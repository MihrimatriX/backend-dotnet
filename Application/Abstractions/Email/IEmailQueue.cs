namespace EcommerceBackend.Application.Abstractions.Email;

public sealed record EmailMessage(string ToEmail, string Subject, string Body);

/// <summary>
/// HTTP isteğini SMTP'den ayırır: istek e-postayı kuyruğa bırakır, gönderim ve yeniden deneme arka planda yapılır.
/// Böylece SMTP hatası veya gecikmesi cevaba yansımaz (ör. <c>forgot-password</c> kayıtlı e-postayı ele vermez).
/// </summary>
public interface IEmailQueue
{
    /// <inheritdoc cref="IEmailSender.CanDeliver"/>
    bool CanDeliver { get; }

    /// <summary>Asla beklemez ve hata fırlatmaz; kuyruk doluysa mesaj loglanıp atılır.</summary>
    void Enqueue(EmailMessage message);
}
