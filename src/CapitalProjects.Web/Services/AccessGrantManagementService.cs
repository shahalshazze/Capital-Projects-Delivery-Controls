using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Services;

public sealed class AccessGrantManagementService(
    CapitalProjectsDbContext database,
    AuthorizationGate gate,
    CurrentActorService currentActor,
    ScopedAccessService scopedAccess,
    GrantDelegationPolicy delegation,
    TransactionService transactions,
    RevisionService revisions,
    AuditService audit)
{
    public sealed record CreateGrantRequest(
        Guid ActorId,
        string ScopeType,
        Guid? ProjectId,
        Guid? PackageId,
        string RoleCode,
        DateTimeOffset? ValidUntilUtc,
        string ChangeReason,
        Guid? PortfolioId = null);

    public sealed record RevokeGrantRequest(
        int ExpectedVersion,
        string RevocationReason);

    public Task<IResult> CreateAsync(
        Guid tenantId,
        CreateGrantRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => CreateCoreAsync(
                tenantId,
                request,
                context,
                cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> CreateCoreAsync(
        Guid tenantId,
        CreateGrantRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var validScope = request.ScopeType switch
        {
            "Tenant" =>
                request.PortfolioId is null &&
                request.ProjectId is null &&
                request.PackageId is null,

            "Portfolio" =>
                request.PortfolioId.HasValue &&
                request.PortfolioId != Guid.Empty &&
                request.ProjectId is null &&
                request.PackageId is null,

            "Project" =>
                request.PortfolioId is null &&
                request.ProjectId.HasValue &&
                request.ProjectId != Guid.Empty &&
                request.PackageId is null,

            "Package" =>
                request.PortfolioId is null &&
                request.ProjectId.HasValue &&
                request.ProjectId != Guid.Empty &&
                request.PackageId.HasValue &&
                request.PackageId != Guid.Empty,

            _ => false
        };

        if (!validScope ||
            request.ActorId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.RoleCode) ||
            request.RoleCode.Length > 64 ||
            string.IsNullOrWhiteSpace(request.ChangeReason) ||
            request.ChangeReason.Trim().Length > 1000)
        {
            return Results.BadRequest(new
            {
                code = "INVALID_GRANT_INPUT"
            });
        }

        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageAccessGrants,
            "AccessGrant",
            projectId: request.ProjectId,
            packageId: request.PackageId,
            cancellationToken: cancellationToken,
            portfolioId: request.PortfolioId);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        if (actor is null ||
            actor.BusinessPartyId.HasValue ||
            actor.Id == request.ActorId)
        {
            return Results.StatusCode(403);
        }

        var target = await database.Actors
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item =>
                    item.Id == request.ActorId &&
                    item.TenantId == tenantId &&
                    item.IsActive &&
                    item.Tenant.IsActive &&
                    (item.BusinessPartyId == null ||
                     item.BusinessParty!.IsActive),
                cancellationToken);

        if (target is null)
        {
            return Results.StatusCode(403);
        }

        var roles = await scopedAccess
            .GetEffectiveRolesAsync(
                actor,
                tenantId,
                request.ProjectId,
                request.PackageId,
                cancellationToken,
                portfolioId: request.PortfolioId);

        if (!delegation.CanDelegate(
                roles,
                request.RoleCode,
                request.ScopeType,
                target.BusinessPartyId.HasValue))
        {
            return Results.StatusCode(403);
        }

        var now = DateTimeOffset.UtcNow;

        var validUntil =
            request.ValidUntilUtc?.ToUniversalTime();

        if (validUntil.HasValue &&
            validUntil.Value <= now)
        {
            return Results.BadRequest(new
            {
                code = "INVALID_GRANT_EXPIRY"
            });
        }

        var duplicate = await database.AccessGrants
            .AnyAsync(
                grant =>
                    grant.TenantId == tenantId &&
                    grant.ActorId == request.ActorId &&
                    grant.ScopeType == request.ScopeType &&
                    grant.PortfolioId == request.PortfolioId &&
                    grant.ProjectId == request.ProjectId &&
                    grant.PackageId == request.PackageId &&
                    grant.RoleCode == request.RoleCode &&
                    grant.RevokedAtUtc == null &&
                    (grant.ValidUntilUtc == null ||
                     grant.ValidUntilUtc > now),
                cancellationToken);

        if (duplicate)
        {
            return Results.Conflict(new
            {
                code = "ACTIVE_GRANT_EXISTS"
            });
        }

        var grant = new AccessGrant
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ActorId = target.Id,
            ScopeType = request.ScopeType,
            PortfolioId = request.PortfolioId,
            ProjectId = request.ProjectId,
            PackageId = request.PackageId,
            RoleCode = request.RoleCode,
            ValidFromUtc = now,
            ValidUntilUtc = validUntil,
            GrantedByActorId = actor.Id,
            GrantedAtUtc = now,
            Version = 1
        };

        database.AccessGrants.Add(grant);

        var snapshot = Snapshot(grant);

        revisions.Record(
            tenantId,
            grant.ProjectId,
            grant.Id,
            "AccessGrant",
            grant.Version,
            snapshot,
            actor.Id,
            request.ChangeReason);

        var auditRecord = audit.Record(
            tenantId: tenantId,
            projectId: grant.ProjectId,
            packageId: grant.PackageId,
            actorId: actor.Id,
            action: "access.grant",
            resourceType: "AccessGrant",
            resourceId: grant.Id,
            outcome: "Success",
            reasonCode: "ACCESS_GRANT_CREATED",
            correlationId: context.TraceIdentifier);

        if (grant.PortfolioId.HasValue)
        {
            auditRecord.DetailsJson = System.Text.Json.JsonSerializer.Serialize(
                new { grant.ScopeType, grant.PortfolioId, grant.Version });
        }

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Json(
            snapshot,
            statusCode: 201);
    }

    public Task<IResult> RevokeAsync(
        Guid tenantId,
        Guid grantId,
        RevokeGrantRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => RevokeCoreAsync(
                tenantId,
                grantId,
                request,
                context,
                cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> RevokeCoreAsync(
        Guid tenantId,
        Guid grantId,
        RevokeGrantRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        if (actor is null ||
            actor.BusinessPartyId.HasValue)
        {
            return Results.StatusCode(403);
        }

        if (grantId == Guid.Empty ||
            request.ExpectedVersion < 1 ||
            request.ExpectedVersion == int.MaxValue ||
            string.IsNullOrWhiteSpace(
                request.RevocationReason) ||
            request.RevocationReason.Trim().Length > 1000)
        {
            return Results.BadRequest(new
            {
                code = "INVALID_REVOCATION_INPUT"
            });
        }

        var grant = await database.AccessGrants
            .SingleOrDefaultAsync(
                item =>
                    item.Id == grantId &&
                    item.TenantId == tenantId,
                cancellationToken);

        if (grant is null)
        {
            return Results.StatusCode(403);
        }

        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageAccessGrants,
            "AccessGrant",
            resourceId: grant.Id,
            projectId: grant.ProjectId,
            packageId: grant.PackageId,
            cancellationToken: cancellationToken,
            portfolioId: grant.PortfolioId);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var target = await database.Actors
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item =>
                    item.Id == grant.ActorId &&
                    item.TenantId == tenantId,
                cancellationToken);

        if (target is null)
        {
            return Results.StatusCode(403);
        }

        var roles = await scopedAccess
            .GetEffectiveRolesAsync(
                actor,
                tenantId,
                grant.ProjectId,
                grant.PackageId,
                cancellationToken,
                portfolioId: grant.PortfolioId);

        if (!delegation.CanDelegate(
                roles,
                grant.RoleCode,
                grant.ScopeType,
                target.BusinessPartyId.HasValue))
        {
            return Results.StatusCode(403);
        }

        if (grant.RevokedAtUtc.HasValue)
        {
            return Results.Conflict(new
            {
                code = "GRANT_ALREADY_REVOKED"
            });
        }

        if (grant.Version != request.ExpectedVersion)
        {
            return Results.Conflict(new
            {
                code = "STALE_GRANT_VERSION"
            });
        }

        var now = DateTimeOffset.UtcNow;

        if (now < grant.GrantedAtUtc)
        {
            return Results.Conflict(new
            {
                code = "INVALID_REVOCATION_TIME"
            });
        }

        grant.RevokedAtUtc = now;
        grant.RevokedByActorId = actor.Id;
        grant.RevocationReason =
            request.RevocationReason.Trim();

        grant.Version++;

        var snapshot = Snapshot(grant);

        revisions.Record(
            tenantId,
            grant.ProjectId,
            grant.Id,
            "AccessGrant",
            grant.Version,
            snapshot,
            actor.Id,
            request.RevocationReason);

        var auditRecord = audit.Record(
            tenantId: tenantId,
            projectId: grant.ProjectId,
            packageId: grant.PackageId,
            actorId: actor.Id,
            action: "access.revoke",
            resourceType: "AccessGrant",
            resourceId: grant.Id,
            outcome: "Success",
            reasonCode: "ACCESS_GRANT_REVOKED",
            correlationId: context.TraceIdentifier);

        if (grant.PortfolioId.HasValue)
        {
            auditRecord.DetailsJson = System.Text.Json.JsonSerializer.Serialize(
                new { grant.ScopeType, grant.PortfolioId, grant.Version });
        }

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Ok(snapshot);
    }

    private static object Snapshot(AccessGrant grant)
    {
        return new
        {
            grant.Id,
            grant.TenantId,
            grant.ActorId,
            grant.ScopeType,
            grant.PortfolioId,
            grant.ProjectId,
            grant.PackageId,
            grant.RoleCode,
            grant.ValidFromUtc,
            grant.ValidUntilUtc,
            grant.GrantedByActorId,
            grant.GrantedAtUtc,
            grant.RevokedByActorId,
            grant.RevokedAtUtc,
            grant.RevocationReason,
            grant.Version
        };
    }
}