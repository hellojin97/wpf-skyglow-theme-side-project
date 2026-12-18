using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;

namespace Skyglow.CursorManager.Windows;

public sealed class CursorReader : ICursorSettings
{
    private const string ActivePath = @"Control Panel\Cursors";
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
        var roles = RoleBinding.Keys.Select(key =>
        {
            try
            {
                object? value = active.GetValue(key,null,Raw);
                if (value == null) return new RoleBinding(key,null,null);
                return Bind(key,active.GetValueKind(key),value as string);
            }
            catch (Exception e) when (ReadFailure(e))
            {
                return new RoleBinding(key,null,null,Error: $"{key} 조회 실패");
            }
        });
        var current = new Scheme(Source.Active,active.GetValue("",null,Raw) as string ?? "",roles);
        if (current.Error != null) warnings.Add(current.Error);
        return new(current,list,warnings.Count == 0 ? null : string.Join(" / ",warnings.Distinct()));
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
