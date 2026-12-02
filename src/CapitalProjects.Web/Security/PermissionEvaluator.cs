namespace CapitalProjects.Web.Security;

public sealed class PermissionEvaluator(
    IConfiguration configuration)
{
    public bool IsAllowed(
        IReadOnlyList<string> effectiveRoles,
        string permission)
    {
        if (effectiveRoles.Count == 0 ||
            string.IsNullOrWhiteSpace(permission))
        {
            return false;
        }

        foreach (var role in effectiveRoles)
        {
            if (string.IsNullOrWhiteSpace(role))
            {
                continue;
            }

            var permissions = configuration
                .GetSection("Authorization:RolePermissions")
                .GetSection(role)
                .Get<string[]>();

            if (permissions is not null &&
                permissions.Contains(
                    permission,
                    StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}