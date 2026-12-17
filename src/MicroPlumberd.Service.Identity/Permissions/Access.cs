namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>"May this user use this permission" (epic 169 README § "The UI: MVVM").</summary>
public readonly record struct Access(bool IsGranted);
