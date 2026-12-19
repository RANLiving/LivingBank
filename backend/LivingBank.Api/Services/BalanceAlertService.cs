using LivingBank.Api.Data;
using LivingBank.Api.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LivingBank.Api.Services;

public interface IBalanceAlertService
{
    /// <summary>Avalia o alerta da conta com o saldo atual. Quem chama é que grava (SaveChanges).</summary>
    Task EvaluateAsync(Guid bankAccountId, decimal balance, CancellationToken ct = default);
}

public class BalanceAlertService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender,
    IAuditService auditService,
    ILogger<BalanceAlertService> logger) : IBalanceAlertService
{
    /// <summary>Histerese: rearma só quando o saldo sobe 5% acima do limite.</summary>
    public const decimal RearmFactor = 1.05m;

    public static bool ShouldTrigger(bool isTriggered, decimal balance, decimal minAmount)
        => !isTriggered && balance < minAmount;

    public static bool ShouldRearm(bool isTriggered, decimal balance, decimal minAmount)
        => isTriggered && balance >= minAmount * RearmFactor;

    public async Task EvaluateAsync(Guid bankAccountId, decimal balance, CancellationToken ct = default)
    {
        var rule = await db.BalanceAlertRules
            .Include(r => r.BankAccount)
            .FirstOrDefaultAsync(r => r.BankAccountId == bankAccountId && r.IsActive, ct);
        if (rule is null) return;

        if (ShouldRearm(rule.IsTriggered, balance, rule.MinAmount))
        {
            rule.IsTriggered = false;
            return;
        }
        if (!ShouldTrigger(rule.IsTriggered, balance, rule.MinAmount)) return;

        rule.IsTriggered = true;
        rule.LastTriggeredAt = DateTimeOffset.UtcNow;

        var accountName = rule.BankAccount.DisplayName;
        var currency = rule.BankAccount.Currency;
        var subject = $"LivingBank: saldo baixo em {accountName}";
        var body = $"<p>O saldo de <b>{accountName}</b> ficou abaixo do limite configurado.</p>"
                 + $"<p>Saldo atual: <b>{balance:N2} {currency}</b> · Limite: {rule.MinAmount:N2} {currency}</p>";

        var admins = await userManager.GetUsersInRoleAsync("Admin");
        foreach (var admin in admins.Where(a => a.IsActive && !string.IsNullOrWhiteSpace(a.Email)))
        {
            try
            {
                await emailSender.SendAsync(admin.Email!, subject, body, ct: ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha ao enviar alerta de saldo para {Email}", admin.Email);
            }
        }

        await auditService.LogAsync(null, "Alert.BalanceLow",
            $"Conta {accountName}: saldo {balance:N2} {currency} abaixo de {rule.MinAmount:N2}.", ct);
    }
}
