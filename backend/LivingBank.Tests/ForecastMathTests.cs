using LivingBank.Api.Services;
using Xunit;

namespace LivingBank.Tests;

public class ForecastMathTests
{
    [Fact]
    public void Average_daily_net_divides_by_window()
        => Assert.Equal(10m, ReportMath.AverageDailyNet(new[] { 300m }, 30));

    [Fact]
    public void Average_daily_net_sums_signed_flows()
        => Assert.Equal(-1.11m, ReportMath.AverageDailyNet(new[] { 100m, -400m, 200m }, 90));

    [Fact]
    public void Average_daily_net_zero_window_is_zero()
        => Assert.Equal(0m, ReportMath.AverageDailyNet(new[] { 100m }, 0));

    [Fact]
    public void Project_applies_rate_to_balance()
        => Assert.Equal(1300m, ReportMath.ProjectBalance(1000m, 10m, 30));

    [Fact]
    public void Runway_null_when_balance_growing()
        => Assert.Null(ReportMath.RunwayDays(500m, 3m));

    [Fact]
    public void Runway_counts_days_to_zero()
        => Assert.Equal(20, ReportMath.RunwayDays(1000m, -50m));

    [Fact]
    public void Runway_zero_when_already_negative()
        => Assert.Equal(0, ReportMath.RunwayDays(-10m, -5m));
}
