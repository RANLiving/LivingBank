namespace LivingBank.Api.Services;

/// <summary>Cálculos puros dos relatórios (testados em LivingBank.Tests).</summary>
public static class ReportMath
{
    /// <summary>Dias até expirar o consentimento; null se não houver data.</summary>
    public static int? DaysUntilConsentExpires(DateTimeOffset? validUntil, DateTimeOffset now)
        => validUntil is null ? null : (int)Math.Floor((validUntil.Value - now).TotalDays);

    /// <summary>Aviso de consentimento: expira dentro de <paramref name="warningDays"/> dias (ou já expirou).</summary>
    public static bool ConsentNeedsWarning(DateTimeOffset? validUntil, DateTimeOffset now, int warningDays = 10)
        => validUntil is not null && validUntil.Value <= now.AddDays(warningDays);

    /// <summary>Média diária do fluxo líquido: soma dos movimentos com sinal / nº de dias da janela.</summary>
    public static decimal AverageDailyNet(IEnumerable<decimal> signedAmounts, int windowDays)
        => windowDays <= 0 ? 0 : decimal.Round(signedAmounts.Sum() / windowDays, 2);

    /// <summary>Saldo projetado para daqui a <paramref name="days"/> dias, mantendo o ritmo médio.</summary>
    public static decimal ProjectBalance(decimal current, decimal averageDailyNet, int days)
        => decimal.Round(current + averageDailyNet * days, 2);

    /// <summary>Dias até o saldo chegar a zero com o ritmo atual; null se não estiver a descer.</summary>
    public static int? RunwayDays(decimal current, decimal averageDailyNet)
    {
        if (averageDailyNet >= 0) return null;
        if (current <= 0) return 0;
        return (int)Math.Floor(current / -averageDailyNet);
    }

    /// <summary>Ritmo diário com stress: entradas reduzidas em <paramref name="incomeDrop"/> (0..1), saídas iguais.</summary>
    public static decimal StressedDailyNet(decimal avgIn, decimal avgOut, decimal incomeDrop)
    {
        var drop = Math.Clamp(incomeDrop, 0m, 1m);
        return decimal.Round(avgIn * (1 - drop) - avgOut, 2);
    }

    /// <summary>Semáforo da conta: vermelho (risco imediato), amarelo (atenção) ou verde.</summary>
    public static string TrafficLight(decimal? runwayDays, bool alertTriggered, bool consentExpired, bool consentWarning)
    {
        if (alertTriggered || consentExpired || (runwayDays.HasValue && runwayDays.Value <= 60)) return "red";
        if (consentWarning || (runwayDays.HasValue && runwayDays.Value <= 180)) return "amber";
        return "green";
    }

    /// <summary>Movimento com sinal: crédito positivo, débito negativo.</summary>
    public static decimal Signed(decimal amount, string creditDebitIndicator)
        => creditDebitIndicator == "CRDT" ? Math.Abs(amount) : -Math.Abs(amount);
}
