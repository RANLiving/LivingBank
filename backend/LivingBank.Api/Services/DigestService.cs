using System.Net;
using LivingBank.Api.Data;
using LivingBank.Api.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LivingBank.Api.Services;

public interface IDigestService
{
    /// <summary>Envia avisos de consentimento a expirar e, à segunda-feira de manhã, o resumo semanal. Idempotente.</summary>
    Task RunAsync(DateTimeOffset now, CancellationToken ct = default);
}

public class DigestService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender,
    IAuditService auditService,
    ILogger<DigestService> logger) : IDigestService
{
    public const string ConsentWarningAction = "Consent.Warning";
    public const string WeeklyDigestAction = "Digest.Weekly";

    /// <summary>Resumo semanal: segunda-feira, a partir das 08:00 UTC.</summary>
    public static bool IsWeeklyDigestDue(DateTimeOffset now)
        => now.DayOfWeek == DayOfWeek.Monday && now.Hour >= 8;

    public async Task RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var admins = (await userManager.GetUsersInRoleAsync("Admin"))
            .Where(a => a.IsActive && !string.IsNullOrWhiteSpace(a.Email))
            .Select(a => a.Email!)
            .ToList();
        if (admins.Count == 0) return;

        await SendConsentWarningsAsync(now, admins, ct);

        if (IsWeeklyDigestDue(now))
        {
            var weekAgo = now.AddDays(-6);
            var alreadySent = await db.AuditLogs.AnyAsync(a => a.Action == WeeklyDigestAction && a.Timestamp >= weekAgo, ct);
            if (!alreadySent) await SendWeeklyDigestAsync(now, admins, ct);
        }
    }

    private async Task SendConsentWarningsAsync(DateTimeOffset now, List<string> admins, CancellationToken ct)
    {
        var startOfDay = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var accounts = await db.BankAccounts.Where(a => a.IsActive && a.ConsentValidUntil != null).ToListAsync(ct);

        foreach (var account in accounts)
        {
            if (!ReportMath.ConsentNeedsWarning(account.ConsentValidUntil, now)) continue;

            var idText = account.Id.ToString();
            var warnedToday = await db.AuditLogs.AnyAsync(a => a.Action == ConsentWarningAction
                && a.Timestamp >= startOfDay && a.Details != null && a.Details.Contains(idText), ct);
            if (warnedToday) continue;

            var days = ReportMath.DaysUntilConsentExpires(account.ConsentValidUntil, now);
            var when = days <= 0 ? "já expirou" : $"expira em {days} dia(s)";
            var subject = $"LivingBank: consentimento a expirar — {account.DisplayName}";
            var body = $"<p>O consentimento PSD2 da conta <b>{Enc(account.DisplayName)}</b> {when}.</p>"
                     + "<p>Sem renovação, as sincronizações param. Renova em Ligar conta.</p>";

            await SendToAsync(admins, subject, body, ct);
            await auditService.LogAsync(null, ConsentWarningAction, $"{{\"bankAccountId\":\"{idText}\"}}", ct);
        }
    }

    private async Task SendWeeklyDigestAsync(DateTimeOffset now, List<string> admins, CancellationToken ct)
    {
        var since = DateOnly.FromDateTime(now.UtcDateTime.AddDays(-7));
        var accounts = await db.BankAccounts.Where(a => a.IsActive).OrderBy(a => a.DisplayName).ToListAsync(ct);

        var rows = new List<AccountWeek>();
        foreach (var a in accounts)
        {
            var latest = await db.Balances.Where(b => b.BankAccountId == a.Id)
                .OrderByDescending(b => b.FetchedAt).FirstOrDefaultAsync(ct);
            var flows = await db.Transactions
                .Where(t => t.BankAccountId == a.Id && t.BookingDate >= since)
                .Select(t => new { t.Amount, t.CreditDebitIndicator })
                .ToListAsync(ct);
            var alert = await db.BalanceAlertRules.FirstOrDefaultAsync(r => r.BankAccountId == a.Id, ct);

            rows.Add(new AccountWeek(
                a.DisplayName,
                latest?.Amount,
                a.Currency,
                flows.Sum(f => ReportMath.Signed(f.Amount, f.CreditDebitIndicator)),
                flows.Count,
                alert?.IsTriggered ?? false));
        }

        var subject = $"LivingBank: resumo semanal ({now:dd/MM/yyyy})";
        await SendToAsync(admins, subject, BuildWeeklyHtml(rows), ct);
        await auditService.LogAsync(null, WeeklyDigestAction, $"{rows.Count} conta(s)", ct);
        logger.LogInformation("Resumo semanal enviado a {Count} administradores", admins.Count);
    }

    public record AccountWeek(string Name, decimal? Balance, string Currency, decimal NetWeek, int Movements, bool LowBalance);

    private static readonly System.Globalization.CultureInfo PtPt = System.Globalization.CultureInfo.GetCultureInfo("pt-PT");

    /// <summary>HTML do resumo semanal (função pura, testável).</summary>
    public static string BuildWeeklyHtml(IReadOnlyList<AccountWeek> rows)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("<h3>Resumo semanal das contas</h3><table border=\"1\" cellpadding=\"6\" style=\"border-collapse:collapse\">");
        sb.Append("<tr><th>Conta</th><th>Saldo</th><th>Fluxo 7 dias</th><th>Movimentos</th><th>Alerta</th></tr>");
        foreach (var r in rows)
        {
            var balance = r.Balance.HasValue ? $"{r.Balance.Value.ToString("N2", PtPt)} {r.Currency}" : "—";
            var net = $"{r.NetWeek.ToString("N2", PtPt)} {r.Currency}";
            var alert = r.LowBalance ? "<b style=\"color:#c62828\">saldo baixo</b>" : "ok";
            sb.Append($"<tr><td>{Enc(r.Name)}</td><td>{balance}</td><td>{net}</td><td>{r.Movements}</td><td>{alert}</td></tr>");
        }
        sb.Append("</table>");
        return sb.ToString();
    }

    private async Task SendToAsync(List<string> to, string subject, string body, CancellationToken ct)
    {
        foreach (var email in to)
        {
            try
            {
                await emailSender.SendAsync(email, subject, body, ct: ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha ao enviar email de resumo para {Email}", email);
            }
        }
    }

    private static string Enc(string s) => WebUtility.HtmlEncode(s);
}
