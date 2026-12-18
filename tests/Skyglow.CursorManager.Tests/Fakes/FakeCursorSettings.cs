using System.IO;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.Tests.Fakes;

public sealed class FakeCursorSettings : ICursorSettings, ICursorChanges
{
    public CursorState State { get; set; } = new(Scheme.Empty(), []);
    public string? FailAt { get; set; }
    public int Writes { get; private set; }
    public CursorState Read() => FailAt == "Read" ? throw new IOException("조회 실패") : State;
    private void Attempt(string key)
    {
        Writes++;
        if (FailAt == key) throw new IOException(key);
    }

    public void ExternalChange(string key, string? raw)
    {
        var active = new Scheme(Source.Active, State.Active.Name, State.Active.Roles.Select(r =>
            r.Key == key ? new RoleBinding(key, raw == null ? null : RegistryValueKind.String, raw) : r));
        State = State with { Active = active };
    }

    public void Register(Scheme scheme)
    {
        Attempt("Register");
        State = State with { Registered = [..State.Registered, scheme] };
    }

    public void Change(string role, string? raw)
    {
        Attempt(role);
        ExternalChange(role, raw);
    }

    public void Reload() => Attempt("Reload");
}
