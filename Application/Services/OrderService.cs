using System.Text.Json;
using EcommerceBackend.Application.Abstractions.Caching;
using EcommerceBackend.Application.Abstractions.Messaging;
using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.IntegrationEvents;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Orders;
using EcommerceBackend.Application.Serialization;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using EcommerceBackend.Infrastructure.Repositories;
using EcommerceBackend.Infrastructure.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EcommerceBackend.Application.Services;

public class OrderService : IOrderService
{
    public const string DemoNextAction = "DEMO_ADVANCE_FULFILLMENT";
    private const string DefaultCarrier = "Yurtiçi Kargo";
    private const int DefaultAdminPageSize = 20;

    private readonly ApplicationDbContext _context;
    private readonly IOrderRepository _orderRepository;
    private readonly IIntegrationEventPublisher _integrationEvents;
    private readonly ICartService _cartService;
    private readonly ICouponService _couponService;
    private readonly IPaymentGateway _paymentGateway;
    private readonly ICatalogReadCache _catalogCache;
    private readonly CheckoutOptions _checkoutOptions;
    private readonly AuthOptions _authOptions;

    public OrderService(
        ApplicationDbContext context,
        IOrderRepository orderRepository,
        IIntegrationEventPublisher integrationEvents,
        ICartService cartService,
        ICouponService couponService,
        IPaymentGateway paymentGateway,
        ICatalogReadCache catalogCache,
        IOptions<CheckoutOptions> checkoutOptions,
        IOptions<AuthOptions> authOptions)
    {
        _context = context;
        _orderRepository = orderRepository;
        _integrationEvents = integrationEvents;
        _cartService = cartService;
        _couponService = couponService;
        _paymentGateway = paymentGateway;
        _catalogCache = catalogCache;
        _checkoutOptions = checkoutOptions.Value;
        _authOptions = authOptions.Value;
    }

    public async Task<BaseResponseDto<List<OrderDto>>> GetUserOrdersAsync(int userId)
    {
        var orders = await _orderRepository.GetUserOrdersAsync(userId);
        return BaseResponseDto<List<OrderDto>>.SuccessResult("Siparişler listelendi", orders.Select(ToDto).ToList());
    }

    public async Task<BaseResponseDto<OrderDto>> GetOrderByIdAsync(int orderId, int userId)
    {
        var order = await FindOwnedOrderAsync(orderId, userId);
        return order == null
            ? OrderNotFound<OrderDto>()
            : BaseResponseDto<OrderDto>.SuccessResult("Sipariş getirildi", ToDto(order));
    }

    /// <summary>Sipariş oluşturma akışı (§5.2): ayrı fatura adresi, kupon, snapshot ve önbellek temizliği dahil.</summary>
    public async Task<BaseResponseDto<OrderDto>> CreateOrderAsync(int userId, CreateOrderDto createOrderDto, string? idempotencyKey)
    {
        // 1. Idempotency-Key: kırpılır, küçük harfe çevrilir; aynı kullanıcı + anahtar → ilk sipariş 200 ile döner.
        string? key = null;
        if (idempotencyKey != null)
        {
            key = idempotencyKey.Trim().ToLowerInvariant();
            if (key.Length is < 8 or > 128)
                return BaseResponseDto<OrderDto>.Fail("Idempotency-Key 8–128 karakter olmalıdır.", ErrorCodes.IdempotencyKeyInvalid);

            var existing = await _orderRepository.GetByIdempotencyKeyAsync(userId, key);
            if (existing != null)
                return IdempotentReplay(existing);
        }

        var buyer = await _context.Users.AsNoTracking().FirstAsync(u => u.Id == userId);
        if (_authOptions.RequireVerifiedEmailForCheckout && !buyer.IsEmailVerified)
        {
            return BaseResponseDto<OrderDto>.Fail(
                "Sipariş verebilmek için e-posta adresinizi doğrulayın.",
                ErrorCodes.EmailNotVerified,
                403);
        }

        // 2. Kalemler ürün + varyanta göre birleştirilir.
        var lines = SortLines(createOrderDto.Items
            .GroupBy(i => (i.ProductId, i.VariantId))
            .Select(g => new CheckoutLine(g.Key.ProductId, g.Key.VariantId, g.Sum(x => x.Quantity))));
        if (lines.Count == 0)
            return BaseResponseDto<OrderDto>.Fail("Sepette ürün yok.", ErrorCodes.EmptyOrder);

        // 3–4. Teslimat/fatura adresi ve ödeme yöntemi kullanıcıya ait ve aktif olmalı.
        var shippingAddress = await _context.Addresses.FirstOrDefaultAsync(a =>
            a.Id == createOrderDto.ShippingAddressId && a.UserId == userId && a.IsActive);
        if (shippingAddress == null)
            return BaseResponseDto<OrderDto>.Fail("Teslimat adresi geçersiz veya size ait değil.", ErrorCodes.InvalidAddress);

        var billingAddress = shippingAddress;
        if (createOrderDto.BillingAddressId is { } billingId && billingId != shippingAddress.Id)
        {
            billingAddress = await _context.Addresses.FirstOrDefaultAsync(a =>
                a.Id == billingId && a.UserId == userId && a.IsActive);
            if (billingAddress == null)
                return BaseResponseDto<OrderDto>.Fail("Fatura adresi geçersiz veya size ait değil.", ErrorCodes.InvalidAddress);
        }

        var paymentMethod = await _context.PaymentMethods.FirstOrDefaultAsync(pm =>
            pm.Id == createOrderDto.PaymentMethodId && pm.UserId == userId && pm.IsActive);
        if (paymentMethod == null)
            return BaseResponseDto<OrderDto>.Fail("Ödeme yöntemi geçersiz veya size ait değil.", ErrorCodes.InvalidPayment);

        // 5. Sunucu sepeti doluysa ödeme özeti onunla birebir eşleşmeli.
        var cartError = await ValidateAgainstCartAsync(userId, lines);
        if (cartError != null)
            return cartError;

        // 6. Tek transaction: stok, kupon, ödeme simülasyonu, sipariş snapshot'ı, sepet temizliği, bildirim ve outbox.
        try
        {
            var strategy = _context.Database.CreateExecutionStrategy();
            var (order, error) = await strategy.ExecuteAsync(() =>
                CheckoutAsync(
                    buyer,
                    createOrderDto.Notes,
                    createOrderDto.CouponCode,
                    key,
                    lines,
                    shippingAddress,
                    billingAddress,
                    paymentMethod));
            if (error != null)
                return error;

            await _catalogCache.InvalidateCatalogListsAsync();
            MetricsController.IncrementOrders(OrderStatuses.Pending);

            var created = await _orderRepository.GetOrderByIdAsync(order!.Id);
            return BaseResponseDto<OrderDto>.SuccessResult("Siparişiniz alındı", ToDto(created!));
        }
        catch (DbUpdateException ex) when (key != null && ex is not DbUpdateConcurrencyException)
        {
            // Aynı anahtarla eşzamanlı iki istek: benzersiz indeks ikincisini reddeder.
            _context.ChangeTracker.Clear();
            if (await _context.Orders.AnyAsync(o => o.UserId == userId && o.IdempotencyKey == key))
            {
                return BaseResponseDto<OrderDto>.Fail(
                    "Bu Idempotency-Key ile bir sipariş zaten işleniyor. Tekrar deneyin.",
                    ErrorCodes.IdempotencyConflict,
                    409);
            }

            throw;
        }
    }

    private readonly record struct CheckoutLine(int ProductId, int? VariantId, int Quantity);

    private static List<CheckoutLine> SortLines(IEnumerable<CheckoutLine> lines) =>
        lines.OrderBy(l => l.ProductId).ThenBy(l => l.VariantId ?? 0).ToList();

    private async Task<(Order? Order, BaseResponseDto<OrderDto>? Error)> CheckoutAsync(
        User buyer,
        string? notes,
        string? couponCode,
        string? idempotencyKey,
        IReadOnlyList<CheckoutLine> lines,
        Address shippingAddress,
        Address billingAddress,
        PaymentMethod paymentMethod)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();

        var userId = buyer.Id;
        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await _context.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        var variantIds = lines.Where(l => l.VariantId != null).Select(l => l.VariantId!.Value).ToList();
        var variants = variantIds.Count == 0
            ? []
            : await _context.ProductVariants.Where(v => variantIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id);

        var now = DateTime.UtcNow;
        var order = new Order
        {
            OrderNumber = GenerateOrderNumber(),
            UserId = userId,
            Status = OrderStatuses.Pending,
            ShippingAddressId = shippingAddress.Id,
            BillingAddressId = billingAddress.Id,
            PaymentMethodId = paymentMethod.Id,
            BuyerNameSnapshot = $"{buyer.FirstName} {buyer.LastName}".Trim(),
            BuyerEmailSnapshot = buyer.Email,
            ShippingAddressSnapshotJson = JsonSerializer.Serialize(AddressService.ToDto(shippingAddress), ApiJson.Options),
            BillingAddressSnapshotJson = JsonSerializer.Serialize(AddressService.ToDto(billingAddress), ApiJson.Options),
            PaymentMethodSnapshotJson = JsonSerializer.Serialize(PaymentMethodService.ToDto(paymentMethod), ApiJson.Options),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            IdempotencyKey = idempotencyKey,
            CreatedAt = now,
            UpdatedAt = now,
        };

        decimal subtotal = 0;
        foreach (var (productId, variantId, quantity) in lines)
        {
            if (!products.TryGetValue(productId, out var product) || !product.IsActive)
                return (null, CheckoutFailed("Bir ürün artık satışta değil veya bulunamadı."));

            ProductVariant? variant = null;
            if (variantId is { } id
                && (!variants.TryGetValue(id, out variant) || !variant.IsActive || variant.ProductId != productId))
            {
                return (null, CheckoutFailed($"Seçilen varyant artık satışta değil: {product.ProductName}."));
            }

            if (ProductPricing.AvailableStock(product, variant) < quantity)
            {
                var label = variant == null ? product.ProductName : $"{product.ProductName} ({variant.VariantName})";
                return (null, CheckoutFailed($"Yetersiz stok: {label}. Miktarı azaltın veya sepetten çıkarın."));
            }

            var unitPrice = ProductPricing.EffectiveUnitPrice(product, variant);
            order.OrderItems.Add(new OrderItem
            {
                ProductId = productId,
                ProductVariantId = variant?.Id,
                Quantity = quantity,
                UnitPrice = unitPrice,
                Discount = 0,
                ProductNameSnapshot = product.ProductName,
                ProductImageUrlSnapshot = variant?.ImageUrl ?? product.ImageUrl,
                VariantNameSnapshot = variant?.VariantName,
                VariantSkuSnapshot = variant?.Sku,
                CreatedAt = now,
                UpdatedAt = now,
            });
            subtotal += unitPrice * quantity;
        }

        subtotal = Math.Round(subtotal, 2, MidpointRounding.AwayFromZero);

        Coupon? appliedCoupon = null;
        decimal discountAmount = 0m;
        if (!string.IsNullOrWhiteSpace(couponCode))
        {
            var (coupon, computedDiscount, couponError) = await _couponService.EvaluateForCheckoutAsync(userId, couponCode, subtotal);
            if (couponError != null)
                return (null, couponError);

            appliedCoupon = coupon;
            discountAmount = computedDiscount;
        }

        var discountedSubtotal = Math.Round(Math.Max(0m, subtotal - discountAmount), 2, MidpointRounding.AwayFromZero);
        var (_, shippingFee, grandTotal) = ShippingQuote.Calculate(discountedSubtotal, _checkoutOptions);
        var payment = await _paymentGateway.AuthorizeAsync(paymentMethod, grandTotal);
        if (!payment.Approved)
            return (null, CheckoutFailed(payment.MessageTr));

        // Stok düşümü; stok kolonları eşzamanlılık belirteci olduğundan çakışma 409 CONFLICT olur.
        foreach (var (productId, variantId, quantity) in lines)
            AdjustStock(products[productId], variantId is { } id ? variants[id] : null, -quantity, now);

        if (appliedCoupon != null)
        {
            appliedCoupon.CurrentUsageCount += 1;
            appliedCoupon.UpdatedAt = now;
            order.CouponCode = appliedCoupon.Code;
        }

        order.SubtotalAmount = subtotal;
        order.DiscountAmount = discountAmount;
        order.ShippingFee = shippingFee;
        order.TotalAmount = grandTotal;
        order.TaxAmount = CalculateIncludedTax(grandTotal, _checkoutOptions.VatRatePercent);
        order.PaymentTransactionId = payment.TransactionId;
        order.PaymentStatus = "Authorized";

        _context.Orders.Add(order);
        _context.CartItems.RemoveRange(await _context.CartItems.Where(c => c.UserId == userId).ToListAsync());
        await _context.SaveChangesAsync();

        if (await ShouldSendOrderNotificationsAsync(userId))
            _context.Notifications.Add(OrderNotifications.Placed(order));

        await _integrationEvents.PublishAsync(new OrderPlacedIntegrationEvent(
            order.Id,
            order.OrderNumber,
            userId,
            order.TotalAmount,
            order.Status,
            DateTimeOffset.UtcNow));
        await _context.SaveChangesAsync();

        await transaction.CommitAsync();
        return (order, null);
    }

    private async Task<BaseResponseDto<OrderDto>?> ValidateAgainstCartAsync(
        int userId,
        IReadOnlyList<CheckoutLine> lines)
    {
        var cart = (await _cartService.GetCartAsync(userId)).Data!;
        var cartLines = cart.Items.Where(i => i.Quantity > 0).ToList();
        if (cartLines.Count == 0)
            return null;

        if (cartLines.Any(i => !i.IsAvailable))
        {
            return BaseResponseDto<OrderDto>.Fail(
                "Sepetinizde stokta olmayan veya miktarı aşan ürün var. Sepeti güncelleyip tekrar deneyin.",
                ErrorCodes.CartUnavailable);
        }

        var fromCart = SortLines(cartLines.Select(i => new CheckoutLine(i.ProductId, i.VariantId, i.Quantity)));
        if (!lines.SequenceEqual(fromCart))
        {
            return BaseResponseDto<OrderDto>.Fail(
                "Sepet ile ödeme özeti uyuşmuyor. Sayfayı yenileyip tekrar deneyin.",
                ErrorCodes.CartMismatch);
        }

        return null;
    }

    /// <summary>Yönetici durum güncellemesi (§5.4); durum makinesi geçersiz geçişleri (çift stok iadesi vb.) reddeder.</summary>
    public async Task<BaseResponseDto<OrderDto>> UpdateOrderStatusAsync(int orderId, UpdateOrderStatusDto updateOrderStatusDto)
    {
        if (!OrderStatuses.TryNormalize(updateOrderStatusDto.Status, out var next))
        {
            return BaseResponseDto<OrderDto>.Fail(
                $"Geçersiz durum. Kullanın: {string.Join(", ", OrderStatuses.All)}.",
                ErrorCodes.InvalidStatus);
        }

        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null)
            return OrderNotFound<OrderDto>();

        var current = CanonicalStatus(order);
        if (!OrderStatuses.CanTransition(current, next))
        {
            return BaseResponseDto<OrderDto>.Fail(
                $"'{current}' durumundaki sipariş '{next}' durumuna geçirilemez.",
                ErrorCodes.InvalidStatusTransition);
        }

        if (!string.IsNullOrWhiteSpace(updateOrderStatusDto.Notes))
            order.Notes = updateOrderStatusDto.Notes.Trim();
        if (next == OrderStatuses.ReturnRequested)
            order.ReturnRequestedAt ??= DateTime.UtcNow;

        var stockRestored = await ChangeStatusAsync(order, next);
        await _context.SaveChangesAsync();

        if (stockRestored)
            await _catalogCache.InvalidateCatalogListsAsync();

        return BaseResponseDto<OrderDto>.SuccessResult("Sipariş durumu güncellendi", ToDto(order));
    }

    /// <summary>Müşteri iptali (§5.3): yalnızca Pending/Processing; stok, kupon hakkı ve ödeme iade edilir.</summary>
    public async Task<BaseResponseDto<string>> CancelOrderAsync(int orderId, int userId, string? reason)
    {
        var order = await FindOwnedOrderAsync(orderId, userId);
        if (order == null)
            return OrderNotFound<string>();

        if (!OrderStatuses.IsCustomerCancellable(CanonicalStatus(order)))
            return BaseResponseDto<string>.Fail("Bu sipariş iptal edilemez.", ErrorCodes.CancelNotAllowed);

        order.CancelReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        var stockRestored = await ChangeStatusAsync(order, OrderStatuses.Cancelled);
        await _context.SaveChangesAsync();

        if (stockRestored)
            await _catalogCache.InvalidateCatalogListsAsync();

        return BaseResponseDto<string>.SuccessResult("Sipariş iptal edildi", "Sipariş iptal edildi");
    }

    /// <summary>İade talebi (§5.3): yalnızca Delivered → ReturnRequested.</summary>
    public async Task<BaseResponseDto<OrderDto>> RequestReturnAsync(int orderId, int userId, string reason)
    {
        var order = await FindOwnedOrderAsync(orderId, userId);
        if (order == null)
            return OrderNotFound<OrderDto>();

        if (CanonicalStatus(order) != OrderStatuses.Delivered)
        {
            return BaseResponseDto<OrderDto>.Fail(
                "Yalnızca teslim edilmiş siparişler için iade talebi oluşturulabilir.",
                ErrorCodes.ReturnNotAllowed);
        }

        order.ReturnReason = reason.Trim();
        order.ReturnRequestedAt = DateTime.UtcNow;
        await ChangeStatusAsync(order, OrderStatuses.ReturnRequested);
        await _context.SaveChangesAsync();

        return BaseResponseDto<OrderDto>.SuccessResult("İade talebiniz alındı", ToDto(order));
    }

    /// <summary>Demo lojistik (§5.5): Pending → Processing → Shipped → Delivered.</summary>
    public async Task<BaseResponseDto<OrderDto>> AdvanceDemoFulfillmentAsync(int orderId, int userId)
    {
        if (!_checkoutOptions.DemoFulfillmentEnabled)
            return BaseResponseDto<OrderDto>.NotFound("Demo lojistik bu ortamda kapalı.", ErrorCodes.DemoFulfillmentDisabled);

        var order = await FindOwnedOrderAsync(orderId, userId);
        if (order == null)
            return OrderNotFound<OrderDto>();

        var next = OrderStatuses.NextDemoStep(CanonicalStatus(order));
        if (next == null)
        {
            return BaseResponseDto<OrderDto>.Fail(
                "Bu sipariş için ilerletilecek demo adımı yok.",
                ErrorCodes.DemoAdvanceInvalidState);
        }

        await ChangeStatusAsync(order, next);
        await _context.SaveChangesAsync();

        return BaseResponseDto<OrderDto>.SuccessResult("Sipariş durumu güncellendi", ToDto(order));
    }

    public async Task<BaseResponseDto<OrderInvoiceDto>> GetOrderInvoiceAsync(int orderId, int userId, bool isAdmin)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null || (!isAdmin && order.UserId != userId))
            return OrderNotFound<OrderInvoiceDto>();

        var dto = ToDto(order);
        var vatRate = Math.Max(0m, _checkoutOptions.VatRatePercent);
        var lines = dto.Items.Select(item =>
        {
            var gross = Math.Round(item.TotalPrice, 2, MidpointRounding.AwayFromZero);
            var tax = CalculateIncludedTax(gross, vatRate);
            return new OrderInvoiceLineDto
            {
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                VariantName = item.VariantName,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                GrossTotal = gross,
                TaxTotal = tax,
                NetTotal = Math.Round(gross - tax, 2, MidpointRounding.AwayFromZero),
            };
        }).ToList();

        var totalTax = dto.TaxAmount > 0 ? dto.TaxAmount : CalculateIncludedTax(dto.TotalAmount, vatRate);
        var invoice = new OrderInvoiceDto
        {
            InvoiceNumber = $"INV-{order.CreatedAt:yyyyMMdd}-{order.Id:D6}",
            OrderNumber = dto.OrderNumber,
            OrderId = dto.Id,
            IssuedAt = order.CreatedAt,
            BuyerName = order.BuyerNameSnapshot ?? dto.UserName,
            BuyerEmail = order.BuyerEmailSnapshot ?? dto.UserEmail,
            BillingAddress = dto.BillingAddress ?? dto.ShippingAddress,
            ShippingAddress = dto.ShippingAddress,
            Lines = lines,
            SubtotalAmount = dto.SubtotalAmount,
            DiscountAmount = dto.DiscountAmount,
            ShippingFee = dto.ShippingFee,
            TaxRatePercent = vatRate,
            TaxAmount = totalTax,
            NetAmount = Math.Round(dto.TotalAmount - totalTax, 2, MidpointRounding.AwayFromZero),
            GrandTotal = dto.TotalAmount,
            Currency = "TRY",
        };

        return BaseResponseDto<OrderInvoiceDto>.SuccessResult("Fatura oluşturuldu", invoice);
    }

    public async Task<BaseResponseDto<List<OrderDto>>> GetAllOrdersAsync(int pageNumber, int pageSize)
    {
        var paging = Paging.Normalize(pageNumber, pageSize <= 0 ? DefaultAdminPageSize : pageSize);
        var orders = await _orderRepository.GetAllOrdersAsync(paging.Skip, paging.PageSize);
        return BaseResponseDto<List<OrderDto>>.SuccessResult("Siparişler listelendi", orders.Select(ToDto).ToList());
    }

    /// <summary>
    /// Durum geçişi: stok/kupon/ödeme iadesi, kargo/teslim alanları, kullanıcı bildirimi ve entegrasyon olayı.
    /// </summary>
    private async Task<bool> ChangeStatusAsync(Order order, string next)
    {
        var previous = CanonicalStatus(order);
        if (previous == next)
            return false;

        var stockRestored = false;
        if (OrderStatuses.RestoresStock(previous, next))
        {
            foreach (var line in order.OrderItems)
                AdjustStock(line.Product, line.ProductVariant, line.Quantity, DateTime.UtcNow);
            stockRestored = true;
        }

        // İadede kupon kullanılmış sayılır; yalnızca iptal hakkı geri verir.
        if (next == OrderStatuses.Cancelled && !string.IsNullOrEmpty(order.CouponCode))
            await _couponService.ReleaseUsageAsync(order.CouponCode);

        var now = DateTime.UtcNow;
        order.Status = next;
        order.Version += 1;
        order.UpdatedAt = now;

        if (next is OrderStatuses.Cancelled or OrderStatuses.Returned
            && !string.Equals(order.PaymentStatus, "Refunded", StringComparison.OrdinalIgnoreCase))
        {
            var refund = await _paymentGateway.RefundAsync(order.PaymentTransactionId, order.TotalAmount);
            if (refund.Succeeded)
                order.PaymentStatus = "Refunded";
        }
        else if (next == OrderStatuses.Delivered && string.Equals(order.PaymentStatus, "Authorized", StringComparison.OrdinalIgnoreCase))
        {
            order.PaymentStatus = "Captured";
        }

        if (next == OrderStatuses.Shipped)
        {
            order.ShippedAt = now;
            if (string.IsNullOrWhiteSpace(order.Carrier))
                order.Carrier = DefaultCarrier;
            if (string.IsNullOrWhiteSpace(order.TrackingNumber))
                order.TrackingNumber = GenerateTrackingNumber();
            order.EstimatedDeliveryAt = now.AddDays(3);
        }
        else if (next == OrderStatuses.Delivered)
        {
            order.DeliveredAt = now;
        }

        if (await ShouldSendOrderNotificationsAsync(order.UserId)
            && OrderNotifications.StatusChanged(order) is { } notification)
        {
            _context.Notifications.Add(notification);
        }

        await _integrationEvents.PublishAsync(new OrderStatusChangedIntegrationEvent(
            order.Id,
            order.OrderNumber,
            order.UserId,
            previous,
            next,
            DateTimeOffset.UtcNow));

        MetricsController.IncrementOrders(next);
        return stockRestored;
    }

    private static void AdjustStock(Product product, ProductVariant? variant, int delta, DateTime now)
    {
        if (variant != null)
        {
            variant.StockQuantity += delta;
            variant.UpdatedAt = now;
            return;
        }

        product.UnitInStock += delta;
        product.UpdatedAt = now;
    }

    private async Task<bool> ShouldSendOrderNotificationsAsync(int userId)
    {
        var setting = await _context.UserSettings
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.IsActive)
            .Select(s => (bool?)s.OrderUpdates)
            .FirstOrDefaultAsync();
        return setting ?? true;
    }

    /// <summary>Başkasının siparişi "bulunamadı" sayılır (404).</summary>
    private async Task<Order?> FindOwnedOrderAsync(int orderId, int userId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        return order?.UserId == userId ? order : null;
    }

    private static string CanonicalStatus(Order order) =>
        OrderStatuses.TryNormalize(order.Status, out var canonical) ? canonical : order.Status;

    private static decimal CalculateIncludedTax(decimal grossAmount, decimal vatRatePercent)
    {
        if (grossAmount <= 0 || vatRatePercent <= 0)
            return 0m;

        var net = grossAmount / (1m + vatRatePercent / 100m);
        return Math.Round(grossAmount - net, 2, MidpointRounding.AwayFromZero);
    }

    private BaseResponseDto<OrderDto> IdempotentReplay(Order order)
    {
        var replay = BaseResponseDto<OrderDto>.SuccessResult("Idempotent replay — same order as first request", ToDto(order));
        replay.StatusCode = 200;
        return replay;
    }

    private static BaseResponseDto<T> OrderNotFound<T>() =>
        BaseResponseDto<T>.NotFound("Sipariş bulunamadı", ErrorCodes.OrderNotFound);

    private static BaseResponseDto<OrderDto> CheckoutFailed(string message) =>
        BaseResponseDto<OrderDto>.Fail(message, ErrorCodes.CheckoutFailed);

    private OrderDto ToDto(Order order)
    {
        var items = order.OrderItems
            .OrderBy(i => i.Id)
            .Select(item => new OrderItemDto
            {
                Id = item.Id,
                ProductId = item.ProductId,
                VariantId = item.ProductVariantId,
                VariantName = item.VariantNameSnapshot,
                Sku = item.VariantSkuSnapshot,
                ProductName = !string.IsNullOrEmpty(item.ProductNameSnapshot)
                    ? item.ProductNameSnapshot
                    : item.Product?.ProductName ?? string.Empty,
                ProductImageUrl = item.ProductImageUrlSnapshot ?? item.Product?.ImageUrl,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                TotalPrice = item.TotalPrice,
            })
            .ToList();

        var computedSubtotal = Math.Round(items.Sum(i => i.TotalPrice), 2, MidpointRounding.AwayFromZero);
        var subtotal = order.SubtotalAmount > 0 ? order.SubtotalAmount : computedSubtotal;
        var shippingFee = order.SubtotalAmount > 0
            ? order.ShippingFee
            : Math.Round(Math.Max(0, order.TotalAmount - subtotal + order.DiscountAmount), 2, MidpointRounding.AwayFromZero);
        var status = CanonicalStatus(order);

        var shippingAddress = TryDeserialize<AddressDto>(order.ShippingAddressSnapshotJson)
            ?? (order.ShippingAddress is { } shipping ? AddressService.ToDto(shipping) : null);
        var billingAddress = TryDeserialize<AddressDto>(order.BillingAddressSnapshotJson)
            ?? (order.BillingAddress is { } billing ? AddressService.ToDto(billing) : null);
        var paymentMethod = TryDeserialize<PaymentMethodDto>(order.PaymentMethodSnapshotJson)
            ?? (order.PaymentMethod is { } payment ? PaymentMethodService.ToDto(payment) : null);

        return new OrderDto
        {
            Id = order.Id,
            OrderNumber = order.OrderNumber,
            UserId = order.UserId,
            UserName = order.User != null ? $"{order.User.FirstName} {order.User.LastName}".Trim() : string.Empty,
            UserEmail = order.User?.Email ?? string.Empty,
            Items = items,
            SubtotalAmount = subtotal,
            ShippingFee = shippingFee,
            DiscountAmount = order.DiscountAmount,
            TaxAmount = order.TaxAmount > 0 ? order.TaxAmount : CalculateIncludedTax(order.TotalAmount, _checkoutOptions.VatRatePercent),
            CouponCode = order.CouponCode,
            PaymentStatus = order.PaymentStatus,
            PaymentTransactionId = order.PaymentTransactionId,
            TotalAmount = order.TotalAmount,
            Status = status,
            Notes = order.Notes,
            ShippingAddress = shippingAddress,
            BillingAddress = billingAddress,
            PaymentMethod = paymentMethod,
            TrackingNumber = order.TrackingNumber,
            Carrier = order.Carrier,
            ShippedAt = order.ShippedAt,
            DeliveredAt = order.DeliveredAt,
            EstimatedDeliveryAt = order.EstimatedDeliveryAt,
            CancelReason = order.CancelReason,
            ReturnReason = order.ReturnReason,
            ReturnRequestedAt = order.ReturnRequestedAt,
            DemoNextAction = _checkoutOptions.DemoFulfillmentEnabled && OrderStatuses.NextDemoStep(status) != null
                ? DemoNextAction
                : null,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
        };
    }

    private static T? TryDeserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json, ApiJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary><c>ORD-yyyyMMdd-XXXXXXXX</c> (8 büyük harf hex).</summary>
    private static string GenerateOrderNumber() =>
        $"ORD-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

    /// <summary><c>TR</c> + 10 hane.</summary>
    private static string GenerateTrackingNumber() =>
        "TR" + Random.Shared.NextInt64(0, 10_000_000_000).ToString("D10", System.Globalization.CultureInfo.InvariantCulture);
}
