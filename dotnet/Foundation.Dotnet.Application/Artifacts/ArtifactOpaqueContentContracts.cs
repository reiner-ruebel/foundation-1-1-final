using System.Text.Json;

namespace Foundation.Dotnet.Application.Artifacts;

/// <summary>A host-resolved object identity, never a path, URL or content body.</summary>
public sealed record ArtifactOpaqueContentBinding(string ProviderId, Guid ObjectId)
{
    public const string Version = "opaque-artifact-content-v1";

    public string ToMetadataJson()
    {
        if (!IsValidProviderId(ProviderId) || ObjectId == Guid.Empty)
            throw new InvalidOperationException("Opaque artifact binding is invalid.");
        return JsonSerializer.Serialize(new { version = Version, providerId = ProviderId, objectId = ObjectId.ToString("D") });
    }

    public static bool TryParse(string? metadataJson, out ArtifactOpaqueContentBinding? binding)
    {
        binding = null;
        if (metadataJson is null || metadataJson.Length > 8192) return false;
        try
        {
            using var doc = JsonDocument.Parse(metadataJson, new JsonDocumentOptions { MaxDepth = 4 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (property.Name is not ("version" or "providerId" or "objectId") ||
                    property.Value.ValueKind != JsonValueKind.String ||
                    !fields.TryAdd(property.Name, property.Value.GetString()!)) return false;
            }
            if (fields.Count != 3 || fields["version"] != Version || !IsValidProviderId(fields["providerId"]) ||
                !Guid.TryParseExact(fields["objectId"], "D", out var id) || id == Guid.Empty ||
                id.ToString("D") != fields["objectId"]) return false;
            binding = new(fields["providerId"], id);
            return true;
        }
        catch (JsonException) { return false; }
    }

    public static bool IsValidProviderId(string? value) =>
        value is { Length: > 0 and <= 64 } && value[0] is >= 'a' and <= 'z' &&
        value.Split('-').All(part => part.Length > 0 && part.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9'));

    public static bool IsValidSha256(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
}

public sealed record ArtifactOpaqueContentOpenRequest(
    Guid ArtifactId, Guid ObjectId, long ExpectedLength, string ExpectedSha256,
    ArtifactPickupAuthorizationContext? AuthorizationContext);

public sealed record ArtifactOpaqueContentOpenResult(
    Guid ObjectId, long Length, string Sha256, Stream Content);

/// <summary>
/// Opt-in trusted host backend. The provider independently validates its owned,
/// immutable object and authority, bounds remote I/O time, and owns the returned
/// read-only stream until handoff. This contract provides no deletion operation.
/// </summary>
public interface IArtifactOpaqueContentProvider
{
    string ProviderId { get; }
    Task<ArtifactOpaqueContentOpenResult?> OpenReadAsync(
        ArtifactOpaqueContentOpenRequest request, CancellationToken cancellationToken = default);
}
