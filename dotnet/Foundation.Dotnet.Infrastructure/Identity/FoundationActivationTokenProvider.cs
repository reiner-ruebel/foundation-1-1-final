using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class FoundationActivationTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<FoundationIdentityOptions> identityOptions,
    ILogger<DataProtectorTokenProvider<FoundationUser>> logger)
    : DataProtectorTokenProvider<FoundationUser>(
        dataProtectionProvider,
        Microsoft.Extensions.Options.Options.Create(new DataProtectionTokenProviderOptions
        {
            Name = "FoundationActivation",
            TokenLifespan = TimeSpan.FromMinutes(Math.Max(1, identityOptions.Value.Activation.ActivationTokenLifetimeMinutes))
        }),
        logger)
{
    public const string ProviderName = "FoundationActivation";
}
