using System.Text;
using EcommerceBackend.Application.Options;
using EcommerceBackend.Infrastructure.Options;

namespace EcommerceBackend.Infrastructure.Configuration;

/// <summary>Üretimde güvensiz veya eksik yapılandırmayla açılışı engeller.</summary>
public static class ProductionConfigurationValidator
{
    private const int MinJwtKeyBytes = 32;

    /// <exception cref="InvalidOperationException">İlk bulunan sorun.</exception>
    public static void Validate(IConfiguration configuration)
    {
        ValidateJwt(Bind<JwtOptions>(configuration, JwtOptions.SectionName));
        ValidateAuth(Bind<AuthOptions>(configuration, AuthOptions.SectionName));
        ValidateRabbitMq(Bind<RabbitMqOptions>(configuration, RabbitMqOptions.SectionName));
        ValidatePayment(Bind<PaymentOptions>(configuration, PaymentOptions.SectionName));
    }

    private static T Bind<T>(IConfiguration configuration, string section) where T : new() =>
        configuration.GetSection(section).Get<T>() ?? new T();

    private static void ValidateJwt(JwtOptions jwt)
    {
        // Repoda commit'li anahtarlar herkese açık: üretimde Jwt__Key ortam değişkeni zorunlu.
        if (Encoding.UTF8.GetByteCount(jwt.Key) < MinJwtKeyBytes || jwt.Key.StartsWith("mySecretKey", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Jwt:Key üretimde Jwt__Key ortam değişkeniyle verilmeli (en az 32 bayt, repodaki örnek anahtar olamaz).");
        }
    }

    private static void ValidateAuth(AuthOptions auth)
    {
        if (auth.AdminEmails.Any(e => AuthOptions.DemoAdminEmails.Contains(e?.Trim(), StringComparer.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                "Auth:AdminEmails üretimde demo yönetici e-postalarını (admin@example.com, manager@shop.demo) içeremez.");
        }
    }

    private static void ValidateRabbitMq(RabbitMqOptions rabbit)
    {
        if (string.Equals(rabbit.Transport.Trim(), "RabbitMq", StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrWhiteSpace(rabbit.Host)
                || string.IsNullOrWhiteSpace(rabbit.Username)
                || string.IsNullOrWhiteSpace(rabbit.Password)))
        {
            throw new InvalidOperationException(
                "RabbitMq:Host, RabbitMq:Username ve RabbitMq:Password üretimde zorunludur.");
        }
    }

    private static void ValidatePayment(PaymentOptions payment)
    {
        if (string.Equals(payment.Provider.Trim(), PaymentOptions.SimulatorProvider, StringComparison.OrdinalIgnoreCase)
            && !payment.AllowSimulatorInProduction)
        {
            throw new InvalidOperationException(
                "Ödeme simülatörü üretimde kapalıdır: siparişleri para çekmeden onaylar. Gerçek bir IPaymentGateway "
                + "ekleyip Payment:Provider ile seçin ya da demo kurulumu için Payment__AllowSimulatorInProduction=true verin.");
        }
    }
}
