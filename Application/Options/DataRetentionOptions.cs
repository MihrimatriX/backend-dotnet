namespace EcommerceBackend.Application.Options;

/// <summary>Arka plan temizliğinin saklama süreleri.</summary>
public sealed class DataRetentionOptions
{
    public const string SectionName = "DataRetention";

    /// <summary>Yayınlanmış outbox mesajları bu kadar gün saklanır.</summary>
    public int ProcessedOutboxDays { get; set; } = 7;

    /// <summary>Giriş geçmişi (IP, User-Agent) bu kadar gün saklanır; 0 = silinmez.</summary>
    public int LoginHistoryDays { get; set; } = 365;
}
