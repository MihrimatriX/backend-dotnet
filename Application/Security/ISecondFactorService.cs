using EcommerceBackend.Domain.Entities;

namespace EcommerceBackend.Application.Security;

/// <summary>İkinci adım doğrulaması: TOTP kodu veya tek kullanımlık kurtarma kodu.</summary>
public interface ISecondFactorService
{
    /// <summary>TOTP kodunu ya da kullanılmamış bir kurtarma kodunu kabul eder; kurtarma kodu anında tüketilir.</summary>
    Task<bool> VerifyAsync(User user, string? code);

    /// <summary>
    /// Eski kurtarma kodlarını geçersiz kılıp yenilerini context'e ekler (kaydetmek çağırana aittir).
    /// Düz metin kodlar yalnızca bu dönüşte görülür; veritabanında karmaları tutulur.
    /// </summary>
    Task<IReadOnlyList<string>> ReplaceRecoveryCodesAsync(int userId);

    /// <summary>Kullanıcının tüm kurtarma kodlarını context'ten siler (kaydetmek çağırana aittir).</summary>
    Task RemoveRecoveryCodesAsync(int userId);
}
