namespace Foundation.Dotnet.Application.Validation;

public interface IValidator<in T>
{
    IReadOnlyList<ValidationError> Validate(T instance);
}
