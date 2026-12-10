using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.Identity;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed partial class FoundationIdentityAdminService
{
    private const string EmailChangeMessageType = "foundation.identity.emailChangeConfirmation";

    public async Task<ResendEmailChangeConfirmationResultDto?> ResendEmailChangeConfirmationAsync(
        Guid id, CancellationToken cancellationToken = default)
    {
        RejectCurrentUserAction(id, "Email confirmation rejected", "You cannot resend confirmation for your own account.");
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return null;
        if (user.IsDeleted || user.EmailChangePendingAtUtc is null || string.IsNullOrWhiteSpace(user.Email))
            throw ValidationProblem("This account has no pending email address change. Refresh the profile.");

        _ = ResolveActivationPublicBaseUri(null);
        var delivered = await SendEmailChangeConfirmationAsync(user, cancellationToken);
        return new ResendEmailChangeConfirmationResultDto(delivered);
    }

    private async Task<bool> SendEmailChangeConfirmationAsync(
        FoundationUser user,
        CancellationToken cancellationToken)
    {
        var delivered = false;
        var deliveryKind = "Unavailable";
        try
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var baseUri = ResolveActivationPublicBaseUri(null);
            var actionUri = new Uri(baseUri, "/confirm-email-change");
            var url = actionUri +
                $"?userId={Uri.EscapeDataString(user.Id.ToString())}" +
                $"&token={Uri.EscapeDataString(token)}";
            var delivery = await deliveryService.DeliverAsync(
                new FoundationDeliveryMessage
                {
                    Recipient = user.Email!,
                    Subject = "Confirm your new email address",
                    MessageType = EmailChangeMessageType,
                    CreatedAtUtc = DateTime.UtcNow,
                    ActionUrl = url,
                    ActionLabel = "Confirm email address",
                    TextBody = "An administrator changed the email address on your account. " +
                        "Use this link to confirm the new address before signing in or resetting your password:\n" +
                        url + "\nIf you did not expect this change, contact your administrator."
                }, cancellationToken);
            delivered = delivery.Delivered;
            deliveryKind = delivery.DeliveryKind;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // The saved account remains blocked. An administrator can diagnose
            // delivery without treating the original profile save as rejected.
        }

        try
        {
            await WriteAuditAsync("foundation.identity.user.emailChangeConfirmationDelivery",
                "User", user.Id.ToString(), user.UserName ?? user.Email,
                new { Delivered = delivered, DeliveryKind = deliveryKind }, cancellationToken);
        }
        catch (Exception)
        {
            // The committed account change remains pending and can be resent.
        }
        return delivered;
    }
}
