using EcommerceBackend.Application.Common;
using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Orders;
using EcommerceBackend.Domain.Entities;
using EcommerceBackend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EcommerceBackend.Application.Services;

public sealed class CouponService : ICouponService
{
    public const string TypePercentage = "Percentage";
    public const string TypeFixedAmount = "FixedAmount";

    private readonly ApplicationDbContext _context;
    private readonly ICartService _cartService;

    public CouponService(ApplicationDbContext context, ICartService cartService)
    {
        _context = context;
        _cartService = cartService;
    }

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();

    public static decimal ComputeDiscount(Coupon coupon, decimal subtotal)
    {
        if (subtotal <= 0)
            return 0m;

        decimal discount = string.Equals(coupon.DiscountType, TypeFixedAmount, StringComparison.OrdinalIgnoreCase)
            ? coupon.DiscountValue
            : Math.Round(subtotal * (coupon.DiscountValue / 100m), 2, MidpointRounding.AwayFromZero);

        if (coupon.MaxDiscountAmount is { } maxDiscount)
            discount = Math.Min(discount, maxDiscount);

        return Math.Round(Math.Clamp(discount, 0m, subtotal), 2, MidpointRounding.AwayFromZero);
    }

    public async Task<BaseResponseDto<List<CouponDto>>> GetAllCouponsAsync()
    {
        var coupons = await _context.Coupons
            .AsNoTracking()
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .ToListAsync();

        return BaseResponseDto<List<CouponDto>>.SuccessResult(
            "Coupons retrieved successfully",
            coupons.Select(ToDto).ToList());
    }

    public async Task<BaseResponseDto<CouponDto>> GetCouponByIdAsync(int id)
    {
        var coupon = await _context.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        return coupon == null
            ? BaseResponseDto<CouponDto>.NotFound("Coupon not found", ErrorCodes.CouponNotFound)
            : BaseResponseDto<CouponDto>.SuccessResult("Coupon retrieved successfully", ToDto(coupon));
    }

    public async Task<BaseResponseDto<CouponDto>> CreateCouponAsync(CreateCouponDto dto)
    {
        var validationError = ValidateDefinition(dto.DiscountType, dto.DiscountValue, dto.StartDate!.Value, dto.EndDate!.Value);
        if (validationError != null)
            return validationError;

        var code = NormalizeCode(dto.Code);
        if (await _context.Coupons.AnyAsync(c => c.Code == code))
            return BaseResponseDto<CouponDto>.Fail("Coupon code already exists.", ErrorCodes.CouponExists);

        var now = DateTime.UtcNow;
        var coupon = new Coupon
        {
            Code = code,
            Description = dto.Description?.Trim(),
            DiscountType = CanonicalType(dto.DiscountType),
            DiscountValue = dto.DiscountValue,
            MinimumOrderAmount = dto.MinimumOrderAmount,
            MaxDiscountAmount = dto.MaxDiscountAmount,
            MaxUsageCount = dto.MaxUsageCount,
            MaxUsagePerUser = dto.MaxUsagePerUser,
            CurrentUsageCount = 0,
            StartDate = dto.StartDate.Value,
            EndDate = dto.EndDate.Value,
            IsActive = dto.IsActive,
            CreatedAt = now,
            UpdatedAt = now,
        };

        _context.Coupons.Add(coupon);
        await _context.SaveChangesAsync();

        return BaseResponseDto<CouponDto>.SuccessResult("Coupon created successfully", ToDto(coupon));
    }

    public async Task<BaseResponseDto<CouponDto>> UpdateCouponAsync(int id, UpdateCouponDto dto)
    {
        var coupon = await _context.Coupons.FirstOrDefaultAsync(c => c.Id == id);
        if (coupon == null)
            return BaseResponseDto<CouponDto>.NotFound("Coupon not found", ErrorCodes.CouponNotFound);

        var validationError = ValidateDefinition(dto.DiscountType, dto.DiscountValue, dto.StartDate!.Value, dto.EndDate!.Value);
        if (validationError != null)
            return validationError;

        coupon.Description = dto.Description?.Trim();
        coupon.DiscountType = CanonicalType(dto.DiscountType);
        coupon.DiscountValue = dto.DiscountValue;
        coupon.MinimumOrderAmount = dto.MinimumOrderAmount;
        coupon.MaxDiscountAmount = dto.MaxDiscountAmount;
        coupon.MaxUsageCount = dto.MaxUsageCount;
        coupon.MaxUsagePerUser = dto.MaxUsagePerUser;
        coupon.StartDate = dto.StartDate.Value;
        coupon.EndDate = dto.EndDate.Value;
        if (dto.IsActive is { } active)
            coupon.IsActive = active;
        coupon.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return BaseResponseDto<CouponDto>.SuccessResult("Coupon updated successfully", ToDto(coupon));
    }

    public async Task<BaseResponseDto<string>> DeleteCouponAsync(int id)
    {
        var coupon = await _context.Coupons.FirstOrDefaultAsync(c => c.Id == id && c.IsActive);
        if (coupon == null)
            return BaseResponseDto<string>.NotFound("Coupon not found", ErrorCodes.CouponNotFound);

        coupon.IsActive = false;
        coupon.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        return BaseResponseDto<string>.SuccessResult("Coupon deleted successfully", "Coupon deleted successfully");
    }

    public async Task<BaseResponseDto<CouponValidationResultDto>> ValidateCouponAsync(int userId, ValidateCouponRequestDto dto)
    {
        var subtotal = dto.OrderSubtotal ?? (await _cartService.GetCartAsync(userId)).Data?.TotalAmount ?? 0m;
        var (coupon, discount, errorCode, errorMessage) = await EvaluateInternalAsync(userId, dto.Code, subtotal, trackEntity: false);
        if (coupon == null)
            return BaseResponseDto<CouponValidationResultDto>.Fail(errorMessage!, errorCode!);

        var result = new CouponValidationResultDto
        {
            Code = coupon.Code,
            DiscountType = coupon.DiscountType,
            DiscountValue = coupon.DiscountValue,
            OrderSubtotal = subtotal,
            DiscountAmount = discount,
            FinalSubtotal = Math.Round(Math.Max(0m, subtotal - discount), 2, MidpointRounding.AwayFromZero),
        };

        return BaseResponseDto<CouponValidationResultDto>.SuccessResult("Coupon is valid", result);
    }

    public async Task<(Coupon? Coupon, decimal DiscountAmount, BaseResponseDto<OrderDto>? Error)> EvaluateForCheckoutAsync(
        int userId,
        string code,
        decimal subtotal)
    {
        var (coupon, discount, errorCode, errorMessage) = await EvaluateInternalAsync(userId, code, subtotal, trackEntity: true);
        if (coupon == null)
            return (null, 0m, BaseResponseDto<OrderDto>.Fail(errorMessage!, errorCode!));

        return (coupon, discount, null);
    }

    public async Task ReleaseUsageAsync(string couponCode)
    {
        var coupon = await _context.Coupons.FirstOrDefaultAsync(c => c.Code == couponCode);
        if (coupon is not { CurrentUsageCount: > 0 })
            return;

        coupon.CurrentUsageCount -= 1;
        coupon.UpdatedAt = DateTime.UtcNow;
    }

    private async Task<(Coupon? Coupon, decimal Discount, string? ErrorCode, string? ErrorMessage)> EvaluateInternalAsync(
        int userId,
        string rawCode,
        decimal subtotal,
        bool trackEntity)
    {
        var code = NormalizeCode(rawCode);
        var query = trackEntity ? _context.Coupons.AsQueryable() : _context.Coupons.AsNoTracking();
        var coupon = await query.FirstOrDefaultAsync(c => c.Code == code && c.IsActive);
        if (coupon == null)
            return (null, 0m, ErrorCodes.CouponNotFound, "Kupon kodu bulunamadı.");

        var now = DateTime.UtcNow;
        if (now < coupon.StartDate || now > coupon.EndDate)
            return (null, 0m, ErrorCodes.CouponExpired, "Kupon kodunun geçerlilik süresi dolmuş veya henüz başlamamış.");

        if (coupon.MaxUsageCount is { } maxUsage && coupon.CurrentUsageCount >= maxUsage)
            return (null, 0m, ErrorCodes.CouponUsageLimitReached, "Bu kupon kodunun kullanım limiti dolmuş.");

        // Kupon satırından sonra sayılır: aynı kullanıcının eşzamanlı iki siparişinde ikincisi ya bu sayımda görülür ya da
        // CurrentUsageCount eşzamanlılık belirtecinde 409 alır.
        if (coupon.MaxUsagePerUser is { } maxPerUser
            && await _context.Orders.CountAsync(o =>
                o.UserId == userId && o.CouponCode == coupon.Code && o.Status != OrderStatuses.Cancelled) >= maxPerUser)
        {
            return (null, 0m, ErrorCodes.CouponUserLimitReached, "Bu kupon kodunu kullanım hakkınız dolmuş.");
        }

        if (coupon.MinimumOrderAmount is { } minAmount && subtotal < minAmount)
            return (null, 0m, ErrorCodes.CouponMinOrderNotMet, $"Bu kupon en az {minAmount:F2} TRY tutarındaki siparişlerde geçerlidir.");

        var discount = ComputeDiscount(coupon, subtotal);
        return (coupon, discount, null, null);
    }

    private static BaseResponseDto<CouponDto>? ValidateDefinition(string discountType, decimal value, DateTime start, DateTime end)
    {
        if (end < start)
            return BaseResponseDto<CouponDto>.Fail("End date must be on or after the start date", ErrorCodes.InvalidDateRange);

        var isPct = string.Equals(discountType?.Trim(), TypePercentage, StringComparison.OrdinalIgnoreCase);
        var isFixed = string.Equals(discountType?.Trim(), TypeFixedAmount, StringComparison.OrdinalIgnoreCase);
        if (!isPct && !isFixed)
            return BaseResponseDto<CouponDto>.Fail("DiscountType must be 'Percentage' or 'FixedAmount'.", ErrorCodes.CouponInvalid);

        if (isPct && (value <= 0 || value > 100))
            return BaseResponseDto<CouponDto>.Fail("Percentage discount must be between 0 and 100.", ErrorCodes.CouponInvalid);

        return null;
    }

    private static string CanonicalType(string discountType) =>
        string.Equals(discountType.Trim(), TypeFixedAmount, StringComparison.OrdinalIgnoreCase)
            ? TypeFixedAmount
            : TypePercentage;

    private static CouponDto ToDto(Coupon c) => new()
    {
        Id = c.Id,
        Code = c.Code,
        Description = c.Description,
        DiscountType = c.DiscountType,
        DiscountValue = c.DiscountValue,
        MinimumOrderAmount = c.MinimumOrderAmount,
        MaxDiscountAmount = c.MaxDiscountAmount,
        MaxUsageCount = c.MaxUsageCount,
        MaxUsagePerUser = c.MaxUsagePerUser,
        CurrentUsageCount = c.CurrentUsageCount,
        StartDate = c.StartDate,
        EndDate = c.EndDate,
        IsActive = c.IsActive,
        CreatedAt = c.CreatedAt,
        UpdatedAt = c.UpdatedAt,
    };
}
