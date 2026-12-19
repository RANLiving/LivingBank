namespace LivingBank.Api.Domain.Entities;

/// <summary>Grupo de possível duplicado marcado pelo utilizador como "não é duplicado".</summary>
public class DuplicateDismissal
{
    public long Id { get; set; }
    public Guid BankAccountId { get; set; }
    public DateOnly BookingDate { get; set; }
    public decimal Amount { get; set; }
    public string Counterparty { get; set; } = string.Empty; // normalizado (minúsculas)
    public Guid? DismissedByUserId { get; set; }
    public DateTimeOffset DismissedAt { get; set; } = DateTimeOffset.UtcNow;
}
