using Microsoft.AspNetCore.Authorization;

namespace CapitalProjects.Web.Security;

public sealed record ScopedPermissionRequirement(
    string Permission) : IAuthorizationRequirement;

public sealed record AuthorizationScope(
    Guid TenantId,
    Guid? ProjectId = null,
    Guid? PackageId = null,
    Guid? PortfolioId = null);