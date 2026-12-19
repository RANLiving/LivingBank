using LivingBank.Api.Middleware;
using Xunit;

namespace LivingBank.Tests;

public class MinAppVersionTests
{
    [Theory]
    [InlineData("2026.12.18-1", "2026.12.18-1", 0)]
    [InlineData("2026.12.18-2", "2026.12.18-1", 1)]
    [InlineData("2026.12.17-9", "2026.12.18-1", -1)]
    [InlineData("2026.12.19-1", "2026.12.18-5", 1)]
    [InlineData("2025.12.31-1", "2026.01.01-1", -1)]
    public void Compare_orders_versions(string a, string b, int sign)
    {
        var result = MinAppVersionMiddleware.Compare(a, b);
        Assert.Equal(sign, Math.Sign(result));
    }
}
