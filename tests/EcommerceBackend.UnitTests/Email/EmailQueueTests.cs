using EcommerceBackend.Application.Abstractions.Email;
using EcommerceBackend.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EcommerceBackend.UnitTests.Email;

public sealed class EmailQueueTests
{
    private static readonly TimeSpan[] FastRetries = [TimeSpan.Zero, TimeSpan.Zero];
    private static readonly TimeSpan[] SlowRetries = [TimeSpan.FromMinutes(1)];

    [Fact]
    public async Task Transient_failure_is_retried_until_the_message_is_sent()
    {
        var sender = new FlakySender(failuresPerSubject: 2);
        await RunAsync(sender, FastRetries, new EmailMessage("a@example.com", "one", "body"));

        Assert.Equal(["one", "one", "one"], sender.Attempts);
        Assert.Equal(["one"], sender.Sent);
    }

    [Fact]
    public async Task A_rejected_address_does_not_delay_the_next_message()
    {
        var sender = new FlakySender(failuresPerSubject: int.MaxValue, onlySubject: "bad");
        await RunAsync(sender, SlowRetries, new EmailMessage("a@example.com", "bad", "body"), new EmailMessage("a@example.com", "good", "body"));

        Assert.Equal(["bad", "good"], sender.Attempts);
        Assert.Equal(["good"], sender.Sent);
    }

    private static async Task RunAsync(FlakySender sender, TimeSpan[] retries, params EmailMessage[] messages)
    {
        using var queue = new EmailQueue(sender, NullLogger<EmailQueue>.Instance, retries);
        foreach (var message in messages)
            queue.Enqueue(message);

        await queue.StartAsync(CancellationToken.None);
        await sender.LastSent(messages[^1].Subject).WaitAsync(TimeSpan.FromSeconds(5));
        await queue.StopAsync(CancellationToken.None);
    }

    private sealed class FlakySender(int failuresPerSubject, string? onlySubject = null) : IEmailSender
    {
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string? _awaited;

        public List<string> Attempts { get; } = [];
        public List<string> Sent { get; } = [];
        public bool CanDeliver => true;

        public Task LastSent(string subject)
        {
            lock (Sent)
            {
                _awaited = subject;
                if (Sent.Contains(subject))
                    _done.TrySetResult();
            }
            return _done.Task;
        }

        public Task SendAsync(string toEmail, string subject, string body, CancellationToken ct = default)
        {
            lock (Sent)
            {
                Attempts.Add(subject);
                if ((onlySubject == null || onlySubject == subject) && Attempts.Count(a => a == subject) <= failuresPerSubject)
                    throw new InvalidOperationException("SMTP down");
                Sent.Add(subject);
                if (subject == _awaited)
                    _done.TrySetResult();
            }
            return Task.CompletedTask;
        }
    }
}
