using System.Threading;
using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Hosting.Audit;

internal sealed class FoundationAmbientExecutionContextAccessor : IFoundationAmbientExecutionContextAccessor
{
    private static readonly AsyncLocal<Holder?> CurrentHolder = new();

    public FoundationExecutionContextSnapshot? Current
    {
        get => CurrentHolder.Value?.Context;
        set
        {
            if (CurrentHolder.Value is { } existing)
            {
                existing.Context = null;
            }

            if (value is not null)
            {
                CurrentHolder.Value = new Holder { Context = value };
            }
        }
    }

    private sealed class Holder
    {
        public FoundationExecutionContextSnapshot? Context;
    }
}
