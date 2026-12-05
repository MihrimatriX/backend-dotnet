using System.Net;
using System.Text.Json;
using EcommerceBackend.IntegrationTests.Support;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Health;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class HealthAndInfraTests
{
    private readonly HttpClient _client;

    public HealthAndInfraTests(IntegrationTestFixture fixture)
    {
        _client = fixture.Factory.CreateClient();
    }

    [Fact]
    public async Task Root_returns_running_message()
    {
        var text = await _client.GetStringAsync("/");
        Assert.Contains("E-Commerce API", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Liveness_health_returns_ok()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadAsStringAsync()).Trim();
        Assert.Equal("OK", body);
    }

    [Fact]
    public async Task Api_health_reports_database_redis_and_rabbitmq()
    {
        var response = await _client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        var root = doc.RootElement;

        Assert.Equal("Healthy", root.GetProperty("status").GetString());

        var entries = root.GetProperty("entries");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in entries.EnumerateArray())
        {
            if (item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                names.Add(n.GetString()!);
        }

        Assert.Contains("self", names);
        Assert.Contains("database", names);
        Assert.Contains("redis", names);
        Assert.Contains("rabbitmq", names);
    }

    [Fact]
    public async Task Readiness_probe_checks_dependencies_and_returns_ready()
    {
        var response = await _client.GetAsync("/api/health/ready");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Ready", doc.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Custom_metrics_returns_live_database_product_counts_and_http_totals()
    {
        await _client.GetAsync("/api/category");
        var response = await _client.GetAsync("/api/metrics/custom");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("products").GetProperty("inStock").GetInt32() > 0);
        Assert.True(doc.RootElement.GetProperty("httpRequests").GetProperty("total").GetInt64() >= 1);
    }

    [Fact]
    public async Task Test_endpoints_match_api_contract_backend_and_service_fields()
    {
        foreach (var path in new[] { "/api/test/hello", "/api/test/health", "/api/test/info" })
        {
            var res = await _client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            Assert.Equal("dotnet", doc.RootElement.GetProperty("backend").GetString());
            if (path == "/api/test/info")
                Assert.Equal("ecommerce-backend-dotnet", doc.RootElement.GetProperty("service").GetString());
        }
    }
}
