using Skyglow.CursorManager.Cursors;

namespace Skyglow.CursorManager.Windows;

public sealed record CursorState(Scheme Active, IReadOnlyList<Scheme> Registered, string? Warning = null);

public interface ICursorSettings
{
    CursorState Read();
}

// Only the test double implements this interface during the read-only milestone.
public interface ICursorChanges
{
    void Register(Scheme scheme);
    void RemoveIfUnchanged(Scheme expected);
    void Replace(RoleBinding expected, RoleBinding next);
    void Reload();
}
