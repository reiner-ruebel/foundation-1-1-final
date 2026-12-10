using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

public sealed class BackgroundJobTerminalEffect
{
    public Guid Id { get; set; }

    public Guid BackgroundJobId { get; set; }

    public BackgroundJob? BackgroundJob { get; set; }

    public string EffectName { get; set; } = string.Empty;

    public string EffectKey { get; set; } = string.Empty;

    public BackgroundOperationTerminalEffectState State { get; set; }

    public Guid LeaseToken { get; set; }

    public string? ResultReference { get; set; }

    public DateTime ReservedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }
}
