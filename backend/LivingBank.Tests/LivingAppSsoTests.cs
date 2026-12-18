using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LivingBank.Api.Domain.Entities;
using LivingBank.Api.Services;
using LivingBank.Tests.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace LivingBank.Tests;

/// <summary>Entrada a partir da LivingAPP: bilhete Ed25519 de 60 s, uso único, sem criar utilizadores.</summary>
public class LivingAppSsoTests : IClassFixture<LivingAppSsoTests.SsoApiFactory>
{
    private const string Origin = "https://livingbank.livingtours.test";
    private const string UserEmail = "maria.sso@livingbank.test";

    // Prefixo SPKI DER de uma chave Ed25519 (OID 1.3.101.112) — seguido dos 32 bytes da chave.
    private static readonly byte[] SpkiPrefix = Convert.FromHexString("302a300506032b6570032100");

    private static readonly Ed25519PrivateKeyParameters Key = NewKey();
    private static readonly Ed25519PrivateKeyParameters OtherKey = NewKey();

    /// <summary>A API de testes com a entrada pela LivingAPP ligada (chave gerada no próprio teste).</summary>
    public class SsoApiFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [LivingAppSsoService.KeySetting] = PublicKeyBase64(Key),
                [LivingAppSsoService.OriginSetting] = Origin + "/",
                [LivingAppSsoService.FrontendUrlSetting] = ""
            }));
        }
    }

    private readonly SsoApiFactory _factory;

    public LivingAppSsoTests(SsoApiFactory factory)
    {
        _factory = factory;
        EnsureUser(_factory).GetAwaiter().GetResult();
    }

    /// <summary>Muda a chave configurada durante um teste (o serviço lê a configuração em cada pedido).</summary>
    private async Task WithKeySetting(string value, Func<Task> action)
    {
        var config = _factory.Services.GetRequiredService<IConfiguration>();
        var previous = config[LivingAppSsoService.KeySetting];
        config[LivingAppSsoService.KeySetting] = value;
        try { await action(); }
        finally { config[LivingAppSsoService.KeySetting] = previous; }
    }

    private static async Task EnsureUser(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await um.FindByEmailAsync(UserEmail) is not null) return;
        var user = new ApplicationUser { UserName = "maria.sso", Email = UserEmail, FullName = "Maria SSO", IsActive = true };
        var created = await um.CreateAsync(user, "Str0ng!Passw0rd");
        Assert.True(created.Succeeded);
        await um.AddToRoleAsync(user, Roles.Viewer);
    }

    private static Ed25519PrivateKeyParameters NewKey() => new(new SecureRandom());

    private static string PublicKeyBase64(Ed25519PrivateKeyParameters key) =>
        Convert.ToBase64String([.. SpkiPrefix, .. key.GeneratePublicKey().GetEncoded()]);

    private static string Ticket(
        Ed25519PrivateKeyParameters key,
        string sub = "Maria.SSO@LivingBank.test",
        string aud = Origin,
        long? iatOffset = 0,
        long expOffset = 60,
        string? jti = null)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var claims = new Dictionary<string, object?>
        {
            ["sub"] = sub,
            ["name"] = "Maria",
            ["aud"] = aud,
            ["iat"] = now + iatOffset,
            ["exp"] = now + expOffset,
            ["jti"] = jti ?? Convert.ToHexString(Guid.NewGuid().ToByteArray()).ToLowerInvariant()
        };
        var body = WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(claims));
        var data = Encoding.ASCII.GetBytes(body);
        var signer = new Ed25519Signer();
        signer.Init(true, key);
        signer.BlockUpdate(data, 0, data.Length);
        return body + "." + WebEncoders.Base64UrlEncode(signer.GenerateSignature());
    }

    private static HttpClient NoRedirect(WebApplicationFactory<Program> f) =>
        f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static Task<HttpResponseMessage> Enter(HttpClient client, string ticket, string next = "/accounts/1") =>
        client.GetAsync($"/api/auth/livingapp?ticket={Uri.EscapeDataString(ticket)}&next={Uri.EscapeDataString(next)}");

    private static Dictionary<string, string> Fragment(HttpResponseMessage res)
    {
        var location = res.Headers.Location!.OriginalString;
        Assert.StartsWith("/sso#", location);
        return location[(location.IndexOf('#') + 1)..].Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
    }

    [Fact]
    public async Task Valid_Ticket_Redirects_With_Working_Jwt_And_Next()
    {
        var client = NoRedirect(_factory);
        var res = await Enter(client, Ticket(Key));

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var fragment = Fragment(res);
        Assert.Equal("/accounts/1", fragment["next"]);
        Assert.Equal("0", fragment["expired"]);

        var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        me.Headers.Authorization = new("Bearer", fragment["token"]);
        var meRes = await client.SendAsync(me);
        Assert.Equal(HttpStatusCode.OK, meRes.StatusCode);
        Assert.Contains(UserEmail, await meRes.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Post_Variant_Returns_Login_Response()
    {
        var res = await _factory.CreateClient().PostAsJsonAsync("/api/auth/livingapp", new { ticket = Ticket(Key) });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrEmpty(doc.RootElement.GetProperty("token").GetString()));
        Assert.Equal("maria.sso", doc.RootElement.GetProperty("userName").GetString());
    }

    [Fact]
    public async Task Wrong_Audience_Is_Rejected()
    {
        var res = await Enter(NoRedirect(_factory), Ticket(Key, aud: "https://outra.livingtours.test"));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Contains("outra aplicação", WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Expired_Ticket_Is_Rejected()
    {
        var res = await Enter(NoRedirect(_factory), Ticket(Key, iatOffset: -120, expOffset: -60));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Contains("expirou", WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Ticket_Issued_In_The_Future_Is_Rejected()
    {
        var res = await Enter(NoRedirect(_factory), Ticket(Key, iatOffset: 120, expOffset: 180));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Reused_Ticket_Is_Rejected()
    {
        var client = NoRedirect(_factory);
        var ticket = Ticket(Key);
        Assert.Equal(HttpStatusCode.Redirect, (await Enter(client, ticket)).StatusCode);

        var second = await Enter(client, ticket);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        Assert.Contains("já usado", WebUtility.HtmlDecode(await second.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Forged_Ticket_Is_Rejected()
    {
        var client = NoRedirect(_factory);

        // Assinado por outra chave.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Enter(client, Ticket(OtherKey))).StatusCode);

        // Claims alteradas depois de assinadas.
        var parts = Ticket(Key).Split('.');
        var tampered = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
            Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(parts[0])).Replace("Maria.SSO", "admin")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Enter(client, tampered + "." + parts[1])).StatusCode);

        // Lixo.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Enter(client, "nada")).StatusCode);
    }

    [Fact]
    public async Task Unknown_Email_Gets_403_And_No_User_Is_Created()
    {
        var res = await Enter(NoRedirect(_factory), Ticket(Key, sub: "desconhecido@livingbank.test"));
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Contains("Não existe nenhum utilizador ativo", WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));

        using var scope = _factory.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await um.FindByEmailAsync("desconhecido@livingbank.test"));
    }

    [Theory]
    [InlineData("//evil.example/x")]
    [InlineData("/\\evil.example")]
    [InlineData("https://evil.example/")]
    [InlineData("")]
    public async Task Unsafe_Next_Falls_Back_To_Root(string next)
    {
        var res = await Enter(NoRedirect(_factory), Ticket(Key), next);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/", Fragment(res)["next"]);
    }

    [Fact]
    public async Task Several_Keys_Accept_Tickets_From_Any_Of_Them()
    {
        var client = NoRedirect(_factory);
        await WithKeySetting($"{PublicKeyBase64(OtherKey)}, {PublicKeyBase64(Key)}", async () =>
        {
            Assert.Equal(HttpStatusCode.Redirect, (await Enter(client, Ticket(Key))).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await Enter(client, Ticket(OtherKey))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await Enter(client, Ticket(NewKey()))).StatusCode);
        });
    }

    [Fact]
    public async Task Feature_Is_Off_When_Key_Is_Empty()
    {
        await WithKeySetting("", async () =>
        {
            var res = await Enter(NoRedirect(_factory), Ticket(Key));
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        });
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/a/b?c=1", "/a/b?c=1")]
    [InlineData("//x", "/")]
    [InlineData("/\\x", "/")]
    [InlineData("x", "/")]
    [InlineData(null, "/")]
    public void SafeNext_Matches_Reference(string? next, string expected) =>
        Assert.Equal(expected, LivingAppSsoService.SafeNext(next));

    [Theory]
    [InlineData("https://LivingBank.LivingTours.com/", "https://livingbank.livingtours.com")]
    [InlineData("https://livingbank.livingtours.com:443/x", "https://livingbank.livingtours.com")]
    [InlineData("http://localhost:5173", "http://localhost:5173")]
    public void NormalizeOrigin_Matches_Url_Origin(string input, string expected) =>
        Assert.Equal(expected, LivingAppSsoService.NormalizeOrigin(input));
}
