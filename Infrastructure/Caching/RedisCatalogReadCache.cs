using System.Text.Json;
using EcommerceBackend.Application.Abstractions.Caching;
using Microsoft.Extensions.Caching.Distributed;

namespace EcommerceBackend.Infrastructure.Caching;

/// <summary>
/// Redis üzerinden katalog önbelleği. Önbellek isteğe bağlıdır (§6): Redis'e ulaşılamazsa okuma ıska sayılır,
/// yazma/silme atlanır ve kısa bir devre kesici (30 sn) sonraki isteklerin 5 sn timeout beklemesini önler.
/// </summary>
public sealed class RedisCatalogReadCache : ICatalogReadCache
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan CircuitOpenDuration = TimeSpan.FromSeconds(30);

    private readonly IDistributedCache _cache;
    private readonly ILogger<RedisCatalogReadCache> _logger;
    private long _circuitOpenUntilTicks;

    public RedisCatalogReadCache(IDistributedCache cache, ILogger<RedisCatalogReadCache> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    private bool IsCircuitOpen() => DateTime.UtcNow.Ticks < Interlocked.Read(ref _circuitOpenUntilTicks);

    private void TripCircuit() =>
        Interlocked.Exchange(ref _circuitOpenUntilTicks, DateTime.UtcNow.Add(CircuitOpenDuration).Ticks);

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class
    {
        if (IsCircuitOpen())
            return null;

        try
        {
            var bytes = await _cache.GetAsync(key, cancellationToken).ConfigureAwait(false);
            return bytes is null || bytes.Length == 0 ? null : JsonSerializer.Deserialize<T>(bytes, JsonOptions);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TripCircuit();
            _logger.LogWarning(ex, "Katalog önbelleği okunamadı ({Key}); veritabanı kullanılacak (30 sn devre kesici).", key);
            return null;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default)
        where T : class
    {
        if (IsCircuitOpen())
            return;

        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
            await _cache.SetAsync(
                key,
                bytes,
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl },
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TripCircuit();
            _logger.LogWarning(ex, "Katalog önbelleğine yazılamadı ({Key}); 30 sn devre kesici açıldı.", key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        if (IsCircuitOpen())
            return;

        try
        {
            await _cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TripCircuit();
            _logger.LogWarning(ex, "Katalog önbellek anahtarı silinemedi ({Key}); 30 sn devre kesici açıldı.", key);
        }
    }
}
