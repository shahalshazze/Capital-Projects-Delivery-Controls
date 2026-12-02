using CapitalProjects.Web.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CapitalProjects.Web.Services;

public sealed class HierarchyValidationService(
    CapitalProjectsDbContext database)
{
    public async Task<string?> ValidateWbsParentAsync(
        Guid tenantId,
        Guid projectId,
        Guid nodeId,
        Guid? parentId,
        CancellationToken cancellationToken = default)
    {
        var nodes = await database.WbsNodes
            .AsNoTracking()
            .Where(node =>
                node.TenantId == tenantId &&
                node.ProjectId == projectId)
            .Select(node => new HierarchyNode(
                node.Id,
                node.ParentId,
                node.IsActive))
            .ToListAsync(cancellationToken);

        return ValidateParent(nodes, nodeId, parentId);
    }

    public async Task<string?> ValidateCbsParentAsync(
        Guid tenantId,
        Guid projectId,
        Guid nodeId,
        Guid? parentId,
        CancellationToken cancellationToken = default)
    {
        var nodes = await database.CbsNodes
            .AsNoTracking()
            .Where(node =>
                node.TenantId == tenantId &&
                node.ProjectId == projectId)
            .Select(node => new HierarchyNode(
                node.Id,
                node.ParentId,
                node.IsActive))
            .ToListAsync(cancellationToken);

        return ValidateParent(nodes, nodeId, parentId);
    }

    private static string? ValidateParent(
        IReadOnlyList<HierarchyNode> nodes,
        Guid nodeId,
        Guid? parentId)
    {
        if (nodeId == Guid.Empty)
        {
            return "INVALID_NODE_ID";
        }

        if (parentId is null)
        {
            return null;
        }

        if (parentId == Guid.Empty)
        {
            return "INVALID_PARENT_ID";
        }

        if (parentId == nodeId)
        {
            return "SELF_PARENT_NOT_ALLOWED";
        }

        var lookup = nodes.ToDictionary(
            node => node.Id);

        var visited = new HashSet<Guid>
        {
            nodeId
        };

        var currentId = parentId;

        while (currentId.HasValue)
        {
            if (!visited.Add(currentId.Value))
            {
                return "HIERARCHY_CYCLE_DETECTED";
            }

            if (!lookup.TryGetValue(
                    currentId.Value,
                    out var currentNode))
            {
                return "INVALID_PARENT_SCOPE";
            }

            if (!currentNode.IsActive)
            {
                return "INACTIVE_PARENT_NODE";
            }

            currentId = currentNode.ParentId;
        }

        return null;
    }

    private sealed record HierarchyNode(
        Guid Id,
        Guid? ParentId,
        bool IsActive);
}