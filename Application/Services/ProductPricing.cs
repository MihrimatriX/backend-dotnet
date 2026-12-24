using EcommerceBackend.Domain.Entities;

namespace EcommerceBackend.Application.Services;

public static class ProductPricing
{
    /// <summary>
    /// Yüzde indirim sonrası birim satış fiyatı (sipariş ve sepet ile uyumlu).
    /// </summary>
    public static decimal EffectiveUnitPrice(decimal unitPrice, int discountPercent)
    {
        var d = Math.Clamp(discountPercent, 0, 100);
        return Math.Round(unitPrice * (1 - d / 100m), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Ürünün veya varyantın satış fiyatı: varyant liste fiyatını değiştirir, ürün indirimi her ikisine uygulanır.</summary>
    public static decimal EffectiveUnitPrice(Product product, ProductVariant? variant) =>
        EffectiveUnitPrice(variant?.PriceOverride ?? product.UnitPrice, product.Discount);

    /// <summary>Satılabilir stok: varyant seçildiyse yalnızca varyantın stoğu.</summary>
    public static int AvailableStock(Product product, ProductVariant? variant) =>
        variant?.StockQuantity ?? product.UnitInStock;
}
