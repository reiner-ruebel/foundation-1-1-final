using System.Text;
using Foundation.Dotnet.Application.Delivery;

namespace Foundation.Dotnet.Infrastructure.Delivery;

internal static class FoundationMailTextBuilder
{
    private const string AccountActivationMessageType = "foundation.identity.accountActivation";
    private const string TwoFactorResetMessageType = "foundation.identity.twoFactorReset";
    internal static string BuildTextBody(FoundationDeliveryMessage message)
    {
        if (!string.IsNullOrWhiteSpace(message.TextBody))
        {
            return message.TextBody.Trim();
        }

        if (string.Equals(message.MessageType, AccountActivationMessageType, StringComparison.OrdinalIgnoreCase))
        {
            return BuildAccountActivationTextBody(message);
        }

        if (string.Equals(message.MessageType, TwoFactorResetMessageType, StringComparison.OrdinalIgnoreCase))
        {
            return BuildTwoFactorResetTextBody(message);
        }

        return BuildPasswordResetTextBody(message);
    }

    private static string BuildPasswordResetTextBody(FoundationDeliveryMessage message)
    {
        var builder = new StringBuilder()
            .AppendLine("A password reset was requested for your account.")
            .AppendLine();

        if (!string.IsNullOrWhiteSpace(message.ActionUrl))
        {
            builder
                .AppendLine("Use the link below to reset your password:")
                .AppendLine(message.ActionUrl)
                .AppendLine();
        }

        if (message.ExpiresAtUtc is not null)
        {
            builder
                .Append("This link expires at ")
                .Append(message.ExpiresAtUtc.Value.ToString("O"))
                .AppendLine(".");
        }

        builder
            .AppendLine()
            .AppendLine("If you did not request this reset, ignore this message.");

        return builder.ToString();
    }

    private static string BuildTwoFactorResetTextBody(FoundationDeliveryMessage message)
    {
        var builder = new StringBuilder()
            .AppendLine("An authenticator reset was requested for your account.")
            .AppendLine();

        if (!string.IsNullOrWhiteSpace(message.ActionUrl))
        {
            builder
                .AppendLine("Use the link below to reset your authenticator:")
                .AppendLine(message.ActionUrl)
                .AppendLine()
                .AppendLine("This link is for one-time use. If you do not complete authenticator setup, request a new reset link.")
                .AppendLine();
        }

        if (message.ExpiresAtUtc is not null)
        {
            builder
                .Append("This link expires at ")
                .Append(message.ExpiresAtUtc.Value.ToString("O"))
                .AppendLine(".");
        }

        builder
            .AppendLine()
            .AppendLine("If you did not request this reset, ignore this message.");

        return builder.ToString();
    }

    private static string BuildAccountActivationTextBody(FoundationDeliveryMessage message)
    {
        var builder = new StringBuilder()
            .AppendLine("An account was created for you.")
            .AppendLine();

        if (!string.IsNullOrWhiteSpace(message.ActionUrl))
        {
            builder
                .AppendLine("Use the link below to activate your account and set your password:")
                .AppendLine(message.ActionUrl)
                .AppendLine();
        }

        if (message.Metadata.TryGetValue("activationLifetimeDescription", out var lifetimeDescription) &&
            !string.IsNullOrWhiteSpace(lifetimeDescription))
        {
            builder
                .Append("This activation link is valid for ")
                .Append(lifetimeDescription.Trim())
                .AppendLine(".");
        }

        if (message.ExpiresAtUtc is not null)
        {
            builder
                .Append("This link expires at ")
                .Append(message.ExpiresAtUtc.Value.ToString("O"))
                .AppendLine(".");
        }

        builder
            .AppendLine()
            .AppendLine("If you were not expecting this invitation, ignore this message.");

        return builder.ToString();
    }
}
