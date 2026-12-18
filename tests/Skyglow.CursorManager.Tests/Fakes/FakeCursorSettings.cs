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
    public bool BlockRemoval { get; set; }
    public Action? AfterRegister { get; set; }
    public Action<int>? BeforeRead { get; set; }
    private int reads;
    public CursorState Read()
    {
        reads++;
        BeforeRead?.Invoke(reads);
        return FailAt == "Read" ? throw new IOException("조회 실패") : State;
    }
    private void Attempt(string key)
    {
        Writes++;
        if (FailAt == key) throw new IOException(key);
    }

    public void ExternalChange(string key, string? raw)
    {
        var active = new Scheme(Source.Active, State.Active.Name, State.Active.Roles.Select(r =>
            r.Key == key ? new RoleBinding(key, raw == null ? null : RegistryValueKind.String, raw) : r),nameKind:State.Active.NameKind,schemeSource:State.Active.SchemeSource);
        State = State with { Active = active };
    }

    public void Register(Scheme scheme)
    {
        Attempt("Register");
        if (State.Registered.Any(s => s.Name.Equals(scheme.Name,StringComparison.OrdinalIgnoreCase)))
            throw new IOException("이름 충돌");
        State = State with { Registered = [..State.Registered, scheme] };
        AfterRegister?.Invoke();
        if (FailAt == "AfterRegister") throw new IOException("등록 후 실패");
    }

    public void RemoveIfUnchanged(Scheme expected)
    {
        Attempt("Remove");
        if (BlockRemoval || !State.Registered.Contains(expected)) throw new IOException("복구 실패");
        State = State with { Registered = State.Registered.Where(s => s != expected).ToArray() };
    }

    public void Change(string role, string? raw)
    {
        Attempt(role);
        ExternalChange(role, raw);
    }

    public int Reloads { get; private set; }
    public RoleBinding ReadActiveValue(string key) => Operations.ApplyScheme.Value(Read().Active,key);
    public Action<string>? AfterChange { get; set; }

    public void Replace(RoleBinding expected, RoleBinding next)
    {
        Attempt(next.Key);
        var active = State.Active;
        if (next.Key == "Name")
        {
            if (active.NameKind != expected.Kind || active.Name != (expected.Raw ?? "")) throw new IOException();
            State = State with { Active = new Scheme(Source.Active,next.Raw ?? "",active.Roles,
                nameKind:next.Kind,schemeSource:active.SchemeSource) };
        }
        else if (next.Key == "Scheme Source")
        {
            if (active.SchemeSource?.ToString() != expected.Raw) throw new IOException();
            State = State with { Active = new Scheme(Source.Active,active.Name,active.Roles,
                nameKind:active.NameKind,schemeSource:next.Raw == null ? null : int.Parse(next.Raw)) };
        }
        else
        {
            if (!active.Roles.Contains(expected)) throw new IOException();
            State = State with { Active = new Scheme(Source.Active,active.Name,
                active.Roles.Select(r => r.Key == next.Key ? next : r),nameKind:active.NameKind,schemeSource:active.SchemeSource) };
        }
        AfterChange?.Invoke(next.Key);
    }

    public Action? AfterReload { get; set; }
    public List<RoleBinding?> PersonTargets { get; } = [];
    public void Reload(RoleBinding? person)
    {
        PersonTargets.Add(person);
        Attempt("Reload");
        Reloads++;
        AfterReload?.Invoke();
    }
}
