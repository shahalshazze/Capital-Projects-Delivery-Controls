using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Endpoints;

public static class ReferenceEndpoints
{
    public static void MapReferenceEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup(
            "/api/v1/tenants/{tenantId:guid}")
            .RequireAuthorization()
            .AddEndpointFilter<RejectionAuditFilter>();

        group.MapGet("/portfolios", ListPortfoliosAsync);
        group.MapGet("/portfolios/{portfolioId:guid}",
            GetPortfolioAsync);

        group.MapGet("/parties", ListPartiesAsync);
        group.MapGet("/parties/{partyId:guid}",
            GetPartyAsync);
    }

    private static async Task<IResult> ListPortfoliosAsync(
        Guid tenantId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        ScopedAuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var tenantAllowed = await authorization.IsAuthorizedAsync(
            context.User, tenantId, PlatformPermissions.ReadPortfolio);

        var portfolios = await database.Portfolios
            .AsNoTracking()
            .Where(item =>
                item.TenantId == tenantId &&
                item.IsActive &&
                item.Tenant.IsActive)
            .OrderBy(item => item.Code)
            .Select(item => new
            {
                item.Id,
                item.TenantId,
                item.Code,
                item.Name,
                item.IsActive,
                item.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        if (tenantAllowed)
        {
            return Results.Ok(portfolios);
        }

        var permitted = new List<object>();
        foreach (var portfolio in portfolios)
        {
            if (await authorization.IsAuthorizedAsync(
                    context.User, tenantId, PlatformPermissions.ReadPortfolio,
                    portfolioId: portfolio.Id))
            {
                permitted.Add(portfolio);
            }
        }

        if (permitted.Count == 0)
        {
            // Preserve the audited denial for actors without portfolio access.
            await gate.CheckAsync(context, tenantId,
                PlatformPermissions.ReadPortfolio, "PortfolioList",
                cancellationToken: cancellationToken);
            return Results.StatusCode(403);
        }

        return Results.Ok(permitted);
    }

    private static async Task<IResult> GetPortfolioAsync(
        Guid tenantId,
        Guid portfolioId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadPortfolio,
            "Portfolio",
            resourceId: portfolioId,
            cancellationToken: cancellationToken,
            portfolioId: portfolioId);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var portfolio = await database.Portfolios
            .AsNoTracking()
            .Where(item =>
                item.Id == portfolioId &&
                item.TenantId == tenantId &&
                item.IsActive &&
                item.Tenant.IsActive)
            .Select(item => new
            {
                item.Id,
                item.TenantId,
                item.Code,
                item.Name,
                item.IsActive,
                item.CreatedAtUtc
            })
            .SingleOrDefaultAsync(cancellationToken);

        return portfolio is null
            ? Results.NotFound()
            : Results.Ok(portfolio);
    }

    private static async Task<IResult> ListPartiesAsync(
        Guid tenantId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadBusinessParty,
            "BusinessPartyList",
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var parties = await database.BusinessParties
            .AsNoTracking()
            .Where(item =>
                item.TenantId == tenantId &&
                item.IsActive &&
                item.Tenant.IsActive)
            .OrderBy(item => item.Code)
            .Select(item => new
            {
                item.Id,
                item.TenantId,
                item.Code,
                item.LegalName,
                item.PartyType,
                item.IsActive,
                item.Version
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(parties);
    }

    private static async Task<IResult> GetPartyAsync(
        Guid tenantId,
        Guid partyId,
        HttpContext context,
        CapitalProjectsDbContext database,
        AuthorizationGate gate,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ReadBusinessParty,
            "BusinessParty",
            resourceId: partyId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var party = await database.BusinessParties
            .AsNoTracking()
            .Where(item =>
                item.Id == partyId &&
                item.TenantId == tenantId &&
                item.IsActive &&
                item.Tenant.IsActive)
            .Select(item => new
            {
                item.Id,
                item.TenantId,
                item.Code,
                item.LegalName,
                item.PartyType,
                item.IsActive,
                item.Version
            })
            .SingleOrDefaultAsync(cancellationToken);

        return party is null
            ? Results.NotFound()
            : Results.Ok(party);
    }
}