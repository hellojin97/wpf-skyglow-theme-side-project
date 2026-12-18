using Microsoft.Win32;

namespace Skyglow.CursorManager.Cursors;

public sealed record RoleBinding(string Key, RegistryValueKind? Kind, string? Raw,
    string? Sha256 = null, string? Error = null)
{
    public bool? Exists => Kind.HasValue ? true : Error is null ? false : null;

    public static IReadOnlyList<string> Keys { get; } = Array.AsReadOnly(new[]
    {
        "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No",
        "SizeNS", "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person"
    });
}
