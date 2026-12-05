using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace EcommerceBackend.Application.Security;

/// <summary>RFC 6238 / RFC 4226 TOTP (HMAC-SHA1, 6 hane, 30 saniye adım).</summary>
public sealed class TotpService : ITotpService
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int TimeStepSeconds = 30;
    private const int Digits = 6;
    private const int AllowedDriftSteps = 1;

    public string GenerateSecret()
    {
        Span<byte> bytes = stackalloc byte[20];
        RandomNumberGenerator.Fill(bytes);
        return EncodeBase32(bytes);
    }

    public string BuildOtpAuthUri(string issuer, string accountEmail, string secret)
    {
        var label = Uri.EscapeDataString($"{issuer}:{accountEmail}");
        var escapedIssuer = Uri.EscapeDataString(issuer);
        return $"otpauth://totp/{label}?secret={secret}&issuer={escapedIssuer}&algorithm=SHA1&digits={Digits}&period={TimeStepSeconds}";
    }

    public string ComputeCode(string base32Secret, DateTimeOffset utcNow)
    {
        var key = DecodeBase32(base32Secret);
        var counter = utcNow.ToUnixTimeSeconds() / TimeStepSeconds;
        return ComputeHotp(key, counter);
    }

    public bool VerifyCode(string base32Secret, string code, DateTimeOffset? utcNow = null)
    {
        if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrWhiteSpace(code))
            return false;

        var normalized = code.Trim().Replace(" ", string.Empty).Replace("-", string.Empty);
        if (normalized.Length != Digits || !normalized.All(char.IsAsciiDigit))
            return false;

        byte[] key;
        try
        {
            key = DecodeBase32(base32Secret);
        }
        catch (FormatException)
        {
            return false;
        }

        var now = utcNow ?? DateTimeOffset.UtcNow;
        var currentStep = now.ToUnixTimeSeconds() / TimeStepSeconds;
        var candidateBytes = Encoding.ASCII.GetBytes(normalized);

        for (var offset = -AllowedDriftSteps; offset <= AllowedDriftSteps; offset++)
        {
            var expected = ComputeHotp(key, currentStep + offset);
            if (CryptographicOperations.FixedTimeEquals(candidateBytes, Encoding.ASCII.GetBytes(expected)))
                return true;
        }

        return false;
    }

    private static string ComputeHotp(byte[] key, long counter)
    {
        Span<byte> counterBytes = stackalloc byte[8];
        for (var i = 7; i >= 0; i--)
        {
            counterBytes[i] = (byte)(counter & 0xFF);
            counter >>= 8;
        }

        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(key, counterBytes, hash);

        var offset = hash[^1] & 0x0F;
        var binaryCode =
            ((hash[offset] & 0x7F) << 24)
            | (hash[offset + 1] << 16)
            | (hash[offset + 2] << 8)
            | hash[offset + 3];

        var otp = binaryCode % 1_000_000;
        return otp.ToString("D6", CultureInfo.InvariantCulture);
    }

    public static string EncodeBase32(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0;
        int bitsLeft = 0;

        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;
            while (bitsLeft >= 5)
            {
                bitsLeft -= 5;
                sb.Append(Base32Alphabet[(buffer >> bitsLeft) & 0x1F]);
            }
        }

        if (bitsLeft > 0)
            sb.Append(Base32Alphabet[(buffer << (5 - bitsLeft)) & 0x1F]);

        return sb.ToString();
    }

    public static byte[] DecodeBase32(string base32)
    {
        var cleaned = base32.Trim().TrimEnd('=').Replace(" ", string.Empty).Replace("-", string.Empty).ToUpperInvariant();
        if (cleaned.Length == 0)
            throw new FormatException("Empty Base32 secret.");

        var output = new byte[cleaned.Length * 5 / 8];
        int buffer = 0;
        int bitsLeft = 0;
        int index = 0;

        foreach (var c in cleaned)
        {
            var val = Base32Alphabet.IndexOf(c);
            if (val < 0)
                throw new FormatException($"Invalid Base32 character '{c}'.");

            buffer = (buffer << 5) | val;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                output[index++] = (byte)((buffer >> bitsLeft) & 0xFF);
            }
        }

        return output;
    }
}
