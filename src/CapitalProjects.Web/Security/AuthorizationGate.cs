using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CapitalProjects.Web.Security;

public sealed class AuthorizationGate(
    ScopedAuthorizationService authorization,
    IServiceScopeFactory scopeFactory)
{
    public async Task<bool> CheckAsync(
        HttpContext context,
        Guid tenantId,
        string permission,
        string resourceType,
        Guid? resourceId = null,
        Guid? projectId = null,
        Guid? packageId = null,
        CancellationToken cancellationToken = default,
        Guid? portfolioId = null)
    {
        var allowed = await authorization.IsAuthorizedAsync(
            context.User,
            tenantId,
            permission,
            projectId,
            packageId,
            portfolioId);

        if (allowed)
        {
            return true;
        }

        await using var scope =
            scopeFactory.CreateAsyncScope();

        var database = scope.ServiceProvider
            .GetRequiredService<CapitalProjectsDbContext>();

        var currentActor = scope.ServiceProvider
            .GetRequiredService<CurrentActorService>();

        var audit = scope.ServiceProvider
            .GetRequiredService<AuditService>();

        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        audit.Record(
            tenantId: actor?.TenantId,
            projectId: null,
            packageId: null,
            actorId: actor?.Id,
            action: permission,
            resourceType: resourceType,
            resourceId: null,
            outcome: "Denied",
            reasonCode: "ACCESS_DENIED",
            correlationId: context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        RejectionAuditFilter.MarkRecorded(context);

        return false;
    }
}