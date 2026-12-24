using EcommerceBackend.Application.Options;
using EcommerceBackend.Domain.Entities;
using Microsoft.Extensions.Options;

namespace EcommerceBackend.Application.Services;

/// <summary>
/// Demo ödeme: kartın son kullanma tarihini kontrol eder, isteğe bağlı oranda reddeder, para çekmez.
/// </summary>
public sealed class SimulatedPaymentGateway : IPaymentGateway
{
    private readonly CheckoutOptions _options;
    private readonly ILogger<SimulatedPaymentGateway> _logger;

    public SimulatedPaymentGateway(IOptions<CheckoutOptions> options, ILogger<SimulatedPaymentGateway> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task<PaymentAuthorizationResult> AuthorizeAsync(
        PaymentMethod paymentMethod,
        decimal amountTry,
        CancellationToken ct = default)
    {
        if (PaymentMethodValidator.IsExpired(paymentMethod.ExpiryMonth, paymentMethod.ExpiryYear, DateTime.UtcNow))
            return Task.FromResult(new PaymentAuthorizationResult(false, "Kartın son kullanma tarihi geçmiş. Lütfen başka bir kart seçin."));

        var rate = Math.Clamp(_options.SimulatedPaymentDeclinePercent, 0, 100);
        if (rate > 0 && Random.Shared.Next(100) < rate)
        {
            _logger.LogWarning("Simüle ödeme reddi (Checkout:SimulatedPaymentDeclinePercent={Rate})", rate);
            return Task.FromResult(new PaymentAuthorizationResult(
                false,
                "Ödeme sağlayıcı işlemi onaylamadı. Bankanızı arayın veya farklı kart deneyin."));
        }

        var txId = $"SIM-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        return Task.FromResult(new PaymentAuthorizationResult(true, "Ödeme yetkisi alındı.", txId));
    }

    public Task<PaymentRefundResult> RefundAsync(
        string? transactionId,
        decimal amountTry,
        CancellationToken ct = default)
    {
        var refundId = $"RFD-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        _logger.LogInformation(
            "Ödeme iadesi işlendi: TransactionId={TransactionId}, AmountTry={Amount}, RefundId={RefundId}",
            transactionId ?? "-",
            amountTry,
            refundId);
        return Task.FromResult(new PaymentRefundResult(true, "Ödeme iadesi tamamlandı.", refundId));
    }
}
