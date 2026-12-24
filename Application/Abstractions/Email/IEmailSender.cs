namespace EcommerceBackend.Application.Abstractions.Email;

public interface IEmailSender
{
    /// <summary>
    /// E-posta gerçekten ulaştırılabilir mi. Üretimde SMTP yapılandırılmamışsa <c>false</c>; geliştirmede
    /// loga yazmak yeterli sayıldığından <c>true</c>.
    /// </summary>
    bool CanDeliver { get; }

    Task SendAsync(string toEmail, string subject, string body, CancellationToken ct = default);
}
