using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Skyglow.CursorManager.Cursors;

namespace Skyglow.CursorManager.Windows;

internal static class PersonCursor
{
    private const int Person = 32672;

    // Never transfer a shared LoadCursor handle to SetSystemCursor.
    [DllImport("user32.dll",ExactSpelling=true)] private static extern nint LoadCursorW(nint module,nint id);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint LoadImageW(nint module,string path,uint type,int width,int height,uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyCursor(nint cursor);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll",SetLastError=true)] private static extern bool SetSystemCursor(nint cursor,uint id);

    private static byte[] Pixels(nint handle,int size)
    {
        if (handle == 0) throw new IOException("사람 선택 커서 읽기 실패");
        var pixels = new byte[size*size*4];
        try { PreviewRenderer.RenderFrames(handle,size,1)[0].CopyPixels(pixels,size*4,0); }
        catch (Win32Exception e) { throw new IOException("사람 선택 표시 확인 실패",e); }
        return pixels;
    }

    internal static void Correct(Func<bool> matches,Func<bool> unchanged,Action replace)
    {
        if (matches()) return;
        if (!unchanged()) throw new IOException("사람 선택 외부 변경 보존");
        replace();
        if (!matches()) throw new IOException("사람 선택 표시 불일치");
    }

    internal static void Ensure(RoleBinding expected)
    {
        if (expected.Key != "Person" || expected.Error != null) throw new InvalidDataException();
        if (string.IsNullOrEmpty(expected.Raw) ||
            !Path.GetExtension(expected.Raw).Equals(".cur",StringComparison.OrdinalIgnoreCase)) return;
        bool Unchanged() => CursorReader.ReadActiveValue("Person") == expected;
        if (!Unchanged()) throw new IOException("사람 선택 외부 변경 보존");
        var path = Environment.ExpandEnvironmentVariables(expected.Raw);
        using var source = File.OpenRead(path);
        var size = GetSystemMetrics(13); // SM_CXCURSOR
        if (size is <= 0 or > 1024) throw new IOException("커서 크기 확인 실패");
        var cursor = LoadImageW(0,path,2,size,size,0x10); // IMAGE_CURSOR, LR_LOADFROMFILE
        try
        {
            var reference = Pixels(cursor,size);
            bool Matches() => Pixels(LoadCursorW(0,Person),size).AsSpan().SequenceEqual(reference);
            Correct(Matches,Unchanged,() =>
            {
                Trace.WriteLine("Person mismatch after SPI_SETCURSORS");
                if (!SetSystemCursor(cursor,Person))
                    throw new IOException($"사람 선택 표시 변경 실패 ({Marshal.GetLastWin32Error()})");
                cursor = 0; // Windows consumed the private handle.
            });
        }
        finally { if (cursor != 0) DestroyCursor(cursor); }
    }
}
