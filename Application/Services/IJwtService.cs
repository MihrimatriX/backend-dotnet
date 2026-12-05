namespace EcommerceBackend.Application.Services
{
    public interface IJwtService
    {
        /// <param name="role">JWT role claim (<c>User</c> veya <c>Admin</c>).</param>
        /// <param name="expirationMinutes">Belirtilirse varsayılan <c>Jwt:ExpirationInMinutes</c> yerine kullanılır.</param>
        string GenerateToken(string email, long userId, string role, int? expirationMinutes = null);
    }
}
