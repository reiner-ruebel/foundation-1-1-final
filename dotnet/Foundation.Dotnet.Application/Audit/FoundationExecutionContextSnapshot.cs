using Foundation.Dotnet.Application.Identity;

namespace Foundation.Dotnet.Application.Audit;

/// <summary>
/// Immutable, serialization-safe execution identity for durable work. It
/// contains no credentials, tokens, arbitrary claims, or authorization grants.
/// </summary>
public sealed record FoundationExecutionContextSnapshot(
    string? CorrelationId,
    string? TraceId,
    string? RequestId,
    string? UserId,
    string? UserName,
    string? CompanyId,
    string? CompanyName,
    FoundationImpersonationContextDto? ImpersonationContext)
{
    public static FoundationExecutionContextSnapshot Empty { get; } =
        new(null, null, null, null, null, null, null, null);

    public static FoundationExecutionContextSnapshot From(ICurrentExecutionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var snapshot = new FoundationExecutionContextSnapshot(
            context.CorrelationId,
            context.TraceId,
            context.RequestId,
            context.UserId,
            context.UserName,
            context.CompanyId,
            context.CompanyName,
            context.ImpersonationContext);
        snapshot.EnsureValid();
        return snapshot;
    }

    public void EnsureValid()
    {
        if (ImpersonationContext is null)
        {
            return;
        }

        if (!Guid.TryParse(UserId, out var effectiveUserId) ||
            !FoundationImpersonationContextRules.IsValid(ImpersonationContext, effectiveUserId))
        {
            throw new InvalidOperationException("The impersonation execution context is incomplete or mismatched.");
        }
    }
}

public interface IFoundationAmbientExecutionContextAccessor
{
    FoundationExecutionContextSnapshot? Current { get; set; }
}
