using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Services;

namespace CapitalProjects.Web.Security;

public sealed class AuthorizationGate(
    ScopedAuthorizationService authorization,
    CurrentActorService currentActor,
    AuditService audit,
    CapitalProjectsDbContext database)
{
    public async Task<bool> CheckAsync(
        HttpContext context,
        Guid tenantId,
        string permission,
        string resourceType,
        Guid? resourceId = null,
        Guid? projectId = null,
        Guid? packageId = null,
        CancellationToken cancellationToken = default)
    {
        var allowed = await authorization.IsAuthorizedAsync(
            context.User,
            tenantId,
            permission,
            projectId,
            packageId);

        if (allowed)
        {
            return true;
        }

        database.ChangeTracker.Clear();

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

        await database.SaveChangesAsync(cancellationToken);

        return false;
    }
}