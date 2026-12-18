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

// Only approved operations inside the application can request active writes.
internal interface ICursorChanges : ICursorRegistration
{
    RoleBinding ReadActiveValue(string key);
    void Replace(RoleBinding expected, RoleBinding next);
    void Reload(RoleBinding? person);
}
