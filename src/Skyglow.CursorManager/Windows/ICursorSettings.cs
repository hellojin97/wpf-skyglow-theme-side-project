using Skyglow.CursorManager.Cursors;

namespace Skyglow.CursorManager.Windows;

public sealed record CursorState(Scheme Active, IReadOnlyList<Scheme> Registered, string? Warning = null);

public interface ICursorSettings
{
    CursorState Read();
}

public interface ICursorRegistration
{
    void Register(Scheme scheme);
    void RemoveIfUnchanged(Scheme expected);
}

// Active settings remain exclusive to the isolated test double.
public interface ICursorChanges : ICursorRegistration
{
    void Replace(RoleBinding expected, RoleBinding next);
    void Reload();
}
