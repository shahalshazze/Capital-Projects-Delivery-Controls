using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Endpoints;

public static class PackageEndpoints
{
    public static void MapPackageEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup(
            "/api/v1/tenants/{tenantId:guid}/projects/{projectId:guid}/packages")
            .RequireAuthorization()
            .AddEndpointFilter<RejectionAuditFilter>();

        group.MapGet("", ListAsync);
        group.MapGet("/{packageId:guid}", GetAsync);
    }

    private static async Task<IResult> ListAsync(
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
            PlatformPermissions.ReadPackage,
            "PackageList",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var packages = await database.Packages
            .AsNoTracking()
            .Where(package =>
                package.TenantId == tenantId &&
                package.ProjectId == projectId &&
                package.IsActive &&
                package.Project.IsActive &&
                package.Project.Portfolio.IsActive &&
                package.Tenant.IsActive)
            .OrderBy(package => package.Code)
            .Select(package => new PackageResponse(
                package.Id,
                package.ProjectId,
                package.Code,
                package.Name,
                package.Version,
                package.IsActive))
            .ToListAsync(cancellationToken);

        return Results.Ok(packages);
    }

    private static async Task<IResult> GetAsync(
        Guid tenantId,
        Guid projectId,
        Guid packageId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadPackage,
            "Package",
            resourceId: packageId,
            projectId: projectId,
            packageId: packageId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var package = await database.Packages
            .AsNoTracking()
            .Where(package =>
                package.Id == packageId &&
                package.TenantId == tenantId &&
                package.ProjectId == projectId &&
                package.IsActive &&
                package.Project.IsActive &&
                package.Project.Portfolio.IsActive &&
                package.Tenant.IsActive)
            .Select(package => new PackageResponse(
                package.Id,
                package.ProjectId,
                package.Code,
                package.Name,
                package.Version,
                package.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

        return package is null
            ? Results.NotFound()
            : Results.Ok(package);
    }

    public sealed record PackageResponse(
        Guid Id,
        Guid ProjectId,
        string Code,
        string Name,
        int Version,
        bool IsActive);
}