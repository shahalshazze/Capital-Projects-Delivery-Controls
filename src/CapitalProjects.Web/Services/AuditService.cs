using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;

namespace CapitalProjects.Web.Services;

public sealed class AuditService(
    CapitalProjectsDbContext database)
{
    public AuditRecord Record(
        Guid? tenantId,
        Guid? projectId,
        Guid? packageId,
        Guid? actorId,
        string action,
        string resourceType,
        Guid? resourceId,
        string outcome,
        string reasonCode,
        string correlationId)
    {
        var record = new AuditRecord
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ProjectId = projectId,
            PackageId = packageId,
            ActorId = actorId,
            Action = action,
            ResourceType = resourceType,
            ResourceId = resourceId,
            Outcome = outcome,
            ReasonCode = reasonCode,
            CorrelationId = correlationId,
            OccurredAtUtc = DateTimeOffset.UtcNow
        };

        database.AuditRecords.Add(record);

        return record;
    }
}