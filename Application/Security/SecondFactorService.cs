using System.Security.Cryptography;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Application.Security;

/// <summary>
/// Kurtarma kodları <c>user_security_tokens</c> tablosunda (<see cref="Purpose"/>) karma olarak saklanır.
/// 80 bit rastgelelik taşıdıkları için hızlı karma (SHA-256) yeterlidir; karma kullanıcıya bağlıdır.
/// </summary>
public sealed class SecondFactorService(ApplicationDbContext context, ITotpService totpService) : ISecondFactorService
{
    public const string Purpose = "TwoFactorRecovery";
    public const int CodeCount = 8;

    private const int CodeBytes = 10;
    private const int CodeLength = 16;
    private const int GroupLength = 4;

    public async Task<bool> VerifyAsync(User user, string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(user.TwoFactorSecret))
            return false;

        return totpService.VerifyCode(user.TwoFactorSecret, code) || await TryConsumeRecoveryCodeAsync(user.Id, code);
    }

    public async Task<IReadOnlyList<string>> ReplaceRecoveryCodesAsync(int userId)
    {
        await RemoveRecoveryCodesAsync(userId);

        var now = DateTime.UtcNow;
        var codes = new List<string>(CodeCount);
        for (var i = 0; i < CodeCount; i++)
        {
            var raw = TotpService.EncodeBase32(RandomNumberGenerator.GetBytes(CodeBytes));
            codes.Add(string.Join('-', raw.Chunk(GroupLength).Select(chunk => new string(chunk))));
            context.UserSecurityTokens.Add(new UserSecurityToken
            {
                UserId = userId,
                Purpose = Purpose,
                TokenHash = HashCode(userId, raw),
                // Kurtarma kodunun süresi dolmaz; kullanılınca veya 2FA kapanınca geçersizleşir.
                ExpiresAtUtc = now.AddYears(100),
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        return codes;
    }

    public async Task RemoveRecoveryCodesAsync(int userId) =>
        context.UserSecurityTokens.RemoveRange(
            await context.UserSecurityTokens.Where(t => t.UserId == userId && t.Purpose == Purpose).ToListAsync());

    /// <summary>Tek SQL UPDATE: aynı kodla eşzamanlı iki istekten yalnızca biri başarılı olur.</summary>
    private async Task<bool> TryConsumeRecoveryCodeAsync(int userId, string code)
    {
        var normalized = Normalize(code);
        if (normalized.Length != CodeLength)
            return false;

        var hash = HashCode(userId, normalized);
        var now = DateTime.UtcNow;
        var consumed = await context.UserSecurityTokens
            .Where(t => t.UserId == userId
                && t.Purpose == Purpose
                && t.TokenHash == hash
                && t.UsedAtUtc == null
                && t.IsActive)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.UsedAtUtc, now)
                .SetProperty(t => t.UpdatedAt, now));
        return consumed == 1;
    }

    private static string Normalize(string code) =>
        code.Replace("-", string.Empty).Replace(" ", string.Empty).Trim().ToUpperInvariant();

    private static string HashCode(int userId, string normalizedCode) =>
        SecurityTokenHasher.Hash($"{Purpose}:{userId}:{normalizedCode}");
}
