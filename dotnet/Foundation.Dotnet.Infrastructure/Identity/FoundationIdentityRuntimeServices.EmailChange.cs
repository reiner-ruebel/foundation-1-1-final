using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed partial class FoundationAuthService
{
    public async Task<ConfirmEmailChangeResultDto> ConfirmEmailChangeAsync(
        ConfirmEmailChangeRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Guid.TryParse(request.UserId, out var userId) ||
            string.IsNullOrWhiteSpace(request.Token))
        {
            throw InvalidEmailChangeProof();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDeleted || user.EmailChangePendingAtUtc is null)
        {
            throw InvalidEmailChangeProof();
        }

        var valid = await userManager.VerifyUserTokenAsync(user,
            userManager.Options.Tokens.EmailConfirmationTokenProvider,
            "EmailConfirmation", request.Token.Trim());
        if (!valid)
        {
            throw InvalidEmailChangeProof();
        }

        user.EmailChangePendingAtUtc = null;
        user.UpdatedAtUtc = DateTime.UtcNow;
        var result = await userManager.ConfirmEmailAsync(user, request.Token.Trim());
        if (!result.Succeeded && result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
        {
            throw InvalidEmailChangeProof();
        }
        ThrowIdentityResultAsProblem(result);
        await WriteAuditAsync("foundation.identity.user.emailChangeConfirmed", "User",
            user.Id.ToString(), user.UserName ?? user.Email,
            new { Confirmed = true }, cancellationToken);
        return new ConfirmEmailChangeResultDto(true,
            "Your new email address is confirmed. Sign in again to continue.");
    }

    private static FoundationProblemException InvalidEmailChangeProof() => new(
        StatusCodes.Status400BadRequest,
        "Email confirmation unavailable",
        "This confirmation link is invalid, expired, or has already been used. Contact your administrator.",
        "https://foundation.dotnet/problems/email-change-proof-invalid");
}
