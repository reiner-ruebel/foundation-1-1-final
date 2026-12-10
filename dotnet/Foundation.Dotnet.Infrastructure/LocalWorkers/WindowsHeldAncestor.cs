using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Text.Json.Serialization;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>Private same-handle observations for a mandatory trusted host policy.</summary>
[SupportedOSPlatform("windows")]
public sealed record WindowsHeldAncestor(
    [property: JsonIgnore] string Path,
    [property: JsonIgnore] RawSecurityDescriptor Security,
    [property: JsonIgnore] Guid VolumeId,
    [property: JsonIgnore] uint VolumeSerialNumber,
    [property: JsonIgnore] string FileSystem)
{
    public override string ToString() => nameof(WindowsHeldAncestor);
}
