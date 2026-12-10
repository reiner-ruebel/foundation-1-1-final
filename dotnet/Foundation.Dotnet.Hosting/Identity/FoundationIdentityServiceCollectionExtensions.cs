using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.CompanyMetadata;
using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Hosting.Persistence;
using Foundation.Dotnet.Infrastructure.CompanyMetadata;
using Foundation.Dotnet.Infrastructure.Delivery;
using Foundation.Dotnet.Infrastructure.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Globalization;
using System.Text;

namespace Foundation.Dotnet.Hosting.Identity;

public static class FoundationIdentityServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationIdentity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        FoundationProductionAuthConfigurationGuard.Validate(configuration);

        services
            .AddOptions<FoundationIdentityOptions>()
            .BindConfiguration(FoundationIdentityOptions.SectionName)
            .Validate(options => !options.Enabled || options.Jwt.AccessTokenLifetimeMinutes > 0, "Foundation:Identity:Jwt:AccessTokenLifetimeMinutes must be greater than zero.")
            .Validate(options => !options.Enabled || options.Jwt.RefreshTokenLifetimeDays > 0, "Foundation:Identity:Jwt:RefreshTokenLifetimeDays must be greater than zero.")
            .Validate(options => !options.Enabled || options.Jwt.ClientAccessTokenLifetimeMinutes > 0, "Foundation client access lifetime must be greater than zero.")
            .Validate(options => !options.Enabled || options.Session.UserLifetimeMinutes > 0, "Foundation:Identity:Session:UserLifetimeMinutes must be greater than zero.")
            .Validate(options => !options.Enabled || options.Session.PrivilegedLifetimeMinutes > 0, "Foundation:Identity:Session:PrivilegedLifetimeMinutes must be greater than zero.")
            .Validate(options => !options.Enabled || options.Password.EffectiveUserRequiredLength > 0, "Foundation:Identity:Password user required length must be greater than zero.")
            .Validate(options => !options.Enabled || options.Password.EffectiveAdminRequiredLength >= options.Password.EffectiveUserRequiredLength, "Foundation:Identity:Password:AdminRequiredLength must be greater than or equal to user required length.")
            .Validate(options => !options.Enabled || options.Password.ForcedChangeSessionLifetimeMinutes > 0, "Foundation:Identity:Password:ForcedChangeSessionLifetimeMinutes must be greater than zero.")
            .Validate(options => !options.Enabled || options.PasswordRecovery.ResetTokenLifetimeMinutes > 0, "Foundation:Identity:PasswordRecovery:ResetTokenLifetimeMinutes must be greater than zero.")
            .Validate(options => !options.Enabled || options.Activation.ActivationTokenLifetimeMinutes > 0, "Foundation:Identity:Activation:ActivationTokenLifetimeMinutes must be greater than zero.")
            .Validate(options => !options.Enabled || options.AuthAbuseGuard.LoginWindowSeconds > 0, "Foundation:Identity:AuthAbuseGuard:LoginWindowSeconds must be greater than zero.")
            .Validate(options => !options.Enabled || options.AuthAbuseGuard.MaxFailedAttemptsPerIpPerWindow > 0, "Foundation:Identity:AuthAbuseGuard:MaxFailedAttemptsPerIpPerWindow must be greater than zero.")
            .Validate(options => !options.Enabled || options.AuthAbuseGuard.MaxFailedAttemptsPerUserPerWindow > 0, "Foundation:Identity:AuthAbuseGuard:MaxFailedAttemptsPerUserPerWindow must be greater than zero.")
            .Validate(options => !options.Enabled || options.AuthAbuseGuard.BlockDurationMinutes > 0, "Foundation:Identity:AuthAbuseGuard:BlockDurationMinutes must be greater than zero.")
            .Validate(options => !options.Enabled || options.AuthAbuseGuard.HasValidPhasePolicies(), "Foundation:Identity:AuthAbuseGuard phase overrides must be greater than zero when supplied.")
            .Validate(options => !options.AuthAbuseEvidence.Enabled || options.AuthAbuseEvidence.RetentionDays > 0, "Foundation:Identity:AuthAbuseEvidence:RetentionDays must be greater than zero when evidence is enabled.")
            .Validate(options => !options.AuthAbuseEvidence.Enabled || options.AuthAbuseEvidence.ScannerWindowSeconds > 0, "Foundation:Identity:AuthAbuseEvidence:ScannerWindowSeconds must be greater than zero when evidence is enabled.")
            .Validate(options => !options.AuthAbuseEvidence.Enabled || options.AuthAbuseEvidence.ScannerDistinctUnknownAccountThreshold > 0, "Foundation:Identity:AuthAbuseEvidence:ScannerDistinctUnknownAccountThreshold must be greater than zero when evidence is enabled.")
            .Validate(options => !options.AuthAbuseEvidence.Enabled || options.AuthAbuseEvidence.PeriodicAggregateIntervalMinutes > 0, "Foundation:Identity:AuthAbuseEvidence:PeriodicAggregateIntervalMinutes must be greater than zero when evidence is enabled.")
            .Validate(options => !options.Enabled || options.TwoFactor.TwoFactorSessionLifetimeMinutes > 0, "Foundation:Identity:TwoFactor:TwoFactorSessionLifetimeMinutes must be greater than zero.")
            .Validate(options => !options.Enabled || options.TwoFactor.EnrollmentSessionLifetimeSeconds > 0, "Foundation:Identity:TwoFactor:EnrollmentSessionLifetimeSeconds must be greater than zero.")
            .Validate(options => !options.Enabled || options.TwoFactor.VerificationCountdownSeconds > 0, "Foundation:Identity:TwoFactor:VerificationCountdownSeconds must be greater than zero.")
            .Validate(options => !options.Enabled || options.TwoFactor.TotpStepSeconds > 0, "Foundation:Identity:TwoFactor:TotpStepSeconds must be greater than zero.")
            .Validate(options => string.Equals(options.TwoFactor.TotpHashMode, "Sha512", StringComparison.OrdinalIgnoreCase), "Foundation:Identity:TwoFactor:TotpHashMode must be Sha512.")
            .ValidateOnStart();
        services.PostConfigure<FoundationIdentityOptions>(options =>
            ApplyHostTwoFactorPolicy(configuration, options));

        services
            .AddOptions<FoundationCompanyMetadataOptions>()
            .BindConfiguration(FoundationCompanyMetadataOptions.SectionName)
            .ValidateOnStart();

        services
            .AddOptions<FoundationDeliveryOptions>()
            .BindConfiguration(FoundationDeliveryOptions.SectionName)
            .Validate(options => !options.Enabled || !options.UsesFileDelivery() || options.FileDeliveryEnabled, "Foundation:Delivery:FileDeliveryEnabled must be true when Foundation:Delivery:Mode uses file delivery.")
            .Validate(options => !options.Enabled || !options.UsesFileDelivery() || !string.IsNullOrWhiteSpace(options.FileOutboxPath), "Foundation:Delivery:FileOutboxPath must be configured when file delivery is enabled.")
            .Validate(options => !options.Enabled || options.FileOutboxListLimit > 0, "Foundation:Delivery:FileOutboxListLimit must be greater than zero.")
            .Validate(options => !options.Enabled || !options.UsesSmtpDelivery() || FoundationSmtpDeliveryService.ValidateSmtpOptions(options.Smtp).Count == 0, "Foundation:Delivery:Smtp:Host, FromAddress, Port, TimeoutSeconds, and paired Username/Password must be configured when SMTP delivery is selected.")
            .Validate(options => !options.Enabled || options.Mode != FoundationDeliveryMode.Gmail || FoundationGmailDeliveryService.ValidateOptions(options.Gmail).Count == 0, "Foundation Gmail delivery configuration is incomplete or invalid.")
            .ValidateOnStart();

        var identityOptions = new FoundationIdentityOptions();
        configuration.GetSection(FoundationIdentityOptions.SectionName).Bind(identityOptions);
        ApplyHostTwoFactorPolicy(configuration, identityOptions);
        var signingKey = FoundationSecretResolver.Resolve(identityOptions.Jwt.SigningKey);
        if (identityOptions.Enabled && string.IsNullOrWhiteSpace(signingKey))
        {
            throw new InvalidOperationException("Foundation:Identity:Jwt:SigningKey must be configured when Foundation Identity is enabled.");
        }

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserContext, HttpContextCurrentUserContext>();
        services.AddScoped<ICurrentCompanyContext>(provider => (HttpContextCurrentUserContext)provider.GetRequiredService<ICurrentUserContext>());
        services.AddScoped<ICurrentImpersonationContext, HttpContextCurrentImpersonationContext>();
        services.AddFoundationSql(configuration);

        services
            .AddIdentityCore<FoundationUser>(options =>
            {
                options.Password.RequiredLength = identityOptions.Password.EffectiveUserRequiredLength;
                options.Password.RequireDigit = identityOptions.Password.RequireDigit;
                options.Password.RequireLowercase = identityOptions.Password.RequireLowercase;
                options.Password.RequireUppercase = identityOptions.Password.RequireUppercase;
                options.Password.RequireNonAlphanumeric = identityOptions.Password.RequireNonAlphanumeric;
                options.Lockout.AllowedForNewUsers = identityOptions.Lockout.AllowedForNewUsers;
                options.Lockout.MaxFailedAccessAttempts = identityOptions.Lockout.MaxFailedAccessAttempts;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(Math.Max(1, identityOptions.Lockout.DefaultLockoutMinutes));
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<FoundationRole>()
            .AddEntityFrameworkStores<FoundationDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddTokenProvider<FoundationActivationTokenProvider>(FoundationActivationTokenProvider.ProviderName)
            .AddTokenProvider<FoundationTotpTokenProvider>(TokenOptions.DefaultAuthenticatorProvider);

        services.Configure<DataProtectionTokenProviderOptions>(options =>
        {
            options.TokenLifespan = TimeSpan.FromMinutes(
                Math.Max(1, identityOptions.PasswordRecovery.ResetTokenLifetimeMinutes));
        });

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ValidIssuer = identityOptions.Jwt.Issuer,
                    ValidAudience = identityOptions.Jwt.Audience,
                    ValidAudiences = [identityOptions.Jwt.Audience, FoundationJwtTokenService.ClientAudience(identityOptions.Jwt.Audience)],
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey ?? string.Empty)),
                    ClockSkew = TimeSpan.FromMinutes(2)
                };
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = ReceiveFoundationHubAccessTokenAsync,
                    OnTokenValidated = async context =>
                    {
                        var purpose = context.Principal?.FindFirstValue(FoundationJwtTokenService.TokenPurposeClaimType)
                            ?? FoundationTokenPurposes.Interactive;
                        var clientPurpose = purpose == FoundationTokenPurposes.Client;
                        var clientAudience = FoundationJwtTokenService.ClientAudience(identityOptions.Jwt.Audience);
                        var audiences = context.Principal?.FindAll("aud").Select(claim => claim.Value).ToArray() ?? [];
                        Guid? clientCompanyId = null;
                        if (purpose != FoundationTokenPurposes.Interactive && !clientPurpose ||
                            clientPurpose && (audiences.Length != 1 || audiences[0] != clientAudience) ||
                            !clientPurpose && audiences.Contains(clientAudience))
                        {
                            context.Fail("Authentication is not currently available for this account.");
                            return;
                        }
                        if (clientPurpose)
                        {
                            // Default deny applies to arbitrary consumer routes, before claims transformation.
                            var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>()
                                .GetUtcNow().ToUnixTimeSeconds();
                            if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<FoundationClientEndpointMetadata>() is null ||
                                !long.TryParse(context.Principal?.FindFirstValue("exp"), out var accessExpiry) || accessExpiry <= now ||
                                !Guid.TryParse(context.Principal?.FindFirstValue("company_id"), out var companyId))
                            {
                                context.Fail("Authentication is not currently available for this account.");
                                return;
                            }
                            clientCompanyId = companyId;
                        }
                        var sessionExpiryClaim = context.Principal?.FindFirstValue(
                            FoundationJwtTokenService.SessionExpiresAtClaimType);
                        var sessionIdClaim = context.Principal?.FindFirstValue(
                            FoundationJwtTokenService.SessionIdClaimType);
                        DateTime sessionExpiresAtUtc = default;
                        if (!string.IsNullOrWhiteSpace(sessionExpiryClaim) &&
                            (!DateTime.TryParse(
                                sessionExpiryClaim,
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.RoundtripKind,
                                out sessionExpiresAtUtc) ||
                             sessionExpiresAtUtc.ToUniversalTime() <= DateTime.UtcNow))
                        {
                            context.Fail("Authentication is not currently available for this account.");
                            return;
                        }

                        var subject = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier) ??
                                      context.Principal?.FindFirstValue("sub");
                        if (!Guid.TryParse(subject, out var userId))
                        {
                            context.Fail("Invalid token subject.");
                            return;
                        }

                        if (!string.IsNullOrWhiteSpace(sessionIdClaim))
                        {
                            var tokenService = context.HttpContext.RequestServices
                                .GetRequiredService<FoundationJwtTokenService>();
                            if (!Guid.TryParse(sessionIdClaim, out var sessionId) ||
                                string.IsNullOrWhiteSpace(sessionExpiryClaim) ||
                                !await tokenService.IsSessionCurrentAsync(
                                        userId,
                                        sessionId,
                                        sessionExpiresAtUtc,
                                        context.HttpContext.RequestAborted,
                                        purpose, clientCompanyId) ||
                                !await tokenService.AreImpersonationClaimsCurrentAsync(
                                    context.Principal!,
                                    userId,
                                    sessionId,
                                    context.HttpContext.RequestAborted))
                            {
                                context.Fail("Authentication is not currently available for this account.");
                                return;
                            }
                        }

                        else if (clientPurpose)
                        {
                            context.Fail("Authentication is not currently available for this account.");
                            return;
                        }

                        var passwordChangeGate = context.HttpContext.RequestServices
                            .GetRequiredService<FoundationPasswordChangeGate>();
                        if (await passwordChangeGate.IsPasswordChangeRequiredAsync(
                                userId,
                                context.HttpContext.RequestAborted))
                        {
                            // Do not reveal why this normal token is rejected. The sign-in
                            // flow returns the single-purpose forced-change capability instead.
                            context.Fail("Authentication is not currently available for this account.");
                            return;
                        }

                        var accessVersion = context.Principal?.FindFirstValue(
                            FoundationJwtTokenService.NormalAccessTokenVersionClaimType);
                        if (!await passwordChangeGate.IsNormalAccessTokenVersionCurrentAsync(
                                userId,
                                accessVersion,
                                context.HttpContext.RequestAborted))
                        {
                            context.Fail("Authentication is not currently available for this account.");
                        }
                    }
                };
            });

        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, FoundationPermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, FoundationPermissionAuthorizationHandler>();
        services.AddScoped<IAuthorizationHandler, FoundationAnyPermissionAuthorizationHandler>();

        services.AddSingleton<FoundationTwoFactorSessionStore>();
        services.AddSingleton<FoundationPasswordChangeSessionStore>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IFoundationAuthAbuseGuard, InMemoryFoundationAuthAbuseGuard>();
        services.AddScoped<FoundationAuthAbuseEvidenceService>();
        services.AddScoped<IFoundationAuthAbuseEvidenceService>(provider =>
            provider.GetRequiredService<FoundationAuthAbuseEvidenceService>());
        services.AddScoped<IFoundationAuthAbuseEvidenceMaintenanceService>(provider =>
            provider.GetRequiredService<FoundationAuthAbuseEvidenceService>());
        services.AddScoped<IFoundationAuthAbuseEvidenceQueryService>(provider =>
            provider.GetRequiredService<FoundationAuthAbuseEvidenceService>());
        services.AddScoped<FoundationPasswordChangeGate>();
        services.AddScoped<IPasswordValidator<FoundationUser>, FoundationPasswordPolicyValidator>();
        services.AddScoped<FoundationFileDeliveryService>();
        services.AddScoped<FoundationSmtpDeliveryService>();
        services.TryAddScoped<FoundationGmailDeliveryService>();
        services.TryAddScoped<IFoundationGmailSender, FoundationGmailSender>();
        services.AddScoped<IFoundationSmtpSender, FoundationSmtpSender>();
        services.AddScoped<IFoundationDeliveryService, FoundationDeliveryService>();
        services.AddScoped<IFoundationDeliveryOutboxService, FoundationFileDeliveryOutboxService>();
        services.AddScoped<FoundationJwtTokenService>();
        services.TryAddScoped<IFoundationImpersonationHostPolicy, DefaultFoundationImpersonationHostPolicy>();
        services.TryAddScoped<IFoundationImpersonationLifecycleNotifier, DefaultFoundationImpersonationLifecycleNotifier>();
        services.AddScoped<FoundationImpersonationService>();
        services.AddScoped<IFoundationImpersonationService>(provider =>
            provider.GetRequiredService<FoundationImpersonationService>());
        services.AddScoped<IFoundationAuthService, FoundationAuthService>();
        services.AddScoped<IFoundationClientAuthService, FoundationAuthService>();
        services.AddScoped<IFoundationReusableClientRefreshService, FoundationAuthService>();
        services.TryAddScoped<IFoundationClientGrantPolicy, DenyFoundationClientGrantPolicy>();
        services.AddScoped<IPermissionChecker, SqlPermissionChecker>();
        services.AddScoped<IFoundationIdentityAdminService, FoundationIdentityAdminService>();
        services.AddScoped<IFoundationIdentityScaleSeedService, FoundationIdentityScaleSeedService>();
        services.AddSingleton<IFoundationCompanyMetadataDefinitionRegistry, FoundationCompanyMetadataDefinitionRegistry>();
        services.AddScoped<IFoundationCompanyMetadataService, FoundationCompanyMetadataService>();
        services.AddScoped<FoundationIdentityAuditEventService>();
        services.AddScoped<IFoundationIdentityAuditEventWriter>(provider =>
            provider.GetRequiredService<FoundationIdentityAuditEventService>());
        services.AddScoped<IFoundationIdentityTransactionalAuditEventWriter>(provider =>
            provider.GetRequiredService<FoundationIdentityAuditEventService>());
        services.AddScoped<IFoundationIdentityAuditEventQueryService>(provider =>
            provider.GetRequiredService<FoundationIdentityAuditEventService>());
        services.AddScoped<IFoundationSemanticActivityQueryService, FoundationSemanticActivityQueryService>();
        services.AddScoped<FoundationIdentitySeeder>();

        return services;
    }

    internal static Task ReceiveFoundationHubAccessTokenAsync(MessageReceivedContext context)
    {
        var accessToken = context.Request.Query["access_token"].ToString();
        if (!string.IsNullOrWhiteSpace(accessToken) &&
            context.HttpContext.Request.Path.StartsWithSegments("/hubs/foundation"))
        {
            context.Token = accessToken;
        }

        return Task.CompletedTask;
    }

    private static void ApplyHostTwoFactorPolicy(
        IConfiguration configuration,
        FoundationIdentityOptions options)
    {
        if (configuration.GetValue<bool?>("Portal:Identity:TwoFactor:RequireForAllUsers") == true)
        {
            options.TwoFactor.RequireTwoFactorForUsers = true;
        }
    }
}
