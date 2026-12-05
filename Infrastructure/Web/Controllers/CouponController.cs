using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EcommerceBackend.Infrastructure.Web.Controllers;

[Route("api/[controller]")]
public class CouponController : ApiControllerBase
{
    private readonly ICouponService _couponService;

    public CouponController(ICouponService couponService)
    {
        _couponService = couponService;
    }

    [HttpPost("validate")]
    [Authorize]
    public async Task<ActionResult<BaseResponseDto<CouponValidationResultDto>>> ValidateCoupon(
        [FromBody] ValidateCouponRequestDto dto) =>
        Respond(await _couponService.ValidateCouponAsync(CurrentUserId, dto));

    [HttpGet]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<List<CouponDto>>>> GetAllCoupons() =>
        Respond(await _couponService.GetAllCouponsAsync());

    [HttpGet("{id}")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<CouponDto>>> GetCouponById(int id) =>
        Respond(await _couponService.GetCouponByIdAsync(id));

    [HttpPost]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<CouponDto>>> CreateCoupon([FromBody] CreateCouponDto dto) =>
        RespondCreated(await _couponService.CreateCouponAsync(dto));

    [HttpPut("{id}")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<CouponDto>>> UpdateCoupon(int id, [FromBody] UpdateCouponDto dto) =>
        Respond(await _couponService.UpdateCouponAsync(id, dto));

    [HttpDelete("{id}")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<string>>> DeleteCoupon(int id) =>
        Respond(await _couponService.DeleteCouponAsync(id));
}
