using System.Globalization;
using System.Text;
using LivingBank.Api.Domain.Entities;

namespace LivingBank.Api.Services;

/// <summary>Classifica um movimento pela primeira regra de palavra-chave que casar (sem maiúsculas nem acentos).</summary>
public static class CategoryClassifier
{
    public const string Default = "Outros";

    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var sb = new StringBuilder();
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>Sugere uma palavra-chave a partir da contraparte (ou descrição): a primeira palavra com 4+ letras.</summary>
    public static string? SuggestKeyword(string? counterparty, string? description)
    {
        var source = Normalize(string.IsNullOrWhiteSpace(counterparty) ? description : counterparty);
        foreach (var word in source.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var letters = new string(word.Where(char.IsLetter).ToArray());
            if (letters.Length >= 4) return letters;
        }
        return null;
    }

    public static string Classify(string? description, string? counterparty, IEnumerable<CategoryRule> rules)
    {
        var text = Normalize($"{description} {counterparty}");
        foreach (var rule in rules.Where(r => r.IsActive).OrderBy(r => r.Priority).ThenBy(r => r.Id))
        {
            var keyword = Normalize(rule.Keyword);
            if (keyword.Length > 0 && text.Contains(keyword, StringComparison.Ordinal))
                return rule.Category;
        }
        return Default;
    }
}
