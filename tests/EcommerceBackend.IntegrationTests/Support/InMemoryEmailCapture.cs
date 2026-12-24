using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using EcommerceBackend.Application.Abstractions.Email;

namespace EcommerceBackend.IntegrationTests.Support;

public sealed record CapturedEmail(string ToEmail, string Subject, string Body, DateTime SentAtUtc)
{
    /// <summary>Gövdedeki doğrulama/sıfırlama kodu.</summary>
    public string Code
    {
        get
        {
            var match = Regex.Match(Body, @"kodunuz:\s*([A-Za-z0-9_-]+)");
            return match.Success ? match.Groups[1].Value : throw new InvalidOperationException($"Kod bulunamadı: {Body}");
        }
    }
}

public sealed class InMemoryEmailCapture : IEmailSender
{
    public const string VerificationSubject = "E-posta Doğrulama";
    public const string PasswordResetSubject = "Şifre Sıfırlama Talebi";

    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(10);

    private readonly ConcurrentQueue<CapturedEmail> _messages = new();
    private readonly ConcurrentDictionary<string, byte> _failing = new(StringComparer.OrdinalIgnoreCase);

    public bool CanDeliver => true;

    public Task SendAsync(string toEmail, string subject, string body, CancellationToken ct = default)
    {
        if (_failing.ContainsKey(toEmail))
            throw new InvalidOperationException("Simüle SMTP hatası");

        _messages.Enqueue(new CapturedEmail(toEmail, subject, body, DateTime.UtcNow));
        return Task.CompletedTask;
    }

    /// <summary>Bu adrese gönderim SMTP hatası verir.</summary>
    public void FailFor(string email) => _failing.TryAdd(email, 0);

    /// <summary>E-posta arka plan kuyruğundan gönderildiği için <paramref name="count"/>. mesajı bekler.</summary>
    public async Task<CapturedEmail> WaitForAsync(string email, string subject, int count = 1)
    {
        var deadline = DateTime.UtcNow + WaitTimeout;
        while (true)
        {
            var matches = _messages
                .Where(m => string.Equals(m.ToEmail, email, StringComparison.OrdinalIgnoreCase) && m.Subject == subject)
                .ToList();
            if (matches.Count >= count)
                return matches[count - 1];
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"'{subject}' e-postası ({count}.) {email} adresine gelmedi.");
            await Task.Delay(50);
        }
    }
}
