using System.Text.Json;

namespace Foundation.Dotnet.Application.Artifacts;

public static class ArtifactStreamDelivery
{
    public static bool RequiresVerifiedFile(ArtifactMetadataDto artifact)
    {
        if (artifact.StorageKind != ArtifactStorageKind.FilePath || string.IsNullOrEmpty(artifact.MetadataJson))
            return false;
        try
        {
            using var document = JsonDocument.Parse(artifact.MetadataJson);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("verifiedFileStream", out var flag)
                && flag.ValueKind == JsonValueKind.True;
        }
        catch (JsonException) { return false; }
    }
}
