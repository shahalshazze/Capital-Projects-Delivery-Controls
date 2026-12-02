using System.Text.Json;
using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;

namespace CapitalProjects.Web.Services;

public sealed class RevisionService(
    CapitalProjectsDbContext database)
{
    public EntityRevision Record<TSnapshot>(
        Guid tenantId,
        Guid? projectId,
        Guid entityId,
        string entityType,
        int version,
        TSnapshot snapshot,
        Guid actorId,
        string changeReason)
    {
        if (tenantId == Guid.Empty ||
            entityId == Guid.Empty ||
            actorId == Guid.Empty ||
            version < 1 ||
            string.IsNullOrWhiteSpace(entityType) ||
            string.IsNullOrWhiteSpace(changeReason))
        {
            throw new ArgumentException(
                "Invalid entity revision information.");
        }

        var snapshotJson = JsonSerializer.Serialize(snapshot);

        using var document = JsonDocument.Parse(snapshotJson);

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException(
                "Revision snapshot must be a JSON object.");
        }

        var revision = new EntityRevision
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ProjectId = projectId,
            EntityId = entityId,
            EntityType = entityType,
            Version = version,
            SnapshotJson = snapshotJson,
            ChangedByActorId = actorId,
            ChangeReason = changeReason.Trim(),
            RecordedAtUtc = DateTimeOffset.UtcNow
        };

        database.EntityRevisions.Add(revision);

        return revision;
    }
}