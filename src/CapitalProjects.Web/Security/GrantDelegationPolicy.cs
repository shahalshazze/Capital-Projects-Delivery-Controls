namespace CapitalProjects.Web.Security;

public sealed class GrantDelegationPolicy(
    IConfiguration configuration,
    PermissionEvaluator permissions)
{
    public bool CanDelegate(
        IReadOnlyList<string> effectiveRoles,
        string targetRole,
        string scopeType,
        bool targetIsExternal)
    {
        if (effectiveRoles.Count == 0 ||
            string.IsNullOrWhiteSpace(targetRole) ||
            targetRole.Length > 64 ||
            scopeType is not ("Tenant" or "Portfolio" or "Project" or "Package"))
        {
            return false;
        }

        if (targetIsExternal && (scopeType is "Tenant" or "Portfolio"))
        {
            return false;
        }

        var targetPermissions = configuration
            .GetSection("Authorization:RolePermissions")
            .GetSection(targetRole)
            .Get<string[]>();

        if (targetPermissions is null ||
            targetPermissions.Length == 0)
        {
            return false;
        }

        var actorType = targetIsExternal
            ? "External"
            : "Internal";

        foreach (var role in effectiveRoles)
        {
            if (!permissions.IsAllowed(
                    new[] { role },
                    PlatformPermissions.ManageAccessGrants))
            {
                continue;
            }

            var delegableRoles = configuration
                .GetSection("Authorization:GrantDelegation")
                .GetSection(role)
                .GetSection(scopeType)
                .GetSection(actorType)
                .Get<string[]>();

            if (delegableRoles is not null &&
                delegableRoles.Contains(
                    targetRole,
                    StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}