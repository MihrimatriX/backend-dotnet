using EcommerceBackend.Application.Abstractions.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EcommerceBackend.IntegrationTests.Support;

/// <summary>
/// Testcontainers ile verilen gerçek Postgres, Redis ve RabbitMQ bağlantılarıyla API host'u üretir.
/// </summary>
public sealed class EcommerceWebApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary><c>Auth:AdminEmails</c> listesinde olup henüz kaydolmamış adresler.</summary>
    public const string UnclaimedAdminEmail = "future-admin@corp.example";
    public const string SecondUnclaimedAdminEmail = "second-admin@corp.example";

    private readonly string _postgresConnectionString;
    private readonly string _redisConnectionString;
    private readonly string _rabbitHost;
    private readonly ushort _rabbitPort;

    public InMemoryEmailCapture EmailCapture { get; } = new();

    public EcommerceWebApplicationFactory(
        string postgresConnectionString,
        string redisConnectionString,
        string rabbitHost,
        ushort rabbitPort)
    {
        _postgresConnectionString = postgresConnectionString;
        _redisConnectionString = redisConnectionString;
        _rabbitHost = rabbitHost;
        _rabbitPort = rabbitPort;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Integration");

        var sutContentRoot = Path.GetDirectoryName(typeof(Program).Assembly.Location)
            ?? AppContext.BaseDirectory;
        builder.UseContentRoot(sutContentRoot);

        // UseSetting, WebApplicationFactory + minimal Program.cs ile appsettings üzerine güvenilir şekilde yazar.
        builder.UseSetting("ConnectionStrings:DefaultConnection", _postgresConnectionString);
        builder.UseSetting("Database:Provider", "Npgsql");
        builder.UseSetting("Redis:ConnectionString", _redisConnectionString);
        builder.UseSetting("Redis:InstanceName", "Test:");
        builder.UseSetting("RabbitMq:Transport", "RabbitMq");
        builder.UseSetting("RabbitMq:Host", _rabbitHost);
        builder.UseSetting("RabbitMq:Port", _rabbitPort.ToString());
        builder.UseSetting("RabbitMq:VirtualHost", "/");
        builder.UseSetting("RabbitMq:Username", "ecommerce");
        builder.UseSetting("RabbitMq:Password", "ecommerce_test");
        builder.UseSetting("Checkout:SimulatedPaymentDeclinePercent", "0");
        builder.UseSetting("Checkout:DemoFulfillmentEnabled", "true");
        // 0 ve 1 appsettings.Integration.json'daki demo yöneticileridir.
        builder.UseSetting("Auth:AdminEmails:2", UnclaimedAdminEmail);
        builder.UseSetting("Auth:AdminEmails:3", SecondUnclaimedAdminEmail);
        builder.UseSetting("Jwt:Key", "integration-test-secret-key-at-least-32-chars-long!!");
        builder.UseSetting("Jwt:Issuer", "EcommerceBackend");
        builder.UseSetting("Jwt:Audience", "EcommerceUsers");
        builder.UseSetting("Jwt:ExpirationInMinutes", "120");
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Warning");
        builder.UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore", "Warning");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailCapture);
        });
    }
}
