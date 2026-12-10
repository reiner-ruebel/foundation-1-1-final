using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.OperationDelivery;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

public sealed partial class SqlFoundationOperationDeliveryIntentService(
    FoundationDbContext db,
    IFoundationOperationDeliveryTemplateCatalog templates) : IFoundationOperationDeliveryIntentService
{
    private const int MaxRecipientAddressLength = 320;
    private const int MaxRecipientReferenceLength = 128;
    private const int MaxActionReferenceLength = 256;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<FoundationOperationDeliveryIntentResult> CreateTerminalIntentAsync(
        IBackgroundOperationContext operation,
        FoundationOperationDeliveryIntentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(request);
        var preference = operation.DeliveryPreference;
        var emailRequest = ValidateRequestShape(request, preference);

        var reservation = await operation.ReserveTerminalEffectAsync(request.EffectName, cancellationToken);
        var effectKey = reservation.EffectKey;
        var existing = await FindByEffectKeyAsync(effectKey, cancellationToken);
        if (existing is not null)
        {
            await CompleteReservationIfNeededAsync(operation, request.EffectName, existing.Id, cancellationToken);
            return new FoundationOperationDeliveryIntentResult(existing.Id, effectKey, existing.State, true);
        }

        if (reservation.IsCompleted)
        {
            // A completed terminal effect without its referenced durable row
            // is inconsistent state. Never create a new delivery intent after
            // a completed effect merely to paper over that corruption.
            throw new InvalidOperationException("The completed terminal effect has no durable operation-delivery result.");
        }

        var now = DateTime.UtcNow;
        var outboxItem = CreateOutboxItem(operation.OperationId, effectKey, preference, request, emailRequest, now);
        db.OperationDeliveryOutbox.Add(outboxItem);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The unique effect key is the final durable arbiter when a
            // recovered execution races a prior reservation writer.
            db.ChangeTracker.Clear();
            existing = await FindByEffectKeyAsync(effectKey, cancellationToken);
            if (existing is null)
            {
                throw;
            }

            await CompleteReservationIfNeededAsync(operation, request.EffectName, existing.Id, cancellationToken);
            return new FoundationOperationDeliveryIntentResult(existing.Id, effectKey, existing.State, true);
        }

        await CompleteReservationIfNeededAsync(operation, request.EffectName, outboxItem.Id, cancellationToken);
        return new FoundationOperationDeliveryIntentResult(outboxItem.Id, effectKey, outboxItem.State, false);
    }

    private FoundationOperationDeliveryOutboxItem CreateOutboxItem(
        Guid operationId,
        string effectKey,
        BackgroundOperationDeliveryPreference preference,
        FoundationOperationDeliveryIntentRequest request,
        ValidatedEmailRequest? emailRequest,
        DateTime now)
    {
        if (preference == BackgroundOperationDeliveryPreference.None)
        {
            return new FoundationOperationDeliveryOutboxItem
            {
                Id = Guid.NewGuid(),
                BackgroundJobId = operationId,
                ProducerKey = request.ProducerKey.Trim(),
                EffectName = request.EffectName.Trim(),
                EffectKey = effectKey,
                Channel = "Email",
                Preference = preference,
                State = FoundationOperationDeliveryState.Suppressed,
                AttemptCount = 0,
                MaxAttempts = Math.Max(1, request.MaxAttempts),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                CompletedAtUtc = now
            };
        }

        if (preference != BackgroundOperationDeliveryPreference.Email)
        {
            throw new InvalidOperationException($"Operation delivery preference '{preference}' is not supported.");
        }

        ArgumentNullException.ThrowIfNull(emailRequest);
        var templateDataJson = JsonSerializer.Serialize(emailRequest.TemplateData, JsonOptions);
        FoundationOperationDeliverySafetyPolicy.ValidateSerializedTemplateData(templateDataJson, nameof(request.TemplateData));
        return new FoundationOperationDeliveryOutboxItem
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = operationId,
            ProducerKey = request.ProducerKey.Trim(),
            EffectName = request.EffectName.Trim(),
            EffectKey = effectKey,
            Channel = "Email",
            Preference = preference,
            RecipientAddress = emailRequest.RecipientAddress,
            RecipientReference = emailRequest.RecipientReference,
            TemplateKey = emailRequest.Template.Key.Trim(),
            TemplateVersion = emailRequest.Template.Version,
            TemplateDataJson = templateDataJson,
            ActionReference = emailRequest.ActionReference,
            State = FoundationOperationDeliveryState.Pending,
            AttemptCount = 0,
            MaxAttempts = Math.Clamp(request.MaxAttempts, 1, 10),
            NextAttemptAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    private async Task<FoundationOperationDeliveryOutboxItem?> FindByEffectKeyAsync(
        string effectKey,
        CancellationToken cancellationToken) =>
        await db.OperationDeliveryOutbox.SingleOrDefaultAsync(item => item.EffectKey == effectKey, cancellationToken);

    private static async Task CompleteReservationIfNeededAsync(
        IBackgroundOperationContext operation,
        string effectName,
        Guid outboxItemId,
        CancellationToken cancellationToken)
    {
        var result = await operation.CompleteTerminalEffectAsync(effectName, outboxItemId.ToString("N"), cancellationToken);
        if (!result.Completed && !string.Equals(result.ResultReference, outboxItemId.ToString("N"), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The terminal effect was completed with a different durable result reference.");
        }
    }

    private ValidatedEmailRequest? ValidateRequestShape(
        FoundationOperationDeliveryIntentRequest request,
        BackgroundOperationDeliveryPreference preference)
    {
        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(request.ProducerKey, nameof(request.ProducerKey), 128);
        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(request.EffectName, nameof(request.EffectName), 128);
        if (request.MaxAttempts is < 1 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(request.MaxAttempts), "Delivery attempts must be between one and ten.");
        }

        if (preference == BackgroundOperationDeliveryPreference.None)
        {
            return null;
        }

        if (preference != BackgroundOperationDeliveryPreference.Email)
        {
            throw new InvalidOperationException($"Operation delivery preference '{preference}' is not supported.");
        }

        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(request.TemplateKey, nameof(request.TemplateKey), 128);
        var template = templates.GetRequired(request.TemplateKey, request.TemplateVersion);
        return new ValidatedEmailRequest(
            template,
            FoundationOperationDeliveryTemplateRenderer.ValidateTemplateData(template, request.TemplateData),
            NormalizeRecipientAddress(request.RecipientAddress),
            NormalizeRecipientReference(request.RecipientReference),
            NormalizeActionReference(request.ActionReference));
    }

    private static string NormalizeRecipientAddress(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var normalized = value.Trim();
        if (normalized.Length > MaxRecipientAddressLength || normalized.Any(char.IsControl) ||
            !normalized.Contains('@', StringComparison.Ordinal))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Delivery recipients must be bounded address-like values.");
        }

        return normalized;
    }

    private static string? NormalizeRecipientReference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        if (normalized.Length > MaxRecipientReferenceLength || normalized.Any(char.IsControl) || normalized.Contains('@'))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Recipient evidence references must be bounded redacted labels.");
        }

        FoundationOperationDeliverySafetyPolicy.ValidateEvidenceLabel(normalized, nameof(value), MaxRecipientReferenceLength);

        return normalized;
    }

    private static string? NormalizeActionReference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        FoundationOperationDeliverySafetyPolicy.ValidateOpaqueActionReference(normalized, nameof(value), MaxActionReferenceLength);

        return normalized;
    }

    private sealed record ValidatedEmailRequest(
        FoundationOperationDeliveryTemplate Template,
        IReadOnlyDictionary<string, string> TemplateData,
        string RecipientAddress,
        string? RecipientReference,
        string? ActionReference);
}
