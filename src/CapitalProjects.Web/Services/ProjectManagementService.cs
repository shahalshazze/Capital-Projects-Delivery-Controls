using CapitalProjects.Web.Domain;
using CapitalProjects.Web.Persistence;
using CapitalProjects.Web.Security;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CapitalProjects.Web.Services;

public sealed class ProjectManagementService(
    CapitalProjectsDbContext database,
    CurrentActorService currentActor,
    AuthorizationGate gate,
    RevisionService revisions,
    AuditService audit,
    TransactionService transactions)
{
    public sealed record CreateProjectRequest(
        Guid PortfolioId,
        string Code,
        string Name,
        string ChangeReason);

    public sealed record UpdateProjectRequest(
        string Name,
        int ExpectedVersion,
        string ChangeReason);

    public Task<IResult> CreateAsync(
        Guid tenantId,
        CreateProjectRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => CreateCoreAsync(tenantId, request, context, cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> CreateCoreAsync(
        Guid tenantId,
        CreateProjectRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageProject,
            "Project",
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        if (request.PortfolioId == Guid.Empty ||
            !IsValidText(request.Code, 64) ||
            !IsValidText(request.Name, 200) ||
            !IsValidText(request.ChangeReason, 1000))
        {
            return Results.BadRequest(new
            {
                code = "INVALID_PROJECT_INPUT"
            });
        }

        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        if (actor is null)
        {
            return Results.StatusCode(403);
        }

        var portfolioExists = await database.Portfolios
            .AnyAsync(
                portfolio =>
                    portfolio.Id == request.PortfolioId &&
                    portfolio.TenantId == tenantId &&
                    portfolio.IsActive &&
                    portfolio.Tenant.IsActive,
                cancellationToken);

        if (!portfolioExists)
        {
            return Results.NotFound();
        }

        var code = request.Code.Trim();

        var duplicate = await database.Projects
            .AnyAsync(
                project =>
                    project.TenantId == tenantId &&
                    project.Code == code,
                cancellationToken);

        if (duplicate)
        {
            return Results.Conflict(new
            {
                code = "PROJECT_CODE_EXISTS"
            });
        }

        var project = new Project
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PortfolioId = request.PortfolioId,
            Code = code,
            Name = request.Name.Trim(),
            Version = 1,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        database.Projects.Add(project);

        RecordChange(
            project,
            actor.Id,
            request.ChangeReason,
            "project.create",
            context.TraceIdentifier);

        try
        {
            await database.SaveChangesAsync(
                cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException postgres &&
                  postgres.SqlState == PostgresErrorCodes.UniqueViolation &&
                  postgres.ConstraintName == "IX_Projects_TenantId_Code")
        {
            return Results.Conflict(new
            {
                code = "PROJECT_CODE_EXISTS"
            });
        }

        return Results.Created(
            $"/api/v1/tenants/{tenantId}/projects/{project.Id}",
            Snapshot(project));
    }

    public Task<IResult> UpdateAsync(
        Guid tenantId,
        Guid projectId,
        UpdateProjectRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        return transactions.ExecuteAsync(
            () => UpdateCoreAsync(tenantId, projectId, request, context, cancellationToken),
            cancellationToken);
    }

    private async Task<IResult> UpdateCoreAsync(
        Guid tenantId,
        Guid projectId,
        UpdateProjectRequest request,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var allowed = await gate.CheckAsync(
            context,
            tenantId,
            PlatformPermissions.ManageProject,
            "Project",
            resourceId: projectId,
            projectId: projectId,
            cancellationToken: cancellationToken);

        if (!allowed)
        {
            return Results.StatusCode(403);
        }

        if (!IsValidText(request.Name, 200) ||
            !IsValidText(request.ChangeReason, 1000) ||
            request.ExpectedVersion < 1 ||
            request.ExpectedVersion == int.MaxValue)
        {
            return Results.BadRequest(new
            {
                code = "INVALID_PROJECT_INPUT"
            });
        }

        var actor = await currentActor.ResolveAsync(
            context.User,
            tenantId,
            cancellationToken);

        if (actor is null)
        {
            return Results.StatusCode(403);
        }

        var project = await database.Projects
            .SingleOrDefaultAsync(
                project =>
                    project.Id == projectId &&
                    project.TenantId == tenantId &&
                    project.IsActive &&
                    project.Portfolio.IsActive &&
                    project.Tenant.IsActive,
                cancellationToken);

        if (project is null)
        {
            return Results.NotFound();
        }

        if (project.Version != request.ExpectedVersion)
        {
            return Results.Conflict(new
            {
                code = "STALE_PROJECT_VERSION"
            });
        }

        project.Name = request.Name.Trim();
        project.Version++;
        project.UpdatedAtUtc = DateTimeOffset.UtcNow;

        RecordChange(
            project,
            actor.Id,
            request.ChangeReason,
            "project.update",
            context.TraceIdentifier);

        try
        {
            await database.SaveChangesAsync(
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            database.ChangeTracker.Clear();

            return Results.Conflict(new
            {
                code = "CONCURRENT_PROJECT_CHANGE"
            });
        }

        return Results.Ok(Snapshot(project));
    }

    private void RecordChange(
        Project project,
        Guid actorId,
        string reason,
        string action,
        string correlationId)
    {
        revisions.Record(
            project.TenantId,
            project.Id,
            project.Id,
            "Project",
            project.Version,
            Snapshot(project),
            actorId,
            reason);

        audit.Record(
            tenantId: project.TenantId,
            projectId: project.Id,
            packageId: null,
            actorId: actorId,
            action: action,
            resourceType: "Project",
            resourceId: project.Id,
            outcome: "Success",
            reasonCode: "PROJECT_CHANGE_RECORDED",
            correlationId: correlationId);
    }

    private static object Snapshot(Project project)
    {
        return new
        {
            project.Id,
            project.TenantId,
            project.PortfolioId,
            project.Code,
            project.Name,
            project.Version,
            project.IsActive,
            project.CreatedAtUtc,
            project.UpdatedAtUtc
        };
    }

    private static bool IsValidText(
        string? value,
        int maximumLength)
    {
        return !string.IsNullOrWhiteSpace(value) &&
            value.Trim().Length <= maximumLength;
    }
}
