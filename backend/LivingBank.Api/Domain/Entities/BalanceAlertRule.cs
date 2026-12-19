namespace LivingBank.Api.Domain.Entities;

/// <summary>Alerta de saldo mínimo por conta (uma regra por conta).</summary>
public class BalanceAlertRule
{
    public Guid BankAccountId { get; set; }
    public BankAccount BankAccount { get; set; } = null!;

    public decimal MinAmount { get; set; }
    public bool IsActive { get; set; } = true;

    // true enquanto o saldo estiver abaixo do limite: evita repetir o alerta a cada sync.
    public bool IsTriggered { get; set; }
    public DateTimeOffset? LastTriggeredAt { get; set; }
}
