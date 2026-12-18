using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;

namespace Skyglow.CursorManager.Windows;

public sealed class CursorReader : ICursorSettings
{
    internal const string ActivePath = @"Control Panel\Cursors";
    private const string SystemPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes";
    private const RegistryValueOptions Raw = RegistryValueOptions.DoNotExpandEnvironmentNames;

    public CursorState Read()
    {
        var list = new List<Scheme>();
        var warnings = new List<string>();
        ReadList(Registry.LocalMachine,SystemPath,Source.System,list,warnings);
        ReadList(Registry.CurrentUser,ActivePath + @"\Schemes",Source.User,list,warnings);
        using var active = Registry.CurrentUser.OpenSubKey(ActivePath);
        if (active == null) throw new IOException("현재 설정을 읽을 수 없습니다.");
        var name = ReadValue(active,"Name");
        var source = ReadValue(active,"Scheme Source");
        var current = new Scheme(Source.Active,name.Raw ?? "",RoleBinding.Keys.Select(k => ReadValue(active,k)),
            name.Error ?? source.Error,name.Kind,source.Raw == null ? null : int.Parse(source.Raw,System.Globalization.CultureInfo.InvariantCulture));
        if (current.Error != null) warnings.Add(current.Error);
        return new(current,list,warnings.Count == 0 ? null : string.Join(" / ",warnings.Distinct()));
    }

    internal static RoleBinding ReadValue(RegistryKey key,string field)
    {
        try
        {
            var name = field == "Name" ? "" : field;
            var raw = key.GetValue(name,null,Raw);
            if (raw == null)
            {
                if (key.GetValueNames().Contains(name,StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException();
                return new(field,null,null);
            }
            var kind = key.GetValueKind(name);
            if (field == "Scheme Source" && kind == RegistryValueKind.DWord && raw is int source)
                return new(field,kind,source.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString) ||
                raw is not string value || field == "Scheme Source") throw new InvalidDataException();
            return field == "Name" ? new(field,kind,value) : Bind(field,kind,value);
        }
        catch (Exception e) when (ReadFailure(e))
        {
            return new(field,null,null,Error: $"{field} 조회 실패");
        }
    }

    internal static RoleBinding ReadActiveValue(string field)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ActivePath) ?? throw new IOException("커서 설정 조회 실패");
        return ReadValue(key,field);
    }

    private static void ReadList(RegistryKey hive, string path, Source origin,
        List<Scheme> list, List<string> warnings)
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            if (key == null)
            {
                if (origin == Source.System) warnings.Add("Windows 목록 조회 실패");
                return;
            }
            foreach (var name in key.GetValueNames().Order(StringComparer.CurrentCultureIgnoreCase))
            {
                try
                {
                    if (key.GetValue(name,null,Raw) is not string raw) throw new InvalidDataException();
                    var scheme = ParseScheme(origin,name,key.GetValueKind(name),raw);
                    list.Add(scheme);
                    if (scheme.Error != null) warnings.Add($"{name} · {scheme.Error}");
                }
                catch (Exception e) when (ReadFailure(e))
                {
                    list.Add(new Scheme(origin,name,Scheme.Empty().Roles,"구성표 형식 확인 필요"));
                    warnings.Add($"{name} 조회 실패");
                }
            }
        }
        catch (Exception e) when (ReadFailure(e)) { warnings.Add("구성표 목록 일부 조회 실패"); }
    }

    public static Scheme ParseScheme(Source origin,string name,RegistryValueKind kind,string raw)
    {
        if (kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString))
            throw new InvalidDataException();
        var parts = raw.Split(',');
        // Windows also supplies a display resource after its seventeen path slots.
        bool localized = origin == Source.System && parts.Length == 19 &&
            parts[17].EndsWith(".cpl",StringComparison.OrdinalIgnoreCase) && int.TryParse(parts[18],out _);
        if (parts.Length != 17 && !localized) throw new InvalidDataException();
        return new Scheme(origin,name,RoleBinding.Keys.Select((r,i) => Bind(r,kind,parts[i])));
    }

    private static bool ReadFailure(Exception e) => e is IOException or InvalidDataException
        or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException;

    private static RoleBinding Bind(string role, RegistryValueKind kind, string? raw)
    {
        if (raw == "") return new(role,kind,raw);
        try
        {
            var path = Environment.ExpandEnvironmentVariables(raw ?? "");
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
                new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
                throw new InvalidDataException();
            using var stream = File.OpenRead(path);
            return new(role,kind,raw,Convert.ToHexString(SHA256.HashData(stream)));
        }
        catch (Exception e) when (ReadFailure(e))
        {
            return new(role,kind,raw,Error: $"{role} 파일 확인 불가");
        }
    }
}
