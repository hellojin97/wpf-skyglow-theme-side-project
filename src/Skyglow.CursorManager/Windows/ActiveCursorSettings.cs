using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Windows;

internal sealed class ActiveCursorSettings : ICursorSettings, ICursorChanges
{
    private readonly SchemeRegistration registration = new();
    public CursorState Read() => registration.Read();
    public void Register(Scheme scheme) => registration.Register(scheme);
    public void RemoveIfUnchanged(Scheme expected) => registration.RemoveIfUnchanged(expected);

    internal static object? Encode(RoleBinding value)
    {
        if (value.Error != null || value.Key is not ("Name" or "Scheme Source") && !RoleBinding.Keys.Contains(value.Key))
            throw new InvalidDataException("커서 설정 항목 오류");
        if (value.Kind == null && value.Raw == null) return null;
        if (value.Key == "Scheme Source")
        {
            if (value.Kind == RegistryValueKind.DWord &&
                int.TryParse(value.Raw,NumberStyles.Integer,CultureInfo.InvariantCulture,out var source)) return source;
        }
        else if (value.Kind is RegistryValueKind.String or RegistryValueKind.ExpandString &&
                 value.Raw != null && !value.Raw.Contains('\0')) return value.Raw;
        throw new InvalidDataException("커서 값 형식 오류");
    }

    RoleBinding ICursorChanges.ReadActiveValue(string key) => CursorReader.ReadActiveValue(key);

    void ICursorChanges.Replace(RoleBinding expected,RoleBinding next)
    {
        if (expected.Key != next.Key) throw new InvalidDataException();
        var data = Encode(next);
        if (RoleBinding.Keys.Contains(next.Key) && !string.IsNullOrEmpty(next.Raw))
            SnapshotStore.Verify(next.Raw,next.Sha256,next.Key);
        CursorTransaction.Update(false,key =>
        {
            if (CursorReader.ReadValue(key,next.Key) != expected) throw new IOException("외부 변경 보존");
            var name = next.Key == "Name" ? "" : next.Key;
            if (data == null) key.DeleteValue(name);
            else key.SetValue(name,data,next.Kind!.Value);
            if (CursorReader.ReadValue(key,next.Key) != next) throw new IOException("커서 값 불일치");
        });
    }

    void ICursorChanges.Reload(RoleBinding? person)
    {
        const uint SPI_SETCURSORS = 0x0057;
        if (!SystemParametersInfoW(SPI_SETCURSORS,0,0,0))
            throw new IOException($"Windows 커서 다시 읽기 실패 ({Marshal.GetLastWin32Error()})");
        if (person != null) PersonCursor.Ensure(person);
    }

    [DllImport("user32.dll",ExactSpelling=true,SetLastError=true)]
    private static extern bool SystemParametersInfoW(uint action,uint parameter,nint data,uint flags);
}
