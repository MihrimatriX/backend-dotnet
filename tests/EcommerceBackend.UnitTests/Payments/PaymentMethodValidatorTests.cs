using EcommerceBackend.Application.Services;
using Xunit;

namespace EcommerceBackend.UnitTests.Payments;

public sealed class PaymentMethodValidatorTests
{
    [Theory]
    [InlineData("4111 1111 1111 1111", "4111111111111111")]
    [InlineData("4111-1111-1111-1111", "4111111111111111")]
    [InlineData("4242424242424242", "4242424242424242")]
    public void NormalizeCardNumber_accepts_valid_luhn_numbers(string input, string expected)
    {
        Assert.Equal(expected, PaymentMethodValidator.NormalizeCardNumber(input));
    }

    [Theory]
    [InlineData("4111 1111 1111 1112")] // Luhn fails
    [InlineData("12345")]               // too short
    [InlineData("4111abcd11111111")]    // non-digits
    [InlineData("")]
    [InlineData(null)]
    public void NormalizeCardNumber_rejects_invalid_or_non_luhn_numbers(string? input)
    {
        Assert.Null(PaymentMethodValidator.NormalizeCardNumber(input));
    }

    [Fact]
    public void IsExpired_allows_last_day_of_expiry_month_and_rejects_next_day()
    {
        var lastDay = new DateTime(2028, 2, 29, 23, 59, 0, DateTimeKind.Utc);
        var nextDay = new DateTime(2028, 3, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.False(PaymentMethodValidator.IsExpired(2, 2028, lastDay));
        Assert.True(PaymentMethodValidator.IsExpired(2, 2028, nextDay));
        Assert.True(PaymentMethodValidator.IsExpired(13, 2028, lastDay));
    }

    [Fact]
    public void MaskCardNumber_and_DisplayCardNumber_preserve_last_four_digits()
    {
        var masked = PaymentMethodValidator.MaskCardNumber("4111111111111111");
        Assert.Equal("**** **** **** 1111", masked);
        Assert.Equal("**** **** **** 1111", PaymentMethodValidator.DisplayCardNumber(masked));
        Assert.Equal(PaymentMethodValidator.UnknownMaskedCardNumber, PaymentMethodValidator.DisplayCardNumber("legacy-base64-hash"));
    }
}
