using System.Reflection;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// The app whose permissions are managed: its assembly holds the embedded <c>permissions.yaml</c> and
/// <c>Permissions.resx</c>; its name is the id of the app's permission-tree stream.
/// </summary>
public sealed class PermissionTreeSource(Assembly appAssembly)
{
    /// <summary>The app assembly's name: the stream <c>PermissionTree-{Name}</c> holds its tree.</summary>
    public string Name { get; } = appAssembly.GetName().Name!;

    /// <summary>The app's assembly.</summary>
    public Assembly Assembly => appAssembly;

    /// <summary>Opens the embedded <c>permissions.yaml</c> of the app.</summary>
    public TextReader OpenPermissionsYaml()
    {
        var resource = appAssembly.GetManifestResourceNames().Single(n => n.EndsWith("permissions.yaml", StringComparison.Ordinal));
        return new StreamReader(appAssembly.GetManifestResourceStream(resource)!);
    }
}
