using System.Net.Sockets;
using EcommerceBackend.Application.Abstractions.Caching;
using EcommerceBackend.Application.Abstractions.Email;
using EcommerceBackend.Application.Abstractions.Messaging;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Security;
using EcommerceBackend.Application.Services;
using EcommerceBackend.Infrastructure.Caching;
using EcommerceBackend.Infrastructure.Data;
using EcommerceBackend.Infrastructure.Email;
using EcommerceBackend.Infrastructure.Messaging.Consumers;
using EcommerceBackend.Infrastructure.Messaging.Outbox;
using EcommerceBackend.Infrastructure.Options;
using MassTransit;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace EcommerceBackend.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    private static readonly TimeSpan RedisHealthCheckTimeout = TimeSpan.FromSeconds(3);

    private static string ResolveRedisConnectionString(this IConfiguration configuration) =>
        configuration["Redis:ConnectionString"]
        ?? configuration.GetConnectionString("Redis")
        ?? "localhost:6379";

    /// <summary>
    /// Redis dağıtık önbellek, katalog önbelleği, e-posta, TOTP ve MassTransit (RabbitMQ veya InMemory).
    /// </summary>
    public static IServiceCollection AddEcommerceInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RedisInfrastructureOptions>(configuration.GetSection(RedisInfrastructureOptions.SectionName));
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.Configure<CatalogCacheOptions>(configuration.GetSection(CatalogCacheOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<RefreshTokenOptions>(configuration.GetSection(RefreshTokenOptions.SectionName));
        services.Configure<DataRetentionOptions>(configuration.GetSection(DataRetentionOptions.SectionName));

        var redisOptions = RedisConnection.ParseOptions(configuration.ResolveRedisConnectionString());
        var redisSection = configuration.GetSection(RedisInfrastructureOptions.SectionName)
            .Get<RedisInfrastructureOptions>() ?? new RedisInfrastructureOptions();

        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));
        services.AddStackExchangeRedisCache(options => options.InstanceName = redisSection.InstanceName);
        services.AddOptions<RedisCacheOptions>().Configure<IServiceProvider>((options, sp) =>
            options.ConnectionMultiplexerFactory = () => Task.FromResult(sp.GetRequiredService<IConnectionMultiplexer>()));

        services.AddSingleton<ICatalogReadCache, RedisCatalogReadCache>();
        services.AddSingleton<ITotpService, TotpService>();
        services.AddScoped<ISecondFactorService, SecondFactorService>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<EmailQueue>();
        services.AddSingleton<IEmailQueue>(sp => sp.GetRequiredService<EmailQueue>());
        services.AddHostedService(sp => sp.GetRequiredService<EmailQueue>());
        services.AddPaymentGateway(configuration);
        services.AddScoped<IIntegrationEventPublisher, OutboxIntegrationEventPublisher>();
        services.AddScoped<OutboxProcessor>();
        services.AddHostedService<OutboxProcessorHostedService>();

        var rabbit = configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>() ?? new RabbitMqOptions();
        var transport = rabbit.Transport.Trim();

        services.AddMassTransit(busConfiguration =>
        {
            busConfiguration.AddConsumer<OrderPlacedConsumer>(c => c.UseMessageRetry(ConfigureEmailRetry));
            busConfiguration.AddConsumer<OrderStatusChangedConsumer>(c => c.UseMessageRetry(ConfigureEmailRetry));

            if (string.Equals(transport, "RabbitMq", StringComparison.OrdinalIgnoreCase))
            {
                busConfiguration.UsingRabbitMq((context, cfg) =>
                {
                    var amqpPort = rabbit.Port == 0 ? (ushort)5672 : rabbit.Port;
                    cfg.Host(rabbit.Host, amqpPort, rabbit.VirtualHost, h =>
                    {
                        h.Username(rabbit.Username);
                        h.Password(rabbit.Password);
                    });

                    cfg.ConfigureEndpoints(context);
                });
            }
            else
            {
                busConfiguration.UsingInMemory((context, cfg) => { cfg.ConfigureEndpoints(context); });
            }
        });

        return services;
    }

    /// <summary>
    /// Geçici SMTP hatalarında yaklaşık 1 dakika 40 saniye boyunca yeniden dener; sonra mesaj <c>*_error</c> kuyruğuna düşer.
    /// Kapanış sırasındaki istisnalar denenmez: elenmiş IServiceProvider'a scope açmak yalnızca log kirliliği üretir.
    /// </summary>
    private static void ConfigureEmailRetry(IRetryConfigurator retry)
    {
        retry.Intervals(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60));
        retry.Ignore<ObjectDisposedException>();
        retry.Ignore<OperationCanceledException>();
    }

    private static void AddPaymentGateway(this IServiceCollection services, IConfiguration configuration)
    {
        var payment = configuration.GetSection(PaymentOptions.SectionName).Get<PaymentOptions>() ?? new PaymentOptions();
        if (!string.Equals(payment.Provider.Trim(), PaymentOptions.SimulatorProvider, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Bilinmeyen Payment:Provider: '{payment.Provider}'. Desteklenen: {PaymentOptions.SimulatorProvider}.");

        services.AddScoped<IPaymentGateway, SimulatedPaymentGateway>();
    }

    public static IHealthChecksBuilder AddEcommerceInfrastructureHealthChecks(
        this IHealthChecksBuilder healthChecks,
        IConfiguration configuration)
    {
        // Veritabanı (PostgreSQL / SQLite): erişilemezse Unhealthy ve readiness 503 döner.
        healthChecks.AddCheck<DatabaseHealthCheck>(
            "database",
            failureStatus: HealthStatus.Unhealthy,
            tags: new[] { "infra", "db", "ready" });

        // Redis yalnızca katalog önbelleği (§6: opsiyonel): erişilemezse Degraded, API çalışmaya devam eder.
        healthChecks.AddRedis(
            sp => sp.GetRequiredService<IConnectionMultiplexer>(),
            name: "redis",
            failureStatus: HealthStatus.Degraded,
            tags: new[] { "infra", "cache", "ready" },
            timeout: RedisHealthCheckTimeout);

        var rabbit = configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>() ?? new RabbitMqOptions();
        if (!string.Equals(rabbit.Transport, "RabbitMq", StringComparison.OrdinalIgnoreCase))
            return healthChecks;

        // AspNetCore.HealthChecks.Rabbitmq, RabbitMQ.Client 6 API kullanır; MassTransit 8 ise Client 7 getirir (IModel uyumsuz).
        var amqpHost = rabbit.Host;
        var amqpPort = rabbit.Port == 0 ? 5672 : rabbit.Port;
        healthChecks.AddAsyncCheck(
            "rabbitmq",
            async (ct) =>
            {
                try
                {
                    using var tcp = new TcpClient();
                    await tcp.ConnectAsync(amqpHost, amqpPort, ct).ConfigureAwait(false);
                    return HealthCheckResult.Healthy();
                }
                catch (Exception ex)
                {
                    return HealthCheckResult.Unhealthy("AMQP port unreachable", ex);
                }
            },
            tags: new[] { "infra", "messaging", "ready" });

        return healthChecks;
    }

    private sealed class DatabaseHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var canConnect = await db.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false);
                return canConnect
                    ? HealthCheckResult.Healthy("Database connection succeeded")
                    : HealthCheckResult.Unhealthy("Database connection returned false");
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Unhealthy("Database unreachable", ex);
            }
        }
    }
}
