using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Services;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Messaging.Outbox;
using Xunit;

namespace EcommerceBackend.UnitTests.Pricing;

public sealed class PricingShippingCouponTests
{
    [Fact]
    public void ProductPricing_rounds_away_from_zero()
    {
        Assert.Equal(80.00m, ProductPricing.EffectiveUnitPrice(100m, 20));
        Assert.Equal(9.95m, ProductPricing.EffectiveUnitPrice(19.90m, 50));
        Assert.Equal(100m, ProductPricing.EffectiveUnitPrice(100m, 0));
    }

    [Fact]
    public void ShippingQuote_applies_fee_under_threshold_and_free_at_or_above()
    {
        var opts = new CheckoutOptions { FreeShippingThresholdTry = 150m, StandardShippingFeeTry = 34.99m };

        var empty = ShippingQuote.Calculate(0m, opts);
        Assert.Equal(0m, empty.ShippingFee);
        Assert.Equal(0m, empty.GrandTotal);
        Assert.Equal(150m, ShippingQuote.FreeShippingRemaining(0m, opts));

        var under = ShippingQuote.Calculate(100m, opts);
        Assert.Equal(34.99m, under.ShippingFee);
        Assert.Equal(134.99m, under.GrandTotal);
        Assert.Equal(50m, ShippingQuote.FreeShippingRemaining(100m, opts));

        var free = ShippingQuote.Calculate(150m, opts);
        Assert.Equal(0m, free.ShippingFee);
        Assert.Equal(150m, free.GrandTotal);
        Assert.Null(ShippingQuote.FreeShippingRemaining(150m, opts));
    }

    [Fact]
    public void CouponService_ComputeDiscount_handles_percentage_caps_and_fixed_amounts()
    {
        var pctCoupon = new Coupon
        {
            Code = "PCT25",
            DiscountType = CouponService.TypePercentage,
            DiscountValue = 25m,
            MaxDiscountAmount = 40m,
        };

        Assert.Equal(25.00m, CouponService.ComputeDiscount(pctCoupon, 100m));
        Assert.Equal(40.00m, CouponService.ComputeDiscount(pctCoupon, 300m)); // capped at 40

        var fixedCoupon = new Coupon
        {
            Code = "FIX100",
            DiscountType = CouponService.TypeFixedAmount,
            DiscountValue = 100m,
        };

        Assert.Equal(100.00m, CouponService.ComputeDiscount(fixedCoupon, 250m));
        Assert.Equal(60.00m, CouponService.ComputeDiscount(fixedCoupon, 60m)); // cannot exceed subtotal
    }

    [Fact]
    public void OutboxProcessor_ComputeBackoff_grows_exponentially_and_caps_at_600_seconds()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), OutboxProcessor.ComputeBackoff(1));
        Assert.Equal(TimeSpan.FromSeconds(4), OutboxProcessor.ComputeBackoff(2));
        Assert.Equal(TimeSpan.FromSeconds(8), OutboxProcessor.ComputeBackoff(3));
        Assert.Equal(TimeSpan.FromSeconds(512), OutboxProcessor.ComputeBackoff(9));
        Assert.Equal(TimeSpan.FromSeconds(600), OutboxProcessor.ComputeBackoff(10));
        Assert.Equal(TimeSpan.FromSeconds(600), OutboxProcessor.ComputeBackoff(25));
    }
}
