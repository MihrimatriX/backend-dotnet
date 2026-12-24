using System.Net;
using System.Net.Mail;
using EcommerceBackend.Application.Abstractions.Email;
using EcommerceBackend.Application.Options;
using Microsoft.Extensions.Options;

namespace EcommerceBackend.Infrastructure.Email;

/// <summary>
/// SMTP yapılandırılmışsa gerçek e-posta gönderir; yapılandırılmamışsa loga kaydeder. İçerik (doğrulama/sıfırlama kodu)
/// yalnızca Development ortamında loglanır.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly IOptionsMonitor<EmailOptions> _options;
    private readonly IHostEnvironment _env;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptionsMonitor<EmailOptions> options, IHostEnvironment env, ILogger<SmtpEmailSender> logger)
    {
        _options = options;
        _env = env;
        _logger = logger;
    }

    public bool CanDeliver => !_env.IsProduction() || !string.IsNullOrWhiteSpace(_options.CurrentValue.SmtpHost);

    public async Task SendAsync(string toEmail, string subject, string body, CancellationToken ct = default)
    {
        var cfg = _options.CurrentValue;
        if (string.IsNullOrWhiteSpace(cfg.SmtpHost))
        {
            _logger.LogInformation(
                "Transactional email (log-only, Email:SmtpHost not configured) To={To} Subject={Subject}",
                toEmail,
                subject);
            if (_env.IsDevelopment())
                _logger.LogInformation("E-posta içeriği (yalnızca Development): {Body}", body);
            return;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(cfg.FromAddress, cfg.FromName),
            Subject = subject,
            Body = body,
            IsBodyHtml = false,
        };
        message.To.Add(toEmail);

        using var client = new SmtpClient(cfg.SmtpHost, cfg.SmtpPort)
        {
            EnableSsl = cfg.UseSsl,
        };

        if (!string.IsNullOrWhiteSpace(cfg.SmtpUser))
            client.Credentials = new NetworkCredential(cfg.SmtpUser, cfg.SmtpPassword);

        await client.SendMailAsync(message, ct).ConfigureAwait(false);
        _logger.LogInformation("Transactional email sent via SMTP To={To} Subject={Subject}", toEmail, subject);
    }
}
