using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using CapitalProjects.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Endpoints;

public static class MappingEndpoints
{
    public static void MapMappingEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup(
            "/api/v1/tenants/{tenantId:guid}/projects/{projectId:guid}/controls/mappings")
            .RequireAuthorization()
            .AddEndpointFilter<RejectionAuditFilter>();

        group.MapGet("", ListAsync);
        group.MapGet("/history", HistoryAsync);
        group.MapPost("", CreateAsync);
        group.MapPost("/{mappingId:guid}/retire", RetireAsync);
    }

    private static async Task<IResult> ListAsync(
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
            "WbsCbsMapping",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var mappings = await database.WbsCbsMappings
            .AsNoTracking()
            .Where(mapping =>
                mapping.TenantId == tenantId &&
                mapping.ProjectId == projectId &&
                mapping.IsActive &&
                mapping.Project.IsActive &&
                mapping.Project.Portfolio.IsActive &&
                mapping.Tenant.IsActive)
            .OrderBy(mapping => mapping.EffectiveFromUtc)
            .ThenBy(mapping => mapping.Id)
            .Select(mapping => new
            {
                mapping.Id,
                mapping.ProjectId,
                mapping.WbsNodeId,
                mapping.CbsNodeId,
                mapping.SourceUnitReference,
                mapping.MeasurementReference,
                mapping.Version,
                mapping.IsActive,
                mapping.EffectiveFromUtc,
                mapping.EffectiveToUtc
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(mappings);
    }

    private static async Task<IResult> HistoryAsync(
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
            PlatformPermissions.ReadHistory,
            "WbsCbsMappingHistory",
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var mappings = await database.WbsCbsMappings
            .AsNoTracking()
            .Where(mapping =>
                mapping.TenantId == tenantId &&
                mapping.ProjectId == projectId &&
                mapping.Project.IsActive &&
                mapping.Project.Portfolio.IsActive &&
                mapping.Tenant.IsActive)
            .OrderBy(mapping => mapping.EffectiveFromUtc)
            .ThenBy(mapping => mapping.Id)
            .Select(mapping => new
            {
                mapping.Id,
                mapping.ProjectId,
                mapping.WbsNodeId,
                mapping.CbsNodeId,
                mapping.SourceUnitReference,
                mapping.MeasurementReference,
                mapping.Version,
                mapping.IsActive,
                mapping.EffectiveFromUtc,
                mapping.EffectiveToUtc,
                mapping.CreatedByActorId,
                mapping.CreatedAtUtc,
                mapping.UpdatedByActorId,
                mapping.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(mappings);
    }

    private static Task<IResult> CreateAsync(
        Guid tenantId,
        Guid projectId,
        MappingManagementService.MappingRequest request,
        HttpContext context,
        MappingManagementService management,
        CancellationToken cancellationToken)
    {
        return management.CreateAsync(
            tenantId,
            projectId,
            request,
            context,
            cancellationToken);
    }

    private static Task<IResult> RetireAsync(
        Guid tenantId,
        Guid projectId,
        Guid mappingId,
        MappingManagementService.RetireMappingRequest request,
        HttpContext context,
        MappingManagementService management,
        CancellationToken cancellationToken)
    {
        return management.RetireAsync(
            tenantId,
            projectId,
            mappingId,
            request,
            context,
            cancellationToken);
    }
}