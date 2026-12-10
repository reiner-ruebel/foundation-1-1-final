namespace Foundation.Dotnet.Application.FileManager;

public sealed class FileManagerManifestRegistry : IFileManagerManifestRegistry
{
    private readonly IReadOnlyDictionary<string, FileManagerRootDescriptor> _roots;

    public FileManagerManifestRegistry(
        IFileManagerManifestProvider manifestProvider,
        IEnumerable<IFileManagerEffectiveRootProvider> effectiveRootProviders,
        IEnumerable<IFileManagerPolicyProvider> policyProviders,
        IEnumerable<IFileManagerResourceResolver> resourceResolvers,
        IEnumerable<IFileManagerProfileProvider> profileProviders,
        IEnumerable<IFileManagerInternalShareSubjectProvider> internalShareSubjectProviders,
        IEnumerable<IFileManagerEventRecipientProvider> eventRecipientProviders,
        IEnumerable<IFileManagerOperationProvider> operationProviders,
        IEnumerable<IFileManagerShareSourceProvider>? shareSourceProviders = null,
        IEnumerable<IFileManagerOpaqueShareSourceProvider>? opaqueShareSourceProviders = null)
    {
        ArgumentNullException.ThrowIfNull(manifestProvider);
        Manifest = manifestProvider.GetManifest() ?? throw new InvalidOperationException("File Manager manifest provider returned no manifest.");
        FileManagerManifestValidator.Validate(Manifest);

        _roots = Manifest.Roots.ToDictionary(root => root.Key, StringComparer.Ordinal);
        EffectiveRoots = Resolve(Manifest.ProviderKeys.EffectiveRoots, effectiveRootProviders, "effective-root");
        Policy = Resolve(Manifest.ProviderKeys.Policy, policyProviders, "policy");
        ResourceResolver = Resolve(Manifest.ProviderKeys.ResourceResolver, resourceResolvers, "resource");
        Profiles = Resolve(Manifest.ProviderKeys.Profiles, profileProviders, "profile");
        InternalShareSubjects = Resolve(Manifest.ProviderKeys.InternalShareSubjects, internalShareSubjectProviders, "internal-share-subject");
        var shareSources = shareSourceProviders?.ToArray() ?? [];
        ShareSources = FileManagerIdentifier.IsValid(Manifest.ProviderKeys.ShareSources) &&
                       shareSources.Any(provider => string.Equals(provider.ProviderKey, Manifest.ProviderKeys.ShareSources, StringComparison.Ordinal))
            ? Resolve(Manifest.ProviderKeys.ShareSources, shareSources, "share-source")
            : new MissingShareSourceProvider();
        var opaqueShareSources = opaqueShareSourceProviders?.ToArray() ?? [];
        OpaqueShareSources = FileManagerIdentifier.IsValid(Manifest.ProviderKeys.OpaqueShareSources) &&
                             opaqueShareSources.Any(provider => string.Equals(provider.ProviderKey, Manifest.ProviderKeys.OpaqueShareSources, StringComparison.Ordinal))
            ? Resolve(Manifest.ProviderKeys.OpaqueShareSources, opaqueShareSources, "opaque-share-source")
            : MissingFileManagerOpaqueShareSourceProvider.Instance;
        EventRecipients = Resolve(Manifest.ProviderKeys.EventRecipients, eventRecipientProviders, "event-recipient");
        Operations = Resolve(Manifest.ProviderKeys.Operations, operationProviders, "operation");
    }

    public FileManagerManifest Manifest { get; }

    public IFileManagerEffectiveRootProvider EffectiveRoots { get; }

    public IFileManagerPolicyProvider Policy { get; }

    public IFileManagerResourceResolver ResourceResolver { get; }

    public IFileManagerProfileProvider Profiles { get; }

    public IFileManagerInternalShareSubjectProvider InternalShareSubjects { get; }

    public IFileManagerShareSourceProvider ShareSources { get; }

    public IFileManagerOpaqueShareSourceProvider OpaqueShareSources { get; }

    public IFileManagerEventRecipientProvider EventRecipients { get; }

    public IFileManagerOperationProvider Operations { get; }

    public FileManagerRootDescriptor GetRootDescriptor(string key) =>
        _roots.TryGetValue(key, out var root)
            ? root
            : throw new InvalidOperationException("The requested File Manager root descriptor is not declared.");

    private static T Resolve<T>(string key, IEnumerable<T> providers, string providerKind)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(providers);
        var matches = providers.Where(provider => string.Equals(GetKey(provider), key, StringComparison.Ordinal)).ToArray();
        return matches.Length == 1
            ? matches[0]
            : throw new InvalidOperationException($"File Manager {providerKind} provider composition is unresolved or ambiguous.");
    }

    private static string GetKey<T>(T provider) => provider switch
    {
        IFileManagerEffectiveRootProvider item => item.ProviderKey,
        IFileManagerPolicyProvider item => item.ProviderKey,
        IFileManagerResourceResolver item => item.ProviderKey,
        IFileManagerProfileProvider item => item.ProviderKey,
        IFileManagerInternalShareSubjectProvider item => item.ProviderKey,
        IFileManagerShareSourceProvider item => item.ProviderKey,
        IFileManagerOpaqueShareSourceProvider item => item.ProviderKey,
        IFileManagerEventRecipientProvider item => item.ProviderKey,
        IFileManagerOperationProvider item => item.ProviderKey,
        _ => throw new InvalidOperationException("File Manager provider does not expose a provider key.")
    };

    private sealed class MissingShareSourceProvider : IFileManagerShareSourceProvider
    {
        public string ProviderKey => string.Empty;
        public Task<FileManagerShareSource?> GetSourceAsync(FileManagerAuthorizationGrant shareGrant, CancellationToken cancellationToken = default) =>
            Task.FromResult<FileManagerShareSource?>(null);
    }
}

public static class FileManagerManifestValidator
{
    public static void Validate(FileManagerManifest? manifest)
    {
        if (manifest is null || !string.Equals(manifest.SchemaVersion, FileManagerManifest.SupportedSchemaVersion, StringComparison.Ordinal) ||
            !FileManagerIdentifier.IsValid(manifest.FeatureKey))
        {
            throw new InvalidOperationException("File Manager manifest is incompatible.");
        }

        ValidateProviders(manifest.ProviderKeys);
        ValidateRoots(manifest);
        ValidateProfiles(manifest);
        ValidatePresentation(manifest.Presentation);
        ValidateCapabilities(manifest);
    }

    private static void ValidateProviders(FileManagerProviderKeys? keys)
    {
        if (keys is null)
        {
            throw new InvalidOperationException("File Manager provider keys are required.");
        }

        var values = new[]
        {
            keys.EffectiveRoots, keys.Policy, keys.ResourceResolver, keys.Profiles,
            keys.InternalShareSubjects, keys.EventRecipients, keys.Operations
        };

        ValidateUniqueIdentifiers(values, "provider");
        if (!string.IsNullOrEmpty(keys.ShareSources)) ValidateRequiredIdentifier(keys.ShareSources, "share-source provider");
        if (!string.IsNullOrEmpty(keys.OpaqueShareSources)) ValidateRequiredIdentifier(keys.OpaqueShareSources, "opaque-share-source provider");
    }

    private static void ValidateRoots(FileManagerManifest manifest)
    {
        if (manifest.Roots.Count == 0)
        {
            throw new InvalidOperationException("File Manager manifest requires roots.");
        }

        ValidateUniqueIdentifiers(manifest.Roots.Select(root => root.Key), "root");
        foreach (var root in manifest.Roots)
        {
            if (!Enum.IsDefined(root.Kind))
            {
                throw new InvalidOperationException("File Manager root kind is invalid.");
            }

            ValidateRequiredIdentifier(root.LimitProfileKey, "root profile");
            ValidateRequiredIdentifier(root.ArchiveProfileKey, "root profile");
            ValidateRequiredIdentifier(root.ContentProfileKey, "root profile");
            ValidateRequiredIdentifier(root.RetentionProfileKey, "root profile");
            ValidateRequiredIdentifier(root.EventProfileKey, "root profile");
        }
    }

    private static void ValidateProfiles(FileManagerManifest manifest)
    {
        ValidateUniqueIdentifiers(manifest.LimitProfiles.Select(profile => profile.Key), "limit profile");
        ValidateUniqueIdentifiers(manifest.ArchiveProfiles.Select(profile => profile.Key), "archive profile");
        if (manifest.PreviewProfiles.Count > 0)
        {
            ValidateUniqueIdentifiers(manifest.PreviewProfiles.Select(profile => profile.Key), "preview profile");
        }
        ValidateUniqueIdentifiers(manifest.ContentProfiles.Select(profile => profile.Key), "content profile");
        ValidateUniqueIdentifiers(manifest.RetentionProfiles.Select(profile => profile.Key), "retention profile");
        ValidateUniqueIdentifiers(manifest.EventProfiles.Select(profile => profile.Key), "event profile");

        foreach (var profile in manifest.LimitProfiles)
        {
            if (profile.MaxItemCount <= 0 || profile.MaxAggregateBytes <= 0)
            {
                throw new InvalidOperationException("File Manager limit profile is invalid.");
            }
        }

        foreach (var profile in manifest.ArchiveProfiles)
        {
            if (profile.MaxSourceItemCount <= 0 || profile.MaxSourceAggregateBytes <= 0 || profile.ExpiresAfter <= TimeSpan.Zero ||
                profile.EffectiveMaxSelectionItemCount <= 0 || profile.EffectiveMaxSelectionItemCount > profile.MaxSourceItemCount)
            {
                throw new InvalidOperationException("File Manager archive profile is invalid.");
            }
        }

        foreach (var profile in manifest.PreviewProfiles)
        {
            if (profile.MaxBytes <= 0 || profile.Formats is null || profile.Formats.Count == 0 ||
                profile.Formats.Any(format => !Enum.IsDefined(format)) ||
                profile.Formats.Distinct().Count() != profile.Formats.Count)
            {
                throw new InvalidOperationException("File Manager preview profile is invalid.");
            }
        }

        foreach (var profile in manifest.ContentProfiles)
        {
            if (!Enum.IsDefined(profile.Availability) || !Enum.IsDefined(profile.XlsxEvidence) || !Enum.IsDefined(profile.ScannerUnavailableHandling))
            {
                throw new InvalidOperationException("File Manager content profile is invalid.");
            }
        }

        foreach (var profile in manifest.RetentionProfiles)
        {
            if (profile.FutureUndoableOperations is null || profile.FutureUndoableOperations.Count == 0 ||
                profile.FutureUndoableOperations.Any(operation => !Enum.IsDefined(operation)))
            {
                throw new InvalidOperationException("File Manager retention profile is invalid.");
            }
        }

        foreach (var profile in manifest.EventProfiles)
        {
            if (profile.EvidenceFields is null || profile.EvidenceFields.Count == 0 ||
                profile.EvidenceFields.Any(field => !Enum.IsDefined(field)) ||
                !FileManagerIdentifier.IsValid(profile.ContentKey) || profile.ContentVersion <= 0 ||
                !profile.AtLeastOnce || !profile.DuplicateTolerant)
            {
                throw new InvalidOperationException("File Manager event profile is invalid.");
            }
        }

        foreach (var root in manifest.Roots)
        {
            RequireReference(root.LimitProfileKey, manifest.LimitProfiles.Select(profile => profile.Key), "limit");
            RequireReference(root.ArchiveProfileKey, manifest.ArchiveProfiles.Select(profile => profile.Key), "archive");
            if (manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Preview))
            {
                RequireReference(root.PreviewProfileKey, manifest.PreviewProfiles.Select(profile => profile.Key), "preview");
            }
            RequireReference(root.ContentProfileKey, manifest.ContentProfiles.Select(profile => profile.Key), "content");
            RequireReference(root.RetentionProfileKey, manifest.RetentionProfiles.Select(profile => profile.Key), "retention");
            RequireReference(root.EventProfileKey, manifest.EventProfiles.Select(profile => profile.Key), "event");
        }
    }

    private static void ValidateCapabilities(FileManagerManifest manifest)
    {
        const FileManagerCapability known = FileManagerCapability.BrowseMetadata |
                                            FileManagerCapability.ReadDownload |
                                            FileManagerCapability.AcquireUpload |
                                            FileManagerCapability.CreateFolder |
                                            FileManagerCapability.Rename |
                                            FileManagerCapability.Copy |
                                            FileManagerCapability.Move |
                                            FileManagerCapability.Delete |
                                            FileManagerCapability.Restore |
                                            FileManagerCapability.Share |
                                            FileManagerCapability.Archive |
                                            FileManagerCapability.Preview;

        if (manifest.EnabledCapabilities == FileManagerCapability.None || (manifest.EnabledCapabilities & ~known) != 0)
        {
            throw new InvalidOperationException("File Manager capability set is invalid.");
        }

        if (manifest.EnabledCapabilities.HasFlag(FileManagerCapability.AcquireUpload) && manifest.LimitProfiles.Count == 0)
        {
            throw new InvalidOperationException("File Manager acquisition capability requires a limit profile.");
        }

        if (manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Archive) && manifest.ArchiveProfiles.Count == 0)
        {
            throw new InvalidOperationException("File Manager archive capability requires an archive profile.");
        }

        if (manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Preview) && manifest.PreviewProfiles.Count == 0)
        {
            throw new InvalidOperationException("File Manager preview capability requires a preview profile.");
        }
    }

    private static void ValidatePresentation(FileManagerPresentationDefaults? defaults)
    {
        if (defaults is null || !Enum.IsDefined(defaults.CurrentFolder) || !Enum.IsDefined(defaults.View) ||
            !Enum.IsDefined(defaults.Panes) || !Enum.IsDefined(defaults.Expansion) ||
            !Enum.IsDefined(defaults.SortFilter) || !Enum.IsDefined(defaults.Selection) ||
            !Enum.IsDefined(defaults.FolderActivation))
        {
            throw new InvalidOperationException("File Manager presentation defaults are invalid.");
        }
    }

    private static void ValidateUniqueIdentifiers(IEnumerable<string> values, string kind)
    {
        var keys = values.ToArray();
        if (keys.Length == 0 || keys.Any(value => !FileManagerIdentifier.IsValid(value)) ||
            keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
        {
            throw new InvalidOperationException($"File Manager {kind} keys are invalid or duplicated.");
        }
    }

    private static void ValidateRequiredIdentifier(string value, string kind)
    {
        if (!FileManagerIdentifier.IsValid(value))
        {
            throw new InvalidOperationException($"File Manager {kind} key is invalid.");
        }
    }

    private static void RequireReference(string key, IEnumerable<string> declared, string kind)
    {
        if (!declared.Contains(key, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"File Manager {kind} profile reference is unresolved.");
        }
    }

}
