namespace LivingBank.Api.Services;

/// <summary>
/// Escolhe o saldo principal de uma conta, pela mesma prioridade usada no dashboard
/// (BankAccountsController): primeiro tipo com valor diferente de zero, senão o primeiro disponível.
/// </summary>
public static class BalanceSelector
{
    public static readonly string[] Priority =
        ["interimAvailable", "ITAV", "closingBooked", "CLBD", "expected", "XPCD", "openingBooked", "OPBD", "OTHR"];

    public static decimal? Pick(IEnumerable<(string Type, decimal Amount)> balances)
    {
        var list = balances.ToList();
        if (list.Count == 0) return null;

        foreach (var type in Priority)
        {
            var hit = list.FirstOrDefault(b => b.Type == type);
            if (hit.Type is not null && hit.Amount != 0) return hit.Amount;
        }
        foreach (var type in Priority)
        {
            var hit = list.FirstOrDefault(b => b.Type == type);
            if (hit.Type is not null) return hit.Amount;
        }
        var anyNonZero = list.FirstOrDefault(b => b.Amount != 0);
        if (anyNonZero.Type is not null) return anyNonZero.Amount;
        return list[0].Amount;
    }
}
