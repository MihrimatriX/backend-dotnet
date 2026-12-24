using EcommerceBackend.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EcommerceBackend.UnitTests.Configuration;

public sealed class ProductionConfigurationValidatorTests
{
    private static readonly Dictionary<string, string?> Valid = new()
    {
        ["Jwt:Key"] = "a-production-secret-key-with-enough-bytes!",
        ["Auth:AdminEmails:0"] = "ops@company.com",
        ["RabbitMq:Transport"] = "RabbitMq",
        ["RabbitMq:Host"] = "mq",
        ["RabbitMq:Username"] = "u",
        ["RabbitMq:Password"] = "p",
        ["Payment:AllowSimulatorInProduction"] = "true",
    };

    [Fact]
    public void Complete_configuration_is_accepted() => Validate(Valid);

    [Theory]
    [InlineData("Jwt:Key", "too-short", "Jwt:Key")]
    [InlineData("Jwt:Key", "mySecretKeyThatIsAtLeast256BitsLongForJWTTokenSecurity", "Jwt:Key")]
    [InlineData("Auth:AdminEmails:0", "Admin@Example.com", "Auth:AdminEmails")]
    [InlineData("RabbitMq:Password", "", "RabbitMq:Password")]
    [InlineData("Payment:AllowSimulatorInProduction", "false", "Payment__AllowSimulatorInProduction")]
    [InlineData("Payment:AllowSimulatorInProduction", null, "Payment__AllowSimulatorInProduction")]
    public void Unsafe_value_blocks_startup(string key, string? value, string expectedInMessage)
    {
        var settings = new Dictionary<string, string?>(Valid) { [key] = value };
        var error = Assert.Throws<InvalidOperationException>(() => Validate(settings));
        Assert.Contains(expectedInMessage, error.Message);
    }

    private static void Validate(Dictionary<string, string?> settings) =>
        ProductionConfigurationValidator.Validate(
            new ConfigurationBuilder().AddInMemoryCollection(settings.Where(s => s.Value != null)).Build());
}
