using EcommerceBackend.Infrastructure.Caching;
using StackExchange.Redis;
using Xunit;

namespace EcommerceBackend.UnitTests.Caching;

public sealed class RedisConnectionTests
{
    [Fact]
    public void Outage_does_not_block_requests_by_default()
    {
        var options = RedisConnection.ParseOptions("redis:6379");

        Assert.Equal("redis:6379", Assert.Single(options.EndPoints).ToString()!.Replace("Unspecified/", ""));
        Assert.Equal((2000, 2000, 1), (options.ConnectTimeout, options.AsyncTimeout, options.ConnectRetry));
        Assert.False(options.AbortOnConnectFail);
        Assert.Same(BacklogPolicy.FailFast, options.BacklogPolicy);
    }

    [Fact]
    public void Connection_string_settings_win_except_abort_on_failure()
    {
        var options = RedisConnection.ParseOptions("redis:6379,password=p,connectTimeout=9000,abortConnect=true");

        Assert.Equal(("p", 9000), (options.Password, options.ConnectTimeout));
        Assert.False(options.AbortOnConnectFail);
    }
}
