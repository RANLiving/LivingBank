using LivingBank.Api.Services;
using Xunit;

namespace LivingBank.Tests;

public class ReportMathTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Consent_without_date_has_no_warning()
    {
        Assert.Null(ReportMath.DaysUntilConsentExpires(null, Now));
        Assert.False(ReportMath.ConsentNeedsWarning(null, Now));
    }

    [Fact]
    public void Consent_expiring_within_ten_days_warns()
        => Assert.True(ReportMath.ConsentNeedsWarning(Now.AddDays(9), Now));

    [Fact]
    public void Consent_far_away_does_not_warn()
        => Assert.False(ReportMath.ConsentNeedsWarning(Now.AddDays(30), Now));

    [Fact]
    public void Expired_consent_warns()
        => Assert.True(ReportMath.ConsentNeedsWarning(Now.AddDays(-1), Now));

    [Fact]
    public void Days_until_expiry_rounds_down()
        => Assert.Equal(4, ReportMath.DaysUntilConsentExpires(Now.AddDays(4.5), Now));

    [Theory]
    [InlineData(100.0, "CRDT", 100.0)]
    [InlineData(100.0, "DBIT", -100.0)]
    [InlineData(-40.0, "DBIT", -40.0)]
    [InlineData(-40.0, "CRDT", 40.0)]
    public void Signed_amount_follows_indicator(double amount, string indicator, double expected)
        => Assert.Equal((decimal)expected, ReportMath.Signed((decimal)amount, indicator));
}
