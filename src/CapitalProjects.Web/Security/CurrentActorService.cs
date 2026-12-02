using System.Security.Claims;
using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Security;

public sealed class CurrentActorService(
    CapitalProjectsDbContext database)
{
    public async Task<Actor?> ResolveAsync(
        ClaimsPrincipal principal,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            tenantId == Guid.Empty)
        {
            return null;
        }

        var issuer = principal.FindFirst("iss")?.Value;
        var subject = principal.FindFirst("sub")?.Value;

        if (string.IsNullOrWhiteSpace(issuer) ||
            string.IsNullOrWhiteSpace(subject))
        {
            return null;
        }

        return await database.Actors
            .AsNoTracking()
            .SingleOrDefaultAsync(
                actor =>
                    actor.TenantId == tenantId &&
                    actor.IdentityIssuer == issuer &&
                    actor.ExternalSubjectId == subject &&
                    actor.IsActive &&
                    actor.Tenant.IsActive &&
                    (actor.BusinessPartyId == null ||
                     actor.BusinessParty!.IsActive),
                cancellationToken);
    }
}