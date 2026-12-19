namespace LivingBank.Api.Domain.Entities;

/// <summary>Conta a pagar (valor negativo) ou a receber (positivo) com data prevista.</summary>
public class PlannedItem
{
    public long Id { get; set; }
    public Guid? BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? Counterparty { get; set; }
    public decimal Amount { get; set; }          // assinado: -1500 = a pagar
    public string Currency { get; set; } = "EUR";
    public DateOnly DueDate { get; set; }
    public PlannedStatus Status { get; set; } = PlannedStatus.Pending;
    public bool RequiresApproval { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum PlannedStatus
{
    Pending = 0,   // por aprovar (se RequiresApproval) ou previsto
    Approved = 1,  // entra na previsão de saldo
    Rejected = 2,
    Paid = 3       // já liquidado: sai da previsão (o movimento real já está no extrato)
}

/// <summary>Orçamento mensal por categoria (opcionalmente por empresa).</summary>
public class Budget
{
    public long Id { get; set; }
    public Guid? CompanyId { get; set; }
    public Company? Company { get; set; }
    public string Category { get; set; } = string.Empty;
    public int Year { get; set; }
    public int Month { get; set; }
    public decimal Amount { get; set; }          // despesa prevista (positivo)
    public string Currency { get; set; } = "EUR";
}
