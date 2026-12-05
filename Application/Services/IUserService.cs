using EcommerceBackend.Application.DTOs;

namespace EcommerceBackend.Application.Services;

public interface IUserService
{
    Task<BaseResponseDto<UserDto>> GetProfileAsync(int userId);
    Task<BaseResponseDto<UserDto>> UpdateProfileAsync(int userId, UpdateUserDto dto);
    Task<BaseResponseDto<string>> DeleteAccountAsync(int userId, DeleteAccountDto dto);
    Task<BaseResponseDto<PagedResultDto<UserDto>>> GetUsersAdminAsync(string? searchTerm, bool? isActive, int pageNumber = 1, int pageSize = 20);
    Task<BaseResponseDto<UserDto>> GetUserByIdAdminAsync(int id);
    Task<BaseResponseDto<UserDto>> UpdateUserStatusAdminAsync(int targetUserId, int adminUserId, AdminUpdateUserStatusDto dto);
    Task<BaseResponseDto<UserDto>> UpdateUserRoleAdminAsync(int targetUserId, int adminUserId, AdminUpdateUserRoleDto dto);
}
