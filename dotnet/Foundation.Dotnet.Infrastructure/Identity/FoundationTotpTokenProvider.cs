using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class FoundationTotpTokenProvider(
    IOptions<FoundationIdentityOptions> options) : IUserTwoFactorTokenProvider<FoundationUser>
{
    private const int CodeDigits = 6;

    public Task<bool> CanGenerateTwoFactorTokenAsync(
        UserManager<FoundationUser> manager,
        FoundationUser user) =>
        Task.FromResult(true);

    public async Task<string> GenerateAsync(
        string purpose,
        UserManager<FoundationUser> manager,
        FoundationUser user)
    {
        var key = await manager.GetAuthenticatorKeyAsync(user);
        return GenerateCode(key, DateTimeOffset.UtcNow);
    }

    public async Task<bool> ValidateAsync(
        string purpose,
        string token,
        UserManager<FoundationUser> manager,
        FoundationUser user)
    {
        var key = await manager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var normalized = token.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (normalized.Length != CodeDigits || !normalized.All(char.IsAsciiDigit)) return false;

        var now = DateTimeOffset.UtcNow;
        for (var offset = -1; offset <= 1; offset++)
        {
            if (string.Equals(
                    GenerateCode(key, now.AddSeconds(offset * StepSeconds)),
                    normalized,
                    StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private int StepSeconds => Math.Max(1, options.Value.TwoFactor.TotpStepSeconds);

    private string GenerateCode(string? base32Key, DateTimeOffset timestamp)
    {
        if (!string.Equals(options.Value.TwoFactor.TotpHashMode, "Sha512", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Portal identity TOTP requires SHA-512.");

        var key = DecodeBase32(base32Key);
        if (key.Length == 0)
        {
            return string.Empty;
        }

        var counter = (ulong)(timestamp.ToUnixTimeSeconds() / StepSeconds);
        Span<byte> counterBytes = stackalloc byte[8];
        for (var index = 7; index >= 0; index--)
        {
            counterBytes[index] = (byte)(counter & 0xff);
            counter >>= 8;
        }

        var hash = HMACSHA512.HashData(key, counterBytes);
        var offset = hash[^1] & 0x0f;
        var binary =
            ((hash[offset] & 0x7f) << 24) |
            ((hash[offset + 1] & 0xff) << 16) |
            ((hash[offset + 2] & 0xff) << 8) |
            (hash[offset + 3] & 0xff);
        var code = binary % (int)Math.Pow(10, CodeDigits);
        return code.ToString($"D{CodeDigits}");
    }

    private static byte[] DecodeBase32(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = 0;
        var bitCount = 0;
        var output = new List<byte>();

        foreach (var raw in value)
        {
            if (raw is '=' or ' ' or '-')
            {
                continue;
            }

            var index = alphabet.IndexOf(char.ToUpperInvariant(raw));
            if (index < 0)
            {
                return [];
            }

            bits = (bits << 5) | index;
            bitCount += 5;
            if (bitCount >= 8)
            {
                output.Add((byte)((bits >> (bitCount - 8)) & 0xff));
                bitCount -= 8;
            }
        }

        return output.ToArray();
    }
}
