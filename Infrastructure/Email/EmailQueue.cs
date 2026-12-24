using System.Threading.Channels;
using EcommerceBackend.Application.Abstractions.Email;

namespace EcommerceBackend.Infrastructure.Email;

/// <summary>
/// Bellek içi e-posta kuyruğu ve göndericisi. Doğrulama/sıfırlama kodları veritabanına düz metin yazılmasın diye
/// kalıcı değildir: süreç kapanırsa bekleyen kodlar kaybolur ve kullanıcı yeni kod ister. Gönderilemeyen mesaj beklerken
/// sıranın sonuna alınır; böylece reddedilen bir adres diğer kullanıcıların e-postasını geciktirmez.
/// </summary>
public sealed class EmailQueue : BackgroundService, IEmailQueue
{
    private const int Capacity = 1000;

    private static readonly TimeSpan[] DefaultRetryDelays =
        [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    private readonly record struct PendingEmail(EmailMessage Message, int FailedAttempts);

    private readonly Channel<PendingEmail> _channel = Channel.CreateBounded<PendingEmail>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.Wait });

    private readonly IEmailSender _sender;
    private readonly ILogger<EmailQueue> _logger;
    private readonly TimeSpan[] _retryDelays;

    public EmailQueue(IEmailSender sender, ILogger<EmailQueue> logger, TimeSpan[]? retryDelays = null)
    {
        _sender = sender;
        _logger = logger;
        _retryDelays = retryDelays ?? DefaultRetryDelays;
    }

    public bool CanDeliver => _sender.CanDeliver;

    public void Enqueue(EmailMessage message) => Enqueue(new PendingEmail(message, FailedAttempts: 0));

    private void Enqueue(PendingEmail pending)
    {
        if (!_channel.Writer.TryWrite(pending))
            _logger.LogError("E-posta kuyruğu dolu ({Capacity}); mesaj atıldı. Subject={Subject}", Capacity, pending.Message.Subject);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var pending in _channel.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            await DeliverAsync(pending, stoppingToken).ConfigureAwait(false);
    }

    private async Task DeliverAsync(PendingEmail pending, CancellationToken ct)
    {
        var (message, failedAttempts) = pending;
        try
        {
            await _sender.SendAsync(message.ToEmail, message.Subject, message.Body, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (failedAttempts >= _retryDelays.Length)
            {
                _logger.LogError(ex, "E-posta {Attempts} denemede gönderilemedi. Subject={Subject}", failedAttempts + 1, message.Subject);
                return;
            }

            _logger.LogWarning(ex, "E-posta gönderilemedi, yeniden denenecek ({Attempt}). Subject={Subject}", failedAttempts + 1, message.Subject);
            _ = RequeueAfterDelayAsync(new PendingEmail(message, failedAttempts + 1), _retryDelays[failedAttempts], ct);
        }
    }

    private async Task RequeueAfterDelayAsync(PendingEmail pending, TimeSpan delay, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, ct).ConfigureAwait(false);
            Enqueue(pending);
        }
        catch (OperationCanceledException)
        {
            // Süreç kapanıyor; bellek içi kuyruk zaten kaybolacak.
        }
    }
}
