using System.Net;
using LivingBank.Api.Domain.Entities;
using LivingBank.Api.Dtos;
using LivingBank.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LivingBank.Api.Controllers;

/// <summary>
/// Entrada a partir da LivingAPP. A LivingAPP abre
/// <c>&lt;origem&gt;/api/auth/livingapp?ticket=...&amp;next=/caminho</c>; o bilhete é validado,
/// o utilizador ativo é procurado pelo email (nunca é criado) e recebe o mesmo JWT do login
/// normal. Como o SPA guarda o JWT no localStorage, a resposta redireciona para a rota
/// <c>/sso#token=...&amp;next=...</c> do frontend, que o guarda e segue para <c>next</c>.
/// </summary>
[ApiController]
[Route("api/auth/livingapp")]
[AllowAnonymous]
public class LivingAppSsoController(
    UserManager<ApplicationUser> userManager,
    IJwtTokenService jwtTokenService,
    IAuditService auditService,
    ILivingAppSsoService ssoService,
    IConfiguration configuration) : ControllerBase
{
    public record TicketRequest(string? Ticket);

    /// <summary>Navegação de topo vinda da LivingAPP: valida e redireciona para o frontend.</summary>
    [HttpGet]
    public async Task<IActionResult> Enter([FromQuery] string? ticket, [FromQuery] string? next)
    {
        NoStore();
        var safeNext = LivingAppSsoService.SafeNext(next);
        try
        {
            var login = await SignInAsync(ticket);
            var frontend = FrontendBase();
            var fragment = $"token={Uri.EscapeDataString(login.Token)}" +
                           $"&expired={(login.PasswordExpired ? "1" : "0")}" +
                           $"&next={Uri.EscapeDataString(safeNext)}";
            return Redirect($"{frontend}/sso#{fragment}");
        }
        catch (LivingAppSsoException e)
        {
            return ErrorPage(e.StatusCode, e.Message);
        }
    }

    /// <summary>
    /// Variante para quando o frontend e a API estão em origens diferentes (Vercel + Render):
    /// a LivingAPP abre a rota <c>/sso?ticket=...</c> do frontend, que envia o bilhete aqui.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<LoginResponse>> EnterFromFrontend(TicketRequest request)
    {
        NoStore();
        try
        {
            return Ok(await SignInAsync(request.Ticket));
        }
        catch (LivingAppSsoException e)
        {
            return StatusCode(e.StatusCode, new { error = e.Message });
        }
    }

    private async Task<LoginResponse> SignInAsync(string? ticket)
    {
        var who = ssoService.Verify(ticket);

        var user = await userManager.FindByEmailAsync(who.Email);
        if (user is null || !user.IsActive)
        {
            await auditService.LogAsync(null, "Auth.LivingAppDenied", $"email={who.Email}");
            throw new LivingAppSsoException(
                $"Não existe nenhum utilizador ativo no LivingBank com o email {who.Email}. Peça acesso a um administrador.",
                StatusCodes.Status403Forbidden);
        }

        var roles = await userManager.GetRolesAsync(user);
        // Quem ainda não definiu password entra só pela LivingAPP: não faz sentido obrigá-lo a trocar
        // uma password que não conhece. Para os restantes aplica-se a mesma regra do login normal.
        var passwordExpired = user.PasswordSet && PasswordPolicy.IsExpired(user, roles);
        var token = jwtTokenService.GenerateToken(user, roles, passwordExpired);

        user.LastLoginAt = DateTimeOffset.UtcNow;
        await userManager.UpdateAsync(user);
        await auditService.LogAsync(user.Id, "Auth.LoginLivingApp");

        return new LoginResponse(token, DateTime.UtcNow.AddMinutes(60), user.UserName!, user.FullName, roles, passwordExpired);
    }

    /// <summary>Endereço do frontend quando está noutra origem; vazio = mesma origem (redireciona para "/sso").</summary>
    private string FrontendBase() =>
        (configuration[LivingAppSsoService.FrontendUrlSetting] ?? string.Empty).Trim().TrimEnd('/');

    private void NoStore()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    private ContentResult ErrorPage(int status, string message)
    {
        var html = $$"""
            <!DOCTYPE html>
            <html lang="pt-PT"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>LivingBank</title>
            <style>body{font-family:system-ui,sans-serif;max-width:32rem;margin:15vh auto;padding:0 1rem;color:#222}a{color:#0b5cad}</style>
            </head><body><h1>LivingBank</h1><p>{{WebUtility.HtmlEncode(message)}}</p><p><a href="{{WebUtility.HtmlEncode(FrontendBase())}}/login">Iniciar sessão com utilizador e password</a></p></body></html>
            """;
        return new ContentResult { StatusCode = status, ContentType = "text/html; charset=utf-8", Content = html };
    }
}
