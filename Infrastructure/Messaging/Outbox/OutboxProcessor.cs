using System.Text.Json;
using EcommerceBackend.Application.IntegrationEvents;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Infrastructure.Messaging.Outbox;

public sealed class OutboxProcessor(
    IServiceScopeFactory scopeFactory,
    IPublishEndpoint publishEndpoint,
    ILogger<OutboxProcessor> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);

    /// <summary>Bu kadar başarısız denemeden sonra mesaj atlanır (dead-letter); <c>LastError</c> nedeni tutar.</summary>
    public const int MaxAttempts = 10;

    private static readonly IReadOnlyDictionary<string, Type> KnownTypes = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        // Stable keys: AssemblyQualifiedName ile yazıldığı için genelde birebir eşleşir; yine de FullName fallback var.
        { typeof(OrderPlacedIntegrationEvent).AssemblyQualifiedName!, typeof(OrderPlacedIntegrationEvent) },
        { typeof(OrderPlacedIntegrationEvent).FullName!, typeof(OrderPlacedIntegrationEvent) },
        { typeof(OrderStatusChangedIntegrationEvent).AssemblyQualifiedName!, typeof(OrderStatusChangedIntegrationEvent) },
        { typeof(OrderStatusChangedIntegrationEvent).FullName!, typeof(OrderStatusChangedIntegrationEvent) },
    };

    /// <summary>Üstel geri çekilme: 2s, 4s, 8s … en fazla 10 dakika.</summary>
    public static TimeSpan ComputeBackoff(int attempts)
    {
        var clamped = Math.Clamp(attempts, 1, 10);
        var seconds = Math.Min(600, Math.Pow(2, clamped));
        return TimeSpan.FromSeconds(seconds);
    }

    public async Task<int> ProcessBatchAsync(int batchSize, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var now = DateTime.UtcNow;
        var claimed = await ClaimPendingBatchAsync(db, batchSize, now, ct).ConfigureAwait(false);
        if (claimed.Count == 0)
            return 0;

        var processed = 0;

        foreach (var msg in claimed)
        {
            ct.ThrowIfCancellationRequested();
            var attemptTime = DateTime.UtcNow;

            try
            {
                if (!TryDeserialize(msg.Type, msg.Payload, out var integrationEvent))
                {
                    // Tekrar denemek düzeltmez: hemen dead-letter (Attempts = MaxAttempts) yap.
                    msg.Attempts = MaxAttempts;
                    msg.LastError = $"Unknown outbox message type: '{msg.Type}'";
                    msg.LockedUntilUtc = null;
                    msg.NextAttemptAtUtc = null;
                    msg.UpdatedAt = attemptTime;
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    logger.LogError("Outbox message {OutboxId} has unknown type {Type}; dead-lettered", msg.Id, msg.Type);
                    continue;
                }

                await publishEndpoint.Publish(integrationEvent, integrationEvent.GetType(), ct).ConfigureAwait(false);

                msg.ProcessedAtUtc = attemptTime;
                msg.Attempts += 1;
                msg.LastError = null;
                msg.LockedUntilUtc = null;
                msg.NextAttemptAtUtc = null;
                msg.UpdatedAt = attemptTime;
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                processed += 1;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                msg.Attempts += 1;
                msg.LastError = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
                msg.LockedUntilUtc = null;
                msg.NextAttemptAtUtc = msg.Attempts >= MaxAttempts
                    ? null
                    : attemptTime.Add(ComputeBackoff(msg.Attempts));
                msg.UpdatedAt = attemptTime;
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                logger.LogError(
                    ex,
                    "Outbox publish failed for {OutboxId} type {Type} (attempt {Attempts}/{Max})",
                    msg.Id,
                    msg.Type,
                    msg.Attempts,
                    MaxAttempts);
            }
        }

        return processed;
    }

    /// <summary>
    /// İşlenmiş eski outbox kayıtlarını, süresi dolmuş token'ları, kullanılmış/iptal edilmiş güvenlik kodlarını ve
    /// saklama süresini aşan giriş geçmişini siler.
    /// </summary>
    public async Task<int> CleanupExpiredRecordsAsync(DataRetentionOptions retention, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var now = DateTime.UtcNow;
        var outboxCutoff = now.AddDays(-retention.ProcessedOutboxDays);

        var total = await db.OutboxMessages
            .Where(m => m.ProcessedAtUtc != null && m.ProcessedAtUtc < outboxCutoff)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        total += await db.RevokedTokens
            .Where(rt => rt.ExpiresAtUtc < now)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        // Döndürülmüş ama süresi dolmamış refresh token'lar yeniden kullanım tespiti için kalır.
        total += await db.RefreshTokens
            .Where(rt => rt.ExpiresAtUtc < now)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        total += await db.UserSecurityTokens
            .Where(t => t.ExpiresAtUtc < now || t.UsedAtUtc != null || !t.IsActive)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        if (retention.LoginHistoryDays > 0)
        {
            var loginCutoff = now.AddDays(-retention.LoginHistoryDays);
            total += await db.LoginHistories
                .Where(h => h.LoginAt < loginCutoff)
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);
        }

        return total;
    }

    /// <summary>
    /// PostgreSQL'de <c>FOR UPDATE SKIP LOCKED</c> ile yatay ölçeklenebilir kiralama (lease); SQLite'da standart sorgu.
    /// </summary>
    private static async Task<List<OutboxMessage>> ClaimPendingBatchAsync(
        ApplicationDbContext db,
        int batchSize,
        DateTime now,
        CancellationToken ct)
    {
        var leaseUntil = now.Add(LeaseDuration);

        if (db.Database.IsNpgsql())
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            var batch = await db.OutboxMessages
                .FromSqlInterpolated(
                    $"""
                     SELECT * FROM outbox_messages
                     WHERE is_active = TRUE
                       AND processed_at_utc IS NULL
                       AND attempts < {MaxAttempts}
                       AND (next_attempt_at_utc IS NULL OR next_attempt_at_utc <= {now})
                       AND (locked_until_utc IS NULL OR locked_until_utc <= {now})
                     ORDER BY occurred_at_utc, id
                     LIMIT {batchSize}
                     FOR UPDATE SKIP LOCKED
                     """)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            foreach (var msg in batch)
                msg.LockedUntilUtc = leaseUntil;

            if (batch.Count > 0)
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

            await tx.CommitAsync(ct).ConfigureAwait(false);
            return batch;
        }

        var sqliteBatch = await db.OutboxMessages
            .Where(m => m.IsActive
                && m.ProcessedAtUtc == null
                && m.Attempts < MaxAttempts
                && (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= now)
                && (m.LockedUntilUtc == null || m.LockedUntilUtc <= now))
            .OrderBy(m => m.OccurredAtUtc)
            .ThenBy(m => m.Id)
            .Take(batchSize)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        foreach (var msg in sqliteBatch)
            msg.LockedUntilUtc = leaseUntil;

        if (sqliteBatch.Count > 0)
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return sqliteBatch;
    }

    private static bool TryDeserialize(string typeKey, string payload, out object integrationEvent)
    {
        integrationEvent = null!;

        // Yalnızca beyaz listedeki tipler: DB'deki string'den rastgele tip yüklenmez.
        if (!KnownTypes.TryGetValue(typeKey, out var type))
            return false;

        var obj = JsonSerializer.Deserialize(payload, type, JsonOptions);
        if (obj == null)
            return false;

        integrationEvent = obj;
        return true;
    }
}
