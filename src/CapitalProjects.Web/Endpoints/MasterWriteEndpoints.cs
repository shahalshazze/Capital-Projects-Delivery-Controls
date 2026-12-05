using CapitalProjects.Web.Security;
using CapitalProjects.Web.Services;

namespace CapitalProjects.Web.Endpoints;

public static class MasterWriteEndpoints
{
    public static void MapMasterWriteEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup(
            "/api/v1/tenants/{tenantId:guid}")
            .RequireAuthorization()
            .AddEndpointFilter<RejectionAuditFilter>();

        group.MapPost(
            "/portfolios",
            CreatePortfolioAsync);

        group.MapPost(
            "/parties",
            CreatePartyAsync);

        group.MapPut(
            "/parties/{partyId:guid}",
            UpdatePartyAsync);

        group.MapPost(
            "/projects/{projectId:guid}/packages",
            CreatePackageAsync);

        group.MapPut(
            "/projects/{projectId:guid}/packages/{packageId:guid}",
            UpdatePackageAsync);
    }

    private static Task<IResult> CreatePortfolioAsync(
        Guid tenantId,
        PortfolioManagementService.CreatePortfolioRequest request,
        HttpContext context,
        PortfolioManagementService management,
        CancellationToken cancellationToken)
    {
        return management.CreateAsync(
            tenantId,
            request,
            context,
            cancellationToken);
    }

    private static Task<IResult> CreatePartyAsync(
        Guid tenantId,
        BusinessPartyManagementService.CreatePartyRequest request,
        HttpContext context,
        BusinessPartyManagementService management,
        CancellationToken cancellationToken)
    {
        return management.CreateAsync(
            tenantId,
            request,
            context,
            cancellationToken);
    }

    private static Task<IResult> UpdatePartyAsync(
        Guid tenantId,
        Guid partyId,
        BusinessPartyManagementService.UpdatePartyRequest request,
        HttpContext context,
        BusinessPartyManagementService management,
        CancellationToken cancellationToken)
    {
        return management.UpdateAsync(
            tenantId,
            partyId,
            request,
            context,
            cancellationToken);
    }

    private static Task<IResult> CreatePackageAsync(
        Guid tenantId,
        Guid projectId,
        PackageManagementService.CreatePackageRequest request,
        HttpContext context,
        PackageManagementService management,
        CancellationToken cancellationToken)
    {
        return management.CreateAsync(
            tenantId,
            projectId,
            request,
            context,
            cancellationToken);
    }

    private static Task<IResult> UpdatePackageAsync(
        Guid tenantId,
        Guid projectId,
        Guid packageId,
        PackageManagementService.UpdatePackageRequest request,
        HttpContext context,
        PackageManagementService management,
        CancellationToken cancellationToken)
    {
        return management.UpdateAsync(
            tenantId,
            projectId,
            packageId,
            request,
            context,
            cancellationToken);
    }
}