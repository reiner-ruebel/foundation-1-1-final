using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.MigrationRuns;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed partial class FoundationIdentityAdminService
{
    public async Task<ResendActivationResultDto?> SendFirstActivationAsync(
        Guid id,
        ResendActivationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureActivationEnabled();
        if (!await HasFirstActivationPermissionAsync(cancellationToken))
        {
            throw new FoundationProblemException(StatusCodes.Status403Forbidden,
                "Additional permission required", "First activation requires invite and update user permissions.",
                "https://foundation.dotnet/problems/permission-required");
        }

        RejectCurrentUserAction(id, "First activation rejected", "You cannot start first activation for your own account.");
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return null;
        if (!await IsFirstActivationEligibleAsync(user, cancellationToken))
        {
            throw ValidationProblem("First activation is only available for an unchanged pending imported account. Refresh account assistance.");
        }

        // Validate delivery routing before claiming the transition. No message is sent here.
        _ = ResolveActivationPublicBaseUri(request.PublicBaseUrl);
        _ = ResolveActivationPath(request.ReturnPath);
        var now = DateTime.UtcNow;
        user.ClearPendingCredentialProof();
        user.EmailConfirmed = false;
        user.LockoutEnabled = userManager.Options.Lockout.AllowedForNewUsers;
        user.SecurityStamp = NewConcurrencyStamp();
        user.InvitationSentAtUtc = now;
        user.ActivationExpiresAtUtc = ResolveActivationExpiry(now);
        user.UpdatedAtUtc = now;
        // Identity's store changes the concurrency stamp and checks the original null
        // version in the same save. Only the winning claimant may attempt delivery.
        var claim = await userManager.UpdateAsync(user);
        if (!claim.Succeeded && claim.Errors.Any(error => error.Code == "ConcurrencyFailure"))
        {
            throw new FoundationProblemException(StatusCodes.Status409Conflict,
                "Concurrency conflict", "This account changed. Refresh account assistance before continuing.",
                "https://foundation.dotnet/problems/concurrency-conflict");
        }
        ThrowIfFailed(claim);
        await WriteAuditAsync("foundation.identity.user.firstActivationStarted", "User",
            user.Id.ToString(), user.UserName ?? user.Email,
            new { ExistingIdentityPreserved = true, user.TwoFactorRequired }, cancellationToken);

        // The durable pending invitation survives a delivery failure. Recovery uses
        // the existing resend operation, never another initial transition or duplicate user.
        var delivery = await SendActivationDeliveryAsync(user, request.PublicBaseUrl, request.ReturnPath, cancellationToken);
        user.InvitationDeliveryMessageId = delivery.MessageId;
        var saved = await userManager.UpdateAsync(user);
        var superseded = !saved.Succeeded && saved.Errors.Any(error => error.Code == "ConcurrencyFailure");
        if (superseded)
            await db.Entry(user).ReloadAsync(cancellationToken);
        else
            ThrowIfFailed(saved);
        await WriteAuditAsync("foundation.identity.user.firstActivationDelivery", "User",
            user.Id.ToString(), user.UserName ?? user.Email,
            new { delivery.Delivered, delivery.DeliveryKind, delivery.MessageId, delivery.ExpiresAtUtc,
                AccountChangedDuringDelivery = superseded }, cancellationToken);
        return new ResendActivationResultDto(await MapUserAsync(user, cancellationToken), delivery)
        {
            AccountChangedDuringDelivery = superseded
        };
    }

    private async Task<bool> CanSendFirstActivationAsync(FoundationUser user, CancellationToken cancellationToken) =>
        options.Value.Activation.Enabled &&
        await HasFirstActivationPermissionAsync(cancellationToken) &&
        await IsFirstActivationEligibleAsync(user, cancellationToken);

    private async Task<bool> HasFirstActivationPermissionAsync(CancellationToken cancellationToken) =>
        await permissionChecker.IsGrantedAsync(FoundationPermissionNames.UsersInvite, cancellationToken) &&
        await permissionChecker.IsGrantedAsync(FoundationPermissionNames.UsersUpdate, cancellationToken);

    private async Task<bool> IsFirstActivationEligibleAsync(FoundationUser user, CancellationToken cancellationToken)
    {
        if (user.IsActive || user.IsDeleted || user.DeletedAtUtc is not null || user.DeletedByUserId is not null ||
            !string.IsNullOrEmpty(user.PasswordHash) ||
            (!string.IsNullOrEmpty(user.SecurityStamp) && user.PendingImportProfileEditedAtUtc is null) ||
            (!string.IsNullOrEmpty(user.ConcurrencyStamp) && user.PendingImportProfileEditedAtUtc is null) ||
            user.TwoFactorEnabled ||
            user.TwoFactorEnrollmentCompletedAtUtc is not null || user.LockoutEnabled ||
            user.LockoutEnd is not null || user.AccessFailedCount != 0 ||
            user.InvitationSentAtUtc is not null || user.InvitationAcceptedAtUtc is not null ||
            user.ActivationExpiresAtUtc is not null || user.ActivationRevokedAtUtc is not null ||
            user.InvitationDeliveryMessageId is not null || user.PasswordChangeRequired ||
            user.PasswordPolicyConfirmedAtUtc is not null || user.NormalAccessTokenVersion is not null ||
            string.IsNullOrWhiteSpace(user.Email) || !string.IsNullOrEmpty(user.PhoneNumber) || user.PhoneNumberConfirmed ||
            user.TwoFactorRequired != (user.TwoFactorRequiredAtUtc is not null)) return false;

        var reference = user.Id.ToString("N");
        return await db.MigrationCrosswalks.AsNoTracking().AnyAsync(item =>
            item.EntityKind == "FoundationPendingIdentityUser" && item.CounterpartReference == reference &&
            item.MigrationRun.State == MigrationRunState.Completed,
            cancellationToken);
    }
}
