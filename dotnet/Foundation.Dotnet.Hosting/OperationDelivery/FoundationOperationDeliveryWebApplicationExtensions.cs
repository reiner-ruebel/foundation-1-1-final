using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.OperationDelivery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.OperationDelivery;

public static class FoundationOperationDeliveryWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationOperationDeliveryEvidenceEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/foundation/operation-delivery/evidence")
            .WithTags("Foundation Operation Delivery")
            .WithDescription("Authorized body-free generic operation delivery evidence.")
            .RequireAuthorization();

        group.MapGet(
                "/{outboxItemId:guid}",
                async Task<IResult> (
                    Guid outboxItemId,
                    HttpContext httpContext,
                    IFoundationOperationDeliveryEvidenceQueryService query,
                    IFoundationOperationDeliveryEvidenceAuthorizer authorizer,
                    CancellationToken cancellationToken) =>
                {
                    var candidate = await query.GetAsync(outboxItemId, cancellationToken);
                    if (candidate is null ||
                        !await authorizer.CanReadAsync(httpContext.User, candidate, cancellationToken))
                    {
                        return Results.NotFound();
                    }

                    SuppressAuditResponseBody(httpContext);
                    return Results.Ok(ToDto(candidate));
                })
            .WithName("FoundationOperationDeliveryEvidenceGet")
            .WithSummary("Gets one authorized body-free operation-delivery evidence item.")
            .Produces<FoundationOperationDeliveryEvidenceDto>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet(
                "/",
                async Task<IResult> (
                    HttpContext httpContext,
                    IFoundationOperationDeliveryEvidenceQueryService query,
                    IFoundationOperationDeliveryEvidenceAuthorizer authorizer,
                    CancellationToken cancellationToken) =>
                {
                    var candidates = await query.ListAsync(cancellationToken);
                    var authorized = new List<FoundationOperationDeliveryEvidenceDto>();
                    foreach (var candidate in candidates)
                    {
                        if (await authorizer.CanReadAsync(httpContext.User, candidate, cancellationToken))
                        {
                            authorized.Add(ToDto(candidate));
                        }
                    }

                    SuppressAuditResponseBody(httpContext);
                    return Results.Ok(authorized);
                })
            .WithName("FoundationOperationDeliveryEvidenceList")
            .WithSummary("Lists authorized body-free operation-delivery evidence.")
            .Produces<IReadOnlyList<FoundationOperationDeliveryEvidenceDto>>();

        return app;
    }

    private static void SuppressAuditResponseBody(HttpContext httpContext) =>
        httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;

    private static FoundationOperationDeliveryEvidenceDto ToDto(FoundationOperationDeliveryEvidenceCandidate candidate) =>
        new(
            candidate.OutboxItemId,
            candidate.OperationId,
            candidate.ProducerKey,
            candidate.Preference,
            candidate.Channel,
            candidate.State,
            candidate.AttemptCount,
            candidate.CreatedAtUtc,
            candidate.UpdatedAtUtc,
            candidate.CompletedAtUtc,
            candidate.TemplateKey,
            candidate.TemplateVersion,
            candidate.RecipientReference);
}
