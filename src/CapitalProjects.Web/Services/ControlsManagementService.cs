using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Services;

public sealed class ControlsManagementService(
    CapitalProjectsDbContext database,
    AuthorizationGate gate,
    CurrentActorService currentActor,
    HierarchyValidationService hierarchy,
    TransactionService transactions,
    RevisionService revisions,
    AuditService audit)
{
    public sealed record NodeRequest(
        string Code,
        string Name,
        string? Description,
        Guid? ParentId,
        int? ExpectedVersion,
        string ChangeReason);

    public Task<IResult> SaveAsync(
        Guid tenantId,
        Guid projectId,
        Guid? nodeId,
        bool isWbs,
        NodeRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => SaveCoreAsync(
                tenantId,
                projectId,
                nodeId,
                isWbs,
                request,
                context,
                cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> SaveCoreAsync(
        Guid tenantId,
        Guid projectId,
        Guid? nodeId,
        bool isWbs,
        NodeRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var entityType = isWbs ? "WbsNode" : "CbsNode";

        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageControls,
            entityType,
            resourceId: nodeId,
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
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

        if (!ValidText(request.Code, 64) ||
            !ValidText(request.Name, 200) ||
            !ValidText(request.ChangeReason, 1000) ||
            request.Description?.Length > 2000 ||
            nodeId == Guid.Empty ||
            (nodeId.HasValue &&
                (request.ExpectedVersion is null ||
                 request.ExpectedVersion < 1 ||
                 request.ExpectedVersion == int.MaxValue)) ||
            (!nodeId.HasValue &&
                request.ExpectedVersion.HasValue))
        {
            return Results.BadRequest(new
            {
                code = "INVALID_CONTROLS_INPUT"
            });
        }

        var id = nodeId ?? Guid.NewGuid();

        var hierarchyError = isWbs
            ? await hierarchy.ValidateWbsParentAsync(
                tenantId, projectId, id,
                request.ParentId, cancellationToken)
            : await hierarchy.ValidateCbsParentAsync(
                tenantId, projectId, id,
                request.ParentId, cancellationToken);

        if (hierarchyError is not null)
        {
            return Results.Conflict(new
            {
                code = hierarchyError
            });
        }

        var code = request.Code.Trim();

        var duplicate = isWbs
            ? await database.WbsNodes.AnyAsync(
                x => x.TenantId == tenantId &&
                     x.ProjectId == projectId &&
                     x.Code == code &&
                     x.Id != id,
                cancellationToken)
            : await database.CbsNodes.AnyAsync(
                x => x.TenantId == tenantId &&
                     x.ProjectId == projectId &&
                     x.Code == code &&
                     x.Id != id,
                cancellationToken);

        if (duplicate)
        {
            return Results.Conflict(new
            {
                code = "CONTROLS_CODE_EXISTS"
            });
        }

        object snapshot;
        int version;

        if (isWbs)
        {
            WbsNode node;

            if (nodeId.HasValue)
            {
                var existing = await database.WbsNodes
                    .SingleOrDefaultAsync(
                        x => x.Id == id &&
                             x.TenantId == tenantId &&
                             x.ProjectId == projectId &&
                             x.IsActive,
                        cancellationToken);

                if (existing is null)
                {
                    return Results.NotFound();
                }

                if (existing.Version != request.ExpectedVersion)
                {
                    return StaleVersion();
                }

                if (existing.Code != code)
                {
                    return Results.Conflict(new
                    {
                        code = "STABLE_CODE_CHANGE_NOT_SUPPORTED"
                    });
                }

                node = existing;
                node.Version++;
                node.UpdatedAtUtc = DateTimeOffset.UtcNow;
            }
            else
            {
                node = new WbsNode
                {
                    Id = id,
                    TenantId = tenantId,
                    ProjectId = projectId,
                    Code = code,
                    Version = 1
                };

                database.WbsNodes.Add(node);
            }

            node.Name = request.Name.Trim();
            node.Description = request.Description?.Trim();
            node.ParentId = request.ParentId;

            version = node.Version;

            snapshot = new
            {
                node.Id,
                node.TenantId,
                node.ProjectId,
                node.ParentId,
                node.Code,
                node.Name,
                node.Description,
                node.Version,
                node.IsActive,
                node.CreatedAtUtc,
                node.UpdatedAtUtc
            };
        }
        else
        {
            CbsNode node;

            if (nodeId.HasValue)
            {
                var existing = await database.CbsNodes
                    .SingleOrDefaultAsync(
                        x => x.Id == id &&
                             x.TenantId == tenantId &&
                             x.ProjectId == projectId &&
                             x.IsActive,
                        cancellationToken);

                if (existing is null)
                {
                    return Results.NotFound();
                }

                if (existing.Version != request.ExpectedVersion)
                {
                    return StaleVersion();
                }

                if (existing.Code != code)
                {
                    return Results.Conflict(new
                    {
                        code = "STABLE_CODE_CHANGE_NOT_SUPPORTED"
                    });
                }

                node = existing;
                node.Version++;
                node.UpdatedAtUtc = DateTimeOffset.UtcNow;
            }
            else
            {
                node = new CbsNode
                {
                    Id = id,
                    TenantId = tenantId,
                    ProjectId = projectId,
                    Code = code,
                    Version = 1
                };

                database.CbsNodes.Add(node);
            }

            node.Name = request.Name.Trim();
            node.Description = request.Description?.Trim();
            node.ParentId = request.ParentId;

            version = node.Version;

            snapshot = new
            {
                node.Id,
                node.TenantId,
                node.ProjectId,
                node.ParentId,
                node.Code,
                node.Name,
                node.Description,
                node.Version,
                node.IsActive,
                node.CreatedAtUtc,
                node.UpdatedAtUtc
            };
        }

        revisions.Record(
            tenantId,
            projectId,
            id,
            entityType,
            version,
            snapshot,
            actor.Id,
            request.ChangeReason);

        audit.Record(
            tenantId: tenantId,
            projectId: projectId,
            packageId: null,
            actorId: actor.Id,
            action: nodeId.HasValue
                ? "controls.update"
                : "controls.create",
            resourceType: entityType,
            resourceId: id,
            outcome: "Success",
            reasonCode: "CONTROLS_CHANGE_RECORDED",
            correlationId: context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        return nodeId.HasValue
            ? Results.Ok(snapshot)
            : Results.Json(snapshot, statusCode: 201);
    }

    private static IResult StaleVersion()
    {
        return Results.Conflict(new
        {
            code = "STALE_CONTROLS_VERSION"
        });
    }

    private static bool ValidText(
        string? value,
        int maximumLength)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               value.Trim().Length <= maximumLength;
    }
}