using LivingBank.Api.Domain.Entities;
using LivingBank.Api.Services;
using Xunit;

namespace LivingBank.Tests;

public class CategoryClassifierTests
{
    private static CategoryRule Rule(string keyword, string category, int priority = 100, bool active = true)
        => new() { Keyword = keyword, Category = category, Priority = priority, IsActive = active };

    [Fact]
    public void Matches_ignoring_case_and_accents()
    {
        var rules = new[] { Rule("Imposto", "Impostos") };
        Assert.Equal("Impostos", CategoryClassifier.Classify("PAGAMENTO IMP\u00D3STO IVA", null, rules));
    }

    [Fact]
    public void Matches_counterparty_as_well_as_description()
    {
        var rules = new[] { Rule("ana silva", "Pessoal") };
        Assert.Equal("Pessoal", CategoryClassifier.Classify("Vencimento", "Ana Silva", rules));
    }

    [Fact]
    public void Falls_back_to_default_when_nothing_matches()
    {
        var rules = new[] { Rule("renda", "Fornecedores") };
        Assert.Equal(CategoryClassifier.Default, CategoryClassifier.Classify("Compra cafe", null, rules));
    }

    [Fact]
    public void Lower_priority_number_wins()
    {
        var rules = new[] { Rule("lisboa", "Viagens", priority: 50), Rule("hotel", "Alojamento", priority: 10) };
        Assert.Equal("Alojamento", CategoryClassifier.Classify("Hotel Lisboa", null, rules));
    }

    [Fact]
    public void Inactive_rules_are_ignored()
    {
        var rules = new[] { Rule("renda", "Fornecedores", active: false) };
        Assert.Equal(CategoryClassifier.Default, CategoryClassifier.Classify("Renda maio", null, rules));
    }

    [Fact]
    public void Empty_keyword_never_matches()
    {
        var rules = new[] { Rule("   ", "Outro") };
        Assert.Equal(CategoryClassifier.Default, CategoryClassifier.Classify("qualquer coisa", null, rules));
    }
}

public class BalanceAlertRulesTests
{
    [Theory]
    [InlineData(false, 99, 100, true)]   // abaixo do limite: dispara
    [InlineData(false, 100, 100, false)] // no limite: não dispara
    [InlineData(true, 10, 100, false)]   // já disparado: não repete
    public void Trigger_only_on_transition(bool triggered, double balance, double min, bool expected)
        => Assert.Equal(expected, LivingBank.Api.Services.BalanceAlertService.ShouldTrigger(triggered, (decimal)balance, (decimal)min));

    [Theory]
    [InlineData(true, 104.99, 100, false)] // dentro da histerese: continua disparado
    [InlineData(true, 105, 100, true)]     // 5% acima: rearma
    [InlineData(false, 500, 100, false)]   // não estava disparado: nada a rearmar
    public void Rearm_needs_five_percent_margin(bool triggered, double balance, double min, bool expected)
        => Assert.Equal(expected, LivingBank.Api.Services.BalanceAlertService.ShouldRearm(triggered, (decimal)balance, (decimal)min));
}

public class BalanceSelectorTests
{
    [Fact]
    public void Prefers_interim_available_when_non_zero()
    {
        var picked = BalanceSelector.Pick(new[] { ("closingBooked", 50m), ("interimAvailable", 120m) });
        Assert.Equal(120m, picked);
    }

    [Fact]
    public void Skips_zero_priority_types()
    {
        var picked = BalanceSelector.Pick(new[] { ("interimAvailable", 0m), ("closingBooked", 75m) });
        Assert.Equal(75m, picked);
    }

    [Fact]
    public void Returns_null_without_balances()
        => Assert.Null(BalanceSelector.Pick(Array.Empty<(string, decimal)>()));
}

