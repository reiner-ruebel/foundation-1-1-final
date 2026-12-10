using Foundation.Dotnet.Application.ExternalApis;
using Foundation.Dotnet.Application.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

internal sealed class SqlExternalApiAuditAttemptStore(
    FoundationExternalApiAuditDbContext db,
    TimeProvider timeProvider)
    : IExternalApiAuditAttemptStore
{
    private const int MaximumCleanupRecords = 1000;

    public async Task WriteAsync(
        ExternalApiAuditPreparedAttempt prepared,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        var model = prepared.Model;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        Validate(model, nowUtc);

        var existing = await db.Attempts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                item => item.Id == model.Id ||
                    (item.LogicalCallId == model.LogicalCallId && item.AttemptOrdinal == model.AttemptOrdinal),
                cancellationToken);
        if (existing is not null)
        {
            if (Equivalent(existing, model, nowUtc))
            {
                return;
            }

            throw new InvalidOperationException("A conflicting external API audit attempt already exists.");
        }

        db.Attempts.Add(Map(model));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            existing = await db.Attempts
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    item => item.Id == model.Id ||
                        (item.LogicalCallId == model.LogicalCallId && item.AttemptOrdinal == model.AttemptOrdinal),
                    cancellationToken);
            if (existing is not null && Equivalent(existing, model, nowUtc))
            {
                return;
            }

            throw;
        }
    }

    public async Task<ExternalApiAuditAttemptWriteModel?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var entity = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return entity is null ? null : Map(entity, timeProvider.GetUtcNow().UtcDateTime);
    }

    public async Task<int> ExpirePayloadsAsync(
        int maximumRecords,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (maximumRecords is < 1 or > MaximumCleanupRecords)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumRecords));
        }

        var candidates = await db.Attempts
            .Where(item =>
                (item.RequestBody != null && item.RequestPayloadExpiresAtUtc <= nowUtc) ||
                (item.ResponseBody != null && item.ResponsePayloadExpiresAtUtc <= nowUtc))
            .OrderBy(item => item.RequestPayloadExpiresAtUtc ?? item.ResponsePayloadExpiresAtUtc)
            .ThenBy(item => item.Id)
            .Take(maximumRecords)
            .ToListAsync(cancellationToken);

        foreach (var item in candidates)
        {
            if (item.RequestPayloadExpiresAtUtc <= nowUtc)
            {
                item.RequestBody = null;
            }

            if (item.ResponsePayloadExpiresAtUtc <= nowUtc)
            {
                item.ResponseBody = null;
            }
        }

        if (candidates.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return candidates.Count;
    }

    internal static void Validate(
        ExternalApiAuditAttemptWriteModel model,
        DateTime? trustedUtcNow = null)
        => ValidateCore(model, trustedUtcNow, metadataOnly: false);

    internal static void ValidateMetadata(
        FoundationExternalApiAuditAttempt entity,
        DateTime trustedUtcNow)
        => ValidateCore(Map(entity, trustedUtcNow), trustedUtcNow, metadataOnly: true);

    private static void ValidateCore(
        ExternalApiAuditAttemptWriteModel model,
        DateTime? trustedUtcNow,
        bool metadataOnly)
    {
        if (model.Id == Guid.Empty || model.LogicalCallId == Guid.Empty)
        {
            throw new ArgumentException("Audit and logical-call identifiers are required.", nameof(model));
        }

        if (model.AttemptOrdinal is < 1 or > ExternalApiAuditAttemptWriteModel.MaximumAttemptOrdinal)
        {
            throw new ArgumentException("Attempt ordinal is outside the supported retry boundary.", nameof(model));
        }

        Required(model.ProviderName, 128, nameof(model.ProviderName));
        Required(model.EndpointName, 256, nameof(model.EndpointName));
        Required(model.AuditManifestVersion, 64, nameof(model.AuditManifestVersion));
        Required(model.HttpMethod, 16, nameof(model.HttpMethod));
        Required(model.Path, 2048, nameof(model.Path));
        Optional(model.BusinessCorrelationId, 128, nameof(model.BusinessCorrelationId));
        ValidateImpersonationContext(model);
        Optional(model.Scheme, 16, nameof(model.Scheme));
        Optional(model.Host, 512, nameof(model.Host));
        if (!model.Path.StartsWith("/", StringComparison.Ordinal) || model.Path.Contains('?'))
        {
            throw new ArgumentException("Audit path must not contain query values.", nameof(model));
        }

        ValidateJsonArray(model.QueryNamesJson, 16384, nameof(model.QueryNamesJson));
        ValidateHeaderJson(model.RequestHeadersJson, nameof(model.RequestHeadersJson));
        ValidateHeaderJson(model.ResponseHeadersJson, nameof(model.ResponseHeadersJson));

        if (model.StartedAtUtc.Kind != DateTimeKind.Utc ||
            model.CompletedAtUtc.Kind != DateTimeKind.Utc ||
            model.CreatedAtUtc.Kind != DateTimeKind.Utc ||
            model.CompletedAtUtc < model.StartedAtUtc ||
            model.DurationMs < 0)
        {
            throw new ArgumentException("Audit timestamps and duration must be ordered UTC values.", nameof(model));
        }

        if (!Enum.IsDefined(model.Outcome) ||
            !Enum.IsDefined(model.ErrorCode) ||
            model.StatusCode is < 100 or > 599 ||
            !HasConsistentOutcome(model))
        {
            throw new ArgumentException("Audit outcome, status, or error code is invalid.", nameof(model));
        }

        ValidateBody(model.RequestBody, model.CompletedAtUtc, trustedUtcNow, metadataOnly, nameof(model.RequestBody));
        ValidateBody(model.ResponseBody, model.CompletedAtUtc, trustedUtcNow, metadataOnly, nameof(model.ResponseBody));
    }

    private static void ValidateImpersonationContext(ExternalApiAuditAttemptWriteModel model)
    {
        var hasAny = model.OriginalActorUserId is not null ||
            model.EffectiveSubjectUserId is not null ||
            model.ImpersonationSessionId is not null ||
            model.ImpersonationStartedAtUtc is not null ||
            model.ImpersonationAbsoluteExpiresAtUtc is not null ||
            model.ImpersonationStartReason is not null ||
            model.ImpersonationCorrelationId is not null;
        if (!hasAny)
        {
            return;
        }

        if (model.OriginalActorUserId is not { } actorUserId ||
            model.EffectiveSubjectUserId is not { } effectiveUserId ||
            model.ImpersonationSessionId is not { } impersonationSessionId ||
            model.ImpersonationStartedAtUtc is not { } startedAtUtc ||
            model.ImpersonationAbsoluteExpiresAtUtc is not { } absoluteExpiresAtUtc ||
            string.IsNullOrWhiteSpace(model.ImpersonationStartReason) ||
            !FoundationImpersonationContextRules.IsValid(
                new FoundationImpersonationContextDto(
                    actorUserId,
                    effectiveUserId,
                    impersonationSessionId,
                    startedAtUtc,
                    absoluteExpiresAtUtc,
                    model.ImpersonationStartReason,
                    null,
                    model.ImpersonationCorrelationId),
                effectiveUserId))
        {
            throw new ArgumentException("The outbound audit impersonation context is invalid.", nameof(model));
        }
    }

    private static void ValidateBody(
        ExternalApiAuditBodyEvidence body,
        DateTime completedAtUtc,
        DateTime? trustedUtcNow,
        bool metadataOnly,
        string parameterName)
    {
        if (!Enum.IsDefined(body.State) || body.OriginalByteCount < 0 || body.RedactedByteCount < 0)
        {
            throw new ArgumentException("Audit body state or counts are invalid.", parameterName);
        }

        if (body.State is ExternalApiAuditBodyState.NotCaptured or ExternalApiAuditBodyState.Unsupported)
        {
            if (body.Content is not null || body.RedactedByteCount != 0 || body.RedactedSha256 is not null ||
                body.Truncated || body.PayloadExpiresAtUtc is not null ||
                (body.State == ExternalApiAuditBodyState.NotCaptured && body.OriginalByteCount != 0))
            {
                throw new ArgumentException("Uncaptured audit bodies cannot carry payload evidence.", parameterName);
            }

            return;
        }

        if (!IsLowerSha256(body.RedactedSha256) ||
            body.PayloadExpiresAtUtc != completedAtUtc.AddDays(7) ||
            body.Truncated != (body.State == ExternalApiAuditBodyState.Truncated) ||
            body.State is not (ExternalApiAuditBodyState.Empty or
                ExternalApiAuditBodyState.Captured or
                ExternalApiAuditBodyState.Truncated))
        {
            throw new ArgumentException("Captured audit body evidence is inconsistent.", parameterName);
        }

        if (body.Content is null)
        {
            var trustedExpired = trustedUtcNow is { Kind: DateTimeKind.Utc } nowUtc &&
                body.PayloadExpiresAtUtc <= nowUtc;
            var emptyDigest = Convert.ToHexString(SHA256.HashData([])).ToLowerInvariant();
            if (!trustedExpired ||
                (body.State == ExternalApiAuditBodyState.Empty &&
                    (body.RedactedByteCount != 0 || body.RedactedSha256 != emptyDigest)) ||
                (body.State == ExternalApiAuditBodyState.Captured &&
                    (body.RedactedByteCount <= 0 || body.Truncated)) ||
                (body.State == ExternalApiAuditBodyState.Truncated &&
                    (body.RedactedByteCount <= 0 || !body.Truncated)))
            {
                throw new ArgumentException("Suppressed audit body evidence requires trusted expiry.", parameterName);
            }

            return;
        }

        if (metadataOnly)
        {
            var emptyDigest = Convert.ToHexString(SHA256.HashData([])).ToLowerInvariant();
            if ((body.State == ExternalApiAuditBodyState.Empty &&
                    (body.RedactedByteCount != 0 || body.RedactedSha256 != emptyDigest)) ||
                (body.State == ExternalApiAuditBodyState.Captured &&
                    (body.RedactedByteCount is <= 0 or > ExternalApiAuditOptions.MaximumBodyBytes || body.Truncated)) ||
                (body.State == ExternalApiAuditBodyState.Truncated &&
                    (body.RedactedByteCount <= 0 || !body.Truncated)))
            {
                throw new ArgumentException("Captured audit body metadata is inconsistent.", parameterName);
            }

            return;
        }

        var contentBytes = Encoding.UTF8.GetByteCount(body.Content);
        var contentDigest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body.Content))).ToLowerInvariant();
        if (contentBytes > ExternalApiAuditOptions.MaximumBodyBytes ||
            body.RedactedByteCount < contentBytes ||
            body.Truncated != (body.RedactedByteCount > contentBytes) ||
            (body.State == ExternalApiAuditBodyState.Empty &&
                (body.Content.Length != 0 || body.RedactedByteCount != 0 || body.RedactedSha256 != contentDigest)) ||
            (body.State == ExternalApiAuditBodyState.Captured &&
                (body.RedactedByteCount != contentBytes || body.RedactedSha256 != contentDigest)))
        {
            throw new ArgumentException("Captured audit body evidence is inconsistent.", parameterName);
        }
    }

    private static FoundationExternalApiAuditAttempt Map(ExternalApiAuditAttemptWriteModel model) =>
        new()
        {
            Id = model.Id,
            LogicalCallId = model.LogicalCallId,
            BusinessCorrelationId = model.BusinessCorrelationId,
            OriginalActorUserId = model.OriginalActorUserId,
            EffectiveSubjectUserId = model.EffectiveSubjectUserId,
            ImpersonationSessionId = model.ImpersonationSessionId,
            ImpersonationStartedAtUtc = model.ImpersonationStartedAtUtc,
            ImpersonationAbsoluteExpiresAtUtc = model.ImpersonationAbsoluteExpiresAtUtc,
            ImpersonationStartReason = model.ImpersonationStartReason,
            ImpersonationCorrelationId = model.ImpersonationCorrelationId,
            AttemptOrdinal = model.AttemptOrdinal,
            ProviderName = model.ProviderName,
            EndpointName = model.EndpointName,
            AuditManifestVersion = model.AuditManifestVersion,
            HttpMethod = model.HttpMethod,
            Scheme = model.Scheme,
            Host = model.Host,
            Path = model.Path,
            QueryNamesJson = model.QueryNamesJson,
            StartedAtUtc = model.StartedAtUtc,
            CompletedAtUtc = model.CompletedAtUtc,
            DurationMs = model.DurationMs,
            Outcome = model.Outcome,
            StatusCode = model.StatusCode,
            ErrorCode = model.ErrorCode == ExternalApiAuditErrorCode.None ? null : model.ErrorCode.ToString(),
            RequestHeadersJson = model.RequestHeadersJson,
            ResponseHeadersJson = model.ResponseHeadersJson,
            RequestBodyState = model.RequestBody.State,
            RequestBody = model.RequestBody.Content,
            RequestOriginalByteCount = model.RequestBody.OriginalByteCount,
            RequestRedactedByteCount = model.RequestBody.RedactedByteCount,
            RequestRedactedSha256 = model.RequestBody.RedactedSha256,
            RequestBodyTruncated = model.RequestBody.Truncated,
            RequestPayloadExpiresAtUtc = model.RequestBody.PayloadExpiresAtUtc,
            ResponseBodyState = model.ResponseBody.State,
            ResponseBody = model.ResponseBody.Content,
            ResponseOriginalByteCount = model.ResponseBody.OriginalByteCount,
            ResponseRedactedByteCount = model.ResponseBody.RedactedByteCount,
            ResponseRedactedSha256 = model.ResponseBody.RedactedSha256,
            ResponseBodyTruncated = model.ResponseBody.Truncated,
            ResponsePayloadExpiresAtUtc = model.ResponseBody.PayloadExpiresAtUtc,
            CreatedAtUtc = model.CreatedAtUtc
        };

    internal static ExternalApiAuditAttemptWriteModel Map(
        FoundationExternalApiAuditAttempt entity,
        DateTime nowUtc) =>
        new()
        {
            Id = entity.Id,
            LogicalCallId = entity.LogicalCallId,
            BusinessCorrelationId = entity.BusinessCorrelationId,
            OriginalActorUserId = entity.OriginalActorUserId,
            EffectiveSubjectUserId = entity.EffectiveSubjectUserId,
            ImpersonationSessionId = entity.ImpersonationSessionId,
            ImpersonationStartedAtUtc = entity.ImpersonationStartedAtUtc is { } startedAtUtc
                ? DateTime.SpecifyKind(startedAtUtc, DateTimeKind.Utc)
                : null,
            ImpersonationAbsoluteExpiresAtUtc = entity.ImpersonationAbsoluteExpiresAtUtc is { } absoluteExpiresAtUtc
                ? DateTime.SpecifyKind(absoluteExpiresAtUtc, DateTimeKind.Utc)
                : null,
            ImpersonationStartReason = entity.ImpersonationStartReason,
            ImpersonationCorrelationId = entity.ImpersonationCorrelationId,
            AttemptOrdinal = entity.AttemptOrdinal,
            ProviderName = entity.ProviderName,
            EndpointName = entity.EndpointName,
            AuditManifestVersion = entity.AuditManifestVersion,
            HttpMethod = entity.HttpMethod,
            Scheme = entity.Scheme,
            Host = entity.Host,
            Path = entity.Path,
            QueryNamesJson = entity.QueryNamesJson,
            StartedAtUtc = DateTime.SpecifyKind(entity.StartedAtUtc, DateTimeKind.Utc),
            CompletedAtUtc = DateTime.SpecifyKind(entity.CompletedAtUtc, DateTimeKind.Utc),
            DurationMs = entity.DurationMs,
            Outcome = entity.Outcome,
            StatusCode = entity.StatusCode,
            ErrorCode = ParseErrorCode(entity.ErrorCode),
            RequestHeadersJson = entity.RequestHeadersJson,
            ResponseHeadersJson = entity.ResponseHeadersJson,
            RequestBody = Body(
                entity.RequestBodyState,
                IsExpired(entity.RequestPayloadExpiresAtUtc, nowUtc) ? null : entity.RequestBody,
                entity.RequestOriginalByteCount,
                entity.RequestRedactedByteCount,
                entity.RequestRedactedSha256,
                entity.RequestBodyTruncated,
                entity.RequestPayloadExpiresAtUtc),
            ResponseBody = Body(
                entity.ResponseBodyState,
                IsExpired(entity.ResponsePayloadExpiresAtUtc, nowUtc) ? null : entity.ResponseBody,
                entity.ResponseOriginalByteCount,
                entity.ResponseRedactedByteCount,
                entity.ResponseRedactedSha256,
                entity.ResponseBodyTruncated,
                entity.ResponsePayloadExpiresAtUtc),
            CreatedAtUtc = DateTime.SpecifyKind(entity.CreatedAtUtc, DateTimeKind.Utc)
        };

    private static ExternalApiAuditBodyEvidence Body(
        ExternalApiAuditBodyState state,
        string? content,
        long originalBytes,
        long redactedBytes,
        string? digest,
        bool truncated,
        DateTime? expiresAtUtc) =>
        new(
            state,
            content,
            originalBytes,
            redactedBytes,
            digest,
            truncated,
            expiresAtUtc is null ? null : DateTime.SpecifyKind(expiresAtUtc.Value, DateTimeKind.Utc));

    private static bool Equivalent(
        FoundationExternalApiAuditAttempt entity,
        ExternalApiAuditAttemptWriteModel model,
        DateTime nowUtc)
    {
        var desired = Map(model);
        return entity.Id == desired.Id &&
            entity.LogicalCallId == desired.LogicalCallId &&
            entity.BusinessCorrelationId == desired.BusinessCorrelationId &&
            entity.AttemptOrdinal == desired.AttemptOrdinal &&
            entity.ProviderName == desired.ProviderName &&
            entity.EndpointName == desired.EndpointName &&
            entity.AuditManifestVersion == desired.AuditManifestVersion &&
            entity.HttpMethod == desired.HttpMethod &&
            entity.Scheme == desired.Scheme &&
            entity.Host == desired.Host &&
            entity.Path == desired.Path &&
            entity.QueryNamesJson == desired.QueryNamesJson &&
            entity.StartedAtUtc == desired.StartedAtUtc &&
            entity.CompletedAtUtc == desired.CompletedAtUtc &&
            entity.DurationMs == desired.DurationMs &&
            entity.Outcome == desired.Outcome &&
            entity.StatusCode == desired.StatusCode &&
            entity.ErrorCode == desired.ErrorCode &&
            entity.RequestHeadersJson == desired.RequestHeadersJson &&
            entity.ResponseHeadersJson == desired.ResponseHeadersJson &&
            entity.RequestBodyState == desired.RequestBodyState &&
            EquivalentPayload(
                entity.RequestBody,
                desired.RequestBody,
                entity.RequestPayloadExpiresAtUtc,
                nowUtc) &&
            entity.RequestOriginalByteCount == desired.RequestOriginalByteCount &&
            entity.RequestRedactedByteCount == desired.RequestRedactedByteCount &&
            entity.RequestRedactedSha256 == desired.RequestRedactedSha256 &&
            entity.RequestBodyTruncated == desired.RequestBodyTruncated &&
            entity.RequestPayloadExpiresAtUtc == desired.RequestPayloadExpiresAtUtc &&
            entity.ResponseBodyState == desired.ResponseBodyState &&
            EquivalentPayload(
                entity.ResponseBody,
                desired.ResponseBody,
                entity.ResponsePayloadExpiresAtUtc,
                nowUtc) &&
            entity.ResponseOriginalByteCount == desired.ResponseOriginalByteCount &&
            entity.ResponseRedactedByteCount == desired.ResponseRedactedByteCount &&
            entity.ResponseRedactedSha256 == desired.ResponseRedactedSha256 &&
            entity.ResponseBodyTruncated == desired.ResponseBodyTruncated &&
            entity.ResponsePayloadExpiresAtUtc == desired.ResponsePayloadExpiresAtUtc &&
            entity.CreatedAtUtc == desired.CreatedAtUtc;
    }

    private static bool EquivalentPayload(
        string? stored,
        string? desired,
        DateTime? expiresAtUtc,
        DateTime nowUtc) =>
        stored == desired ||
        ((stored is null || desired is null) && IsExpired(expiresAtUtc, nowUtc));

    private static bool IsExpired(DateTime? expiresAtUtc, DateTime nowUtc) =>
        expiresAtUtc is not null && expiresAtUtc <= nowUtc;

    private static bool IsLowerSha256(string? value) =>
        value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool HasConsistentOutcome(ExternalApiAuditAttemptWriteModel model) =>
        model.Outcome switch
        {
            ExternalApiAttemptOutcome.Succeeded =>
                model.StatusCode is >= 200 and <= 299 &&
                model.ErrorCode == ExternalApiAuditErrorCode.None,
            ExternalApiAttemptOutcome.Failed when model.StatusCode is not null =>
                model.StatusCode is < 200 or > 299 &&
                model.ErrorCode == ExternalApiAuditErrorCode.HttpNonSuccess,
            ExternalApiAttemptOutcome.Failed =>
                model.ErrorCode is ExternalApiAuditErrorCode.Timeout or
                    ExternalApiAuditErrorCode.TransportFailure,
            ExternalApiAttemptOutcome.Cancelled =>
                model.StatusCode is null &&
                model.ErrorCode == ExternalApiAuditErrorCode.Cancelled,
            _ => false
        };

    private static ExternalApiAuditErrorCode ParseErrorCode(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return ExternalApiAuditErrorCode.None;
        }

        if (!Enum.TryParse<ExternalApiAuditErrorCode>(value, ignoreCase: false, out var parsed) ||
            !Enum.IsDefined(parsed) || parsed == ExternalApiAuditErrorCode.None)
        {
            throw new ArgumentException("Stored audit error code is invalid.", nameof(value));
        }

        return parsed;
    }

    private static void Required(string? value, int maximumLength, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength)
        {
            throw new ArgumentException($"{name} is required and bounded.", name);
        }
    }

    private static void Optional(string? value, int maximumLength, string name)
    {
        if (value?.Length > maximumLength)
        {
            throw new ArgumentException($"{name} exceeds its bound.", name);
        }
    }

    private static void ValidateJsonArray(string value, int maximumLength, string name)
    {
        Required(value, maximumLength, name);
        using var document = JsonDocument.Parse(value);
        var items = document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.EnumerateArray().ToArray()
            : [];
        if (document.RootElement.ValueKind != JsonValueKind.Array ||
            items.Length > 64 ||
            items.Any(item => item.ValueKind != JsonValueKind.String || !IsSafeQueryName(item.GetString())) ||
            items.Select(item => item.GetString()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length)
        {
            throw new ArgumentException($"{name} must contain only unique safe query names without values.", name);
        }
    }

    private static void ValidateHeaderJson(string value, string name)
    {
        Required(value, 32768, name);
        if (Encoding.UTF8.GetByteCount(value) > 32768)
        {
            throw new ArgumentException($"{name} exceeds its UTF-8 bound.", name);
        }

        using var document = JsonDocument.Parse(value);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            document.RootElement.EnumerateObject().Count() > 9)
        {
            throw new ArgumentException($"{name} must be a bounded JSON object.", name);
        }

        var sensitive = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Authorization", "Cookie", "Set-Cookie", "X-Api-Key", "Proxy-Authorization"
        };
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Name != "_truncated" && !ExternalApiAuditOptions.SafeHeaderNames.Contains(property.Name))
            {
                throw new ArgumentException($"{name} contains a header outside the code-owned safe set.", name);
            }

            if (property.Value.ValueKind != JsonValueKind.Array)
            {
                throw new ArgumentException($"{name} header values must be arrays.", name);
            }

            var values = property.Value.EnumerateArray().ToArray();
            if (values.Length > 4 ||
                values.Any(item => item.ValueKind != JsonValueKind.String ||
                    item.GetString()!.EnumerateRunes().Count() > 128) ||
                (sensitive.Contains(property.Name) && values.Any(item => item.GetString() != "****")) ||
                (property.Name == "_truncated" && values.Any(item => item.GetString() != "true")))
            {
                throw new ArgumentException($"{name} contains unsafe or unbounded header evidence.", name);
            }
        }
    }

    private static bool IsSafeQueryName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 128 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.');
}
