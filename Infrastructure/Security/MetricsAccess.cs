using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using EcommerceBackend.Application.Options;

namespace EcommerceBackend.Infrastructure.Security;

/// <summary>
/// <c>/actuator/prometheus</c> yetkisi: yönetici JWT'si veya <c>Metrics:ScrapeToken</c>. Prometheus süresi dolan bir JWT'yi
/// yenileyemediği için sabit token ile bağlanır.
/// </summary>
public static class MetricsAccess
{
    public const string ScrapeTokenKey = "Metrics:ScrapeToken";

    public static bool IsAllowed(HttpContext context, string? scrapeToken) =>
        context.User.IsInRole(UserRoles.Admin)
        || HasScrapeToken(context.Request.Headers.Authorization.ToString(), scrapeToken);

    private static bool HasScrapeToken(string authorizationHeader, string? scrapeToken) =>
        !string.IsNullOrWhiteSpace(scrapeToken)
        && AuthenticationHeaderValue.TryParse(authorizationHeader, out var header)
        && string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
        && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(header.Parameter ?? string.Empty)),
            SHA256.HashData(Encoding.UTF8.GetBytes(scrapeToken)));
}
