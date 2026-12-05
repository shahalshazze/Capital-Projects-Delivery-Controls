using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using CapitalProjects.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Endpoints;

public static class ControlsEndpoints
{
    public static void MapControlsEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup(
            "/api/v1/tenants/{tenantId:guid}/projects/{projectId:guid}/controls")
            .RequireAuthorization()
            .AddEndpointFilter<RejectionAuditFilter>();

        group.MapGet("/wbs", ListWbsAsync);
        group.MapGet("/cbs", ListCbsAsync);

        group.MapPost("/wbs", CreateWbsAsync);
        group.MapPost("/cbs", CreateCbsAsync);

        group.MapPut("/wbs/{nodeId:guid}", UpdateWbsAsync);
        group.MapPut("/cbs/{nodeId:guid}", UpdateCbsAsync);
    }

    private static async Task<IResult> ListWbsAsync(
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
            PlatformPermissions.ReadControls,
            "WbsNode",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var nodes = await database.WbsNodes
            .AsNoTracking()
            .Where(node =>
                node.TenantId == tenantId &&
                node.ProjectId == projectId &&
                node.IsActive &&
                node.Project.IsActive &&
                node.Project.Portfolio.IsActive &&
                node.Tenant.IsActive)
            .OrderBy(node => node.Code)
            .Select(node => new
            {
                node.Id,
                node.ProjectId,
                node.ParentId,
                node.Code,
                node.Name,
                node.Description,
                node.Version,
                node.IsActive
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(nodes);
    }

    private static async Task<IResult> ListCbsAsync(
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
            PlatformPermissions.ReadControls,
            "CbsNode",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var nodes = await database.CbsNodes
            .AsNoTracking()
            .Where(node =>
                node.TenantId == tenantId &&
                node.ProjectId == projectId &&
                node.IsActive &&
                node.Project.IsActive &&
                node.Project.Portfolio.IsActive &&
                node.Tenant.IsActive)
            .OrderBy(node => node.Code)
            .Select(node => new
            {
                node.Id,
                node.ProjectId,
                node.ParentId,
                node.Code,
                node.Name,
                node.Description,
                node.Version,
                node.IsActive
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(nodes);
    }

    private static Task<IResult> CreateWbsAsync(
        Guid tenantId,
        Guid projectId,
        ControlsManagementService.NodeRequest request,
        HttpContext context,
        ControlsManagementService management,
        CancellationToken cancellationToken)
    {
        return management.SaveAsync(
            tenantId, projectId, null, true,
            request, context, cancellationToken);
    }

    private static Task<IResult> CreateCbsAsync(
        Guid tenantId,
        Guid projectId,
        ControlsManagementService.NodeRequest request,
        HttpContext context,
        ControlsManagementService management,
        CancellationToken cancellationToken)
    {
        return management.SaveAsync(
            tenantId, projectId, null, false,
            request, context, cancellationToken);
    }

    private static Task<IResult> UpdateWbsAsync(
        Guid tenantId,
        Guid projectId,
        Guid nodeId,
        ControlsManagementService.NodeRequest request,
        HttpContext context,
        ControlsManagementService management,
        CancellationToken cancellationToken)
    {
        return management.SaveAsync(
            tenantId, projectId, nodeId, true,
            request, context, cancellationToken);
    }

    private static Task<IResult> UpdateCbsAsync(
        Guid tenantId,
        Guid projectId,
        Guid nodeId,
        ControlsManagementService.NodeRequest request,
        HttpContext context,
        ControlsManagementService management,
        CancellationToken cancellationToken)
    {
        return management.SaveAsync(
            tenantId, projectId, nodeId, false,
            request, context, cancellationToken);
    }
}