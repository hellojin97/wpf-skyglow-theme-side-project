using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Skyglow.CursorManager.Cursors;

public static class PreviewRenderer
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public int Size, Width, Height;
        public ushort Planes, Bits;
        public int Compression, Bytes, X, Y, Used, Important;
    }

    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern nint LoadImageW(nint instance, string path, uint type, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyCursor(nint cursor);
    [DllImport("user32.dll", SetLastError=true)]
    private static extern bool DrawIconEx(nint dc,int x,int y,nint cursor,int width,int height,int frame,nint brush,uint flags);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc,ref Header header,uint usage,out nint bits,nint section,uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();

    public static IReadOnlyList<BitmapSource> Render(CursorAsset asset,int size)
    {
        if (size is not (32 or 48 or 64)) throw new ArgumentOutOfRangeException(nameof(size));
        string path = Path.Combine(CursorCatalog.Directory,asset.File);
        using var input = File.OpenRead(path);
        if (Convert.ToHexString(SHA256.HashData(input)) != asset.Sha256)
            throw new InvalidDataException(asset.File);
        var cursor = LoadImageW(0,path,2,size,size,0x10); // IMAGE_CURSOR, LR_LOADFROMFILE
        if (cursor == 0) throw new Win32Exception();
        try { return RenderFrames(cursor,size,asset.Frames); }
        finally { DestroyCursor(cursor); }
    }

    internal static IReadOnlyList<BitmapSource> RenderFrames(nint cursor,int size,int frames)
    {
        nint dc=0, bitmap=0, previous=0;
        try
        {
            dc = CreateCompatibleDC(0);
            if (dc == 0) throw new Win32Exception();
            Header header = new() { Size=40, Width=size, Height=-size, Planes=1, Bits=32 };
            bitmap = CreateDIBSection(dc,ref header,0,out var bits,0,0);
            if (bitmap == 0 || bits == 0) throw new Win32Exception();
            previous = SelectObject(dc,bitmap);
            if (previous == 0 || previous == -1) throw new Win32Exception();
            var result = new List<BitmapSource>();
            var clear = new byte[size*size*4];
            for(int i=0;i<frames;i++)
            {
                Marshal.Copy(clear,0,bits,clear.Length);
                if (!DrawIconEx(dc,0,0,cursor,size,size,i,0,3)) throw new Win32Exception();
                GdiFlush();
                var image = BitmapSource.Create(size,size,96,96,PixelFormats.Pbgra32,null,bits,clear.Length,size*4);
                image.Freeze();
                result.Add(image);
            }
            return result;
        }
        finally
        {
            if (previous != 0 && previous != -1) SelectObject(dc,previous);
            if (bitmap != 0) DeleteObject(bitmap);
            if (dc != 0) DeleteDC(dc);
        }
    }
}
