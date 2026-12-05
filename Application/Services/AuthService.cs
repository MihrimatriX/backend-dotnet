using EcommerceBackend.Application.Abstractions.Email;
using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Security;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EcommerceBackend.Application.Services
{
    public class AuthService : IAuthService
    {
        public const string PurposePasswordReset = "PasswordReset";
        public const string PurposeEmailVerification = "EmailVerification";

        private const string InvalidCredentialsMessage = "Invalid email or password";
        private const string LockedOutMessage = "Too many failed login attempts. Try again later.";
        private const int MaxFailedAttempts = 5;
        private static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan PasswordResetTokenTtl = TimeSpan.FromHours(1);
        private static readonly TimeSpan EmailVerificationTokenTtl = TimeSpan.FromHours(24);

        private readonly ApplicationDbContext _context;
        private readonly IJwtService _jwtService;
        private readonly AuthOptions _authOptions;
        private readonly RefreshTokenOptions _refreshTokenOptions;
        private readonly ITotpService _totpService;
        private readonly IEmailSender _emailSender;

        public AuthService(
            ApplicationDbContext context,
            IJwtService jwtService,
            IOptions<AuthOptions> authOptions,
            IOptions<RefreshTokenOptions> refreshTokenOptions,
            ITotpService totpService,
            IEmailSender emailSender)
        {
            _context = context;
            _jwtService = jwtService;
            _authOptions = authOptions.Value;
            _refreshTokenOptions = refreshTokenOptions.Value;
            _totpService = totpService;
            _emailSender = emailSender;
        }

        /// <summary>E-postalar kırpılıp küçük harfe çevrilerek saklanır ve karşılaştırılır (§2).</summary>
        public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

        public async Task<BaseResponseDto<AuthResponseDto>> LoginAsync(LoginRequestDto loginRequest, ClientInfo client)
        {
            var email = NormalizeEmail(loginRequest.Email);
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email);
            if (user == null)
                return InvalidCredentials();

            if (await IsLockedOutAsync(user.Id))
                return BaseResponseDto<AuthResponseDto>.Fail(LockedOutMessage, ErrorCodes.RateLimited, 429);

            if (!user.IsActive || !VerifyPassword(loginRequest.Password, user.Password))
            {
                RecordLogin(user.Id, client, failureReason: user.IsActive ? "Invalid password" : "Inactive account");
                await _context.SaveChangesAsync();
                return InvalidCredentials();
            }

            if (user.TwoFactorEnabled)
            {
                if (string.IsNullOrWhiteSpace(loginRequest.TwoFactorCode))
                {
                    return BaseResponseDto<AuthResponseDto>.Fail(
                        "Two-factor authentication code is required.",
                        ErrorCodes.TwoFactorRequired,
                        401);
                }

                if (string.IsNullOrWhiteSpace(user.TwoFactorSecret)
                    || !_totpService.VerifyCode(user.TwoFactorSecret, loginRequest.TwoFactorCode))
                {
                    RecordLogin(user.Id, client, failureReason: "Invalid 2FA code");
                    await _context.SaveChangesAsync();
                    return BaseResponseDto<AuthResponseDto>.Fail(
                        "Invalid two-factor authentication code.",
                        ErrorCodes.InvalidTwoFactorCode,
                        401);
                }
            }

            var previousSuccessIp = await _context.LoginHistories
                .AsNoTracking()
                .Where(h => h.UserId == user.Id && h.IsSuccessful)
                .OrderByDescending(h => h.LoginAt)
                .ThenByDescending(h => h.Id)
                .Select(h => h.IpAddress)
                .FirstOrDefaultAsync();

            var securitySettings = await _context.SecuritySettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.UserId == user.Id);

            RecordLogin(user.Id, client, failureReason: null);

            var rawRefreshToken = IssueRefreshToken(user.Id, familyId: null, client);

            var isNewIp = !string.IsNullOrWhiteSpace(previousSuccessIp)
                && !string.IsNullOrWhiteSpace(client.IpAddress)
                && !string.Equals(previousSuccessIp, client.IpAddress, StringComparison.Ordinal);

            if (isNewIp && (securitySettings?.LoginAlerts ?? true))
            {
                _context.Notifications.Add(new Notification
                {
                    UserId = user.Id,
                    Title = "Yeni cihazdan giriş",
                    Message = $"Hesabınıza yeni bir IP adresinden ({Truncate(client.IpAddress, 45)}) giriş yapıldı.",
                    Type = "Security",
                    ActionUrl = "/security",
                    IsRead = false,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                });
            }

            await _context.SaveChangesAsync();

            if (isNewIp && (securitySettings?.LoginAlerts ?? true) && (securitySettings?.EmailNotifications ?? true))
            {
                await _emailSender.SendAsync(
                    user.Email,
                    "Yeni cihazdan giriş bildirimi",
                    $"Hesabınıza {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC tarihinde {client.IpAddress} IP adresinden giriş yapıldı.");
            }

            int? customLifetime = securitySettings is { SessionTimeout: > 0 } ? securitySettings.SessionTimeout : null;
            return BaseResponseDto<AuthResponseDto>.SuccessResult(
                "Login successful",
                CreateAuthResponse(user, rawRefreshToken, customLifetime));
        }

        public async Task<BaseResponseDto<AuthResponseDto>> RegisterAsync(RegisterRequestDto registerRequest, ClientInfo? client = null)
        {
            var email = NormalizeEmail(registerRequest.Email);
            if (await _context.Users.AnyAsync(u => u.Email.ToLower() == email))
                return BaseResponseDto<AuthResponseDto>.Fail("Email is already taken", ErrorCodes.EmailTaken, 409);

            var now = DateTime.UtcNow;
            var resolvedRole = _authOptions.ResolveRole(email);
            var user = new User
            {
                Email = email,
                Password = HashPassword(registerRequest.Password),
                FirstName = registerRequest.FirstName.Trim(),
                LastName = registerRequest.LastName.Trim(),
                PhoneNumber = registerRequest.PhoneNumber,
                Address = registerRequest.Address,
                City = registerRequest.City,
                PostalCode = registerRequest.PostalCode,
                Role = resolvedRole,
                LastPasswordChangedAt = now,
                IsEmailVerified = false,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            var rawRefreshToken = IssueRefreshToken(user.Id, familyId: null, client);
            await _context.SaveChangesAsync();

            return BaseResponseDto<AuthResponseDto>.SuccessResult(
                "User registered successfully",
                CreateAuthResponse(user, rawRefreshToken, expirationMinutes: null));
        }

        public async Task<BaseResponseDto<AuthResponseDto>> RefreshTokenAsync(RefreshTokenRequestDto request, ClientInfo client)
        {
            var tokenHash = SecurityTokenHasher.Hash(request.RefreshToken.Trim());
            var existing = await _context.RefreshTokens
                .Include(rt => rt.User)
                .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash);

            if (existing == null || !existing.IsActive || !existing.User.IsActive)
                return BaseResponseDto<AuthResponseDto>.Fail("Invalid refresh token.", ErrorCodes.InvalidRefreshToken, 401);

            var now = DateTime.UtcNow;

            // Yeniden kullanım tespiti: daha önce döndürülmüş token tekrar geldiyse tüm aileyi iptal et.
            if (existing.RevokedAtUtc != null)
            {
                var family = await _context.RefreshTokens
                    .Where(rt => rt.UserId == existing.UserId && rt.FamilyId == existing.FamilyId && rt.RevokedAtUtc == null)
                    .ToListAsync();
                foreach (var member in family)
                {
                    member.RevokedAtUtc = now;
                    member.UpdatedAt = now;
                }
                await _context.SaveChangesAsync();
                return BaseResponseDto<AuthResponseDto>.Fail("Refresh token has been revoked.", ErrorCodes.InvalidRefreshToken, 401);
            }

            if (existing.ExpiresAtUtc <= now)
                return BaseResponseDto<AuthResponseDto>.Fail("Refresh token has expired.", ErrorCodes.InvalidRefreshToken, 401);

            var newRawToken = IssueRefreshToken(existing.UserId, existing.FamilyId, client);
            var newHash = SecurityTokenHasher.Hash(newRawToken);
            existing.RevokedAtUtc = now;
            existing.ReplacedByTokenHash = newHash;
            existing.UpdatedAt = now;

            var securitySettings = await _context.SecuritySettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.UserId == existing.UserId);

            await _context.SaveChangesAsync();

            int? customLifetime = securitySettings is { SessionTimeout: > 0 } ? securitySettings.SessionTimeout : null;
            return BaseResponseDto<AuthResponseDto>.SuccessResult(
                "Token refreshed successfully",
                CreateAuthResponse(existing.User, newRawToken, customLifetime));
        }

        public async Task<BaseResponseDto<string>> LogoutAsync(
            int? userId = null,
            string? tokenId = null,
            DateTime? tokenExpiresAtUtc = null,
            string? refreshToken = null)
        {
            var now = DateTime.UtcNow;
            var changed = false;

            if (userId is > 0 && !string.IsNullOrWhiteSpace(tokenId))
            {
                var alreadyRevoked = await _context.RevokedTokens.AnyAsync(rt => rt.TokenId == tokenId);
                if (!alreadyRevoked)
                {
                    _context.RevokedTokens.Add(new RevokedToken
                    {
                        TokenId = tokenId,
                        UserId = userId.Value,
                        ExpiresAtUtc = tokenExpiresAtUtc ?? now.AddDays(1),
                        IsActive = true,
                        CreatedAt = now,
                        UpdatedAt = now,
                    });
                    changed = true;
                }
            }

            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                var hash = SecurityTokenHasher.Hash(refreshToken.Trim());
                var stored = await _context.RefreshTokens
                    .FirstOrDefaultAsync(rt => rt.TokenHash == hash && rt.RevokedAtUtc == null);
                if (stored != null && (userId == null || stored.UserId == userId))
                {
                    stored.RevokedAtUtc = now;
                    stored.UpdatedAt = now;
                    changed = true;
                }
            }

            if (changed)
                await _context.SaveChangesAsync();

            return BaseResponseDto<string>.SuccessResult("User logged out successfully", "Logout successful");
        }

        public async Task<BaseResponseDto<string>> ForgotPasswordAsync(ForgotPasswordRequestDto request)
        {
            const string genericMessage = "If an account exists for this email, a password reset link has been sent.";
            var email = NormalizeEmail(request.Email);
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.IsActive);
            if (user == null)
                return BaseResponseDto<string>.SuccessResult(genericMessage, genericMessage);

            var rawToken = await CreateSecurityTokenAsync(user.Id, PurposePasswordReset, PasswordResetTokenTtl);
            await _emailSender.SendAsync(
                user.Email,
                "Şifre Sıfırlama Talebi",
                $"Şifrenizi sıfırlamak için doğrulama kodunuz: {rawToken} (1 saat geçerlidir).");

            return BaseResponseDto<string>.SuccessResult(genericMessage, genericMessage);
        }

        public async Task<BaseResponseDto<string>> ResetPasswordAsync(ResetPasswordRequestDto request)
        {
            if (request.NewPassword != request.ConfirmPassword)
                return BaseResponseDto<string>.Fail("New password and confirm password do not match", ErrorCodes.ValidationError);

            var email = NormalizeEmail(request.Email);
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.IsActive);
            if (user == null)
                return BaseResponseDto<string>.Fail("Invalid or expired reset token.", ErrorCodes.InvalidToken);

            var now = DateTime.UtcNow;
            var tokenHash = SecurityTokenHasher.Hash(request.Token.Trim());
            var tokenRow = await _context.UserSecurityTokens.FirstOrDefaultAsync(t =>
                t.UserId == user.Id
                && t.Purpose == PurposePasswordReset
                && t.TokenHash == tokenHash
                && t.UsedAtUtc == null
                && t.ExpiresAtUtc > now
                && t.IsActive);

            if (tokenRow == null)
                return BaseResponseDto<string>.Fail("Invalid or expired reset token.", ErrorCodes.InvalidToken);

            tokenRow.UsedAtUtc = now;
            tokenRow.UpdatedAt = now;

            user.Password = HashPassword(request.NewPassword);
            user.LastPasswordChangedAt = now;
            user.TokensRevokedAt = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            user.RevokeExceptJti = null;
            user.UpdatedAt = now;

            var activeRefreshTokens = await _context.RefreshTokens
                .Where(rt => rt.UserId == user.Id && rt.RevokedAtUtc == null)
                .ToListAsync();
            foreach (var rt in activeRefreshTokens)
            {
                rt.RevokedAtUtc = now;
                rt.UpdatedAt = now;
            }

            await _context.SaveChangesAsync();

            return BaseResponseDto<string>.SuccessResult("Password has been reset successfully", "Password has been reset successfully");
        }

        public async Task<BaseResponseDto<string>> RequestEmailVerificationAsync(int userId)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
            if (user == null)
                return BaseResponseDto<string>.NotFound("User not found", ErrorCodes.UserNotFound);

            if (user.IsEmailVerified)
                return BaseResponseDto<string>.SuccessResult("Email is already verified", "Email is already verified");

            var rawToken = await CreateSecurityTokenAsync(user.Id, PurposeEmailVerification, EmailVerificationTokenTtl);
            await _emailSender.SendAsync(
                user.Email,
                "E-posta Doğrulama",
                $"E-posta adresinizi doğrulamak için kodunuz: {rawToken} (24 saat geçerlidir).");

            return BaseResponseDto<string>.SuccessResult("Verification email sent", "Verification email sent");
        }

        public async Task<BaseResponseDto<string>> VerifyEmailAsync(VerifyEmailRequestDto request)
        {
            var email = NormalizeEmail(request.Email);
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.IsActive);
            if (user == null)
                return BaseResponseDto<string>.Fail("Invalid or expired verification token.", ErrorCodes.InvalidToken);

            var now = DateTime.UtcNow;
            var tokenHash = SecurityTokenHasher.Hash(request.Token.Trim());
            var tokenRow = await _context.UserSecurityTokens.FirstOrDefaultAsync(t =>
                t.UserId == user.Id
                && t.Purpose == PurposeEmailVerification
                && t.TokenHash == tokenHash
                && t.UsedAtUtc == null
                && t.ExpiresAtUtc > now
                && t.IsActive);

            if (tokenRow == null)
                return BaseResponseDto<string>.Fail("Invalid or expired verification token.", ErrorCodes.InvalidToken);

            tokenRow.UsedAtUtc = now;
            tokenRow.UpdatedAt = now;
            user.IsEmailVerified = true;
            user.UpdatedAt = now;

            await _context.SaveChangesAsync();

            return BaseResponseDto<string>.SuccessResult("Email verified successfully", "Email verified successfully");
        }

        private async Task<string> CreateSecurityTokenAsync(int userId, string purpose, TimeSpan ttl)
        {
            var now = DateTime.UtcNow;
            var existingUnused = await _context.UserSecurityTokens
                .Where(t => t.UserId == userId && t.Purpose == purpose && t.UsedAtUtc == null && t.IsActive)
                .ToListAsync();
            foreach (var old in existingUnused)
            {
                old.IsActive = false;
                old.UpdatedAt = now;
            }

            var raw = SecurityTokenHasher.GenerateOpaqueToken();
            _context.UserSecurityTokens.Add(new UserSecurityToken
            {
                UserId = userId,
                Purpose = purpose,
                TokenHash = SecurityTokenHasher.Hash(raw),
                ExpiresAtUtc = now.Add(ttl),
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            });
            await _context.SaveChangesAsync();
            return raw;
        }

        private string IssueRefreshToken(int userId, string? familyId, ClientInfo? client)
        {
            var raw = SecurityTokenHasher.GenerateOpaqueToken(48);
            var now = DateTime.UtcNow;
            var days = Math.Clamp(_refreshTokenOptions.ExpirationDays, 1, 90);
            _context.RefreshTokens.Add(new RefreshToken
            {
                UserId = userId,
                TokenHash = SecurityTokenHasher.Hash(raw),
                FamilyId = familyId ?? Guid.NewGuid().ToString("N"),
                ExpiresAtUtc = now.AddDays(days),
                CreatedByIp = Truncate(client?.IpAddress, 45),
                UserAgent = Truncate(client?.UserAgent, 500),
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now,
            });
            return raw;
        }

        private AuthResponseDto CreateAuthResponse(User user, string refreshToken, int? expirationMinutes)
        {
            var role = _authOptions.ResolveRole(NormalizeEmail(user.Email), user.Role);
            return new AuthResponseDto
            {
                Token = _jwtService.GenerateToken(user.Email, user.Id, role, expirationMinutes),
                RefreshToken = refreshToken,
                UserId = user.Id,
                Email = user.Email,
                FirstName = user.FirstName,
                LastName = user.LastName,
                IsEmailVerified = user.IsEmailVerified,
                Role = role,
            };
        }

        /// <summary>
        /// Kaba kuvvete karşı: pencere içindeki son <see cref="MaxFailedAttempts"/> denemenin hepsi başarısızsa kilitli.
        /// Kilitliyken yapılan denemeler kaydedilmez, böylece kilit pencere dolunca kendiliğinden kalkar.
        /// </summary>
        private async Task<bool> IsLockedOutAsync(int userId)
        {
            var since = DateTime.UtcNow - LockoutWindow;
            var recent = await _context.LoginHistories
                .AsNoTracking()
                .Where(h => h.UserId == userId && h.LoginAt >= since)
                .OrderByDescending(h => h.LoginAt)
                .Take(MaxFailedAttempts)
                .Select(h => h.IsSuccessful)
                .ToListAsync();

            return recent.Count == MaxFailedAttempts && recent.All(successful => !successful);
        }

        private static BaseResponseDto<AuthResponseDto> InvalidCredentials() =>
            BaseResponseDto<AuthResponseDto>.Fail(InvalidCredentialsMessage, ErrorCodes.InvalidCredentials, 401);

        private void RecordLogin(int userId, ClientInfo client, string? failureReason)
        {
            _context.LoginHistories.Add(new LoginHistory
            {
                UserId = userId,
                LoginAt = DateTime.UtcNow,
                IpAddress = Truncate(client.IpAddress, 45),
                UserAgent = Truncate(client.UserAgent, 500),
                IsSuccessful = failureReason == null,
                FailureReason = failureReason,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            });
        }

        private static string? Truncate(string? value, int maxLength) =>
            string.IsNullOrEmpty(value) || value.Length <= maxLength ? value : value[..maxLength];

        public static string HashPassword(string password) =>
            BCrypt.Net.BCrypt.HashPassword(password, BCrypt.Net.BCrypt.GenerateSalt(12));

        public static bool VerifyPassword(string password, string hashedPassword)
        {
            try
            {
                return BCrypt.Net.BCrypt.Verify(password, hashedPassword);
            }
            catch (BCrypt.Net.SaltParseException)
            {
                return false;
            }
        }
    }
}
