using System.Text;

namespace LivingBank.Api.Services;

/// <summary>Regras puras de planeamento, orçamento e exportação (testadas em LivingBank.Tests).</summary>
public static class PlanningMath
{
    /// <summary>Pagamentos acima do limite precisam de aprovação de um segundo responsável.</summary>
    public static bool RequiresApproval(decimal amount, decimal threshold)
        => amount < 0 && Math.Abs(amount) >= threshold;

    /// <summary>Quem criou não pode aprovar o próprio pagamento (segregação de funções).</summary>
    public static bool CanApprove(Guid? createdBy, Guid approver)
        => createdBy is null || createdBy.Value != approver;

    /// <summary>Variância do orçamento: positivo = abaixo do orçamento; negativo = estouro.</summary>
    public static decimal Variance(decimal budget, decimal actual) => budget - actual;

    /// <summary>Percentagem executada (0 se não houver orçamento).</summary>
    public static decimal ExecutionPercent(decimal budget, decimal actual)
        => budget <= 0 ? 0 : decimal.Round(actual / budget * 100m, 1);

    /// <summary>Escapa um campo CSV (aspas duplicadas; campo entre aspas se tiver separador, aspas ou quebra de linha).</summary>
    public static string CsvField(string? value, char separator = ';')
    {
        var v = value ?? string.Empty;
        if (v.IndexOfAny(new[] { separator, '"', '\n', '\r' }) < 0) return v;
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>Linha CSV a partir de campos; separador ponto e vírgula (padrão em Excel pt-PT).</summary>
    public static string CsvLine(IEnumerable<string?> fields, char separator = ';')
        => string.Join(separator, fields.Select(f => CsvField(f, separator)));

    public static string FormatAmount(decimal value) => value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}
