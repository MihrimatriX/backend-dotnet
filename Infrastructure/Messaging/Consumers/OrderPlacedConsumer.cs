using EcommerceBackend.Application.Abstractions.Email;
using EcommerceBackend.Application.IntegrationEvents;
using EcommerceBackend.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Infrastructure.Messaging.Consumers;

/// <summary>
/// Sipariş oluşturuldu olayı: kullanıcı e-posta bildirimleri açıksa işlem e-postası gönderir.
/// </summary>
public sealed class OrderPlacedConsumer : IConsumer<OrderPlacedIntegrationEvent>
{
    private readonly ApplicationDbContext _context;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<OrderPlacedConsumer> _logger;

    public OrderPlacedConsumer(
        ApplicationDbContext context,
        IEmailSender emailSender,
        ILogger<OrderPlacedConsumer> logger)
    {
        _context = context;
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<OrderPlacedIntegrationEvent> context)
    {
        var msg = context.Message;
        _logger.LogInformation(
            "OrderPlaced: order {OrderNumber} ({OrderId}) for user {UserId}, total {TotalAmount}",
            msg.OrderNumber,
            msg.OrderId,
            msg.UserId,
            msg.TotalAmount);

        var user = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == msg.UserId && u.IsActive)
            .Select(u => new { u.Email, u.FirstName })
            .FirstOrDefaultAsync(context.CancellationToken);
        if (user == null)
            return;

        var emailEnabled = await _context.UserSettings
            .AsNoTracking()
            .Where(s => s.UserId == msg.UserId && s.IsActive)
            .Select(s => (bool?)(s.EmailNotifications && s.OrderUpdates))
            .FirstOrDefaultAsync(context.CancellationToken) ?? true;

        if (!emailEnabled)
            return;

        await _emailSender.SendAsync(
            user.Email,
            $"Siparişiniz alındı: #{msg.OrderNumber}",
            $"Merhaba {user.FirstName}, #{msg.OrderNumber} numaralı siparişiniz oluşturuldu. Toplam tutar: {msg.TotalAmount:F2} TRY.",
            context.CancellationToken);
    }
}
