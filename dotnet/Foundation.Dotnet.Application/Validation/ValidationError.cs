namespace Foundation.Dotnet.Application.Validation;

public sealed record ValidationError(
    string PropertyName,
    string ErrorMessage);
