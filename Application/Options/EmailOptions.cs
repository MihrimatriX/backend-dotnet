namespace EcommerceBackend.Application.Options;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>Boş bırakılırsa e-postalar SMTP yerine yapılandırılmış loga yazılır.</summary>
    public string? SmtpHost { get; set; }

    public int SmtpPort { get; set; } = 587;

    public string? SmtpUser { get; set; }

    public string? SmtpPassword { get; set; }

    public bool UseSsl { get; set; } = true;

    public string FromAddress { get; set; } = "no-reply@ecommerce.local";

    public string FromName { get; set; } = "PazarKapısı";
}
