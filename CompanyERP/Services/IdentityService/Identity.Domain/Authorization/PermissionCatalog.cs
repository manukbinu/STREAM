using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Domain.Authorization;

/// <summary>The four levels of the permission tree. A business module has all four; a system module has no sections.</summary>
public enum NodeType
{
    Module = 0,
    Section = 1,
    Menu = 2,
    Page = 3,
}

/// <summary>Whether a direct user permission allows or forbids.</summary>
public enum PermissionEffect
{
    Grant = 0,
    Deny = 1,
}

/// <summary>The one action code the engine itself knows: a grant or denial that covers every action. All other actions are data.</summary>
public static class ActionCodes
{
    public const string All = "all";
}

/// <summary>
/// An action a user can be allowed to perform on a page: view, create, edit and so on. Actions are rows, not an enum, so a new one is
/// data. The built-in <see cref="ActionCodes.All"/> stands for every action. Catalog data, written by the migrator.
/// </summary>
[NotAudited]
public sealed class PermissionAction : AuditableEntity
{
    private PermissionAction()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public int SortOrder { get; private set; }

    public static PermissionAction Create(string code, string name, int sortOrder) => new() { Code = code, Name = name, SortOrder = sortOrder };

    public void Update(string name, int sortOrder)
    {
        Name = name;
        SortOrder = sortOrder;
    }
}

/// <summary>
/// One node of the permission tree: module, section, menu or page. The tree drives both enforcement and navigation. A node is never
/// deleted: when it disappears from its module's manifest it is deactivated, which switches off everything beneath it. Catalog data.
/// </summary>
[NotAudited]
public sealed class PermissionNode : AuditableEntity
{
    private PermissionNode()
    {
    }

    public long? ParentId { get; private set; }

    public NodeType Type { get; private set; }

    /// <summary>The path code, such as <c>administration.basic.companies.company</c>. Unique.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Icon { get; private set; }

    public string? Route { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public static PermissionNode Create(NodeType type, string code, string name, long? parentId, string? icon, string? route, int sortOrder) => new()
    {
        Type = type,
        Code = code,
        Name = name,
        ParentId = parentId,
        Icon = icon,
        Route = route,
        SortOrder = sortOrder,
        IsActive = true,
    };

    public void Update(string name, long? parentId, string? icon, string? route, int sortOrder)
    {
        Name = name;
        ParentId = parentId;
        Icon = icon;
        Route = route;
        SortOrder = sortOrder;
        IsActive = true;
    }

    public void Deactivate() => IsActive = false;
}

/// <summary>
/// A valid pair of a page and an action (the <c>permissions</c> table), with the flat code that endpoints check (<c>administration.basic.companies.company.create</c>)
/// and the permission matrix offers. Catalog data.
/// </summary>
[NotAudited]
public sealed class PermissionEntry : AuditableEntity
{
    private PermissionEntry()
    {
    }

    public long PageNodeId { get; private set; }

    public long ActionId { get; private set; }

    /// <summary>The page's code, a dot, and the action's code. Unique.</summary>
    public string Code { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public static PermissionEntry Create(long pageNodeId, long actionId, string code) => new()
    {
        PageNodeId = pageNodeId,
        ActionId = actionId,
        Code = code,
        IsActive = true,
    };

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;
}
