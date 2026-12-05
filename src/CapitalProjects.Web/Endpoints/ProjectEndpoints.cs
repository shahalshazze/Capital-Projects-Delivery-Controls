using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using CapitalProjects.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Endpoints;

public static class ProjectEndpoints
{
    public static void MapProjectEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup(
            "/api/v1/tenants/{tenantId:guid}/projects")
            .RequireAuthorization()
            .AddEndpointFilter<RejectionAuditFilter>();

        group.MapGet("", ListAsync);
        group.MapGet("/{projectId:guid}", GetAsync);

        group.MapPost("", CreateAsync);
        group.MapPut("/{projectId:guid}", UpdateAsync);
    }

    private static async Task<IResult> ListAsync(
        Guid tenantId,
        HttpContext context,
        CapitalProjectsDbContext database,
        CurrentActorService currentActor,
        ScopedAuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        if (actor is null)
        {
            return Results.StatusCode(403);
        }

        var projects = await database.Projects
            .AsNoTracking()
            .Where(project =>
                project.TenantId == tenantId &&
                project.IsActive &&
                project.Portfolio.IsActive &&
                project.Tenant.IsActive)
            .OrderBy(project => project.Code)
            .Select(project => new ProjectResponse(
                project.Id,
                project.PortfolioId,
                project.Code,
                project.Name,
                project.Version,
                project.IsActive))
            .ToListAsync(cancellationToken);

        var permitted = new List<ProjectResponse>();

        foreach (var project in projects)
        {
            if (await authorization.IsAuthorizedAsync(
                    context.User,
                    tenantId,
                    PlatformPermissions.ReadProject,
                    project.Id))
            {
                permitted.Add(project);
            }
        }

        return Results.Ok(permitted);
    }

    private static async Task<IResult> GetAsync(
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
            PlatformPermissions.ReadProject,
            "Project",
            resourceId: projectId,
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var project = await database.Projects
            .AsNoTracking()
            .Where(project =>
                project.Id == projectId &&
                project.TenantId == tenantId &&
                project.IsActive &&
                project.Portfolio.IsActive &&
                project.Tenant.IsActive)
            .Select(project => new ProjectResponse(
                project.Id,
                project.PortfolioId,
                project.Code,
                project.Name,
                project.Version,
                project.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

        return project is null
            ? Results.NotFound()
            : Results.Ok(project);
    }

    private static Task<IResult> CreateAsync(
        Guid tenantId,
        ProjectManagementService.CreateProjectRequest request,
        HttpContext context,
        ProjectManagementService management,
        CancellationToken cancellationToken)
    {
        return management.CreateAsync(
            tenantId,
            request,
            context,
            cancellationToken);
    }

    private static Task<IResult> UpdateAsync(
        Guid tenantId,
        Guid projectId,
        ProjectManagementService.UpdateProjectRequest request,
        HttpContext context,
        ProjectManagementService management,
        CancellationToken cancellationToken)
    {
        return management.UpdateAsync(
            tenantId,
            projectId,
            request,
            context,
            cancellationToken);
    }

    public sealed record ProjectResponse(
        Guid Id,
        Guid PortfolioId,
        string Code,
        string Name,
        int Version,
        bool IsActive);
}