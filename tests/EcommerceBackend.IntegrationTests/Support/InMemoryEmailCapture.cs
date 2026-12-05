using System.Collections.Concurrent;
using EcommerceBackend.Application.Abstractions.Email;

namespace EcommerceBackend.IntegrationTests.Support;

public sealed record CapturedEmail(string ToEmail, string Subject, string Body, DateTime SentAtUtc);

public sealed class InMemoryEmailCapture : IEmailSender
{
    private readonly ConcurrentQueue<CapturedEmail> _messages = new();

    public Task SendAsync(string toEmail, string subject, string body, CancellationToken ct = default)
    {
        _messages.Enqueue(new CapturedEmail(toEmail, subject, body, DateTime.UtcNow));
        return Task.CompletedTask;
    }

    public IReadOnlyList<CapturedEmail> GetEmailsFor(string email) =>
        _messages.Where(m => string.Equals(m.ToEmail, email, StringComparison.OrdinalIgnoreCase)).ToList();
}
