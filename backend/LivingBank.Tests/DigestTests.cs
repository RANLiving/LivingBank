using LivingBank.Api.Services;
using Xunit;

namespace LivingBank.Tests;

public class DigestTests
{
    [Fact]
    public void Weekly_digest_due_on_monday_morning()
        => Assert.True(DigestService.IsWeeklyDigestDue(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Weekly_digest_not_due_before_eight()
        => Assert.False(DigestService.IsWeeklyDigestDue(new DateTimeOffset(2026, 12, 21, 7, 59, 0, TimeSpan.Zero)));

    [Fact]
    public void Weekly_digest_not_due_on_other_days()
        => Assert.False(DigestService.IsWeeklyDigestDue(new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Weekly_html_escapes_account_name_and_flags_low_balance()
    {
        var html = DigestService.BuildWeeklyHtml(new[]
        {
            new DigestService.AccountWeek("<script>X</script>", 1234.5m, "EUR", -50m, 3, true)
        });
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("saldo baixo", html);
        Assert.Contains("234,50 EUR", html);
    }

    [Fact]
    public void Weekly_html_shows_dash_without_balance()
    {
        var html = DigestService.BuildWeeklyHtml(new[]
        {
            new DigestService.AccountWeek("Conta", null, "EUR", 0m, 0, false)
        });
        Assert.Contains("<td>—</td>", html);
        Assert.Contains(">ok<", html);
    }
}
