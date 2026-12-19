using LivingBank.Api.Services;
using Xunit;

namespace LivingBank.Tests;

public class PlanningTests
{
    [Fact]
    public void Large_outflow_requires_approval()
        => Assert.True(PlanningMath.RequiresApproval(-1500m, 1000m));

    [Fact]
    public void Small_outflow_and_inflow_do_not_require_approval()
    {
        Assert.False(PlanningMath.RequiresApproval(-200m, 1000m));
        Assert.False(PlanningMath.RequiresApproval(5000m, 1000m));
    }

    [Fact]
    public void Creator_cannot_approve_own_item()
    {
        var user = Guid.NewGuid();
        Assert.False(PlanningMath.CanApprove(user, user));
        Assert.True(PlanningMath.CanApprove(user, Guid.NewGuid()));
    }

    [Fact]
    public void Variance_positive_when_under_budget()
        => Assert.Equal(300m, PlanningMath.Variance(1000m, 700m));

    [Fact]
    public void Variance_negative_when_over_budget()
        => Assert.Equal(-200m, PlanningMath.Variance(1000m, 1200m));

    [Fact]
    public void Execution_percent_zero_without_budget()
        => Assert.Equal(0m, PlanningMath.ExecutionPercent(0m, 500m));

    [Fact]
    public void Execution_percent_rounds_one_decimal()
        => Assert.Equal(66.7m, PlanningMath.ExecutionPercent(300m, 200m));

    [Fact]
    public void Csv_quotes_fields_with_separator_and_escapes_quotes()
        => Assert.Equal("\"Pagamento; \"\"urgente\"\"\";10,00", PlanningMath.CsvLine(new[] { "Pagamento; \"urgente\"", "10,00" }));

    [Fact]
    public void Csv_plain_fields_unchanged()
        => Assert.Equal("a;b;c", PlanningMath.CsvLine(new[] { "a", "b", "c" }));

    [Fact]
    public void Amount_uses_dot_decimal()
        => Assert.Equal("-1500.50", PlanningMath.FormatAmount(-1500.5m));
}
