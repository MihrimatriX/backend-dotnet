using StackExchange.Redis;

namespace EcommerceBackend.Infrastructure.Caching;

/// <summary>
/// Önbellek ve sağlık denetiminin paylaştığı Redis bağlantısının ayarları. Redis isteğe bağlıdır (§6): sunucu yokken
/// istekler bağlantıyı beklemez, komutlar anında hata verir ve bağlantı arka planda yeniden kurulur.
/// </summary>
public static class RedisConnection
{
    // Bağlantı dizesindeki aynı adlı ayar sonra okunduğu için bunları geçersiz kılar.
    private const string Defaults = "connectTimeout=2000,syncTimeout=2000,connectRetry=1";

    public static ConfigurationOptions ParseOptions(string connectionString)
    {
        var options = ConfigurationOptions.Parse($"{Defaults},{connectionString}");
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        return options;
    }
}
