using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace LivingBank.Api.Services;

/// <summary>Quem a LivingAPP diz que é (email já em minúsculas).</summary>
public record LivingAppIdentity(string Email, string Name);

/// <summary>Erro ao validar o bilhete da LivingAPP; a mensagem é mostrada ao utilizador (pt-PT).</summary>
public class LivingAppSsoException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public interface ILivingAppSsoService
{
    /// <summary>Verdadeiro quando LIVINGAPP_SSO_KEY e LIVINGAPP_SSO_ORIGIN estão preenchidos.</summary>
    bool IsEnabled { get; }

    /// <summary>Valida o bilhete (assinatura, validade, destino, uso único) ou lança <see cref="LivingAppSsoException"/>.</summary>
    LivingAppIdentity Verify(string? ticket);
}

/// <summary>
/// Entrada a partir da LivingAPP (lançador de aplicações da empresa). O bilhete é
/// base64url(JSON) + "." + base64url(assinatura Ed25519 sobre os bytes ASCII da 1.ª parte),
/// válido 60 s e uma só vez. Replica as verificações de livingapp/scripts/livingapp-sso.js.
/// Configuração (variáveis planas, como nas outras aplicações):
///   LIVINGAPP_SSO_KEY    chave(s) pública(s) Ed25519 em base64 (SPKI DER), separadas por vírgulas
///                        durante a rotação de chaves (a antiga e a nova valem em simultâneo);
///   LIVINGAPP_SSO_ORIGIN endereço público desta aplicação (tem de coincidir com "aud").
/// Com qualquer um vazio a funcionalidade fica desligada.
/// </summary>
public class LivingAppSsoService(IConfiguration configuration) : ILivingAppSsoService
{
    public const string KeySetting = "LIVINGAPP_SSO_KEY";
    public const string OriginSetting = "LIVINGAPP_SSO_ORIGIN";
    public const string FrontendUrlSetting = "LIVINGAPP_SSO_FRONTEND_URL";

    private const string InvalidMessage = "Pedido de entrada inválido.";

    // jti -> exp (segundos unix). Em memória: a API corre num só processo.
    private static readonly ConcurrentDictionary<string, long> UsedTickets = new();

    public bool IsEnabled =>
        !string.IsNullOrWhiteSpace(configuration[KeySetting]) &&
        !string.IsNullOrWhiteSpace(configuration[OriginSetting]);

    public LivingAppIdentity Verify(string? ticket)
    {
        if (!IsEnabled)
            throw new LivingAppSsoException("Entrada pela LivingAPP não configurada (LIVINGAPP_SSO_KEY).", StatusCodes.Status404NotFound);

        var parts = (ticket ?? string.Empty).Split('.');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            throw Invalid();

        byte[] signature;
        try { signature = WebEncoders.Base64UrlDecode(parts[1]); }
        catch (FormatException) { throw Invalid(); }

        var signedBytes = Encoding.ASCII.GetBytes(parts[0]);
        if (!ParseKeys(configuration[KeySetting]!).Any(k => VerifySignature(k, signedBytes, signature)))
            throw Invalid();

        JsonElement claims;
        try
        {
            using var doc = JsonDocument.Parse(WebEncoders.Base64UrlDecode(parts[0]));
            claims = doc.RootElement.Clone();
        }
        catch (Exception e) when (e is FormatException or JsonException) { throw Invalid(); }
        if (claims.ValueKind != JsonValueKind.Object) throw Invalid();

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var exp = ReadNumber(claims, "exp");
        var iat = ReadNumber(claims, "iat");
        if (exp is null || exp < now || (iat is not null && iat > now + 60))
            throw new LivingAppSsoException("O pedido de entrada expirou. Abra de novo a partir da LivingAPP.", StatusCodes.Status401Unauthorized);

        var aud = ReadString(claims, "aud");
        if (aud is null || !string.Equals(NormalizeOrigin(configuration[OriginSetting]!), aud, StringComparison.Ordinal))
            throw new LivingAppSsoException("Pedido de entrada para outra aplicação.", StatusCodes.Status401Unauthorized);

        var jti = ReadString(claims, "jti");
        if (string.IsNullOrEmpty(jti)) throw Invalid();
        foreach (var (key, keyExp) in UsedTickets)
            if (keyExp < now) UsedTickets.TryRemove(key, out _);
        if (!UsedTickets.TryAdd(jti, (long)exp.Value))
            throw new LivingAppSsoException("Pedido de entrada já usado.", StatusCodes.Status401Unauthorized);

        var email = (ReadString(claims, "sub") ?? string.Empty).Trim().ToLowerInvariant();
        if (email.Length == 0) throw Invalid();
        return new LivingAppIdentity(email, ReadString(claims, "name") ?? string.Empty);
    }

    /// <summary>Só caminhos deste site depois da entrada ("/..." mas não "//" nem "/\").</summary>
    public static string SafeNext(string? next) =>
        !string.IsNullOrEmpty(next) && next[0] == '/' && (next.Length == 1 || (next[1] != '/' && next[1] != '\\'))
            ? next
            : "/";

    /// <summary>Equivalente a <c>new URL(origin).origin</c>: esquema://anfitrião[:porta não-padrão], sem caminho.</summary>
    public static string NormalizeOrigin(string origin)
    {
        if (!Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri)) return string.Empty;
        var port = uri.IsDefaultPort ? string.Empty : $":{uri.Port}";
        return $"{uri.Scheme.ToLowerInvariant()}://{uri.IdnHost.ToLowerInvariant()}{port}";
    }

    private static List<Ed25519PublicKeyParameters> ParseKeys(string setting)
    {
        var keys = new List<Ed25519PublicKeyParameters>();
        foreach (var entry in setting.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var der = Convert.FromBase64String(entry);
                if (der.Length < Ed25519PublicKeyParameters.KeySize) continue;
                // A chave "crua" de 32 bytes são os últimos 32 bytes do SPKI DER.
                keys.Add(new Ed25519PublicKeyParameters(der, der.Length - Ed25519PublicKeyParameters.KeySize));
            }
            catch (FormatException)
            {
                // Entrada mal formada: ignora-a (as restantes chaves continuam válidas).
            }
        }
        return keys;
    }

    private static bool VerifySignature(Ed25519PublicKeyParameters key, byte[] data, byte[] signature)
    {
        var signer = new Ed25519Signer();
        signer.Init(false, key);
        signer.BlockUpdate(data, 0, data.Length);
        return signer.VerifySignature(signature);
    }

    private static double? ReadNumber(JsonElement claims, string name) =>
        claims.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static string? ReadString(JsonElement claims, string name) =>
        claims.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static LivingAppSsoException Invalid() => new(InvalidMessage, StatusCodes.Status401Unauthorized);
}
