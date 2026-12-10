using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Hosting.TableQueries;

internal sealed class FoundationTableValueBatchValidatorRegistry : ITableValueBatchValidatorRegistry
{
    private readonly IReadOnlyDictionary<string, ITableValueBatchValidator> validatorsByKey;

    public FoundationTableValueBatchValidatorRegistry(IEnumerable<ITableValueBatchValidator> validators)
    {
        var materialized = validators.ToList();
        if (materialized.Any(validator => validator is null || !IsSafeCode(validator.ValidatorKey)))
        {
            throw new InvalidOperationException("Table value validator registrations contain an invalid key.");
        }

        if (materialized.Select(validator => validator.ValidatorKey)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != materialized.Count)
        {
            throw new InvalidOperationException("Table value validator registrations contain a duplicate key.");
        }

        validatorsByKey = materialized.ToDictionary(
            validator => validator.ValidatorKey,
            StringComparer.OrdinalIgnoreCase);
    }

    public ITableValueBatchValidator? GetValidator(string validatorKey) =>
        validatorsByKey.GetValueOrDefault(validatorKey);

    internal static bool IsSafeCode(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 128 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');
}

internal sealed class FoundationTableValueValidationService(
    ITableQueryProviderRegistry tableRegistry,
    ITableValueBatchValidatorRegistry validatorRegistry) : ITableValueValidationService
{
    private const int MaxRules = 16;
    private const int MaxValues = 100_000;
    private const int MaxIssues = 1_000;
    private const int MaxValueLength = 512;
    private const int MaxMessageLength = 256;

    public async Task<TableValueValidationRunResult> ValidateAsync(
        TableValueValidationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.TableKey) || !Enum.IsDefined(request.Mode) || request.Values is null)
        {
            throw new InvalidOperationException("Table value validation request is invalid.");
        }

        if (request.Values.Count > MaxValues || request.Values.Any(value =>
                value is null || value.RowNumber < 0 || value.Value is null || value.Value.Length > MaxValueLength ||
                !FoundationTableValueBatchValidatorRegistry.IsSafeCode(value.Field)))
        {
            throw new InvalidOperationException("Table value validation request exceeds its bounded contract.");
        }

        var provider = tableRegistry.GetProvider(request.TableKey)
            ?? throw new InvalidOperationException($"Table '{request.TableKey}' has no registered query provider.");
        var definition = await provider.GetDefinitionAsync(cancellationToken);
        FoundationTableValueValidationPolicyValidator.Validate(definition, validatorRegistry, importHandler: null);
        var rules = (definition.ValueValidation?.Rules ?? [])
            .Where(rule => rule.Modes.Contains(request.Mode))
            .ToList();
        if (rules.Count == 0)
        {
            return new(false, true, [], [], null);
        }

        var issues = new List<TableValueValidationIssue>();
        var rejected = new HashSet<(string Field, string Value)>(new FieldValueComparer());
        var evidence = new List<object>();
        var allAvailable = true;

        foreach (var rule in rules)
        {
            var validator = validatorRegistry.GetValidator(rule.ValidatorKey)
                ?? throw new InvalidOperationException(
                    $"Table '{definition.TableKey}' references missing value validator '{rule.ValidatorKey}'.");
            var ruleValues = request.Values
                .Where(value => string.Equals(value.Field, rule.Field, StringComparison.OrdinalIgnoreCase))
                .ToList();
            List<NormalizedOccurrence> occurrences;
            var normalizationFailed = false;
            try
            {
                occurrences = ruleValues
                    .Select(value => new NormalizedOccurrence(
                        value.RowNumber,
                        validator.Normalize(value.Value)?.Trim() ?? string.Empty))
                    .ToList();
                if (occurrences.Any(value => value.Value.Length > MaxValueLength))
                {
                    throw new InvalidOperationException("Table value validator returned an overlong normalized value.");
                }
            }
            catch
            {
                normalizationFailed = true;
                occurrences = ruleValues
                    .Select(value => new NormalizedOccurrence(value.RowNumber, value.Value.Trim()))
                    .ToList();
            }

            var distinctValues = occurrences.Select(value => value.Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList();
            if (distinctValues.Count == 0)
            {
                evidence.Add(new { rule.Field, rule.ValidatorKey, status = "empty" });
                continue;
            }

            TableValueBatchValidationResult batch;
            if (normalizationFailed)
            {
                batch = Unavailable();
            }
            else try
            {
                batch = await validator.ValidateAsync(
                    new(definition.TableKey, rule.Field, request.Mode, distinctValues),
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                batch = Unavailable();
            }

            if (!TryValidateBatch(batch, distinctValues, out var outcomes, out var unavailableCode, out var unavailableMessage))
            {
                batch = Unavailable();
                TryValidateBatch(batch, distinctValues, out outcomes, out unavailableCode, out unavailableMessage);
            }

            if (!batch.IsAvailable)
            {
                allAvailable = false;
                foreach (var value in distinctValues)
                {
                    rejected.Add((rule.Field, value));
                }

                foreach (var occurrence in occurrences)
                {
                    AddIssue(new(
                        occurrence.RowNumber,
                        rule.Field,
                        unavailableCode!,
                        unavailableMessage!));
                }

                evidence.Add(new
                {
                    rule.Field,
                    rule.ValidatorKey,
                    status = "unavailable",
                    code = unavailableCode,
                    values = distinctValues
                });
                continue;
            }

            foreach (var outcome in outcomes!.Values.OrderBy(outcome => outcome.NormalizedValue, StringComparer.Ordinal))
            {
                if (outcome.Status == TableValueBatchValidationStatus.Valid)
                {
                    continue;
                }

                rejected.Add((rule.Field, outcome.NormalizedValue));
                foreach (var occurrence in occurrences.Where(value =>
                             string.Equals(value.Value, outcome.NormalizedValue, StringComparison.Ordinal)))
                {
                    AddIssue(new(
                        occurrence.RowNumber,
                        rule.Field,
                        outcome.Code!,
                        outcome.Message!));
                }
            }

            evidence.Add(new
            {
                rule.Field,
                rule.ValidatorKey,
                status = "available",
                outcomes = outcomes.Values
                    .OrderBy(outcome => outcome.NormalizedValue, StringComparer.Ordinal)
                    .Select(outcome => new
                    {
                        outcome.NormalizedValue,
                        status = outcome.Status.ToString(),
                        outcome.Code
                    })
            });
        }

        var canonical = JsonSerializer.Serialize(new
        {
            tableKey = definition.TableKey.ToLowerInvariant(),
            mode = request.Mode.ToString(),
            evidence
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        return new(
            true,
            allAvailable,
            issues,
            rejected.OrderBy(value => value.Field, StringComparer.OrdinalIgnoreCase)
                .ThenBy(value => value.Value, StringComparer.Ordinal)
                .Select(value => new TableValueValidationRejectedValue(value.Field, value.Value))
                .ToList(),
            fingerprint);

        void AddIssue(TableValueValidationIssue issue)
        {
            if (issues.Count < MaxIssues)
            {
                issues.Add(issue);
            }
        }
    }

    private static TableValueBatchValidationResult Unavailable() =>
        new(false, [], "validation.unavailable", "Value validation is temporarily unavailable.");

    private static bool TryValidateBatch(
        TableValueBatchValidationResult? result,
        IReadOnlyList<string> requestedValues,
        out IReadOnlyDictionary<string, TableValueBatchValidationOutcome>? outcomes,
        out string? unavailableCode,
        out string? unavailableMessage)
    {
        outcomes = null;
        unavailableCode = null;
        unavailableMessage = null;
        if (result is null || result.Outcomes is null)
        {
            return false;
        }

        if (!result.IsAvailable)
        {
            unavailableCode = SafeCodeOrDefault(result.UnavailableCode, "validation.unavailable");
            unavailableMessage = SafeMessageOrDefault(
                result.UnavailableMessage,
                "Value validation is temporarily unavailable.");
            return result.Outcomes.Count == 0;
        }

        if (result.Outcomes.Count != requestedValues.Count ||
            result.Outcomes.Any(outcome => outcome is null || !Enum.IsDefined(outcome.Status) ||
                outcome.NormalizedValue is null || outcome.NormalizedValue.Length > MaxValueLength) ||
            result.Outcomes.Select(outcome => outcome.NormalizedValue)
                .Distinct(StringComparer.Ordinal).Count() != result.Outcomes.Count)
        {
            return false;
        }

        var byValue = result.Outcomes.ToDictionary(outcome => outcome.NormalizedValue, StringComparer.Ordinal);
        if (requestedValues.Any(value => !byValue.ContainsKey(value)))
        {
            return false;
        }

        foreach (var outcome in result.Outcomes)
        {
            if ((outcome.Status == TableValueBatchValidationStatus.Invalid &&
                 (!IsSafeCode(outcome.Code) || !IsSafeMessage(outcome.Message))) ||
                (outcome.Status == TableValueBatchValidationStatus.Valid &&
                 (outcome.Code is not null || outcome.Message is not null)))
            {
                return false;
            }
        }

        outcomes = byValue;
        return true;
    }

    private static string SafeCodeOrDefault(string? value, string fallback) =>
        IsSafeCode(value) ? value! : fallback;

    private static string SafeMessageOrDefault(string? value, string fallback) =>
        IsSafeMessage(value) ? value! : fallback;

    private static bool IsSafeCode(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 64 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    private static bool IsSafeMessage(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MaxMessageLength &&
        value.All(character => !char.IsControl(character));

    private sealed record NormalizedOccurrence(int RowNumber, string Value);

    private sealed class FieldValueComparer : IEqualityComparer<(string Field, string Value)>
    {
        public bool Equals((string Field, string Value) left, (string Field, string Value) right) =>
            string.Equals(left.Field, right.Field, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(left.Value, right.Value, StringComparison.Ordinal);

        public int GetHashCode((string Field, string Value) value) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(value.Field),
                StringComparer.Ordinal.GetHashCode(value.Value));
    }
}

internal static class FoundationTableValueValidationPolicyValidator
{
    public static void Validate(
        TableDefinitionDto definition,
        ITableValueBatchValidatorRegistry registry,
        ITableImportHandler? importHandler)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var rules = definition.ValueValidation?.Rules ?? [];
        if (rules.Count > 16)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' declares too many value-validation rules.");
        }

        var columns = definition.Columns.Select(column => column.Field)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var modeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            if (rule is null || !FoundationTableValueBatchValidatorRegistry.IsSafeCode(rule.Field) ||
                !FoundationTableValueBatchValidatorRegistry.IsSafeCode(rule.ValidatorKey) ||
                !columns.Contains(rule.Field) || rule.Modes is not { Count: > 0 } ||
                rule.Modes.Any(mode => !Enum.IsDefined(mode)) ||
                rule.Modes.Distinct().Count() != rule.Modes.Count ||
                registry.GetValidator(rule.ValidatorKey) is null)
            {
                throw new InvalidOperationException($"Table '{definition.TableKey}' declares an invalid value-validation rule.");
            }

            foreach (var mode in rule.Modes)
            {
                var enabled = mode switch
                {
                    TableValueValidationMode.Import => definition.CanImport,
                    TableValueValidationMode.Insert => definition.CanInsert,
                    TableValueValidationMode.Edit => definition.CanEdit,
                    _ => false
                };
                if (!enabled || !modeKeys.Add($"{rule.Field}|{mode}"))
                {
                    throw new InvalidOperationException(
                        $"Table '{definition.TableKey}' declares an unavailable or duplicate value-validation mode.");
                }
            }

            if (rule.Modes.Contains(TableValueValidationMode.Import))
            {
                if (importHandler is null)
                {
                    continue;
                }

                var sourceHeader = rule.SourceHeader?.Trim();
                if (string.IsNullOrWhiteSpace(sourceHeader) ||
                    !importHandler.SourceSchema.RequiredHeaders.Concat(importHandler.SourceSchema.OptionalHeaders ?? [])
                        .Contains(sourceHeader, StringComparer.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"Table '{definition.TableKey}' declares an invalid import value-validation source header.");
                }
            }
        }
    }
}

internal static class FoundationTableValueValidationImportReader
{
    public static IReadOnlyList<TableValueValidationValue> Read(
        string csv,
        TableDefinitionDto definition)
    {
        var rules = (definition.ValueValidation?.Rules ?? [])
            .Where(rule => rule.Modes.Contains(TableValueValidationMode.Import))
            .ToList();
        if (rules.Count == 0)
        {
            return [];
        }

        var records = Parse(csv);
        if (records.Count == 0)
        {
            return [];
        }

        var headers = records[0].Fields
            .Select((value, index) => (Value: index == 0 ? value.TrimStart('\uFEFF').Trim() : value.Trim(), Index: index))
            .ToDictionary(value => value.Value, value => value.Index, StringComparer.OrdinalIgnoreCase);
        var result = new List<TableValueValidationValue>();
        foreach (var record in records.Skip(1).Where(record => record.Fields.Any(value => !string.IsNullOrWhiteSpace(value))))
        {
            foreach (var rule in rules)
            {
                if (!headers.TryGetValue(rule.SourceHeader!, out var index) || index >= record.Fields.Count)
                {
                    throw new InvalidOperationException("Import validation source does not match its declared header.");
                }

                result.Add(new(rule.Field, record.RowNumber, record.Fields[index]));
            }
        }

        return result;
    }

    private static IReadOnlyList<CsvRecord> Parse(string csv)
    {
        var records = new List<CsvRecord>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var recordStarted = false;
        var line = 1;
        var recordLine = 1;
        for (var index = 0; index < csv.Length; index++)
        {
            var character = csv[index];
            if (character == '"')
            {
                recordStarted = true;
                if (inQuotes && index + 1 < csv.Length && csv[index + 1] == '"')
                {
                    field.Append('"');
                    index++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
                continue;
            }

            if (!inQuotes && character == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
                recordStarted = true;
                continue;
            }

            if (!inQuotes && (character == '\r' || character == '\n'))
            {
                if (character == '\r' && index + 1 < csv.Length && csv[index + 1] == '\n')
                {
                    index++;
                }
                fields.Add(field.ToString());
                field.Clear();
                if (recordStarted || fields.Any(value => value.Length > 0))
                {
                    records.Add(new(recordLine, fields.ToList()));
                }
                fields.Clear();
                line++;
                recordLine = line;
                recordStarted = false;
                continue;
            }

            if (character == '\n')
            {
                line++;
            }
            field.Append(character);
            recordStarted = true;
        }

        if (inQuotes)
        {
            throw new InvalidOperationException("CSV source contains an unterminated quoted field.");
        }
        if (recordStarted || field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            records.Add(new(recordLine, fields));
        }
        return records;
    }

    private sealed record CsvRecord(int RowNumber, IReadOnlyList<string> Fields);
}

internal sealed class FoundationTableValueValidatingImportHandler(
    ITableImportHandler inner,
    ITableQueryProviderRegistry tableRegistry,
    ITableValueValidationService validationService,
    ITableValueBatchValidatorRegistry validatorRegistry) : ITableImportHandler
{
    public string TableKey => inner.TableKey;
    public string RequiredConfirmation => inner.RequiredConfirmation;
    public TableImportSourceSchema SourceSchema => inner.SourceSchema;
    public IReadOnlyCollection<string> SupportedFormats => inner.SupportedFormats;
    public IReadOnlyCollection<string> SupportedModes => inner.SupportedModes;

    public async Task<TableImportPreviewHandlerResult> PreviewAsync(
        TableImportPreviewHandlerRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await ValidateAsync(request.ContentText, TableValueValidationMode.Import, cancellationToken);
        var result = await inner.PreviewAsync(request with { ValueValidation = validation }, cancellationToken);
        if (validation.IsApplicable)
        {
            if (!validation.IsAvailable)
            {
                result = result with
                {
                    Accepted = 0,
                    Created = 0,
                    Updated = 0,
                    Unchanged = 0,
                    Rejected = result.RowsRead,
                    ExactDuplicates = 0,
                    ConflictingDuplicates = 0
                };
            }
            else if (validation.RejectedValues.Count > 0 && result.Rejected == 0)
            {
                throw new InvalidOperationException("Import handler did not apply required table value validation.");
            }
        }

        var validationIssues = validation.Issues.Select(issue => new TableImportPreviewIssue(
            issue.RowNumber,
            issue.Field,
            issue.Code,
            TableImportPreviewIssueSeverity.Error,
            issue.Message));
        var issues = validationIssues.Concat(result.Issues)
            .Distinct()
            .Take(1_000)
            .ToList();
        return result with
        {
            Issues = issues,
            SemanticFingerprint = CombineFingerprints(result.SemanticFingerprint, validation.SemanticFingerprint)
        };
    }

    public async Task<TableImportHandlerResult> ImportAsync(
        TableImportHandlerRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await ValidateAsync(request.ContentText, TableValueValidationMode.Import, cancellationToken);
        if (!validation.IsAvailable || validation.RejectedValues.Count > 0)
        {
            throw new InvalidOperationException("Table value validation no longer accepts the import source.");
        }

        return await inner.ImportAsync(request with { ValueValidation = validation }, cancellationToken);
    }

    private async Task<TableValueValidationRunResult> ValidateAsync(
        string content,
        TableValueValidationMode mode,
        CancellationToken cancellationToken)
    {
        var provider = tableRegistry.GetProvider(TableKey)
            ?? throw new InvalidOperationException($"Table '{TableKey}' has no registered query provider.");
        var definition = await provider.GetDefinitionAsync(cancellationToken);
        FoundationTableValueValidationPolicyValidator.Validate(definition, validatorRegistry, inner);
        var values = FoundationTableValueValidationImportReader.Read(content, definition);
        return await validationService.ValidateAsync(new(TableKey, mode, values), cancellationToken);
    }

    private static string? CombineFingerprints(string? first, string? second)
    {
        if (first is null)
        {
            return second;
        }
        if (second is null)
        {
            return first;
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{first}|{second}"))).ToLowerInvariant();
    }
}
