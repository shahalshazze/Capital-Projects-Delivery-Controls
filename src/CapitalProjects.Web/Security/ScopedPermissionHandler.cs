using Microsoft.AspNetCore.Authorization;

namespace CapitalProjects.Web.Security;

public sealed class ScopedPermissionHandler(
    CurrentActorService currentActorService,
    ScopedAccessService scopedAccessService,
    PermissionEvaluator permissionEvaluator)
    : AuthorizationHandler<
        ScopedPermissionRequirement,
        AuthorizationScope>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ScopedPermissionRequirement requirement,
        AuthorizationScope resource)
    {
        var actor = await currentActorService.ResolveAsync(
            context.User,
            resource.TenantId);

        if (actor is null)
        {
            context.Fail();
            return;
        }

        var effectiveRoles =
            await scopedAccessService.GetEffectiveRolesAsync(
                actor,
                resource.TenantId,
                resource.ProjectId,
                resource.PackageId,
                portfolioId: resource.PortfolioId);

        if (!permissionEvaluator.IsAllowed(
                effectiveRoles,
                requirement.Permission))
        {
            context.Fail();
            return;
        }

        context.Succeed(requirement);
    }
}