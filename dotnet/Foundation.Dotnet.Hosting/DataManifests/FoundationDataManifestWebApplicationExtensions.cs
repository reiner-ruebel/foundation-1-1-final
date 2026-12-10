using System.Security.Claims;
using Foundation.Dotnet.Application.DataManifests;
using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.DataManifests;

public static class FoundationDataManifestWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationDataManifestEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app
            .MapGroup("/api/foundation/data-manifests")
            .WithTags("Foundation Data Manifests")
            .WithDescription("Authorized discovery for registered versioned table and report manifests.")
            .RequireAuthorization();

        group.MapGet(
                "/",
                async Task<IResult> (
                    IDataManifestRegistry registry,
                    IPermissionChecker permissionChecker,
                    ClaimsPrincipal user,
                    CancellationToken cancellationToken) =>
                {
                    var visible = new List<DataManifestDefinition>();
                    foreach (var manifest in await registry.ListAsync(cancellationToken))
                    {
                        if (await CanDiscoverAsync(manifest, permissionChecker, user, cancellationToken))
                        {
                            visible.Add(manifest);
                        }
                    }

                    return TypedResults.Ok<IReadOnlyList<DataManifestDefinition>>(visible);
                })
            .WithName("FoundationDataManifestList")
            .WithSummary("Lists authorized versioned table and report manifests.")
            .Produces<IReadOnlyList<DataManifestDefinition>>();

        group.MapGet(
                "/{manifestKey}",
                async Task<IResult> (
                    string manifestKey,
                    IDataManifestRegistry registry,
                    IPermissionChecker permissionChecker,
                    ClaimsPrincipal user,
                    CancellationToken cancellationToken) =>
                {
                    var manifest = await registry.GetAsync(manifestKey, cancellationToken);
                    if (manifest is null ||
                        !await CanDiscoverAsync(manifest, permissionChecker, user, cancellationToken))
                    {
                        return TypedResults.NotFound();
                    }

                    return TypedResults.Ok(manifest);
                })
            .WithName("FoundationDataManifestGet")
            .WithSummary("Gets one authorized versioned table or report manifest.")
            .Produces<DataManifestDefinition>()
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<bool> CanDiscoverAsync(
        DataManifestDefinition manifest,
        IPermissionChecker permissionChecker,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        foreach (var permissionName in manifest.DiscoveryPermissionNames)
        {
            if (!await permissionChecker.IsGrantedAsync(permissionName, cancellationToken))
            {
                return false;
            }
        }

        if (manifest.DiscoveryAnyPermissionNames is { Count: > 0 } alternativePermissionNames)
        {
            var granted = false;
            foreach (var permissionName in alternativePermissionNames)
            {
                if (await permissionChecker.IsGrantedAsync(permissionName, cancellationToken))
                {
                    granted = true;
                    break;
                }
            }

            if (!granted)
            {
                return false;
            }
        }

        foreach (var requirement in manifest.DiscoveryClaimRequirements ?? [])
        {
            var matches = user.Claims.Any(claim =>
                string.Equals(claim.Type, requirement.ClaimType, StringComparison.Ordinal) &&
                requirement.AllowedValues.Contains(claim.Value, StringComparer.Ordinal));
            if (!matches)
            {
                return false;
            }
        }

        return true;
    }
}
