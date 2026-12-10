using Foundation.Dotnet.Application.ExternalApis;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

public sealed class TotpGenerator(IConfiguration configuration) : ITotpGenerator
{
    public string GenerateCode(TotpOptions options, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Algorithm != TotpAlgorithm.SHA512)
            throw new InvalidOperationException("External provider TOTP requires SHA-512.");

        var secret = ResolveSecret(options.Secret, options.SecretSecretName);
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException("TOTP secret is not configured.");
        }

        var key = DecodeSecret(secret, options.SecretEncoding);
        var timestamp = now ?? DateTimeOffset.UtcNow;
        var timestep = timestamp.ToUnixTimeSeconds() / Math.Max(1, options.PeriodSeconds);
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, timestep);

        var hash = HMACSHA512.HashData(key, counter);
        var offset = hash[^1] & 0x0f;
        var binary =
            ((hash[offset] & 0x7f) << 24) |
            ((hash[offset + 1] & 0xff) << 16) |
            ((hash[offset + 2] & 0xff) << 8) |
            (hash[offset + 3] & 0xff);
        var modulo = (int)Math.Pow(10, Math.Clamp(options.Digits, 1, 10));
        var code = binary % modulo;

        return code.ToString(new string('0', Math.Clamp(options.Digits, 1, 10)));
    }

    private string? ResolveSecret(string? value, string? secretName)
    {
        if (!string.IsNullOrWhiteSpace(secretName))
        {
            return configuration[secretName];
        }

        if (value is not null &&
            value.StartsWith("${", StringComparison.Ordinal) &&
            value.EndsWith('}'))
        {
            var name = value[2..^1];
            return Environment.GetEnvironmentVariable(name) ?? configuration[name];
        }

        return value;
    }

    private static byte[] DecodeSecret(string secret, TotpSecretEncoding encoding) =>
        encoding switch
        {
            TotpSecretEncoding.Utf8 => Encoding.UTF8.GetBytes(secret),
            TotpSecretEncoding.Hex => Convert.FromHexString(secret),
            _ => DecodeBase32(secret)
        };

    private static byte[] DecodeBase32(string value)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var clean = value
            .Trim()
            .Replace("=", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .ToUpperInvariant();
        var bytes = new List<byte>();
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var c in clean)
        {
            var index = alphabet.IndexOf(c, StringComparison.Ordinal);
            if (index < 0)
            {
                throw new InvalidOperationException("TOTP Base32 secret contains invalid characters.");
            }

            buffer = (buffer << 5) | index;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bytes.Add((byte)((buffer >> (bitsLeft - 8)) & 0xff));
                bitsLeft -= 8;
            }
        }

        return [.. bytes];
    }
}
