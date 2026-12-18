using Skyglow.CursorManager.Cursors;

namespace Skyglow.CursorManager.Storage;

// Each non-empty role references its private copy by SHA-256 and original extension.
public sealed record Snapshot(Guid Id, string Owner, DateTimeOffset CreatedUtc, string Name, RoleBinding[] Roles,
    Microsoft.Win32.RegistryValueKind? NameKind, int? SchemeSource);
