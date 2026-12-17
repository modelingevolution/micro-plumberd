namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>Anything a view can bind to that has an access (epic 169 README § "`Access` and `IAccessible`").</summary>
public interface IAccessible
{
    /// <summary>May the signed-in user use it.</summary>
    Access IsAccessible { get; }
}
