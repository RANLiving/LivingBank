using LivingBank.Api.Services;
using Xunit;

namespace LivingBank.Tests;

public class QuickWinTests
{
    [Fact]
    public void Stress_reduces_income_only()
        => Assert.Equal(50m, ReportMath.StressedDailyNet(100m, 30m, 0.2m));

    [Fact]
    public void Stress_drop_is_clamped()
        => Assert.Equal(-30m, ReportMath.StressedDailyNet(100m, 30m, 5m));

    [Fact]
    public void Traffic_red_on_short_runway()
        => Assert.Equal("red", ReportMath.TrafficLight(30, false, false, false));

    [Fact]
    public void Traffic_red_on_triggered_alert()
        => Assert.Equal("red", ReportMath.TrafficLight(null, true, false, false));

    [Fact]
    public void Traffic_red_on_expired_consent()
        => Assert.Equal("red", ReportMath.TrafficLight(null, false, true, false));

    [Fact]
    public void Traffic_amber_on_medium_runway_or_consent_warning()
    {
        Assert.Equal("amber", ReportMath.TrafficLight(120, false, false, false));
        Assert.Equal("amber", ReportMath.TrafficLight(null, false, false, true));
    }

    [Fact]
    public void Traffic_green_otherwise()
        => Assert.Equal("green", ReportMath.TrafficLight(null, false, false, false));
}
