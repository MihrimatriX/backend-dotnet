using EcommerceBackend.Domain.Entities;

namespace EcommerceBackend.Application.Services;

/// <summary>
/// Ödeme sağlayıcı sınırı. Gerçek sağlayıcı (iyzico, Stripe …) bu arayüzü uygulayıp <c>Payment:Provider</c> ile seçilir.
/// </summary>
public interface IPaymentGateway
{
    Task<PaymentAuthorizationResult> AuthorizeAsync(
        PaymentMethod paymentMethod,
        decimal amountTry,
        CancellationToken ct = default);

    /// <summary>Sipariş iptali veya iadesinde ödeme iadesi (refund).</summary>
    Task<PaymentRefundResult> RefundAsync(
        string? transactionId,
        decimal amountTry,
        CancellationToken ct = default);
}

public sealed record PaymentAuthorizationResult(bool Approved, string MessageTr, string? TransactionId = null);

public sealed record PaymentRefundResult(bool Succeeded, string MessageTr, string? RefundId = null);
