using EcommerceBackend.Application.DTOs;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EcommerceBackend.Infrastructure.Web.Controllers;

[Route("api/[controller]")]
[Authorize]
public class UserController : ApiControllerBase
{
    private readonly IUserService _userService;

    public UserController(IUserService userService)
    {
        _userService = userService;
    }

    [HttpGet("me")]
    public async Task<ActionResult<BaseResponseDto<UserDto>>> GetMyProfile() =>
        Respond(await _userService.GetProfileAsync(CurrentUserId));

    [HttpPut("me")]
    public async Task<ActionResult<BaseResponseDto<UserDto>>> UpdateMyProfile([FromBody] UpdateUserDto dto) =>
        Respond(await _userService.UpdateProfileAsync(CurrentUserId, dto));

    [HttpDelete("me")]
    public async Task<ActionResult<BaseResponseDto<string>>> DeleteMyAccount([FromBody] DeleteAccountDto dto) =>
        Respond(await _userService.DeleteAccountAsync(CurrentUserId, dto));

    [HttpGet("admin")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<PagedResultDto<UserDto>>>> GetUsersAdmin(
        [FromQuery] string? searchTerm = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20) =>
        Respond(await _userService.GetUsersAdminAsync(searchTerm, isActive, pageNumber, pageSize));

    [HttpGet("admin/{id}")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<UserDto>>> GetUserByIdAdmin(int id) =>
        Respond(await _userService.GetUserByIdAdminAsync(id));

    [HttpPut("admin/{id}/status")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<UserDto>>> UpdateUserStatus(
        int id,
        [FromBody] AdminUpdateUserStatusDto dto) =>
        Respond(await _userService.UpdateUserStatusAdminAsync(id, CurrentUserId, dto));

    [HttpPut("admin/{id}/role")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<ActionResult<BaseResponseDto<UserDto>>> UpdateUserRole(
        int id,
        [FromBody] AdminUpdateUserRoleDto dto) =>
        Respond(await _userService.UpdateUserRoleAdminAsync(id, CurrentUserId, dto));
}
