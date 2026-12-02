using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Services;

public sealed class PortfolioManagementService(
    CapitalProjectsDbContext database,
    AuthorizationGate gate,
    CurrentActorService currentActor,
    TransactionService transactions,
    RevisionService revisions,
    AuditService audit)
{
    public sealed record CreatePortfolioRequest(
        string Code,
        string Name,
        string ChangeReason);

    public Task<IResult> CreateAsync(
        Guid tenantId,
        CreatePortfolioRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => CreateCoreAsync(
                tenantId,
                request,
                context,
                cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> CreateCoreAsync(
        Guid tenantId,
        CreatePortfolioRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManagePortfolio,
            "Portfolio",
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        if (actor is null || actor.BusinessPartyId.HasValue)
        {
            return Results.StatusCode(403);
        }

        if (!ValidText(request.Code, 64) ||
            !ValidText(request.Name, 200) ||
            !ValidText(request.ChangeReason, 1000))
        {
            return Results.BadRequest(new
            {
                code = "INVALID_PORTFOLIO_INPUT"
            });
        }

        var code = request.Code.Trim();

        var duplicate = await database.Portfolios
            .AnyAsync(
                portfolio =>
                    portfolio.TenantId == tenantId &&
                    portfolio.Code == code,
                cancellationToken);

        if (duplicate)
        {
            return Results.Conflict(new
            {
                code = "PORTFOLIO_CODE_EXISTS"
            });
        }

        var portfolio = new Portfolio
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Code = code,
            Name = request.Name.Trim(),
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        database.Portfolios.Add(portfolio);

        var snapshot = new
        {
            portfolio.Id,
            portfolio.TenantId,
            portfolio.Code,
            portfolio.Name,
            portfolio.IsActive,
            portfolio.CreatedAtUtc
        };

        revisions.Record(
            tenantId,
            null,
            portfolio.Id,
            "Portfolio",
            1,
            snapshot,
            actor.Id,
            request.ChangeReason);

        audit.Record(
            tenantId: tenantId,
            projectId: null,
            packageId: null,
            actorId: actor.Id,
            action: "portfolio.create",
            resourceType: "Portfolio",
            resourceId: portfolio.Id,
            outcome: "Success",
            reasonCode: "PORTFOLIO_CREATED",
            correlationId: context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Created(
            $"/api/v1/tenants/{tenantId}/portfolios/{portfolio.Id}",
            snapshot);
    }

    private static bool ValidText(
        string? value,
        int maximumLength)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               value.Trim().Length <= maximumLength;
    }
}