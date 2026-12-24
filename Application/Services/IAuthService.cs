using EcommerceBackend.Application.DTOs;

namespace EcommerceBackend.Application.Services
{
    public interface IAuthService
    {
        Task<BaseResponseDto<AuthResponseDto>> LoginAsync(LoginRequestDto loginRequest, ClientInfo client);
        Task<BaseResponseDto<AuthResponseDto>> RegisterAsync(RegisterRequestDto registerRequest, ClientInfo? client = null);
        Task<BaseResponseDto<AuthResponseDto>> RefreshTokenAsync(RefreshTokenRequestDto request, ClientInfo client);
        Task<BaseResponseDto<string>> LogoutAsync(int? userId = null, string? tokenId = null, DateTime? tokenExpiresAtUtc = null, string? refreshToken = null);
        Task<BaseResponseDto<string>> ForgotPasswordAsync(ForgotPasswordRequestDto request);
        Task<BaseResponseDto<string>> ResetPasswordAsync(ResetPasswordRequestDto request);
        Task<BaseResponseDto<string>> RequestEmailVerificationAsync(int userId);
        Task<BaseResponseDto<string>> VerifyEmailAsync(VerifyEmailRequestDto request);

        /// <summary>Kullanıcının güncel e-postasına doğrulama kodu gönderir (arka planda; hata fırlatmaz).</summary>
        Task SendEmailVerificationAsync(Domain.Entities.User user);
    }
}
