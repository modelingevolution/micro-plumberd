# MicroPlumberd.Services.Identity.Blazor

Blazor components for user and role management with MicroPlumberd.Services.Identity.

## Installation

```bash
dotnet add package MicroPlumberd.Services.Identity.Blazor
```

## Components

### UsersList

A row per user, a column per role, a tick per membership: a tick sends `AddUserToRole`, an untick
`RemoveUserFromRole`, to the user. A tick is disabled when the signed-in user may not send its command.

```csharp
builder.Services.AddUsersList();
```

```razor
@using MicroPlumberd.Services.Identity.Blazor.Components.Users
@inject UsersListVm Vm

<UsersList Vm="Vm" />
```

### RolesList

Displays all roles with options to add, edit, and delete roles, and a link to each role's permissions.

```csharp
builder.Services.AddRolesList();
```

```razor
@using MicroPlumberd.Services.Identity.Blazor.Components.Roles
@inject RolesListVm Vm

<RolesList Vm="Vm" />
```

## Requirements

- MicroPlumberd.Services.Identity configured in your application
- ASP.NET Core Identity with UserManager and RoleManager registered
