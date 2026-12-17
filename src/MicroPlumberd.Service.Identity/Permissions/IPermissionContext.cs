namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>The signed-in user's permissions, one per scope (a circuit, a request): epic 169 README § "The UI: MVVM".</summary>
public interface IPermissionContext
{
    /// <summary>May the signed-in user use <paramref name="permission"/>.</summary>
    Access For(PermissionId permission);
}

/// <summary>The access of a command or read model type.</summary>
public static class PermissionExtensions
{
    /// <summary>May the signed-in user use <typeparamref name="T"/> (a command or a read model).</summary>
    public static Access IsAccessible<T>(this IPermissionContext p) => p.For(PermissionId.Of<T>());
}
