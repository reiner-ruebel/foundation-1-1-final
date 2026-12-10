using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.OperatorNotifications;
using Foundation.Dotnet.Infrastructure.Delivery;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.OperatorNotifications;

public sealed class FoundationOperatorNotificationReadinessEvaluator(
    IOptions<FoundationOperatorNotificationOptions> options,
    IFoundationOperatorNotificationRecipientResolver recipientResolver,
    IOptions<FoundationDeliveryOptions>? applicationDeliveryOptions = null) : IFoundationOperatorNotificationReadinessEvaluator
{
    public FoundationOperatorNotificationReadinessResult Evaluate(
        FoundationOperatorNotificationReadinessRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var notificationOptions = options.Value;
        var applicationId = NormalizeRequired(request.ApplicationId, nameof(request.ApplicationId));
        var applicationConfigured = notificationOptions.Applications.TryGetValue(applicationId, out var applicationOptions);
        var recipientResolution = recipientResolver.Resolve(new(
            applicationId,
            request.EnvironmentName,
            request.Severity,
            request.EventCode));

        var warnings = new List<string>();
        if (!notificationOptions.Enabled)
        {
            warnings.Add("Foundation:OperatorNotifications:Enabled is false.");
        }

        if (!applicationConfigured)
        {
            warnings.Add(
                $"Foundation:OperatorNotifications:Applications:{applicationId} is not configured.");
        }
        else if (applicationOptions is not null && !applicationOptions.Enabled)
        {
            warnings.Add(
                $"Foundation:OperatorNotifications:Applications:{applicationId}:Enabled is false.");
        }

        warnings.AddRange(recipientResolution.ValidationWarnings);

        var recipientsConfigured = recipientResolution.ToRecipients.Count > 0;
        if (!recipientsConfigured)
        {
            warnings.Add(
                $"No operator notification recipients are configured for application '{applicationId}' and environment '{recipientResolution.EnvironmentMode}'.");
        }

        var deliveryMode = ResolveDeliveryMode(
            notificationOptions,
            applicationOptions,
            recipientResolution.EnvironmentMode);
        var deliveryConfigured = ValidateDelivery(
            notificationOptions.Delivery,
            deliveryMode,
            applicationDeliveryOptions?.Value ?? new FoundationDeliveryOptions(),
            warnings);
        var mail = applicationDeliveryOptions?.Value;
        if (deliveryMode == FoundationOperatorNotificationDeliveryMode.ApplicationMail &&
            mail?.Mode == FoundationDeliveryMode.Gmail && mail.Gmail.AllowedRecipients.Count > 0 &&
            recipientResolution.ToRecipients.Concat(recipientResolution.CcRecipients)
                .Any(recipient => !mail.Gmail.AllowedRecipients.Contains(recipient, StringComparer.OrdinalIgnoreCase)))
        {
            warnings.Add("Operator recipients are outside the Foundation Gmail delivery allowlist.");
            deliveryConfigured = false;
        }
        var operatorEnabled = notificationOptions.Enabled;
        var applicationEnabled = applicationOptions?.Enabled == true;
        var canDispatch = operatorEnabled &&
                          applicationEnabled &&
                          recipientsConfigured &&
                          deliveryConfigured &&
                          deliveryMode != FoundationOperatorNotificationDeliveryMode.Disabled;

        return new FoundationOperatorNotificationReadinessResult(
            ApplicationId: applicationId,
            EventCode: NormalizeOptional(request.EventCode),
            EnvironmentName: NormalizeOptional(request.EnvironmentName),
            EnvironmentMode: recipientResolution.EnvironmentMode,
            OperatorNotificationsEnabled: operatorEnabled,
            ApplicationNotificationsEnabled: applicationEnabled,
            DeliveryMode: deliveryMode,
            DeliveryConfigured: deliveryConfigured,
            RecipientsConfigured: recipientsConfigured,
            CanDispatch: canDispatch,
            ToRecipients: recipientResolution.ToRecipients,
            CcRecipients: recipientResolution.CcRecipients,
            Warnings: warnings,
            MatchedManifestEventDefinition: recipientResolution.MatchedManifestEventDefinition);
    }

    private static FoundationOperatorNotificationDeliveryMode ResolveDeliveryMode(
        FoundationOperatorNotificationOptions notificationOptions,
        FoundationOperatorNotificationApplicationOptions? applicationOptions,
        FoundationOperatorEnvironmentMode environmentMode)
    {
        if (applicationOptions?.Environments.TryGetValue(
                environmentMode.ToString(),
                out var environmentOptions) == true &&
            environmentOptions.DeliveryMode is not null)
        {
            return environmentOptions.DeliveryMode.Value;
        }

        return notificationOptions.Delivery.Mode;
    }

    private static bool ValidateDelivery(
        FoundationOperatorNotificationDeliveryOptions options,
        FoundationOperatorNotificationDeliveryMode mode,
        FoundationDeliveryOptions applicationDeliveryOptions,
        List<string> warnings)
    {
        return mode switch
        {
            FoundationOperatorNotificationDeliveryMode.Disabled => WarnDisabled(warnings),
            FoundationOperatorNotificationDeliveryMode.NoSend => true,
            FoundationOperatorNotificationDeliveryMode.File => ValidateFile(options.File, warnings),
            FoundationOperatorNotificationDeliveryMode.Smtp => ValidateSmtp(options, warnings),
            FoundationOperatorNotificationDeliveryMode.ApplicationMail => ValidateApplicationMail(
                applicationDeliveryOptions,
                warnings),
            _ => WarnUnsupportedMode(mode, warnings)
        };
    }

    private static bool WarnDisabled(List<string> warnings)
    {
        warnings.Add("Foundation:OperatorNotifications:Delivery:Mode is Disabled.");
        return false;
    }

    private static bool ValidateFile(
        FoundationOperatorNotificationFileOptions fileOptions,
        List<string> warnings)
    {
        if (!string.IsNullOrWhiteSpace(fileOptions.Directory))
        {
            return true;
        }

        warnings.Add(
            "Foundation:OperatorNotifications:Delivery:File:Directory must be configured when File mode is selected.");
        return false;
    }

    private static bool ValidateSmtp(
        FoundationOperatorNotificationDeliveryOptions deliveryOptions,
        List<string> warnings)
    {
        var smtpOptions = deliveryOptions.Smtp;
        if (string.IsNullOrWhiteSpace(smtpOptions.Host))
        {
            warnings.Add(
                "Foundation:OperatorNotifications:Delivery:Smtp:Host must be configured when SMTP mode is selected.");
        }

        if (smtpOptions.Port is <= 0 or > 65535)
        {
            warnings.Add(
                "Foundation:OperatorNotifications:Delivery:Smtp:Port must be between 1 and 65535 when SMTP mode is selected.");
        }

        if (string.IsNullOrWhiteSpace(deliveryOptions.DefaultFromAddress))
        {
            warnings.Add(
                "Foundation:OperatorNotifications:Delivery:DefaultFromAddress must be configured when SMTP mode is selected.");
        }

        if (string.IsNullOrWhiteSpace(smtpOptions.Username) != string.IsNullOrWhiteSpace(smtpOptions.Password))
        {
            warnings.Add(
                "Foundation:OperatorNotifications:Delivery:Smtp:Username and Password must both be configured or both be empty.");
        }

        return warnings.All(warning =>
            !warning.Contains("Foundation:OperatorNotifications:Delivery:Smtp:", StringComparison.Ordinal) &&
            !warning.Contains("Foundation:OperatorNotifications:Delivery:DefaultFromAddress", StringComparison.Ordinal));
    }

    private static bool ValidateApplicationMail(
        FoundationDeliveryOptions deliveryOptions,
        List<string> warnings)
    {
        var warningCount = warnings.Count;
        if (!deliveryOptions.Enabled)
        {
            warnings.Add("Foundation:Delivery:Enabled is false when ApplicationMail mode is selected.");
        }

        switch (deliveryOptions.Mode)
        {
            case FoundationDeliveryMode.File:
                ValidateFoundationFileDelivery(deliveryOptions, warnings);
                break;
            case FoundationDeliveryMode.Smtp:
                AddFoundationSmtpWarnings(deliveryOptions, warnings);
                break;
            case FoundationDeliveryMode.Gmail:
                warnings.AddRange(FoundationGmailDeliveryService.ValidateOptions(deliveryOptions.Gmail));
                break;
            case FoundationDeliveryMode.FileAndSmtp:
                ValidateFoundationFileDelivery(deliveryOptions, warnings);
                AddFoundationSmtpWarnings(deliveryOptions, warnings);
                break;
            default:
                warnings.Add(
                    $"Foundation:Delivery:Mode '{deliveryOptions.Mode}' is not supported when ApplicationMail mode is selected.");
                break;
        }

        return warnings.Count == warningCount;
    }

    private static void ValidateFoundationFileDelivery(
        FoundationDeliveryOptions deliveryOptions,
        List<string> warnings)
    {
        if (!deliveryOptions.FileDeliveryEnabled)
        {
            warnings.Add(
                "Foundation:Delivery:FileDeliveryEnabled must be true when ApplicationMail uses File delivery.");
        }

        if (string.IsNullOrWhiteSpace(deliveryOptions.FileOutboxPath))
        {
            warnings.Add(
                "Foundation:Delivery:FileOutboxPath must be configured when ApplicationMail uses File delivery.");
        }
    }

    private static void AddFoundationSmtpWarnings(
        FoundationDeliveryOptions deliveryOptions,
        List<string> warnings)
    {
        warnings.AddRange(FoundationSmtpDeliveryService.ValidateSmtpOptions(deliveryOptions.Smtp));
    }

    private static bool WarnUnsupportedMode(
        FoundationOperatorNotificationDeliveryMode mode,
        List<string> warnings)
    {
        warnings.Add($"Foundation:OperatorNotifications:Delivery:Mode '{mode}' is not supported.");
        return false;
    }

    private static string NormalizeRequired(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Foundation operator notification readiness {name} must not be empty.");
        }

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
