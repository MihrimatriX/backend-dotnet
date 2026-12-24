using System.Text.Json;
using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Security;
using EcommerceBackend.Application.Serialization;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EcommerceBackend.Application.Services;

public sealed class UserService : IUserService
{
    private readonly ApplicationDbContext _context;
    private readonly AuthOptions _authOptions;

    public UserService(ApplicationDbContext context, IOptions<AuthOptions> authOptions)
    {
        _context = context;
        _authOptions = authOptions.Value;
    }

    public async Task<BaseResponseDto<UserDto>> GetProfileAsync(int userId)
    {
        var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
        if (user == null)
            return BaseResponseDto<UserDto>.NotFound("User not found", ErrorCodes.UserNotFound);

        var lastLoginAt = await GetLastLoginAtAsync(userId);
        return BaseResponseDto<UserDto>.SuccessResult("User profile retrieved successfully", ToDto(user, lastLoginAt));
    }

    public async Task<BaseResponseDto<UserDto>> UpdateProfileAsync(int userId, UpdateUserDto dto)
    {
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
        if (user == null)
            return BaseResponseDto<UserDto>.NotFound("User not found", ErrorCodes.UserNotFound);

        if (!string.IsNullOrWhiteSpace(dto.FirstName))
            user.FirstName = dto.FirstName.Trim();
        if (!string.IsNullOrWhiteSpace(dto.LastName))
            user.LastName = dto.LastName.Trim();
        if (dto.PhoneNumber != null)
            user.PhoneNumber = string.IsNullOrWhiteSpace(dto.PhoneNumber) ? null : dto.PhoneNumber.Trim();
        if (dto.Address != null)
            user.Address = string.IsNullOrWhiteSpace(dto.Address) ? null : dto.Address.Trim();
        if (dto.City != null)
            user.City = string.IsNullOrWhiteSpace(dto.City) ? null : dto.City.Trim();
        if (dto.PostalCode != null)
            user.PostalCode = string.IsNullOrWhiteSpace(dto.PostalCode) ? null : dto.PostalCode.Trim();
        user.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        var lastLoginAt = await GetLastLoginAtAsync(userId);
        return BaseResponseDto<UserDto>.SuccessResult("User profile updated successfully", ToDto(user, lastLoginAt));
    }

    /// <summary>
    /// KVKK/GDPR: şifre doğrulamasıyla hesabı kalıcı olarak anonimleştirir. Ad, e-posta, adresler, kayıtlı kartlar, giriş
    /// geçmişi, bildirimler, favoriler, sepet ve ayarlar silinir. Siparişler ve fatura alıcı/adres kopyaları yasal saklama
    /// yükümlülüğü nedeniyle kalır; yorum ve destek mesajları anonim adla görünür.
    /// </summary>
    public async Task<BaseResponseDto<string>> DeleteAccountAsync(int userId, DeleteAccountDto dto)
    {
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
        if (user == null)
            return BaseResponseDto<string>.NotFound("User not found", ErrorCodes.UserNotFound);

        if (!AuthService.VerifyPassword(dto.Password, user.Password))
            return BaseResponseDto<string>.Fail("Password is incorrect", ErrorCodes.InvalidPassword);

        await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            await PreserveInvoiceDataAsync(user);
            AnonymizeUser(user);
            // Değişiklikler commit'e kadar "kaydedildi" sayılmaz: geri alınan deneme tekrarlanırsa yeniden yazılmaları gerekir.
            await _context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            await ErasePersonalRecordsAsync(userId);
            await transaction.CommitAsync();
        });
        _context.ChangeTracker.AcceptAllChanges();

        return BaseResponseDto<string>.SuccessResult("Account deactivated successfully", "Account deactivated successfully");
    }

    /// <summary>Snapshot'tan önceki siparişlerde alıcı ve adres yalnızca silinecek kayıtlarda durur; önce siparişe kopyalanır.</summary>
    private async Task PreserveInvoiceDataAsync(User user)
    {
        var orders = await _context.Orders
            .Where(o => o.UserId == user.Id
                && (o.BuyerNameSnapshot == null
                    || (o.ShippingAddressSnapshotJson == null && o.ShippingAddressId != null)
                    || (o.BillingAddressSnapshotJson == null && o.BillingAddressId != null)))
            .ToListAsync();
        if (orders.Count == 0)
            return;

        var addresses = await _context.Addresses
            .AsNoTracking()
            .Where(a => a.UserId == user.Id)
            .ToDictionaryAsync(a => a.Id);

        foreach (var order in orders)
        {
            order.BuyerNameSnapshot ??= $"{user.FirstName} {user.LastName}".Trim();
            order.BuyerEmailSnapshot ??= user.Email;
            order.ShippingAddressSnapshotJson ??= Serialize(order.ShippingAddressId);
            order.BillingAddressSnapshotJson ??= Serialize(order.BillingAddressId);
        }

        string? Serialize(int? addressId) =>
            addressId is { } id && addresses.TryGetValue(id, out var address)
                ? JsonSerializer.Serialize(AddressService.ToDto(address), ApiJson.Options)
                : null;
    }

    private static void AnonymizeUser(User user)
    {
        var now = DateTime.UtcNow;
        user.IsActive = false;
        // .invalid (RFC 2606) hiçbir zaman teslim edilemez; asıl e-posta yeni kayıt için serbest kalır.
        user.Email = $"deleted-{user.Id}@deleted.invalid";
        user.IsEmailVerified = false;
        user.FirstName = "Silinmiş";
        user.LastName = "Kullanıcı";
        user.Password = AuthService.HashPassword(SecurityTokenHasher.GenerateOpaqueToken());
        user.Role = UserRoles.User;
        user.PhoneNumber = null;
        user.Address = null;
        user.City = null;
        user.PostalCode = null;
        user.TwoFactorEnabled = false;
        user.TwoFactorSecret = null;
        user.TokensRevokedAt = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        user.RevokeExceptJti = null;
        user.UpdatedAt = now;
    }

    private async Task ErasePersonalRecordsAsync(int userId)
    {
        const string erased = "-";
        var now = DateTime.UtcNow;

        // Siparişler bu satırlara yabancı anahtarla bağlı olduğundan silinmez, içleri boşaltılır.
        await _context.Addresses.Where(a => a.UserId == userId).ExecuteUpdateAsync(s => s
            .SetProperty(a => a.Title, erased)
            .SetProperty(a => a.FullAddress, erased)
            .SetProperty(a => a.City, erased)
            .SetProperty(a => a.District, erased)
            .SetProperty(a => a.PostalCode, erased)
            .SetProperty(a => a.PhoneNumber, (string?)null)
            .SetProperty(a => a.IsDefault, false)
            .SetProperty(a => a.IsActive, false)
            .SetProperty(a => a.UpdatedAt, now));
        await _context.PaymentMethods.Where(p => p.UserId == userId).ExecuteUpdateAsync(s => s
            .SetProperty(p => p.CardHolderName, erased)
            .SetProperty(p => p.CardNumber, erased)
            .SetProperty(p => p.BankName, (string?)null)
            .SetProperty(p => p.AccountNumber, (string?)null)
            .SetProperty(p => p.AccountHolderName, (string?)null)
            .SetProperty(p => p.IsDefault, false)
            .SetProperty(p => p.IsActive, false)
            .SetProperty(p => p.UpdatedAt, now));

        await _context.CartItems.Where(x => x.UserId == userId).ExecuteDeleteAsync();
        await _context.Favorites.Where(x => x.UserId == userId).ExecuteDeleteAsync();
        await _context.Notifications.Where(x => x.UserId == userId).ExecuteDeleteAsync();
        await _context.LoginHistories.Where(x => x.UserId == userId).ExecuteDeleteAsync();
        await _context.RefreshTokens.Where(x => x.UserId == userId).ExecuteDeleteAsync();
        await _context.UserSecurityTokens.Where(x => x.UserId == userId).ExecuteDeleteAsync();
        await _context.UserSettings.Where(x => x.UserId == userId).ExecuteDeleteAsync();
        await _context.PrivacySettings.Where(x => x.UserId == userId).ExecuteDeleteAsync();
        await _context.SecuritySettings.Where(x => x.UserId == userId).ExecuteDeleteAsync();
    }

    public async Task<BaseResponseDto<PagedResultDto<UserDto>>> GetUsersAdminAsync(
        string? searchTerm,
        bool? isActive,
        int pageNumber = 1,
        int pageSize = 20)
    {
        var paging = Paging.Normalize(pageNumber, pageSize);
        var query = _context.Users.AsNoTracking().AsQueryable();

        if (isActive.HasValue)
            query = query.Where(u => u.IsActive == isActive.Value);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim().ToLower();
            query = query.Where(u =>
                u.Email.ToLower().Contains(term)
                || u.FirstName.ToLower().Contains(term)
                || u.LastName.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync();
        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .ThenByDescending(u => u.Id)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync();

        var ids = users.Select(u => u.Id).ToList();
        var lastLogins = await _context.LoginHistories
            .AsNoTracking()
            .Where(h => ids.Contains(h.UserId) && h.IsSuccessful)
            .GroupBy(h => h.UserId)
            .Select(g => new { UserId = g.Key, LastLogin = g.Max(x => x.LoginAt) })
            .ToDictionaryAsync(x => x.UserId, x => (DateTime?)x.LastLogin);

        var page = new PagedResultDto<UserDto>
        {
            Items = users.Select(u => ToDto(u, lastLogins.GetValueOrDefault(u.Id))).ToList(),
            TotalCount = totalCount,
            PageNumber = paging.PageNumber,
            PageSize = paging.PageSize,
        };

        return BaseResponseDto<PagedResultDto<UserDto>>.SuccessResult("Users retrieved successfully", page);
    }

    public async Task<BaseResponseDto<UserDto>> GetUserByIdAdminAsync(int id)
    {
        var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
            return BaseResponseDto<UserDto>.NotFound("User not found", ErrorCodes.UserNotFound);

        var lastLoginAt = await GetLastLoginAtAsync(id);
        return BaseResponseDto<UserDto>.SuccessResult("User retrieved successfully", ToDto(user, lastLoginAt));
    }

    public async Task<BaseResponseDto<UserDto>> UpdateUserStatusAdminAsync(
        int targetUserId,
        int adminUserId,
        AdminUpdateUserStatusDto dto)
    {
        if (targetUserId == adminUserId && !dto.IsActive)
            return BaseResponseDto<UserDto>.Fail("You cannot deactivate your own account.", ErrorCodes.CannotModifySelf);

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == targetUserId);
        if (user == null)
            return BaseResponseDto<UserDto>.NotFound("User not found", ErrorCodes.UserNotFound);

        var now = DateTime.UtcNow;
        user.IsActive = dto.IsActive;
        user.UpdatedAt = now;
        if (!dto.IsActive)
        {
            user.TokensRevokedAt = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            user.RevokeExceptJti = null;
            await RevokeAllRefreshTokensAsync(targetUserId, now);
        }

        await _context.SaveChangesAsync();
        var lastLoginAt = await GetLastLoginAtAsync(targetUserId);
        return BaseResponseDto<UserDto>.SuccessResult("User status updated successfully", ToDto(user, lastLoginAt));
    }

    public async Task<BaseResponseDto<UserDto>> UpdateUserRoleAdminAsync(
        int targetUserId,
        int adminUserId,
        AdminUpdateUserRoleDto dto)
    {
        var normalizedRole = dto.Role.Trim();
        var canonical = string.Equals(normalizedRole, UserRoles.Admin, StringComparison.OrdinalIgnoreCase)
            ? UserRoles.Admin
            : string.Equals(normalizedRole, UserRoles.User, StringComparison.OrdinalIgnoreCase)
                ? UserRoles.User
                : null;

        if (canonical == null)
            return BaseResponseDto<UserDto>.Fail("Invalid role. Use 'User' or 'Admin'.", ErrorCodes.InvalidRole);

        if (targetUserId == adminUserId && canonical != UserRoles.Admin)
            return BaseResponseDto<UserDto>.Fail("You cannot remove your own Admin role.", ErrorCodes.CannotModifySelf);

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == targetUserId);
        if (user == null)
            return BaseResponseDto<UserDto>.NotFound("User not found", ErrorCodes.UserNotFound);

        var now = DateTime.UtcNow;
        user.Role = canonical;
        user.TokensRevokedAt = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        user.RevokeExceptJti = null;
        user.UpdatedAt = now;

        await RevokeAllRefreshTokensAsync(targetUserId, now);
        await _context.SaveChangesAsync();

        var lastLoginAt = await GetLastLoginAtAsync(targetUserId);
        return BaseResponseDto<UserDto>.SuccessResult("User role updated successfully", ToDto(user, lastLoginAt));
    }

    private Task<DateTime?> GetLastLoginAtAsync(int userId) =>
        _context.LoginHistories
            .AsNoTracking()
            .Where(h => h.UserId == userId && h.IsSuccessful)
            .OrderByDescending(h => h.LoginAt)
            .Select(h => (DateTime?)h.LoginAt)
            .FirstOrDefaultAsync();

    private async Task RevokeAllRefreshTokensAsync(int userId, DateTime now)
    {
        var tokens = await _context.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAtUtc == null)
            .ToListAsync();
        foreach (var rt in tokens)
        {
            rt.RevokedAtUtc = now;
            rt.UpdatedAt = now;
        }
    }

    private UserDto ToDto(User u, DateTime? lastLoginAt) => new()
    {
        Id = u.Id,
        Email = u.Email,
        FirstName = u.FirstName,
        LastName = u.LastName,
        PhoneNumber = u.PhoneNumber,
        Address = u.Address,
        City = u.City,
        PostalCode = u.PostalCode,
        Role = _authOptions.ResolveRole(AuthService.NormalizeEmail(u.Email), u.IsEmailVerified, u.Role),
        IsEmailVerified = u.IsEmailVerified,
        TwoFactorEnabled = u.TwoFactorEnabled,
        IsActive = u.IsActive,
        LastLoginAt = lastLoginAt,
        CreatedAt = u.CreatedAt,
        UpdatedAt = u.UpdatedAt,
    };
}
