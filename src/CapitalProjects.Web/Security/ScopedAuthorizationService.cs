using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace CapitalProjects.Web.Security;

public sealed class ScopedAuthorizationService(
    IAuthorizationService authorizationService)
{
    public async Task<bool> IsAuthorizedAsync(
        ClaimsPrincipal principal,
        Guid tenantId,
        string permission,
        Guid? projectId = null,
        Guid? packageId = null,
        Guid? portfolioId = null)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            tenantId == Guid.Empty ||
            string.IsNullOrWhiteSpace(permission) ||
            projectId == Guid.Empty ||
            packageId == Guid.Empty ||
            portfolioId == Guid.Empty ||
            (portfolioId.HasValue && (projectId.HasValue || packageId.HasValue)) ||
            (packageId.HasValue && !projectId.HasValue))
        {
            return false;
        }

        var scope = new AuthorizationScope(
            tenantId,
            projectId,
            packageId,
            portfolioId);

        var requirement =
            new ScopedPermissionRequirement(permission);

        var result = await authorizationService.AuthorizeAsync(
            principal,
            scope,
            new[] { requirement });

        return result.Succeeded;
    }
}