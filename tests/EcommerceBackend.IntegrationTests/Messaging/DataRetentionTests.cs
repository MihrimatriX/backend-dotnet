using EcommerceBackend.Application.Options;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using EcommerceBackend.Infrastructure.Messaging.Outbox;
using EcommerceBackend.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EcommerceBackend.IntegrationTests.Messaging;

[Collection(nameof(IntegrationCollection))]
[Trait("Category", "Integration")]
public sealed class DataRetentionTests(IntegrationTestFixture fixture)
{
    [Fact]
    public async Task Cleanup_removes_only_expired_tokens_used_codes_and_old_login_history()
    {
        var session = await ApiSession.RegisterAsync(fixture.Factory.CreateClient(), "retention");
        var userId = (int)session.Auth.UserId;
        var now = DateTime.UtcNow;

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.RefreshTokens.AddRange(Refresh("expired", now.AddMinutes(-1)), Refresh("rotated", now.AddDays(1), revokedAt: now));
        db.UserSecurityTokens.AddRange(
            Code("live", now.AddHours(1)), Code("expired", now.AddMinutes(-1)), Code("used", now.AddHours(1), usedAt: now));
        db.LoginHistories.AddRange(Login(now.AddDays(-29)), Login(now.AddDays(-31)));
        await db.SaveChangesAsync();

        await scope.ServiceProvider.GetRequiredService<OutboxProcessor>()
            .CleanupExpiredRecordsAsync(new DataRetentionOptions { LoginHistoryDays = 30 }, CancellationToken.None);

        var suffix = $":{userId}";
        // "rotated" yeniden kullanım tespiti için süresi dolana kadar kalmalı
        Assert.Equal(["rotated"], await db.RefreshTokens.Where(t => t.UserId == userId && t.FamilyId == "retention")
            .Select(t => t.TokenHash.Replace(suffix, "")).ToListAsync());
        Assert.Equal(["live"], await db.UserSecurityTokens.Where(t => t.UserId == userId && t.Purpose == "RetentionTest")
            .Select(t => t.TokenHash.Replace(suffix, "")).ToListAsync());
        Assert.Equal(1, await db.LoginHistories.CountAsync(h => h.UserId == userId));

        RefreshToken Refresh(string name, DateTime expiresAt, DateTime? revokedAt = null) => new()
        {
            UserId = userId, FamilyId = "retention", TokenHash = name + $":{userId}", ExpiresAtUtc = expiresAt, RevokedAtUtc = revokedAt,
        };
        UserSecurityToken Code(string name, DateTime expiresAt, DateTime? usedAt = null) => new()
        {
            UserId = userId, Purpose = "RetentionTest", TokenHash = name + $":{userId}", ExpiresAtUtc = expiresAt, UsedAtUtc = usedAt,
        };
        LoginHistory Login(DateTime at) => new() { UserId = userId, LoginAt = at };
    }
}
