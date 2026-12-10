using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class SqlArtifactAcquisitionService(
    IArtifactService artifacts,
    IArtifactSafetyScanner scanner,
    IOptions<FoundationArtifactOptions> options,
    FoundationDbContext? db = null) : IArtifactAcquisitionService
{
    private const int InspectionBytes = 4096;

    public async Task<ArtifactAcquisitionResult> AcquireAsync(
        ArtifactAcquisitionRequest request,
        CancellationToken cancellationToken = default) =>
        (await AcquireBatchAsync(new ArtifactAcquisitionBatchRequest
        {
            Items = [request],
            Policy = request?.Policy ?? new ArtifactAcquisitionPolicy()
        }, cancellationToken)).Single();

    public async Task<IReadOnlyList<ArtifactAcquisitionResult>> AcquireBatchAsync(
        ArtifactAcquisitionBatchRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidatePolicy(request.Policy);
        if (request.Items.Count == 0 || request.Items.Count > request.Policy.MaxItemCount)
        {
            throw new InvalidOperationException("Artifact acquisition request exceeds the item count limit.");
        }

        var results = new List<ArtifactAcquisitionResult>(request.Items.Count);
        long aggregateBytes = 0;
        foreach (var item in request.Items)
        {
            var remainingAggregateBytes = request.Policy.MaxAggregateBytes - aggregateBytes;
            if (remainingAggregateBytes < 0)
            {
                throw new InvalidOperationException("Artifact acquisition exceeded the aggregate byte limit.");
            }

            var result = await AcquireOneAsync(item, request.Policy, remainingAggregateBytes, cancellationToken);
            aggregateBytes += result.Metadata.ContentLength ?? 0;
            results.Add(result);
        }

        return results;
    }

    private async Task<ArtifactAcquisitionResult> AcquireOneAsync(
        ArtifactAcquisitionRequest request,
        ArtifactAcquisitionPolicy policy,
        long remainingAggregateBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Artifact);
        var fileName = NormalizeFileName(request.FileName);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var idempotency = CreateIdempotencyContext(request);
        if (idempotency is not null)
        {
            var existing = await FindExistingAsync(idempotency, request.Artifact, fileName, request.DeclaredContentType, cancellationToken);
            if (existing is not null)
            {
                return existing;
            }
        }

        var stagingPath = CreatePrivateStagingPath(extension);
        string? finalPath = null;
        try
        {
            var copy = await CopyAndHashAsync(
                request.Content,
                stagingPath,
                policy.MaxItemBytes,
                remainingAggregateBytes,
                cancellationToken);
            if (request.DeclaredLength is not null && request.DeclaredLength != copy.Length)
            {
                throw new InvalidOperationException("Artifact acquisition length did not match the declared length.");
            }

            var inspection = await InspectAsync(stagingPath, extension, request.DeclaredContentType, cancellationToken);
            var scan = await scanner.ScanAsync(
                new ArtifactSafetyScanRequest(fileName, request.DeclaredContentType, copy.Length, copy.Sha256, stagingPath),
                cancellationToken);

            var scanAllowed = scan.Status == ArtifactScannerStatus.Allowed ||
                (scan.Status == ArtifactScannerStatus.Unavailable && policy.AllowUnavailableScanner) ||
                (scan.Status == ArtifactScannerStatus.Faulted && policy.AllowFaultedScanner);
            var inspectionAllowed = inspection.Status is not ArtifactInspectionStatus.Rejected;
            var allowed = inspectionAllowed && scanAllowed;
            var status = allowed ? ArtifactStatus.Available : ArtifactStatus.Failed;
            // Failed/rejected artifacts intentionally retain only sanitized
            // metadata. They cannot be file-path artifacts because no final
            // content path is created for an ineligible acquisition.
            var storageKind = allowed && copy.Length > policy.DatabaseStorageMaxBytes
                ? ArtifactStorageKind.FilePath
                : ArtifactStorageKind.Database;

            var create = CloneArtifactRequest(request.Artifact, fileName, request.DeclaredContentType, status, inspection, scan, copy, idempotency);
            create.StorageKind = storageKind;

            if (allowed && storageKind == ArtifactStorageKind.Database)
            {
                create.ContentBytes = await File.ReadAllBytesAsync(stagingPath, cancellationToken);
            }
            else if (allowed)
            {
                finalPath = CreateFinalStoragePath(extension);
                Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
                File.Move(stagingPath, finalPath);
                create.StoragePath = finalPath;
            }

            Guid artifactId;
            try
            {
                artifactId = await artifacts.CreateAsync(create, cancellationToken);
            }
            catch (DbUpdateException) when (idempotency is not null)
            {
                TryDelete(finalPath);
                finalPath = null;
                db?.ChangeTracker.Clear();
                var existing = await FindExistingAsync(idempotency, request.Artifact, fileName, request.DeclaredContentType, cancellationToken);
                if (existing is not null)
                {
                    return existing;
                }

                throw;
            }

            finalPath = null;
            var metadata = await artifacts.GetAsync(artifactId, cancellationToken)
                ?? throw new InvalidOperationException("Artifact metadata could not be loaded after acquisition.");

            return new ArtifactAcquisitionResult(
                artifactId,
                metadata,
                ResolveReportedInspectionStatus(inspection.Status, scan.Status),
                inspection.DetectedKind,
                scan.Status.ToString());
        }
        catch
        {
            TryDelete(finalPath);
            throw;
        }
        finally
        {
            TryDelete(stagingPath);
        }
    }

    private static CreateArtifactRequest CloneArtifactRequest(
        CreateArtifactRequest source,
        string fileName,
        string? declaredContentType,
        ArtifactStatus status,
        InspectionResult inspection,
        ArtifactSafetyScanResult scan,
        CopyResult copy,
        AcquisitionIdempotencyContext? idempotency)
    {
        return new CreateArtifactRequest
        {
            ArtifactType = source.ArtifactType,
            Status = status,
            Title = string.IsNullOrWhiteSpace(source.Title) ? fileName : Truncate(Path.GetFileName(source.Title.Replace('\\', '/')), 512),
            Description = source.Description,
            Group = source.Group,
            TagsJson = source.TagsJson,
            MimeType = NormalizeContentType(declaredContentType),
            FileName = fileName,
            RunId = idempotency?.RunId ?? NormalizeRunId(source.RunId),
            JobId = source.JobId,
            ParentArtifactId = source.ParentArtifactId,
            Producer = source.Producer,
            ProducerVersion = source.ProducerVersion,
            RetentionCategory = source.RetentionCategory,
            ExpiresAtUtc = source.ExpiresAtUtc,
            ContentLength = copy.Length,
            ContentHash = copy.Sha256,
            AcquisitionKeyHash = idempotency?.KeyHash,
            MetadataJson = JsonSerializer.Serialize(new
            {
                inspectionVersion = "v1",
                declaredExtension = Path.GetExtension(fileName).ToLowerInvariant(),
                declaredContentType = NormalizeContentType(declaredContentType),
                inspectionStatus = inspection.Status.ToString(),
                detectedContentKind = inspection.DetectedKind,
                inspectionCode = inspection.SafeCode,
                scannerStatus = scan.Status.ToString(),
                scannerCode = ResolveSafeScannerCode(scan.Status),
                sha256 = copy.Sha256,
                length = copy.Length,
                hasAcquisitionIdempotencyKey = idempotency is not null,
                inspectedAtUtc = DateTime.UtcNow
            })
        };
    }

    private static ArtifactInspectionStatus ResolveReportedInspectionStatus(
        ArtifactInspectionStatus inspection,
        ArtifactScannerStatus scannerStatus) =>
        scannerStatus switch
        {
            ArtifactScannerStatus.Unavailable => ArtifactInspectionStatus.ScannerUnavailable,
            ArtifactScannerStatus.Faulted => ArtifactInspectionStatus.ScannerFaulted,
            _ => inspection
        };

    /// <summary>Checks a staged file using the same declared-format rules as acquisition.</summary>
    public static async Task<bool> MatchesDeclaredFileFormatAsync(
        string path, string extension, CancellationToken cancellationToken = default)
    {
        var inspection = await InspectAsync(path, extension.ToLowerInvariant(), null, cancellationToken);
        return inspection.Status == ArtifactInspectionStatus.Passed;
    }

    private static async Task<InspectionResult> InspectAsync(
        string stagingPath,
        string extension,
        string? declaredContentType,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[InspectionBytes];
        int read;
        await using (var stream = new FileStream(stagingPath, FileMode.Open, FileAccess.Read, FileShare.Read, InspectionBytes, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken);
        }

        var detected = DetectKind(buffer.AsSpan(0, read), stagingPath);
        var declaredKind = ResolveDeclaredKind(extension, declaredContentType);
        if (declaredKind is null)
        {
            return new InspectionResult(ArtifactInspectionStatus.NotDetermined, detected, "DetectionNotDetermined");
        }

        if (detected == "NotDetermined")
        {
            return declaredKind is "Pdf" or "Png" or "Jpeg" or "Xlsx" or "Zip" or "Xls" or "Doc" or "Docx" or "Xlsm" or "Xlsb"
                ? new InspectionResult(ArtifactInspectionStatus.Rejected, detected, "DeclaredTypeMismatch")
                : new InspectionResult(ArtifactInspectionStatus.NotDetermined, detected, "DetectionNotDetermined");
        }

        return string.Equals(declaredKind, detected, StringComparison.OrdinalIgnoreCase) ||
               (string.Equals(declaredKind, "Zip", StringComparison.OrdinalIgnoreCase) &&
                detected is "Xlsx" or "Docx" or "Xlsm" or "Xlsb")
            ? new InspectionResult(ArtifactInspectionStatus.Passed, detected, "DeclaredTypeMatches")
            : new InspectionResult(ArtifactInspectionStatus.Rejected, detected, "DeclaredTypeMismatch");
    }

    private static string DetectKind(ReadOnlySpan<byte> header, string stagingPath)
    {
        if (header.StartsWith("%PDF-"u8))
        {
            return "Pdf";
        }

        if (header.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "Png";
        }

        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return "Jpeg";
        }

        if (OfficeArtifactFormat.IsCompoundFile(header))
            return OfficeArtifactFormat.DetectCompoundFile(stagingPath);

        if (header.Length >= 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] is 0x03 or 0x05 or 0x07 && header[3] is 0x04 or 0x06 or 0x08)
        {
            try
            {
                using var archive = ZipFile.OpenRead(stagingPath);
                var officeKind = OfficeArtifactFormat.DetectOpenXml(archive);
                if (officeKind is not null)
                    return officeKind;

                return archive.Entries.Any(entry => string.Equals(entry.FullName, "[Content_Types].xml", StringComparison.OrdinalIgnoreCase)) &&
                    archive.Entries.Any(entry => string.Equals(entry.FullName, "xl/workbook.xml", StringComparison.OrdinalIgnoreCase))
                    ? "Xlsx"
                    : "Zip";
            }
            catch (InvalidDataException)
            {
                return "NotDetermined";
            }
        }

        var text = System.Text.Encoding.UTF8.GetString(header).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return text.StartsWith('{') || text.StartsWith('[') ? "Json" : "NotDetermined";
    }

    private static string? ResolveDeclaredKind(string extension, string? contentType) =>
        OfficeArtifactFormat.DeclaredKind(extension) ?? (extension switch
        {
            ".pdf" => "Pdf",
            ".png" => "Png",
            ".jpg" => "Jpeg",
            ".xlsx" => "Xlsx",
            ".zip" => "Zip",
            ".json" => "Json",
            ".csv" => "Csv",
            ".txt" => "Text",
            _ when string.Equals(NormalizeContentType(contentType), "application/pdf", StringComparison.OrdinalIgnoreCase) => "Pdf",
            _ when string.Equals(NormalizeContentType(contentType), "image/png", StringComparison.OrdinalIgnoreCase) => "Png",
            _ when string.Equals(NormalizeContentType(contentType), "image/jpeg", StringComparison.OrdinalIgnoreCase) => "Jpeg",
            _ when string.Equals(NormalizeContentType(contentType), "application/zip", StringComparison.OrdinalIgnoreCase) => "Zip",
            _ when string.Equals(NormalizeContentType(contentType), "application/json", StringComparison.OrdinalIgnoreCase) => "Json",
            _ when string.Equals(NormalizeContentType(contentType), "text/csv", StringComparison.OrdinalIgnoreCase) => "Csv",
            _ when string.Equals(NormalizeContentType(contentType), "text/plain", StringComparison.OrdinalIgnoreCase) => "Text",
            _ => null
        });

    private static async Task<CopyResult> CopyAndHashAsync(
        Stream source,
        string stagingPath,
        long maximumItemBytes,
        long maximumAggregateBytes,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(stagingPath)!);
        await using var target = new FileStream(stagingPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long length = 0;
        int read;
        while ((read = await source.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            length += read;
            if (length > maximumItemBytes)
            {
                throw new InvalidOperationException("Artifact acquisition exceeded the item byte limit.");
            }

            if (length > maximumAggregateBytes)
            {
                throw new InvalidOperationException("Artifact acquisition exceeded the aggregate byte limit.");
            }

            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return new CopyResult(length, Convert.ToHexString(hash.GetHashAndReset()));
    }

    private string CreatePrivateStagingPath(string extension)
    {
        var root = Path.GetFullPath(options.Value.FileStorageRootPath);
        return Path.Combine(root, ".staging", $"{Guid.NewGuid():N}{extension}");
    }

    private string CreateFinalStoragePath(string extension)
    {
        var root = Path.GetFullPath(options.Value.FileStorageRootPath);
        var now = DateTime.UtcNow;
        return Path.Combine(root, now.ToString("yyyy"), now.ToString("MM"), $"{Guid.NewGuid():N}{extension}");
    }

    private static string NormalizeFileName(string fileName)
    {
        var basename = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(basename))
        {
            throw new InvalidOperationException("Artifact file name is required.");
        }

        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var normalized = new string(basename.Select(character => invalid.Contains(character) || char.IsControl(character) ? '_' : character).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized is "." or "..")
        {
            throw new InvalidOperationException("Artifact file name is invalid.");
        }

        return normalized[..Math.Min(normalized.Length, 240)];
    }

    private static AcquisitionIdempotencyContext? CreateIdempotencyContext(ArtifactAcquisitionRequest request)
    {
        if (request.IdempotencyKey is null)
        {
            return null;
        }

        var key = request.IdempotencyKey.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 512)
        {
            throw new InvalidOperationException("Artifact acquisition idempotency key is invalid.");
        }

        if (request.Artifact.JobId is not Guid operationId || operationId == Guid.Empty)
        {
            throw new InvalidOperationException("Artifact acquisition idempotency requires an operation reference.");
        }

        var runId = NormalizeRunId(request.Artifact.RunId);
        if (string.IsNullOrWhiteSpace(runId) || runId.Length > 256)
        {
            throw new InvalidOperationException("Artifact acquisition idempotency requires a run reference.");
        }

        return new AcquisitionIdempotencyContext(
            operationId,
            runId,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))));
    }

    private async Task<ArtifactAcquisitionResult?> FindExistingAsync(
        AcquisitionIdempotencyContext context,
        CreateArtifactRequest request,
        string fileName,
        string? declaredContentType,
        CancellationToken cancellationToken)
    {
        if (db is null)
        {
            throw new InvalidOperationException("Artifact acquisition idempotency requires Foundation persistence.");
        }

        var existing = await db.Artifacts
            .AsNoTracking()
            .SingleOrDefaultAsync(item =>
                item.JobId == context.OperationId &&
                item.RunId == context.RunId &&
                item.AcquisitionKeyHash == context.KeyHash,
                cancellationToken);
        if (existing is null)
        {
            return null;
        }

        var normalizedDeclaredContentType = NormalizeContentType(declaredContentType);
        if (existing.ArtifactType != request.ArtifactType ||
            !string.Equals(existing.FileName, fileName, StringComparison.Ordinal) ||
            (normalizedDeclaredContentType is not null && !string.Equals(NormalizeContentType(existing.MimeType), normalizedDeclaredContentType, StringComparison.Ordinal)) ||
            !string.Equals(existing.Group, request.Group, StringComparison.Ordinal) ||
            !string.Equals(existing.Producer, request.Producer, StringComparison.Ordinal))
        {
            throw new ArtifactAcquisitionIdempotencyConflictException(
                "Artifact acquisition idempotency key was reused with a different acquisition intent.");
        }

        var metadata = await artifacts.GetAsync(existing.Id, cancellationToken)
            ?? throw new InvalidOperationException("Existing artifact metadata could not be loaded for the idempotent acquisition.");
        var inspectionStatus = TryReadEnum(metadata.MetadataJson, "inspectionStatus", ArtifactInspectionStatus.NotDetermined);
        var scannerStatus = ReadMetadataValue(metadata.MetadataJson, "scannerStatus") ?? "NotDetermined";
        return new ArtifactAcquisitionResult(
            metadata.Id,
            metadata,
            ResolveReportedInspectionStatus(inspectionStatus, ParseScannerStatus(scannerStatus)),
            ReadMetadataValue(metadata.MetadataJson, "detectedContentKind") ?? "NotDetermined",
            scannerStatus,
            ReusedExisting: true);
    }

    private static void ValidatePolicy(ArtifactAcquisitionPolicy policy)
    {
        if (policy.MaxItemBytes <= 0 || policy.MaxAggregateBytes <= 0 || policy.MaxItemCount <= 0 || policy.DatabaseStorageMaxBytes <= 0)
        {
            throw new InvalidOperationException("Artifact acquisition limits must be positive.");
        }

    }

    private static string? NormalizeRunId(string? runId) =>
        string.IsNullOrWhiteSpace(runId) ? null : runId.Trim();

    private static TEnum TryReadEnum<TEnum>(string? metadataJson, string propertyName, TEnum fallback)
        where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(ReadMetadataValue(metadataJson, propertyName), ignoreCase: true, out var value)
            ? value
            : fallback;

    private static ArtifactScannerStatus ParseScannerStatus(string value) =>
        Enum.TryParse<ArtifactScannerStatus>(value, ignoreCase: true, out var status)
            ? status
            : ArtifactScannerStatus.Faulted;

    private static string? ReadMetadataValue(string? metadataJson, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            return document.RootElement.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
                ? property.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? NormalizeContentType(string? contentType) =>
        string.IsNullOrWhiteSpace(contentType) ? null : contentType.Split(';', 2)[0].Trim().ToLowerInvariant();

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];

    private static string ResolveSafeScannerCode(ArtifactScannerStatus status) =>
        status switch
        {
            ArtifactScannerStatus.Allowed => "ScannerAllowed",
            ArtifactScannerStatus.Blocked => "ScannerBlocked",
            ArtifactScannerStatus.Unavailable => "ScannerUnavailable",
            ArtifactScannerStatus.Faulted => "ScannerFaulted",
            _ => "ScannerOutcome"
        };

    private static void TryDelete(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // Preserve the original failure. Maintenance can safely remove
                // a stale private staging or unreferenced final file later.
            }
        }
    }

    private sealed record InspectionResult(ArtifactInspectionStatus Status, string DetectedKind, string SafeCode);

    private sealed record CopyResult(long Length, string Sha256);

    private sealed record AcquisitionIdempotencyContext(Guid OperationId, string RunId, string KeyHash);
}
