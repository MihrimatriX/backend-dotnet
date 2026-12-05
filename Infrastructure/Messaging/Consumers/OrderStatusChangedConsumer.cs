using EcommerceBackend.Application.Abstractions.Email;
using EcommerceBackend.Application.IntegrationEvents;
using EcommerceBackend.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Infrastructure.Messaging.Consumers;

/// <summary>
/// Sipariş durum değişimi olayı: kullanıcı e-posta bildirimleri açıksa durum güncelleme e-postası gönderir.
/// </summary>
public sealed class OrderStatusChangedConsumer : IConsumer<OrderStatusChangedIntegrationEvent>
{
    private readonly ApplicationDbContext _context;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<OrderStatusChangedConsumer> _logger;

    public OrderStatusChangedConsumer(
        ApplicationDbContext context,
        IEmailSender emailSender,
        ILogger<OrderStatusChangedConsumer> logger)
    {
        _context = context;
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<OrderStatusChangedIntegrationEvent> context)
    {
        var msg = context.Message;
        _logger.LogInformation(
            "OrderStatusChanged: order {OrderNumber} ({OrderId}) {Previous} -> {Current}",
            msg.OrderNumber,
            msg.OrderId,
            msg.PreviousStatus,
            msg.CurrentStatus);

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
            $"Sipariş durumu güncellendi: #{msg.OrderNumber} ({msg.CurrentStatus})",
            $"Merhaba {user.FirstName}, #{msg.OrderNumber} numaralı siparişinizin durumu {msg.PreviousStatus} → {msg.CurrentStatus} olarak güncellendi.",
            context.CancellationToken);
    }
}
