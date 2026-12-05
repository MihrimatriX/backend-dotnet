using EcommerceBackend.Application.Catalog;

namespace EcommerceBackend.Application.Abstractions.Caching;

public static class CatalogCacheInvalidationExtensions
{
    public static async Task InvalidateCatalogListsAsync(
        this ICatalogReadCache cache,
        CancellationToken cancellationToken = default)
    {
        await cache.RemoveAsync(CatalogCacheKeys.FeaturedProducts, cancellationToken).ConfigureAwait(false);
        await cache.RemoveAsync(CatalogCacheKeys.DiscountedProducts, cancellationToken).ConfigureAwait(false);
    }
}
