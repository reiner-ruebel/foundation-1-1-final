using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace Foundation.Dotnet.Hosting.Web;

public static class FoundationWebApplicationExtensions
{
    public static WebApplication UseFoundationWebApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = new FoundationWebApiOptions();
        app.Configuration.GetSection(FoundationWebApiOptions.SectionName).Bind(options);

        var policyName = string.IsNullOrWhiteSpace(options.Cors.PolicyName)
            ? "DefaultCors"
            : options.Cors.PolicyName;

        app.UseExceptionHandler();
        app.UseHttpsRedirection();
        app.UseCors(policyName);

        return app;
    }
}
