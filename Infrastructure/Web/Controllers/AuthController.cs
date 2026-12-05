using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Security;
using EcommerceBackend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace EcommerceBackend.Infrastructure.Web.Controllers
{
    [Route("api/[controller]")]
    public class AuthController : ApiControllerBase
    {
        private readonly IAuthService _authService;

        public AuthController(IAuthService authService)
        {
            _authService = authService;
        }

        [HttpPost("register")]
        [EnableRateLimiting(ApiWebSetup.AuthRateLimitPolicyName)]
        public async Task<ActionResult<BaseResponseDto<AuthResponseDto>>> Register(RegisterRequestDto registerRequest) =>
            RespondCreated(await _authService.RegisterAsync(registerRequest, GetClientInfo()));

        [HttpPost("login")]
        [EnableRateLimiting(ApiWebSetup.AuthRateLimitPolicyName)]
        public async Task<ActionResult<BaseResponseDto<AuthResponseDto>>> Login(LoginRequestDto loginRequest) =>
            Respond(await _authService.LoginAsync(loginRequest, GetClientInfo()));

        [HttpPost("refresh")]
        [EnableRateLimiting(ApiWebSetup.AuthRateLimitPolicyName)]
        public async Task<ActionResult<BaseResponseDto<AuthResponseDto>>> Refresh([FromBody] RefreshTokenRequestDto request) =>
            Respond(await _authService.RefreshTokenAsync(request, GetClientInfo()));

        [HttpPost("logout")]
        public async Task<ActionResult<BaseResponseDto<string>>> Logout(
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LogoutRequestDto? request = null) =>
            Respond(await _authService.LogoutAsync(
                User.GetUserId(),
                User.GetTokenId(),
                User.GetExpirationUtc(),
                request?.RefreshToken));

        [HttpPost("forgot-password")]
        [EnableRateLimiting(ApiWebSetup.AuthRateLimitPolicyName)]
        public async Task<ActionResult<BaseResponseDto<string>>> ForgotPassword([FromBody] ForgotPasswordRequestDto request) =>
            Respond(await _authService.ForgotPasswordAsync(request));

        [HttpPost("reset-password")]
        [EnableRateLimiting(ApiWebSetup.AuthRateLimitPolicyName)]
        public async Task<ActionResult<BaseResponseDto<string>>> ResetPassword([FromBody] ResetPasswordRequestDto request) =>
            Respond(await _authService.ResetPasswordAsync(request));

        [HttpPost("request-email-verification")]
        [Authorize]
        public async Task<ActionResult<BaseResponseDto<string>>> RequestEmailVerification() =>
            Respond(await _authService.RequestEmailVerificationAsync(CurrentUserId));

        [HttpPost("verify-email")]
        [EnableRateLimiting(ApiWebSetup.AuthRateLimitPolicyName)]
        public async Task<ActionResult<BaseResponseDto<string>>> VerifyEmail([FromBody] VerifyEmailRequestDto request) =>
            Respond(await _authService.VerifyEmailAsync(request));

        private ClientInfo GetClientInfo() => new(
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers[HeaderNames.UserAgent].ToString());
    }
}
