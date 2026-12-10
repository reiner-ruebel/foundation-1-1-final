using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.Settings;
using Foundation.Dotnet.Hosting.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.Settings;

public static class FoundationSettingsWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app
            .MapGroup("/api/foundation/settings")
            .WithTags("Foundation Settings")
            .WithDescription("Foundation app and user settings endpoints.")
            .RequireAuthorization()
            .DisallowFoundationImpersonation();

        group.MapGet(
                "/definitions",
                async (
                    string? appId,
                    IFoundationSettingsService service,
                    IPermissionChecker permissionChecker,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        var canUpdateGlobal = await permissionChecker.IsGrantedAsync(
                            FoundationPermissionNames.SettingsUpdateGlobal,
                            cancellationToken);
                        var definitions = await service.GetDefinitionsAsync(RequireAppId(appId), cancellationToken);
                        return Results.Ok(definitions.Select(definition => MapDefinition(definition, canUpdateGlobal)).ToList());
                    }))
            .WithName("FoundationSettingsDefinitions")
            .WithSummary("Lists registered Foundation setting definitions for one app.")
            .Produces<IReadOnlyList<FoundationSettingDefinitionDto>>();

        group.MapGet(
                "/resolved",
                async (
                    string? appId,
                    HttpRequest request,
                    ICurrentUserContext currentUser,
                    IFoundationSettingsService service,
                    IPermissionChecker permissionChecker,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        var userId = RequireCurrentUserId(currentUser);
                        var canUpdateGlobal = await permissionChecker.IsGrantedAsync(
                            FoundationPermissionNames.SettingsUpdateGlobal,
                            cancellationToken);
                        var resolved = await service.ResolveSettingsAsync(
                            RequireAppId(appId),
                            userId,
                            ParseKeys(request),
                            cancellationToken);

                        return Results.Ok(resolved.Select(item => MapResolved(item, canUpdateGlobal)).ToList());
                    }))
            .WithName("FoundationSettingsResolved")
            .WithSummary("Resolves settings for the current user.")
            .Produces<IReadOnlyList<FoundationResolvedSettingDto>>();

        group.MapGet(
                "/me",
                async (
                    string? appId,
                    ICurrentUserContext currentUser,
                    IFoundationSettingsService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        var values = await service.GetOwnValuesAsync(
                            RequireAppId(appId),
                            RequireCurrentUserId(currentUser),
                            cancellationToken);
                        return Results.Ok(values.Select(MapValue).ToList());
                    }))
            .WithName("FoundationSettingsOwnValues")
            .WithSummary("Lists own setting overrides for the current user.")
            .Produces<IReadOnlyList<FoundationSettingValueDto>>();

        group.MapPut(
                "/me/{key}",
                async (
                    string? appId,
                    string key,
                    FoundationSettingValueUpdateRequest request,
                    ICurrentUserContext currentUser,
                    IFoundationSettingsService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        var value = await service.SetOwnValueAsync(
                            RequireAppId(appId),
                            key,
                            RequireCurrentUserId(currentUser),
                            request,
                            cancellationToken);
                        return Results.Ok(MapValue(value));
                    }))
            .WithName("FoundationSettingsOwnValuePut")
            .WithSummary("Creates or updates one own setting override.")
            .Produces<FoundationSettingValueDto>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete(
                "/me/{key}",
                async (
                    string? appId,
                    string key,
                    ICurrentUserContext currentUser,
                    IFoundationSettingsService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        await service.ClearOwnValueAsync(
                            RequireAppId(appId),
                            key,
                            RequireCurrentUserId(currentUser),
                            cancellationToken);
                        return Results.NoContent();
                    }))
            .WithName("FoundationSettingsOwnValueDelete")
            .WithSummary("Deletes one own setting override.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet(
                "/global",
                async (
                    string? appId,
                    IFoundationSettingsService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        var values = await service.GetGlobalValuesAsync(RequireAppId(appId), cancellationToken);
                        return Results.Ok(values.Select(MapValue).ToList());
                    }))
            .RequirePermission(FoundationPermissionNames.SettingsReadGlobal)
            .WithName("FoundationSettingsGlobalValues")
            .WithSummary("Lists global setting defaults for one app.")
            .Produces<IReadOnlyList<FoundationSettingValueDto>>();

        group.MapPut(
                "/global/{key}",
                async (
                    string? appId,
                    string key,
                    FoundationSettingValueUpdateRequest request,
                    ICurrentUserContext currentUser,
                    IFoundationSettingsService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        var value = await service.SetGlobalValueAsync(
                            RequireAppId(appId),
                            key,
                            currentUser.UserId,
                            request,
                            cancellationToken);
                        return Results.Ok(MapValue(value));
                    }))
            .RequirePermission(FoundationPermissionNames.SettingsUpdateGlobal)
            .WithName("FoundationSettingsGlobalValuePut")
            .WithSummary("Creates or updates one global setting default.")
            .Produces<FoundationSettingValueDto>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete(
                "/global/{key}",
                async (
                    string? appId,
                    string key,
                    IFoundationSettingsService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        await service.ClearGlobalValueAsync(RequireAppId(appId), key, cancellationToken);
                        return Results.NoContent();
                    }))
            .RequirePermission(FoundationPermissionNames.SettingsUpdateGlobal)
            .WithName("FoundationSettingsGlobalValueDelete")
            .WithSummary("Deletes one global setting default.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    private static async Task<IResult> HandleAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Unauthorized();
        }
        catch (InvalidOperationException exception)
        {
            return Results.Problem(
                title: "Invalid Foundation setting request",
                detail: exception.Message,
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: "https://foundation.dotnet/problems/settings-validation");
        }
    }

    private static FoundationSettingDefinitionDto MapDefinition(
        FoundationSettingDefinition definition,
        bool canUpdateGlobal)
    {
        var canUpdateOwn = definition.AllowUserOverride;
        var canUpdateGlobalValue = definition.AllowGlobalDefault && canUpdateGlobal;

        return new FoundationSettingDefinitionDto(
            definition.AppId,
            definition.Key,
            definition.Namespace,
            definition.Category,
            definition.DisplayName,
            definition.Description,
            definition.ValueType,
            definition.IsSensitive ? null : definition.DefaultValueJson,
            definition.AllowedValues.ToList(),
            definition.AllowUserOverride,
            definition.AllowGlobalDefault,
            definition.IsSensitive,
            definition.SortOrder,
            canUpdateOwn,
            canUpdateGlobalValue);
    }

    private static FoundationSettingValueDto MapValue(FoundationSettingValue value) =>
        new(
            value.Id,
            value.AppId,
            value.Key,
            value.Scope,
            value.UserId,
            value.ValueJson,
            value.ValueType,
            value.UpdatedByUserId,
            value.CreatedAtUtc,
            value.UpdatedAtUtc);

    private static FoundationResolvedSettingDto MapResolved(
        FoundationResolvedSetting setting,
        bool canUpdateGlobal)
    {
        var sensitive = setting.Definition.IsSensitive;
        return new FoundationResolvedSettingDto(
            MapDefinition(setting.Definition, canUpdateGlobal),
            sensitive ? null : setting.EffectiveValueJson,
            setting.Source,
            sensitive ? null : setting.UserOverrideValueJson,
            sensitive ? null : setting.GlobalDefaultValueJson);
    }

    private static string RequireAppId(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            throw new InvalidOperationException("appId is required.");
        }

        return appId.Trim();
    }

    private static Guid RequireCurrentUserId(ICurrentUserContext currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null || currentUser.UserId == Guid.Empty)
        {
            throw new UnauthorizedAccessException("Authentication is required.");
        }

        return currentUser.UserId.Value;
    }

    private static IReadOnlyCollection<string>? ParseKeys(HttpRequest request)
    {
        var keys = request.Query["keys"]
            .SelectMany(value => value?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return keys.Count == 0 ? null : keys;
    }
}
