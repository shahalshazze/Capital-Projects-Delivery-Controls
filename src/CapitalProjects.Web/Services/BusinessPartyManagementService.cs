using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Services;

public sealed class BusinessPartyManagementService(
    CapitalProjectsDbContext database,
    AuthorizationGate gate,
    CurrentActorService currentActor,
    TransactionService transactions,
    RevisionService revisions,
    AuditService audit)
{
    public sealed record CreatePartyRequest(
        string Code,
        string LegalName,
        string PartyType,
        string ChangeReason);

    public sealed record UpdatePartyRequest(
        string LegalName,
        int ExpectedVersion,
        string ChangeReason);

    public Task<IResult> CreateAsync(
        Guid tenantId,
        CreatePartyRequest request,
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
        CreatePartyRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageBusinessParty,
            "BusinessParty",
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
            !ValidText(request.LegalName, 250) ||
            !ValidText(request.PartyType, 32) ||
            !ValidText(request.ChangeReason, 1000))
        {
            return Results.BadRequest(new
            {
                code = "INVALID_PARTY_INPUT"
            });
        }

        var code = request.Code.Trim();

        var duplicate = await database.BusinessParties
            .AnyAsync(
                party =>
                    party.TenantId == tenantId &&
                    party.Code == code,
                cancellationToken);

        if (duplicate)
        {
            return Results.Conflict(new
            {
                code = "PARTY_CODE_EXISTS"
            });
        }

        var party = new BusinessParty
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Code = code,
            LegalName = request.LegalName.Trim(),
            PartyType = request.PartyType.Trim(),
            IsActive = true,
            Version = 1,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        database.BusinessParties.Add(party);

        RecordChange(
            party,
            actor.Id,
            request.ChangeReason,
            "party.create",
            context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Created(
            $"/api/v1/tenants/{tenantId}/parties/{party.Id}",
            Snapshot(party));
    }

    public Task<IResult> UpdateAsync(
        Guid tenantId,
        Guid partyId,
        UpdatePartyRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => UpdateCoreAsync(
                tenantId,
                partyId,
                request,
                context,
                cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> UpdateCoreAsync(
        Guid tenantId,
        Guid partyId,
        UpdatePartyRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageBusinessParty,
            "BusinessParty",
            resourceId: partyId,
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

        if (partyId == Guid.Empty ||
            !ValidText(request.LegalName, 250) ||
            !ValidText(request.ChangeReason, 1000) ||
            request.ExpectedVersion < 1 ||
            request.ExpectedVersion == int.MaxValue)
        {
            return Results.BadRequest(new
            {
                code = "INVALID_PARTY_INPUT"
            });
        }

        var party = await database.BusinessParties
            .SingleOrDefaultAsync(
                item =>
                    item.Id == partyId &&
                    item.TenantId == tenantId &&
                    item.IsActive &&
                    item.Tenant.IsActive,
                cancellationToken);

        if (party is null)
        {
            return Results.NotFound();
        }

        if (party.Version != request.ExpectedVersion)
        {
            return Results.Conflict(new
            {
                code = "STALE_PARTY_VERSION"
            });
        }

        party.LegalName = request.LegalName.Trim();
        party.Version++;
        party.UpdatedAtUtc = DateTimeOffset.UtcNow;

        RecordChange(
            party,
            actor.Id,
            request.ChangeReason,
            "party.update",
            context.TraceIdentifier);

        await database.SaveChangesAsync(
            cancellationToken);

        return Results.Ok(Snapshot(party));
    }

    private void RecordChange(
        BusinessParty party,
        Guid actorId,
        string reason,
        string action,
        string correlationId)
    {
        revisions.Record(
            party.TenantId,
            null,
            party.Id,
            "BusinessParty",
            party.Version,
            Snapshot(party),
            actorId,
            reason);

        audit.Record(
            tenantId: party.TenantId,
            projectId: null,
            packageId: null,
            actorId: actorId,
            action: action,
            resourceType: "BusinessParty",
            resourceId: party.Id,
            outcome: "Success",
            reasonCode: "PARTY_CHANGE_RECORDED",
            correlationId: correlationId);
    }

    private static object Snapshot(BusinessParty party)
    {
        return new
        {
            party.Id,
            party.TenantId,
            party.Code,
            party.LegalName,
            party.PartyType,
            party.IsActive,
            party.Version,
            party.CreatedAtUtc,
            party.UpdatedAtUtc
        };
    }

    private static bool ValidText(
        string? value,
        int maximumLength)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               value.Trim().Length <= maximumLength;
    }
}