namespace Foundation.Dotnet.Application.Validation;

public static class ValidationResultExtensions
{
    public static Dictionary<string, string[]> ToDictionary(
        this IReadOnlyList<ValidationError> errors)
    {
        return errors
            .GroupBy(
                x => string.IsNullOrWhiteSpace(x.PropertyName) ? string.Empty : x.PropertyName,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.ErrorMessage).Distinct().ToArray(),
                StringComparer.OrdinalIgnoreCase);
    }
}
