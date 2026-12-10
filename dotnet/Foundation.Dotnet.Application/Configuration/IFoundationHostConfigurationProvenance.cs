namespace Foundation.Dotnet.Application.Configuration;

/// <summary>Proof that a current bound value came from the validated private host layer.</summary>
public interface IFoundationHostConfigurationProvenance
{
    bool MatchesHostValue(string key, string? value);
}
