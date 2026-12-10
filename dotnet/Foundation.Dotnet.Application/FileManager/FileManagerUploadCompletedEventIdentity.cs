using System.Security.Cryptography;
using System.Text;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Creates the stable identity shared by the host's atomic event capture and
/// Foundation's post-bind event projection.
/// </summary>
public static class FileManagerUploadCompletedEventIdentity
{
    public static Guid Create(
        FileManagerAuthorizationGrant grant,
        IEnumerable<Guid> artifactIds)
    {
        ArgumentNullException.ThrowIfNull(grant);
        ArgumentNullException.ThrowIfNull(artifactIds);
        ArgumentNullException.ThrowIfNull(grant.Subject);
        ArgumentNullException.ThrowIfNull(grant.EffectiveRoot);

        var ids = artifactIds.ToArray();
        if (ids.Length == 0 || ids.Any(id => id == Guid.Empty))
        {
            throw new ArgumentOutOfRangeException(nameof(artifactIds));
        }

        var input = new StringBuilder();
        Append(input, CanonicalSubjectKey(grant.Subject.Key));
        Append(input, grant.EffectiveRoot.DescriptorKey);
        Append(input, grant.EffectiveRoot.RootKey);
        foreach (var id in ids)
        {
            Append(input, id.ToString("N"));
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input.ToString()));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes.AsSpan(0, 16));
    }

    private static string CanonicalSubjectKey(string value) =>
        Guid.TryParse(value, out var subjectId) && subjectId != Guid.Empty
            ? subjectId.ToString("N")
            : value;

    private static void Append(StringBuilder target, string value) =>
        target.Append(value.Length).Append(':').Append(value).Append(';');
}
