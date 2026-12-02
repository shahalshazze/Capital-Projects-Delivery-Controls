using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Services;

public sealed class MappingManagementService(
    CapitalProjectsDbContext database,
    AuthorizationGate gate,
    CurrentActorService currentActor,
    TransactionService transactions,
    RevisionService revisions,
    AuditService audit)
{
    public sealed record MappingRequest(
        Guid WbsNodeId,
        Guid CbsNodeId,
        string? SourceUnitReference,
        string? MeasurementReference,
        string ChangeReason);

    public sealed record RetireMappingRequest(
        int ExpectedVersion,
        string ChangeReason);

    public Task<IResult> CreateAsync(
        Guid tenantId,
        Guid projectId,
        MappingRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => CreateCoreAsync(
                tenantId, projectId, request,
                context, cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> CreateCoreAsync(
        Guid tenantId,
        Guid projectId,
        MappingRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageControls,
            "WbsCbsMapping",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var actor = await currentActor.ResolveAsync(
            context.User, tenantId, cancellationToken);

        if (actor is null || actor.BusinessPartyId.HasValue)
        {
            return Results.StatusCode(403);
        }

        if (request.WbsNodeId == Guid.Empty ||
            request.CbsNodeId == Guid.Empty ||
            request.SourceUnitReference?.Length > 100 ||
            request.MeasurementReference?.Length > 100 ||
            !ValidReason(request.ChangeReason))
        {
            return Results.BadRequest(new
            {
                code = "INVALID_MAPPING_INPUT"
            });
        }

        var wbsExists = await database.WbsNodes.AnyAsync(
            node =>
                node.Id == request.WbsNodeId &&
                node.TenantId == tenantId &&
                node.ProjectId == projectId &&
                node.IsActive,
            cancellationToken);

        var cbsExists = await database.CbsNodes.AnyAsync(
            node =>
                node.Id == request.CbsNodeId &&
                node.TenantId == tenantId &&
                node.ProjectId == projectId &&
                node.IsActive,
            cancellationToken);

        if (!wbsExists || !cbsExists)
        {
            return Results.BadRequest(new
            {
                code = "INVALID_MAPPING_NODE_SCOPE"
            });
        }

        var duplicate = await database.WbsCbsMappings
            .AnyAsync(
                mapping =>
                    mapping.TenantId == tenantId &&
                    mapping.ProjectId == projectId &&
                    mapping.WbsNodeId == request.WbsNodeId &&
                    mapping.CbsNodeId == request.CbsNodeId &&
                    mapping.IsActive,
                cancellationToken);

        if (duplicate)
        {
            return Results.Conflict(new
            {
                code = "ACTIVE_MAPPING_EXISTS"
            });
        }

        var now = DateTimeOffset.UtcNow;

        var mapping = new WbsCbsMapping
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ProjectId = projectId,
            WbsNodeId = request.WbsNodeId,
            CbsNodeId = request.CbsNodeId,
            SourceUnitReference =
                request.SourceUnitReference?.Trim(),
            MeasurementReference =
                request.MeasurementReference?.Trim(),
            IsActive = true,
            Version = 1,
            EffectiveFromUtc = now,
            CreatedByActorId = actor.Id,
            CreatedAtUtc = now
        };

        database.WbsCbsMappings.Add(mapping);

        RecordChange(
            mapping,
            actor.Id,
            request.ChangeReason,
            "mapping.create",
            context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Json(
            Snapshot(mapping),
            statusCode: 201);
    }

    public Task<IResult> RetireAsync(
        Guid tenantId,
        Guid projectId,
        Guid mappingId,
        RetireMappingRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => RetireCoreAsync(
                tenantId, projectId, mappingId,
                request, context, cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> RetireCoreAsync(
        Guid tenantId,
        Guid projectId,
        Guid mappingId,
        RetireMappingRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageControls,
            "WbsCbsMapping",
            resourceId: mappingId,
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var actor = await currentActor.ResolveAsync(
            context.User, tenantId, cancellationToken);

        if (actor is null || actor.BusinessPartyId.HasValue)
        {
            return Results.StatusCode(403);
        }

        if (!ValidReason(request.ChangeReason) ||
            request.ExpectedVersion < 1 ||
            request.ExpectedVersion == int.MaxValue)
        {
            return Results.BadRequest(new
            {
                code = "INVALID_MAPPING_INPUT"
            });
        }

        var mapping = await database.WbsCbsMappings
            .SingleOrDefaultAsync(
                item =>
                    item.Id == mappingId &&
                    item.TenantId == tenantId &&
                    item.ProjectId == projectId,
                cancellationToken);

        if (mapping is null)
        {
            return Results.NotFound();
        }

        if (!mapping.IsActive)
        {
            return Results.Conflict(new
            {
                code = "MAPPING_ALREADY_RETIRED"
            });
        }

        if (mapping.Version != request.ExpectedVersion)
        {
            return Results.Conflict(new
            {
                code = "STALE_MAPPING_VERSION"
            });
        }

        var now = DateTimeOffset.UtcNow;

        if (now <= mapping.EffectiveFromUtc)
        {
            return Results.Conflict(new
            {
                code = "INVALID_MAPPING_EFFECTIVE_TIME"
            });
        }

        mapping.IsActive = false;
        mapping.EffectiveToUtc = now;
        mapping.UpdatedAtUtc = now;
        mapping.UpdatedByActorId = actor.Id;
        mapping.Version++;

        RecordChange(
            mapping,
            actor.Id,
            request.ChangeReason,
            "mapping.retire",
            context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Ok(Snapshot(mapping));
    }

    private void RecordChange(
        WbsCbsMapping mapping,
        Guid actorId,
        string reason,
        string action,
        string correlationId)
    {
        revisions.Record(
            mapping.TenantId,
            mapping.ProjectId,
            mapping.Id,
            "WbsCbsMapping",
            mapping.Version,
            Snapshot(mapping),
            actorId,
            reason);

        audit.Record(
            tenantId: mapping.TenantId,
            projectId: mapping.ProjectId,
            packageId: null,
            actorId: actorId,
            action: action,
            resourceType: "WbsCbsMapping",
            resourceId: mapping.Id,
            outcome: "Success",
            reasonCode: "MAPPING_CHANGE_RECORDED",
            correlationId: correlationId);
    }

    private static object Snapshot(
        WbsCbsMapping mapping)
    {
        return new
        {
            mapping.Id,
            mapping.TenantId,
            mapping.ProjectId,
            mapping.WbsNodeId,
            mapping.CbsNodeId,
            mapping.SourceUnitReference,
            mapping.MeasurementReference,
            mapping.IsActive,
            mapping.Version,
            mapping.EffectiveFromUtc,
            mapping.EffectiveToUtc,
            mapping.CreatedByActorId,
            mapping.CreatedAtUtc,
            mapping.UpdatedByActorId,
            mapping.UpdatedAtUtc
        };
    }

    private static bool ValidReason(string? value)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               value.Trim().Length <= 1000;
    }
}