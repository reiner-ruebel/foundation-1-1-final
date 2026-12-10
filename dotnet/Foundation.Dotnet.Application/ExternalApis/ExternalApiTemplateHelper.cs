namespace Foundation.Dotnet.Application.ExternalApis;

public static class ExternalApiTemplateHelper
{
    public static string ApplyPathParameters(
        string path,
        IDictionary<string, string>? parameters)
    {
        if (parameters is null || parameters.Count == 0)
        {
            return path;
        }

        var result = path;
        foreach (var (key, value) in parameters)
        {
            result = result.Replace(
                "{" + key + "}",
                Uri.EscapeDataString(value),
                StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }
}
