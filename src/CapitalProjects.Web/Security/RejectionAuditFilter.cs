using System.Text.Json;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Services;
using Microsoft.AspNetCore.Routing;

namespace CapitalProjects.Web.Security;

// Records explicit rejected handler results after the handler transaction
// completes, but before the result is written to the response.
// Does not change permissions, response bodies or status codes.
public sealed class RejectionAuditFilter(
    IServiceScopeFactory scopeFactory) : IEndpointFilter
{
    private static readonly object RecordedKey = new();

    internal static void MarkRecorded(HttpContext context) =>
        context.Items[RecordedKey] = true;

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        var result = await next(invocation);
        var context = invocation.HttpContext;

        if (result is not IStatusCodeHttpResult response ||
            response.StatusCode is not (400 or 403 or 404 or 409) ||
            context.Items.ContainsKey(RecordedKey) ||
            context.User.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.Request.RouteValues["tenantId"]?.ToString(),
                out var tenantId))
        {
            return result;
        }

        // Separate context prevents a rejected business transaction from
        // rolling back its rejection audit, or saving tracked business changes.
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider
            .GetRequiredService<CapitalProjectsDbContext>();
        var currentActor = scope.ServiceProvider
            .GetRequiredService<CurrentActorService>();
        var audit = scope.ServiceProvider
            .GetRequiredService<AuditService>();

        var actor = await currentActor.ResolveAsync(
            context.User, tenantId, context.RequestAborted);

        // Keep unresolved and cross-tenant actors unassociated with the
        // target tenant. Never trust route identifiers as authorized scope.
        var status = response.StatusCode.Value;
        var record = audit.Record(
            tenantId: actor?.TenantId,
            projectId: null,
            packageId: null,
            actorId: actor?.Id,
            action: "http." + context.Request.Method.ToLowerInvariant(),
            resourceType: "ProtectedEndpoint",
            resourceId: null,
            outcome: status == 403 ? "Denied" : "Rejected",
            reasonCode: ReadReasonCode(result, status),
            correlationId: context.TraceIdentifier);

        // Use the registered route template, never the raw URL, request body,
        // JWT claims, headers or arbitrary query values.
        record.DetailsJson = JsonSerializer.Serialize(new
        {
            HttpStatus = status,
            RouteTemplate = (context.GetEndpoint() as RouteEndpoint)
                ?.RoutePattern.RawText
        });

        await database.SaveChangesAsync(context.RequestAborted);
        MarkRecorded(context);
        return result;
    }

    private static string ReadReasonCode(object result, int status)
    {
        // Existing error payloads use server-defined code properties.
        // Only retain short uppercase identifiers, not arbitrary error text.
        if (result is IValueHttpResult valueResult &&
            valueResult.Value is { } value &&
            value.GetType().GetProperty("code")?.GetValue(value) is string code &&
            code.Length is > 0 and <= 100 &&
            code.All(character => character is >= 'A' and <= 'Z' or
                >= '0' and <= '9' or '_'))
        {
            return code;
        }

        return status switch
        {
            400 => "INVALID_REQUEST",
            403 => "ACCESS_DENIED",
            404 => "RESOURCE_NOT_FOUND",
            409 => "CONFLICT",
            _ => "REQUEST_REJECTED"
        };
    }
}
