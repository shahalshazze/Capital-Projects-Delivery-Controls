using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using CapitalProjects.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Endpoints;

public static class AccessGrantEndpoints
{
    public static void MapAccessGrantEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup(
            "/api/v1/tenants/{tenantId:guid}/access-grants")
            .RequireAuthorization()
            .AddEndpointFilter<RejectionAuditFilter>();

        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync);
        group.MapPost("/{grantId:guid}/revoke", RevokeAsync);
    }

    private static async Task<IResult> ListAsync(
        Guid tenantId,
        Guid? projectId,
        Guid? packageId,
        Guid? portfolioId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadAccessGrants,
            "AccessGrantList",
            projectId: projectId,
            packageId: packageId,
            cancellationToken: cancellationToken,
            portfolioId: portfolioId);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var grants = await database.AccessGrants
            .AsNoTracking()
            .Where(grant =>
                grant.TenantId == tenantId &&
                (!portfolioId.HasValue || grant.PortfolioId == portfolioId) &&
                (!projectId.HasValue ||
                 grant.ProjectId == projectId) &&
                (!packageId.HasValue ||
                 grant.PackageId == packageId))
            .OrderByDescending(grant => grant.GrantedAtUtc)
            .ThenBy(grant => grant.Id)
            .Select(grant => new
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
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(grants);
    }

    private static Task<IResult> CreateAsync(
        Guid tenantId,
        AccessGrantManagementService.CreateGrantRequest request,
        HttpContext context,
        AccessGrantManagementService management,
        CancellationToken cancellationToken)
    {
        return management.CreateAsync(
            tenantId,
            request,
            context,
            cancellationToken);
    }

    private static Task<IResult> RevokeAsync(
        Guid tenantId,
        Guid grantId,
        AccessGrantManagementService.RevokeGrantRequest request,
        HttpContext context,
        AccessGrantManagementService management,
        CancellationToken cancellationToken)
    {
        return management.RevokeAsync(
            tenantId,
            grantId,
            request,
            context,
            cancellationToken);
    }
}