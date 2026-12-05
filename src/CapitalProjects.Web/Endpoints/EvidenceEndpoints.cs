using System.Text.Json;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using CapitalProjects.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Endpoints;

public static class EvidenceEndpoints
{
    public static void MapEvidenceEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup(
            "/api/v1/tenants/{tenantId:guid}/projects/{projectId:guid}")
            .RequireAuthorization()
            .AddEndpointFilter<RejectionAuditFilter>();

        group.MapGet("/audit", ListAuditAsync);
        group.MapGet("/history", ListHistoryAsync);

        group.MapGet(
            "/evidence/revisions/{revisionId:guid}/download",
            DownloadRevisionAsync);

        group.MapGet(
            "/reports/controls/export",
            ExportControlsAsync);
    }

    private static async Task<IResult> ListAuditAsync(
        Guid tenantId,
        Guid projectId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadAudit,
            "AuditRecord",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var records = await database.AuditRecords
            .AsNoTracking()
            .Where(record =>
                record.TenantId == tenantId &&
                record.ProjectId == projectId)
            .OrderByDescending(record =>
                record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .Take(500)
            .Select(record => new
            {
                record.Id,
                record.TenantId,
                record.ProjectId,
                record.PackageId,
                record.ActorId,
                record.Action,
                record.ResourceType,
                record.ResourceId,
                record.Outcome,
                record.ReasonCode,
                record.CorrelationId,
                record.OccurredAtUtc
            })
            .ToListAsync(cancellationToken);

        context.Response.Headers["Cache-Control"] =
            "no-store";

        return Results.Ok(records);
    }

    private static async Task<IResult> ListHistoryAsync(
        Guid tenantId,
        Guid projectId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadHistory,
            "EntityRevision",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var records = await database.EntityRevisions
            .AsNoTracking()
            .Where(record =>
                record.TenantId == tenantId &&
                record.ProjectId == projectId)
            .OrderByDescending(record =>
                record.RecordedAtUtc)
            .ThenBy(record => record.Id)
            .Take(500)
            .Select(record => new
            {
                record.Id,
                record.TenantId,
                record.ProjectId,
                record.EntityId,
                record.EntityType,
                record.Version,
                record.ChangedByActorId,
                record.ChangeReason,
                record.RecordedAtUtc
            })
            .ToListAsync(cancellationToken);

        context.Response.Headers["Cache-Control"] =
            "no-store";

        return Results.Ok(records);
    }

    private static async Task<IResult> DownloadRevisionAsync(
        Guid tenantId,
        Guid projectId,
        Guid revisionId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CurrentActorService currentActor,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.DownloadEvidence,
            "EntityRevision",
            resourceId: revisionId,
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var historyAllowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadHistory,
            "EntityRevision",
            resourceId: revisionId,
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!historyAllowed)
        {
            return Results.StatusCode(403);
        }

        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        if (actor is null || actor.BusinessPartyId.HasValue)
        {
            return Results.StatusCode(403);
        }

        var revision = await database.EntityRevisions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                record =>
                    record.Id == revisionId &&
                    record.TenantId == tenantId &&
                    record.ProjectId == projectId,
                cancellationToken);

        if (revision is null)
        {
            return Results.NotFound();
        }

        using var snapshot =
            JsonDocument.Parse(revision.SnapshotJson);

        var evidence = new
        {
            revision.Id,
            revision.TenantId,
            revision.ProjectId,
            revision.EntityId,
            revision.EntityType,
            revision.Version,
            revision.ChangedByActorId,
            revision.ChangeReason,
            revision.RecordedAtUtc,
            Snapshot = snapshot.RootElement
        };

        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            evidence,
            new JsonSerializerOptions
            {
                WriteIndented = true
            });

        audit.Record(
            tenantId: tenantId,
            projectId: projectId,
            packageId: null,
            actorId: actor.Id,
            action: "evidence.download",
            resourceType: "EntityRevision",
            resourceId: revisionId,
            outcome: "Success",
            reasonCode: "REVISION_DOWNLOAD_PREPARED",
            correlationId: context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        context.Response.Headers["Cache-Control"] =
            "no-store";

        return Results.File(
            bytes,
            "application/json",
            $"revision-{revisionId}.json");
    }

    private static async Task<IResult> ExportControlsAsync(
        Guid tenantId,
        Guid projectId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CurrentActorService currentActor,
        AuditService audit,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ExportReport,
            "ControlsReport",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var controlsAllowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadControls,
            "ControlsReport",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!controlsAllowed)
        {
            return Results.StatusCode(403);
        }

        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        if (actor is null || actor.BusinessPartyId.HasValue)
        {
            return Results.StatusCode(403);
        }

        var wbs = await database.WbsNodes
            .AsNoTracking()
            .Where(node =>
                node.TenantId == tenantId &&
                node.ProjectId == projectId &&
                node.IsActive)
            .OrderBy(node => node.Code)
            .Select(node => new
            {
                node.Id,
                node.ParentId,
                node.Code,
                node.Name,
                node.Version
            })
            .ToListAsync(cancellationToken);

        var cbs = await database.CbsNodes
            .AsNoTracking()
            .Where(node =>
                node.TenantId == tenantId &&
                node.ProjectId == projectId &&
                node.IsActive)
            .OrderBy(node => node.Code)
            .Select(node => new
            {
                node.Id,
                node.ParentId,
                node.Code,
                node.Name,
                node.Version
            })
            .ToListAsync(cancellationToken);

        var mappings = await database.WbsCbsMappings
            .AsNoTracking()
            .Where(mapping =>
                mapping.TenantId == tenantId &&
                mapping.ProjectId == projectId &&
                mapping.IsActive)
            .OrderBy(mapping => mapping.Id)
            .Select(mapping => new
            {
                mapping.Id,
                mapping.WbsNodeId,
                mapping.CbsNodeId,
                mapping.SourceUnitReference,
                mapping.MeasurementReference,
                mapping.Version,
                mapping.EffectiveFromUtc
            })
            .ToListAsync(cancellationToken);

        var report = new
        {
            TenantId = tenantId,
            ProjectId = projectId,
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            GeneratedByActorId = actor.Id,
            Wbs = wbs,
            Cbs = cbs,
            Mappings = mappings
        };

        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            report,
            new JsonSerializerOptions
            {
                WriteIndented = true
            });

        audit.Record(
            tenantId: tenantId,
            projectId: projectId,
            packageId: null,
            actorId: actor.Id,
            action: "report.export",
            resourceType: "ControlsReport",
            resourceId: projectId,
            outcome: "Success",
            reasonCode: "CONTROLS_EXPORT_PREPARED",
            correlationId: context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        context.Response.Headers["Cache-Control"] =
            "no-store";

        return Results.File(
            bytes,
            "application/json",
            $"controls-{projectId}.json");
    }
}