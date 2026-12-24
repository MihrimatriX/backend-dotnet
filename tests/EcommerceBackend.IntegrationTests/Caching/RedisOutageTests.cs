using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using EcommerceBackend.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Testcontainers.Redis;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Caching;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class RedisOutageTests(IntegrationTestFixture fixture)
{
    [Fact]
    public async Task Api_stays_fast_without_redis_and_reconnects_when_it_returns()
    {
        var port = FindFreePort();
        await using var factory = fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Redis:ConnectionString", $"127.0.0.1:{port}");
            builder.UseSetting("RabbitMq:Transport", "InMemory");
        });
        using var client = factory.CreateClient();

        // Yalnızca ilk istek tek bir bağlantı denemesini (2 sn) bekleyebilir.
        await AssertFasterThanAsync(TimeSpan.FromSeconds(5), () => client.GetAsync("/api/product/featured"));
        await AssertFasterThanAsync(TimeSpan.FromSeconds(1), () => client.GetAsync("/api/product/featured"));
        await AssertFasterThanAsync(TimeSpan.FromSeconds(1), () => client.GetAsync("/api/health/ready"));
        Assert.Equal("Degraded", await RedisStatusAsync(client));

        await using var redis = new RedisBuilder("redis:7-alpine").WithPortBinding(port, 6379).Build();
        await redis.StartAsync();

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await RedisStatusAsync(client) != "Healthy")
        {
            Assert.True(DateTime.UtcNow < deadline, "Redis geri geldiği hâlde bağlantı 30 sn içinde kurulmadı.");
            await Task.Delay(500);
        }
    }

    private static async Task AssertFasterThanAsync(TimeSpan limit, Func<Task<HttpResponseMessage>> send)
    {
        var stopwatch = Stopwatch.StartNew();
        using var response = await send();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(stopwatch.Elapsed < limit, $"{response.RequestMessage!.RequestUri} {stopwatch.Elapsed.TotalSeconds:F1} sn sürdü.");
    }

    private static async Task<string?> RedisStatusAsync(HttpClient client)
    {
        using var health = JsonDocument.Parse(await client.GetStringAsync("/api/health"));
        return health.RootElement.GetProperty("entries").EnumerateArray()
            .Single(e => e.GetProperty("name").GetString() == "redis")
            .GetProperty("status").GetString();
    }

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
