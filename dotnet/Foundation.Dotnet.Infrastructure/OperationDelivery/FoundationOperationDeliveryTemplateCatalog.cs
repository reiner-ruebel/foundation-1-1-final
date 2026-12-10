using Foundation.Dotnet.Application.OperationDelivery;
using System.Collections.ObjectModel;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

public sealed class FoundationOperationDeliveryTemplateCatalog : IFoundationOperationDeliveryTemplateCatalog
{
    private readonly IReadOnlyDictionary<(string Key, int Version), FoundationOperationDeliveryTemplate> templates;

    public FoundationOperationDeliveryTemplateCatalog(IEnumerable<FoundationOperationDeliveryTemplate> templates)
    {
        var registered = new Dictionary<(string Key, int Version), FoundationOperationDeliveryTemplate>();
        foreach (var template in templates)
        {
            ArgumentNullException.ThrowIfNull(template);
            FoundationOperationDeliveryTemplateRenderer.ValidateTemplate(template);
            var key = (template.Key.Trim(), template.Version);
            if (registered.TryGetValue(key, out var existing) && !Equals(existing, template))
            {
                throw new InvalidOperationException(
                    $"Operation delivery template '{key.Item1}' version {key.Item2} was published with different content.");
            }

            registered[key] = template;
        }

        this.templates = new ReadOnlyDictionary<(string Key, int Version), FoundationOperationDeliveryTemplate>(registered);
    }

    public FoundationOperationDeliveryTemplate GetRequired(string key, int version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (!templates.TryGetValue((key.Trim(), version), out var template))
        {
            throw new InvalidOperationException(
                $"No developer-published operation delivery template exists for '{key.Trim()}' version {version}.");
        }

        return template;
    }
}
