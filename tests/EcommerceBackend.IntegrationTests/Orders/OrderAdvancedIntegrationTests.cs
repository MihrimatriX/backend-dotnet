using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Infrastructure.Data;
using EcommerceBackend.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Orders;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class OrderAdvancedIntegrationTests
{
    private readonly IntegrationTestFixture _fixture;
    private readonly HttpClient _client;

    public OrderAdvancedIntegrationTests(IntegrationTestFixture fixture)
    {
        _fixture = fixture;
        _client = fixture.Factory.CreateClient();
    }

    [Fact]
    public async Task Order_preserves_address_snapshot_applies_coupon_generates_invoice_and_publishes_outbox()
    {
        var admin = await LoginAsync("admin@example.com", "admin123");
        var user = await RegisterAsync($"order-adv-{Guid.NewGuid():N}@example.com", "Order123!");

        // Kupon oluştur (Admin)
        var couponCode = $"SAVE15_{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        var couponRes = await SendJsonAsync(HttpMethod.Post, "/api/coupon", admin.Token, new CreateCouponDto
        {
            Code = couponCode,
            Description = "15% test indirimi",
            DiscountType = "Percentage",
            DiscountValue = 15,
            MinimumOrderAmount = 10,
            MaxUsageCount = 5,
            StartDate = DateTime.UtcNow.AddHours(-1),
            EndDate = DateTime.UtcNow.AddDays(5),
            IsActive = true
        });
        Assert.Equal(HttpStatusCode.Created, couponRes.StatusCode);

        // Teslimat ve ayrı fatura adresi + ödeme yöntemi
        var shipAddr = (await (await SendJsonAsync(HttpMethod.Post, "/api/address", user.Token, new CreateAddressDto
        {
            Title = "Eski Teslimat",
            FullAddress = "İlk Sokak No:10",
            City = "İstanbul",
            District = "Kadıköy",
            PostalCode = "34710",
            Country = "Turkey",
            IsDefault = true
        })).Content.ReadFromJsonAsync<BaseResponseDto<AddressDto>>(TestJson.Options))!.Data!;

        var billAddr = (await (await SendJsonAsync(HttpMethod.Post, "/api/address", user.Token, new CreateAddressDto
        {
            Title = "Fatura Adresi",
            FullAddress = "Ofis Plaza Kat:4",
            City = "Ankara",
            District = "Çankaya",
            PostalCode = "06690",
            Country = "Turkey",
            IsDefault = false
        })).Content.ReadFromJsonAsync<BaseResponseDto<AddressDto>>(TestJson.Options))!.Data!;

        var pm = (await (await SendJsonAsync(HttpMethod.Post, "/api/paymentmethod", user.Token, new CreatePaymentMethodDto
        {
            Type = "Card",
            CardHolderName = "Test Buyer",
            CardNumber = "4111 1111 1111 1111",
            ExpiryMonth = 12,
            ExpiryYear = DateTime.UtcNow.Year + 3,
            Cvv = "123",
            IsDefault = false
        })).Content.ReadFromJsonAsync<BaseResponseDto<PaymentMethodDto>>(TestJson.Options))!.Data!;
        Assert.True(pm.IsDefault); // İlk kart otomatik varsayılan

        // Aktif stoklu bir ürün bul
        var page = (await _client.GetFromJsonAsync<BaseResponseDto<PagedResultDto<ProductDto>>>(
            "/api/product?pageNumber=1&pageSize=20", TestJson.Options))!.Data!;
        var product = page.Items.First(p => p.UnitInStock >= 5 && p.UnitPrice >= 20m);

        // Kupon doğrulama ucu
        var valRes = await SendJsonAsync(HttpMethod.Post, "/api/coupon/validate", user.Token, new ValidateCouponRequestDto
        {
            Code = couponCode,
            OrderSubtotal = 200m
        });
        Assert.Equal(HttpStatusCode.OK, valRes.StatusCode);
        var valData = (await valRes.Content.ReadFromJsonAsync<BaseResponseDto<CouponValidationResultDto>>(TestJson.Options))!.Data!;
        Assert.Equal(30m, valData.DiscountAmount);

        // Sipariş oluştur (Idempotency-Key + ayrı fatura adresi + kupon)
        var idemKey = $"idem-{Guid.NewGuid():N}";
        var orderPayload = new CreateOrderDto
        {
            ShippingAddressId = shipAddr.Id,
            BillingAddressId = billAddr.Id,
            PaymentMethodId = pm.Id,
            CouponCode = couponCode,
            Items = [new CreateOrderItemDto { ProductId = product.Id, Quantity = 1 }],
            Notes = "snapshot-test"
        };

        var orderRes = await SendJsonAsync(HttpMethod.Post, "/api/order", user.Token, orderPayload, idemKey);
        Assert.Equal(HttpStatusCode.Created, orderRes.StatusCode);
        var order = (await orderRes.Content.ReadFromJsonAsync<BaseResponseDto<OrderDto>>(TestJson.Options))!.Data!;
        Assert.Equal(couponCode, order.CouponCode);
        Assert.True(order.DiscountAmount > 0);
        Assert.Equal("Authorized", order.PaymentStatus);
        Assert.False(string.IsNullOrWhiteSpace(order.PaymentTransactionId));
        Assert.Equal("İlk Sokak No:10", order.ShippingAddress?.FullAddress);
        Assert.Equal("Ofis Plaza Kat:4", order.BillingAddress?.FullAddress);

        // Idempotent replay → 200 ve aynı sipariş ID
        var replayRes = await SendJsonAsync(HttpMethod.Post, "/api/order", user.Token, orderPayload, idemKey);
        Assert.Equal(HttpStatusCode.OK, replayRes.StatusCode);
        var replay = (await replayRes.Content.ReadFromJsonAsync<BaseResponseDto<OrderDto>>(TestJson.Options))!.Data!;
        Assert.Equal(order.Id, replay.Id);

        // Kullanıcı teslimat adresini değiştirse bile geçmiş sipariş snapshot'ı korunmalı!
        var addrUpdateRes = await SendJsonAsync(HttpMethod.Put, $"/api/address/{shipAddr.Id}", user.Token, new UpdateAddressDto
        {
            Title = "Yeni Taşınılan Adres",
            FullAddress = "Tamamen Yeni Cadde No:99",
            City = "İzmir",
            District = "Karşıyaka",
            PostalCode = "35590",
            Country = "Turkey",
            IsDefault = true
        });
        Assert.Equal(HttpStatusCode.OK, addrUpdateRes.StatusCode);

        var fetchedAfterEdit = (await (await SendJsonAsync(HttpMethod.Get, $"/api/order/{order.Id}", user.Token))
            .Content.ReadFromJsonAsync<BaseResponseDto<OrderDto>>(TestJson.Options))!.Data!;
        Assert.Equal("İlk Sokak No:10", fetchedAfterEdit.ShippingAddress?.FullAddress);
        Assert.Equal("İstanbul", fetchedAfterEdit.ShippingAddress?.City);

        // Fatura ucu
        var invRes = await SendJsonAsync(HttpMethod.Get, $"/api/order/{order.Id}/invoice", user.Token);
        Assert.Equal(HttpStatusCode.OK, invRes.StatusCode);
        var invoice = (await invRes.Content.ReadFromJsonAsync<BaseResponseDto<OrderInvoiceDto>>(TestJson.Options))!.Data!;
        Assert.Equal(order.OrderNumber, invoice.OrderNumber);
        Assert.Equal(order.TotalAmount, invoice.GrandTotal);
        Assert.Equal(invoice.GrandTotal, Math.Round(invoice.NetAmount + invoice.TaxAmount, 2));

        // Outbox mesajı gerçek RabbitMQ'ya yayınlanıp işlenmiş olmalı
        var processed = false;
        for (var i = 0; i < 20; i++)
        {
            await using var scope = _fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            processed = await db.OutboxMessages
                .AsNoTracking()
                .AnyAsync(m => m.Payload.Contains(order.OrderNumber) && m.ProcessedAtUtc != null);
            if (processed)
                break;
            await Task.Delay(250);
        }
        Assert.True(processed, "OrderPlaced outbox message was not published to RabbitMQ within timeout.");
    }

    [Fact]
    public async Task Cancelled_order_refunds_payment_and_blocks_reopening_to_prevent_double_stock_restore()
    {
        var admin = await LoginAsync("admin@example.com", "admin123");
        var user = await RegisterAsync($"cancel-fsm-{Guid.NewGuid():N}@example.com", "Cancel123!");

        var addr = (await (await SendJsonAsync(HttpMethod.Post, "/api/address", user.Token, new CreateAddressDto
        {
            Title = "Ev",
            FullAddress = "Test Mah. No:1",
            City = "İstanbul",
            District = "Beşiktaş",
            PostalCode = "34353"
        })).Content.ReadFromJsonAsync<BaseResponseDto<AddressDto>>(TestJson.Options))!.Data!;

        var pm = (await (await SendJsonAsync(HttpMethod.Post, "/api/paymentmethod", user.Token, new CreatePaymentMethodDto
        {
            Type = "Card",
            CardHolderName = "Test",
            CardNumber = "4111111111111111",
            ExpiryMonth = 12,
            ExpiryYear = DateTime.UtcNow.Year + 3
        })).Content.ReadFromJsonAsync<BaseResponseDto<PaymentMethodDto>>(TestJson.Options))!.Data!;

        // 1 stoklu yeni ürün oluştur
        var categories = (await _client.GetFromJsonAsync<BaseResponseDto<List<CategoryDto>>>("/api/category", TestJson.Options))!.Data!;
        var prodRes = await SendJsonAsync(HttpMethod.Post, "/api/product", admin.Token, new ProductDto
        {
            ProductName = $"FSM Ürün {Guid.NewGuid():N}",
            UnitPrice = 100m,
            UnitInStock = 3,
            QuantityPerUnit = "1 adet",
            CategoryId = categories[0].Id,
            IsActive = true
        });
        Assert.Equal(HttpStatusCode.Created, prodRes.StatusCode);
        var prod = (await prodRes.Content.ReadFromJsonAsync<BaseResponseDto<ProductDto>>(TestJson.Options))!.Data!;

        var orderRes = await SendJsonAsync(HttpMethod.Post, "/api/order", user.Token, new CreateOrderDto
        {
            ShippingAddressId = addr.Id,
            PaymentMethodId = pm.Id,
            Items = [new CreateOrderItemDto { ProductId = prod.Id, Quantity = 2 }]
        });
        Assert.Equal(HttpStatusCode.Created, orderRes.StatusCode);
        var order = (await orderRes.Content.ReadFromJsonAsync<BaseResponseDto<OrderDto>>(TestJson.Options))!.Data!;

        // Müşteri iptal eder → stok 1 → 3 olur, paymentStatus = Refunded
        var cancelRes = await SendJsonAsync(HttpMethod.Put, $"/api/order/{order.Id}/cancel", user.Token, new CancelOrderDto { Reason = "Vazgeçtim" });
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);

        var cancelledOrder = (await (await SendJsonAsync(HttpMethod.Get, $"/api/order/{order.Id}", user.Token))
            .Content.ReadFromJsonAsync<BaseResponseDto<OrderDto>>(TestJson.Options))!.Data!;
        Assert.Equal("Cancelled", cancelledOrder.Status);
        Assert.Equal("Refunded", cancelledOrder.PaymentStatus);

        // Admin iptal edilmiş siparişi tekrar Pending yapamamalı (çift stok iadesi engeli!)
        var badTransition = await SendJsonAsync(HttpMethod.Put, $"/api/order/{order.Id}/status", admin.Token, new UpdateOrderStatusDto
        {
            Status = "Pending"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badTransition.StatusCode);
        var badEnv = await badTransition.Content.ReadFromJsonAsync<BaseResponseDto<OrderDto>>(TestJson.Options);
        Assert.Equal("INVALID_STATUS_TRANSITION", badEnv?.ErrorCode);

        var afterProduct = (await _client.GetFromJsonAsync<BaseResponseDto<ProductDto>>($"/api/product/{prod.Id}", TestJson.Options))!.Data!;
        Assert.Equal(3, afterProduct.UnitInStock);
    }

    private async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string path,
        string token,
        object? body = null,
        string? idempotencyKey = null)
    {
        using var req = new HttpRequestMessage(method, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrEmpty(idempotencyKey))
            req.Headers.Add("Idempotency-Key", idempotencyKey);
        if (body != null)
            req.Content = JsonContent.Create(body, options: TestJson.Options);
        return await _client.SendAsync(req);
    }

    private async Task<AuthResponseDto> LoginAsync(string email, string password)
    {
        var res = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = email, Password = password }, TestJson.Options);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<BaseResponseDto<AuthResponseDto>>(TestJson.Options))!.Data!;
    }

    private async Task<AuthResponseDto> RegisterAsync(string email, string password)
    {
        var res = await _client.PostAsJsonAsync("/api/auth/register", new RegisterRequestDto
        {
            Email = email,
            Password = password,
            FirstName = "Order",
            LastName = "Tester"
        }, TestJson.Options);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<BaseResponseDto<AuthResponseDto>>(TestJson.Options))!.Data!;
    }
}
