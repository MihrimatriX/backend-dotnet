namespace EcommerceBackend.Application.Options;

public sealed class PaymentOptions
{
    public const string SectionName = "Payment";
    public const string SimulatorProvider = "Simulator";

    /// <summary>Etkin ödeme sağlayıcısı. Şu an yalnızca <c>Simulator</c> var: para çekmeden onaylar.</summary>
    public string Provider { get; set; } = SimulatorProvider;

    /// <summary>
    /// Üretimde simülatör varsayılan olarak reddedilir (uygulama açılmaz). Yalnızca gerçek satış yapılmayan demo
    /// kurulumlarında bilinçli olarak <c>true</c> yapın.
    /// </summary>
    public bool AllowSimulatorInProduction { get; set; }
}
