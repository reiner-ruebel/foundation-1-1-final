using System.Text.Json;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.UiPreferences;
using Foundation.Dotnet.Hosting.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.UiPreferences;

public static class FoundationUiPreferenceWebApplicationExtensions
{
    private const string ServerOwnedKeyPrefix = "server-";

    public static IEndpointRouteBuilder MapFoundationUiPreferenceEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app
            .MapGroup("/api/foundation/preferences")
            .WithTags("Foundation UI Preferences")
            .WithDescription("Authenticated current-user UI preference endpoints.")
            .RequireAuthorization();

        group.MapGet(
                "/{scope}/{key}",
                async (
                    string scope,
                    string key,
                    ICurrentUserContext currentUser,
                    IFoundationUiPreferenceService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        var value = await service.GetOwnPreferenceAsync(
                            RequireCurrentUserId(currentUser),
                            scope,
                            key,
                            cancellationToken);

                        return value is null ? Results.NoContent() : Results.Ok(Map(value));
                    }))
            .WithName("FoundationUiPreferenceGet")
            .WithSummary("Gets one current-user UI preference.")
            .Produces<FoundationUiPreferenceDto>()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPut(
                "/{scope}/{key}",
                async (
                    string scope,
                    string key,
                    FoundationUiPreferenceUpdateRequest request,
                    ICurrentUserContext currentUser,
                    IFoundationUiPreferenceService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        if (IsServerOwnedKey(key)) return Results.Forbid();
                        var value = await service.SetOwnPreferenceAsync(
                            RequireCurrentUserId(currentUser),
                            scope,
                            key,
                            request,
                            cancellationToken);

                        return Results.Ok(Map(value));
                    }))
            .WithName("FoundationUiPreferencePut")
            .DisallowFoundationImpersonation()
            .WithSummary("Creates or updates one current-user UI preference.")
            .Produces<FoundationUiPreferenceDto>()
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete(
                "/{scope}/{key}",
                async (
                    string scope,
                    string key,
                    ICurrentUserContext currentUser,
                    IFoundationUiPreferenceService service,
                    CancellationToken cancellationToken) =>
                    await HandleAsync(async () =>
                    {
                        if (IsServerOwnedKey(key)) return Results.Forbid();
                        await service.ClearOwnPreferenceAsync(
                            RequireCurrentUserId(currentUser),
                            scope,
                            key,
                            cancellationToken);

                        return Results.NoContent();
                    }))
            .WithName("FoundationUiPreferenceDelete")
            .DisallowFoundationImpersonation()
            .WithSummary("Deletes one current-user UI preference.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status403Forbidden)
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
                title: "Invalid Foundation UI preference request",
                detail: exception.Message,
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: "https://foundation.dotnet/problems/ui-preference-validation");
        }
        catch (JsonException exception)
        {
            return Results.Problem(
                title: "Invalid Foundation UI preference JSON",
                detail: exception.Message,
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: "https://foundation.dotnet/problems/ui-preference-json");
        }
    }

    private static FoundationUiPreferenceDto Map(FoundationUiPreference preference)
    {
        using var document = JsonDocument.Parse(preference.ValueJson);
        return new FoundationUiPreferenceDto(
            preference.Id,
            preference.Scope,
            preference.Key,
            preference.Version,
            document.RootElement.Clone(),
            preference.CreatedAtUtc,
            preference.UpdatedAtUtc);
    }

    private static Guid RequireCurrentUserId(ICurrentUserContext currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null || currentUser.UserId == Guid.Empty)
        {
            throw new UnauthorizedAccessException("Authentication is required.");
        }

        return currentUser.UserId.Value;
    }

    private static bool IsServerOwnedKey(string? key) =>
        key?.Trim().StartsWith(ServerOwnedKeyPrefix, StringComparison.OrdinalIgnoreCase) == true;
}
