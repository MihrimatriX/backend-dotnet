using EcommerceBackend.Application.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace EcommerceBackend.Infrastructure.Messaging.Outbox;

public sealed class OutboxProcessorHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<DataRetentionOptions> retentionOptions,
    ILogger<OutboxProcessorHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Outbox processor started.");
        // İlk temizlik açılışta yapılır; sık yeniden başlayan süreçlerde de hiç atlanmaz.
        var lastCleanup = DateTime.MinValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<OutboxProcessor>();

                var processed = await processor.ProcessBatchAsync(batchSize: 50, stoppingToken).ConfigureAwait(false);

                if (DateTime.UtcNow - lastCleanup >= CleanupInterval)
                {
                    var cleaned = await processor.CleanupExpiredRecordsAsync(retentionOptions.Value, stoppingToken).ConfigureAwait(false);
                    if (cleaned > 0)
                        logger.LogInformation("Cleaned up {Count} expired outbox, token and login-history records.", cleaned);
                    lastCleanup = DateTime.UtcNow;
                }

                await Task.Delay(processed > 0 ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(2), stoppingToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // graceful shutdown
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox processor loop error.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ConfigureAwait(false);
            }
        }

        logger.LogInformation("Outbox processor stopped.");
    }
}
