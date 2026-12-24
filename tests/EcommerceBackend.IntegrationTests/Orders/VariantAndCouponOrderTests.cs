using System.Net;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.IntegrationTests.Support;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Orders;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class VariantAndCouponOrderTests(IntegrationTestFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task Variants_are_sold_with_their_own_price_and_stock_and_restored_on_cancel()
    {
        var admin = await ApiSession.LoginAsAdminAsync(_client);
        var product = await admin.CreateProductAsync(price: 100m, stock: 10, discount: 10);
        var small = await CreateVariantAsync(admin, product.Id, "S", price: null, stock: 5);
        var large = await CreateVariantAsync(admin, product.Id, "L", price: 200m, stock: 3);

        var (user, address, card) = await RegisterBuyerAsync();
        await AddToCartAsync(user, product.Id, small.Id, 2);
        await AddToCartAsync(user, product.Id, null, 1);
        var cart = await AddToCartAsync(user, product.Id, large.Id, 99);

        // Üç ayrı satır; miktar varyantın stoğuyla sınırlı, ürün indirimi varyant fiyatına da uygulanır
        Assert.Equal(3, cart.Items.Count);
        var largeLine = cart.Items.Single(i => i.VariantId == large.Id);
        Assert.Equal((3, 180m, "L"), (largeLine.Quantity, largeLine.UnitPrice, largeLine.VariantName));
        Assert.Equal(90m, cart.Items.Single(i => i.VariantId == small.Id).UnitPrice);

        CreateOrderItemDto[] items =
        [
            new() { ProductId = product.Id, VariantId = large.Id, Quantity = 3 },
            new() { ProductId = product.Id, Quantity = 1 },
            new() { ProductId = product.Id, VariantId = small.Id, Quantity = 2 },
        ];

        // Aynı ürün ve toplam adet, yanlış varyant → sepetle uyuşmaz
        await user.ExpectErrorAsync(HttpStatusCode.BadRequest, "CART_MISMATCH", HttpMethod.Post, "/api/order",
            Order(address, card, new CreateOrderItemDto { ProductId = product.Id, Quantity = 6 }));

        var order = await user.ExpectAsync<OrderDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/order", Order(address, card, items));
        Assert.Equal(3 * 180m + 90m + 2 * 90m, order.SubtotalAmount);
        var orderedLarge = order.Items.Single(i => i.VariantId == large.Id);
        Assert.Equal(("L", large.Sku), (orderedLarge.VariantName, orderedLarge.Sku));
        await AssertStockAsync(product.Id, baseStock: 9, (small.Id, 3), (large.Id, 0));

        await user.ExpectAsync<string>(HttpStatusCode.OK, HttpMethod.Put, $"/api/order/{order.Id}/cancel", new CancelOrderDto());
        await AssertStockAsync(product.Id, baseStock: 10, (small.Id, 5), (large.Id, 3));
    }

    [Fact]
    public async Task A_variant_of_another_product_or_an_inactive_one_cannot_be_bought()
    {
        var admin = await ApiSession.LoginAsAdminAsync(_client);
        var product = await admin.CreateProductAsync();
        var other = await admin.CreateProductAsync();
        var foreign = await CreateVariantAsync(admin, other.Id, "M", price: 1m, stock: 5);
        var retired = await CreateVariantAsync(admin, product.Id, "XL", price: null, stock: 5);

        var (user, address, card) = await RegisterBuyerAsync();
        await AddToCartAsync(user, product.Id, retired.Id, 1);
        await admin.ExpectAsync<string>(HttpStatusCode.OK, HttpMethod.Delete, $"/api/product/{product.Id}/variants/{retired.Id}");

        var cart = await user.ExpectAsync<CartDto>(HttpStatusCode.OK, HttpMethod.Get, "/api/cart");
        Assert.Empty(cart.Items);

        await user.ExpectErrorAsync(HttpStatusCode.BadRequest, "VARIANT_NOT_FOUND", HttpMethod.Post, "/api/cart/add",
            new AddToCartDto { ProductId = product.Id, VariantId = foreign.Id, Quantity = 1 });
        foreach (var variantId in new[] { foreign.Id, retired.Id })
        {
            await user.ExpectErrorAsync(HttpStatusCode.BadRequest, "CHECKOUT_FAILED", HttpMethod.Post, "/api/order",
                Order(address, card, new CreateOrderItemDto { ProductId = product.Id, VariantId = variantId, Quantity = 1 }));
        }
    }

    [Fact]
    public async Task Coupon_per_user_limit_is_enforced_and_cancelling_gives_the_usage_back()
    {
        var admin = await ApiSession.LoginAsAdminAsync(_client);
        var product = await admin.CreateProductAsync();
        var coupon = await admin.ExpectAsync<CouponDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/coupon", new CreateCouponDto
        {
            Code = $"ONCE{Guid.NewGuid().ToString("N")[..8]}",
            DiscountType = "FixedAmount",
            DiscountValue = 10,
            MaxUsageCount = 2,
            MaxUsagePerUser = 1,
            StartDate = DateTime.UtcNow.AddHours(-1),
            EndDate = DateTime.UtcNow.AddDays(1),
        });
        Assert.Equal(1, coupon.MaxUsagePerUser);

        var (user, address, card) = await RegisterBuyerAsync();
        var body = Order(address, card, new CreateOrderItemDto { ProductId = product.Id, Quantity = 1 });
        body.CouponCode = coupon.Code;

        var first = await user.ExpectAsync<OrderDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/order", body);
        await user.ExpectErrorAsync(HttpStatusCode.BadRequest, "COUPON_USER_LIMIT_REACHED", HttpMethod.Post, "/api/order", body);
        await user.ExpectErrorAsync(HttpStatusCode.BadRequest, "COUPON_USER_LIMIT_REACHED", HttpMethod.Post, "/api/coupon/validate",
            new ValidateCouponRequestDto { Code = coupon.Code, OrderSubtotal = 100 });
        Assert.Equal(1, await UsageAsync());

        await user.ExpectAsync<string>(HttpStatusCode.OK, HttpMethod.Put, $"/api/order/{first.Id}/cancel", new CancelOrderDto());
        Assert.Equal(0, await UsageAsync());
        await user.ExpectAsync<OrderDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/order", body);
        Assert.Equal(1, await UsageAsync());

        async Task<int> UsageAsync() =>
            (await admin.ExpectAsync<CouponDto>(HttpStatusCode.OK, HttpMethod.Get, $"/api/coupon/{coupon.Id}")).CurrentUsageCount;
    }

    [Fact]
    public async Task Return_request_requires_delivery_and_restores_stock_and_payment_when_completed()
    {
        var admin = await ApiSession.LoginAsAdminAsync(_client);
        var product = await admin.CreateProductAsync(stock: 4);
        var (user, address, card) = await RegisterBuyerAsync();
        var order = await user.ExpectAsync<OrderDto>(HttpStatusCode.Created, HttpMethod.Post, "/api/order",
            Order(address, card, new CreateOrderItemDto { ProductId = product.Id, Quantity = 3 }));
        var request = new ReturnRequestDto { Reason = "Beden olmadı" };

        await user.ExpectErrorAsync(HttpStatusCode.BadRequest, "RETURN_NOT_ALLOWED", HttpMethod.Post, $"/api/order/{order.Id}/return-request", request);

        await admin.SetOrderStatusAsync(order.Id, "Shipped");
        await admin.SetOrderStatusAsync(order.Id, "Delivered");
        var requested = await user.ExpectAsync<OrderDto>(HttpStatusCode.OK, HttpMethod.Post, $"/api/order/{order.Id}/return-request", request);
        Assert.Equal(("ReturnRequested", "Beden olmadı"), (requested.Status, requested.ReturnReason));
        Assert.NotNull(requested.ReturnRequestedAt);
        await AssertStockAsync(product.Id, baseStock: 1);

        var returned = await admin.SetOrderStatusAsync(order.Id, "Returned");
        Assert.Equal("Refunded", returned.PaymentStatus);
        await AssertStockAsync(product.Id, baseStock: 4);
    }

    private static CreateOrderDto Order(AddressDto address, PaymentMethodDto card, params CreateOrderItemDto[] items) =>
        new() { ShippingAddressId = address.Id, PaymentMethodId = card.Id, Items = [.. items] };

    private async Task<(ApiSession User, AddressDto Address, PaymentMethodDto Card)> RegisterBuyerAsync()
    {
        var user = await ApiSession.RegisterAsync(_client, "buyer");
        return (user, await user.CreateAddressAsync(), await user.CreateCardAsync());
    }

    private static Task<CartDto> AddToCartAsync(ApiSession user, int productId, int? variantId, int quantity) =>
        user.ExpectAsync<CartDto>(HttpStatusCode.OK, HttpMethod.Post, "/api/cart/add",
            new AddToCartDto { ProductId = productId, VariantId = variantId, Quantity = quantity });

    private static Task<ProductVariantDto> CreateVariantAsync(ApiSession admin, int productId, string name, decimal? price, int stock) =>
        admin.ExpectAsync<ProductVariantDto>(HttpStatusCode.Created, HttpMethod.Post, $"/api/product/{productId}/variants",
            new CreateProductVariantDto
            {
                Sku = $"SKU-{Guid.NewGuid().ToString("N")[..10]}",
                VariantName = name,
                PriceOverride = price,
                StockQuantity = stock,
            });

    private async Task AssertStockAsync(int productId, int baseStock, params (int VariantId, int Stock)[] variants)
    {
        var anonymous = new ApiSession(_client, "-", "-");
        var product = await anonymous.ExpectAsync<ProductDto>(HttpStatusCode.OK, HttpMethod.Get, $"/api/product/{productId}");
        Assert.Equal(baseStock, product.UnitInStock);
        var actual = await anonymous.ExpectAsync<List<ProductVariantDto>>(HttpStatusCode.OK, HttpMethod.Get, $"/api/product/{productId}/variants");
        Assert.All(variants, v => Assert.Equal(v.Stock, actual.Single(a => a.Id == v.VariantId).StockQuantity));
    }
}
