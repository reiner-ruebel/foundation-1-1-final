namespace Foundation.Dotnet.Application.Exceptions;

public sealed class FoundationProblemException : Exception
{
    public FoundationProblemException(
        int statusCode,
        string title,
        string detail,
        string type = "https://foundation.dotnet/problems/application-error",
        IReadOnlyDictionary<string, object?>? extensions = null)
        : base(detail)
    {
        StatusCode = statusCode;
        Title = title;
        Type = type;
        Extensions = extensions;
    }

    public int StatusCode { get; }
    public string Title { get; }
    public string Type { get; }
    public IReadOnlyDictionary<string, object?>? Extensions { get; }

    public static FoundationProblemException Unprocessable(
        string detail,
        string title = "Request could not be processed",
        string type = "https://foundation.dotnet/problems/unprocessable-request")
    {
        return new FoundationProblemException(
            422,
            title,
            detail,
            type);
    }
}
