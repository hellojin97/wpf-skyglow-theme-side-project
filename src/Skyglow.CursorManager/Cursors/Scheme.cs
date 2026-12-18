using Microsoft.Win32;

namespace Skyglow.CursorManager.Cursors;

public enum Source { System, User, BuiltIn, Active }

public sealed class Scheme
{
    public Source Origin { get; }
    public string Name { get; }
    public RegistryValueKind? NameKind { get; }
    public int? SchemeSource { get; }
    public IReadOnlyList<RoleBinding> Roles { get; }
    public string? Error { get; }
    public string Label => Origin == Source.System ? $"Windows  ·  {Name}" : $"사용자  ·  {Name}";

    public Scheme(Source origin, string name, IEnumerable<RoleBinding> roles, string? error = null,
        RegistryValueKind? nameKind = RegistryValueKind.String, int? schemeSource = null)
    {
        var items = roles.ToArray();
        if (!RoleBinding.Keys.SequenceEqual(items.Select(r => r.Key)))
            throw new ArgumentException("커서 역할 또는 순서가 올바르지 않습니다.", nameof(roles));
        Origin = origin;
        Name = name;
        NameKind = nameKind;
        SchemeSource = schemeSource;
        Roles = Array.AsReadOnly(items);
        Error = error ?? items.FirstOrDefault(x => x.Error != null)?.Error;
    }

    public bool SameRoles(Scheme other) => Error == null && other.Error == null &&
        Roles.Zip(other.Roles).All(pair => pair.First.Sha256 is string hash
            ? hash == pair.Second.Sha256
            : string.IsNullOrEmpty(pair.First.Raw) && string.IsNullOrEmpty(pair.Second.Raw));

    public static Scheme Empty(string name = "") => new(Source.Active, name,
        RoleBinding.Keys.Select(key => new RoleBinding(key, null, null)));
}
