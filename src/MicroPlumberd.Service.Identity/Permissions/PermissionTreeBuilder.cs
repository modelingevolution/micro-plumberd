using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Builds the permission tree from the app's discovered types and its <c>permissions.yaml</c>.
/// </summary>
public static class PermissionTreeBuilder
{
    /// <summary>
    /// Every command type is a Write permission, every read model type a Read permission. The file gives the
    /// groups, their order and which permission sits in which group; a discovered permission the file does not
    /// place sits at the root. An event handler marked <see cref="NoPermissionAttribute"/> is no permission; an id the
    /// file places that was not discovered is left out of its group.
    /// </summary>
    public static PermissionTreeDefined Build(IEnumerable<Type> commandTypes, IEnumerable<Type> readModelTypes,
        TextReader permissionsYaml)
    {
        var discovered = commandTypes.Select(t => new PermissionNode { Permission = PermissionId.Of(t), Kind = PermissionKind.Write })
            .Concat(readModelTypes.Where(IsPermission).Select(t => new PermissionNode { Permission = PermissionId.Of(t), Kind = PermissionKind.Read }))
            .ToList();
        var byId = discovered.ToDictionary(x => x.Permission);
        var placed = new HashSet<PermissionId>();

        var file = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build()
            .Deserialize<PermissionsFile>(permissionsYaml);

        PermissionGroupNode ToNode(GroupEntry entry) => new()
        {
            Group = new PermissionGroupId(entry.Id),
            Groups = entry.Groups.Select(ToNode).ToList(),
            Permissions = entry.Permissions
                .Select(id => new PermissionId(id))
                .Where(byId.ContainsKey)
                .Select(id => { placed.Add(id); return byId[id]; })
                .ToList()
        };

        var groups = file.Groups.Select(ToNode).ToList();
        return new PermissionTreeDefined
        {
            Groups = groups,
            Permissions = discovered.Where(x => !placed.Contains(x.Permission)).ToList()
        };
    }

    /// <summary>An event handler is a permission unless it is marked <see cref="NoPermissionAttribute"/> (a processor, a saga).</summary>
    private static bool IsPermission(Type handler) => !handler.IsDefined(typeof(NoPermissionAttribute), inherit: true);

    private sealed class PermissionsFile
    {
        public List<GroupEntry> Groups { get; set; } = new();
    }

    private sealed class GroupEntry
    {
        public string Id { get; set; } = string.Empty;
        public List<GroupEntry> Groups { get; set; } = new();
        public List<string> Permissions { get; set; } = new();
    }
}
