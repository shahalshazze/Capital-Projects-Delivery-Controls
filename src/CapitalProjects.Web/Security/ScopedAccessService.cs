using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Security;

public sealed class ScopedAccessService(
    CapitalProjectsDbContext database)
{
    public async Task<IReadOnlyList<string>> GetEffectiveRolesAsync(
        Actor actor,
        Guid tenantId,
        Guid? projectId,
        Guid? packageId,
        CancellationToken cancellationToken = default,
        Guid? portfolioId = null)
    {
        if (!actor.IsActive ||
            actor.TenantId != tenantId ||
            tenantId == Guid.Empty ||
            projectId == Guid.Empty ||
            packageId == Guid.Empty ||
            portfolioId == Guid.Empty ||
            (portfolioId.HasValue && (projectId.HasValue || packageId.HasValue)) ||
            (packageId.HasValue && !projectId.HasValue))
        {
            return Array.Empty<string>();
        }

        Guid? effectivePortfolioId = portfolioId;

        if (portfolioId.HasValue)
        {
            if (actor.BusinessPartyId.HasValue ||
                !await database.Portfolios.AnyAsync(
                    item => item.Id == portfolioId.Value &&
                        item.TenantId == tenantId && item.IsActive &&
                        item.Tenant.IsActive, cancellationToken))
            {
                return Array.Empty<string>();
            }
        }

        if (projectId.HasValue)
        {
            effectivePortfolioId = await database.Projects
                .Where(project => project.Id == projectId.Value &&
                    project.TenantId == tenantId && project.IsActive &&
                    project.Portfolio.IsActive && project.Tenant.IsActive)
                .Select(project => (Guid?)project.PortfolioId)
                .SingleOrDefaultAsync(cancellationToken);

            if (!effectivePortfolioId.HasValue)
            {
                return Array.Empty<string>();
            }
        }

        if (packageId.HasValue)
        {
            var packageExists = await database.Packages
                .AnyAsync(
                    package =>
                        package.Id == packageId.Value &&
                        package.ProjectId == projectId &&
                        package.TenantId == tenantId &&
                        package.IsActive,
                    cancellationToken);

            if (!packageExists)
            {
                return Array.Empty<string>();
            }
        }

        var now = DateTimeOffset.UtcNow;

        return await database.AccessGrants
            .AsNoTracking()
            .Where(grant =>
                grant.TenantId == tenantId &&
                grant.ActorId == actor.Id &&
                grant.Actor.IsActive &&
                grant.Tenant.IsActive &&
                (grant.Actor.BusinessPartyId == null ||
                 grant.Actor.BusinessParty!.IsActive) &&
                grant.RevokedAtUtc == null &&
                grant.ValidFromUtc <= now &&
                (grant.ValidUntilUtc == null ||
                 grant.ValidUntilUtc > now) &&
                (
                    (grant.ScopeType == "Tenant" &&
                     grant.PortfolioId == null &&
                     grant.ProjectId == null &&
                     grant.PackageId == null &&
                     grant.Actor.BusinessPartyId == null)
                    ||
                    (grant.ScopeType == "Portfolio" &&
                     effectivePortfolioId.HasValue &&
                     grant.PortfolioId == effectivePortfolioId &&
                     grant.ProjectId == null &&
                     grant.PackageId == null &&
                     grant.Actor.BusinessPartyId == null)
                    ||
                    (grant.ScopeType == "Project" &&
                     grant.PortfolioId == null &&
                     projectId.HasValue &&
                     grant.ProjectId == projectId &&
                     grant.PackageId == null)
                    ||
                    (grant.ScopeType == "Package" &&
                     grant.PortfolioId == null &&
                     projectId.HasValue &&
                     packageId.HasValue &&
                     grant.ProjectId == projectId &&
                     grant.PackageId == packageId)
                ))
            .Select(grant => grant.RoleCode)
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}