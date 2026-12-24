using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Domain.Entities;

namespace EcommerceBackend.Application.Services;

public interface ICouponService
{
    Task<BaseResponseDto<List<CouponDto>>> GetAllCouponsAsync();
    Task<BaseResponseDto<CouponDto>> GetCouponByIdAsync(int id);
    Task<BaseResponseDto<CouponDto>> CreateCouponAsync(CreateCouponDto dto);
    Task<BaseResponseDto<CouponDto>> UpdateCouponAsync(int id, UpdateCouponDto dto);
    Task<BaseResponseDto<string>> DeleteCouponAsync(int id);
    Task<BaseResponseDto<CouponValidationResultDto>> ValidateCouponAsync(int userId, ValidateCouponRequestDto dto);
    Task<(Coupon? Coupon, decimal DiscountAmount, BaseResponseDto<OrderDto>? Error)> EvaluateForCheckoutAsync(int userId, string code, decimal subtotal);

    /// <summary>İptal edilen siparişin kupon hakkını geri verir (kaydetmek çağırana aittir).</summary>
    Task ReleaseUsageAsync(string couponCode);
}
