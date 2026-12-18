using Microsoft.Win32;

namespace Skyglow.CursorManager.Storage;

// Registration is add-only. An occupied value never reaches the write stage.
public sealed record RegistrationBackup(Guid Id, string Name, bool Existed,
    RegistryValueKind? Kind, string? Raw, string[] NewFiles);
