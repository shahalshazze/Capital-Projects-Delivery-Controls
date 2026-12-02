using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Services;

public sealed class PackageManagementService(
    CapitalProjectsDbContext database,
    AuthorizationGate gate,
    CurrentActorService currentActor,
    TransactionService transactions,
    RevisionService revisions,
    AuditService audit)
{
    public sealed record CreatePackageRequest(
        string Code,
        string Name,
        string ChangeReason);

    public sealed record UpdatePackageRequest(
        string Name,
        int ExpectedVersion,
        string ChangeReason);

    public Task<IResult> CreateAsync(
        Guid tenantId,
        Guid projectId,
        CreatePackageRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => CreateCoreAsync(
                tenantId,
                projectId,
                request,
                context,
                cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> CreateCoreAsync(
        Guid tenantId,
        Guid projectId,
        CreatePackageRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManagePackage,
            "Package",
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
            !ValidText(request.ChangeReason, 1000))
        {
            return Results.BadRequest(new
            {
                code = "INVALID_PACKAGE_INPUT"
            });
        }

        var code = request.Code.Trim();

        var duplicate = await database.Packages
            .AnyAsync(
                package =>
                    package.TenantId == tenantId &&
                    package.ProjectId == projectId &&
                    package.Code == code,
                cancellationToken);

        if (duplicate)
        {
            return Results.Conflict(new
            {
                code = "PACKAGE_CODE_EXISTS"
            });
        }

        var package = new Package
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ProjectId = projectId,
            Code = code,
            Name = request.Name.Trim(),
            IsActive = true,
            Version = 1,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        database.Packages.Add(package);

        RecordChange(
            package,
            actor.Id,
            request.ChangeReason,
            "package.create",
            context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Created(
            $"/api/v1/tenants/{tenantId}/projects/{projectId}/packages/{package.Id}",
            Snapshot(package));
    }

    public Task<IResult> UpdateAsync(
        Guid tenantId,
        Guid projectId,
        Guid packageId,
        UpdatePackageRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => UpdateCoreAsync(
                tenantId,
                projectId,
                packageId,
                request,
                context,
                cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> UpdateCoreAsync(
        Guid tenantId,
        Guid projectId,
        Guid packageId,
        UpdatePackageRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManagePackage,
            "Package",
            resourceId: packageId,
            projectId: projectId,
            packageId: packageId,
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

        if (packageId == Guid.Empty ||
            !ValidText(request.Name, 200) ||
            !ValidText(request.ChangeReason, 1000) ||
            request.ExpectedVersion < 1 ||
            request.ExpectedVersion == int.MaxValue)
        {
            return Results.BadRequest(new
            {
                code = "INVALID_PACKAGE_INPUT"
            });
        }

        var package = await database.Packages
            .SingleOrDefaultAsync(
                item =>
                    item.Id == packageId &&
                    item.TenantId == tenantId &&
                    item.ProjectId == projectId &&
                    item.IsActive &&
                    item.Project.IsActive &&
                    item.Project.Portfolio.IsActive &&
                    item.Tenant.IsActive,
                cancellationToken);

        if (package is null)
        {
            return Results.NotFound();
        }

        if (package.Version != request.ExpectedVersion)
        {
            return Results.Conflict(new
            {
                code = "STALE_PACKAGE_VERSION"
            });
        }

        package.Name = request.Name.Trim();
        package.Version++;
        package.UpdatedAtUtc = DateTimeOffset.UtcNow;

        RecordChange(
            package,
            actor.Id,
            request.ChangeReason,
            "package.update",
            context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Ok(Snapshot(package));
    }

    private void RecordChange(
        Package package,
        Guid actorId,
        string reason,
        string action,
        string correlationId)
    {
        revisions.Record(
            package.TenantId,
            package.ProjectId,
            package.Id,
            "Package",
            package.Version,
            Snapshot(package),
            actorId,
            reason);

        audit.Record(
            tenantId: package.TenantId,
            projectId: package.ProjectId,
            packageId: package.Id,
            actorId: actorId,
            action: action,
            resourceType: "Package",
            resourceId: package.Id,
            outcome: "Success",
            reasonCode: "PACKAGE_CHANGE_RECORDED",
            correlationId: correlationId);
    }

    private static object Snapshot(Package package)
    {
        return new
        {
            package.Id,
            package.TenantId,
            package.ProjectId,
            package.Code,
            package.Name,
            package.IsActive,
            package.Version,
            package.CreatedAtUtc,
            package.UpdatedAtUtc
        };
    }

    private static bool ValidText(
        string? value,
        int maximumLength)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               value.Trim().Length <= maximumLength;
    }
}