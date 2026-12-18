using System.IO;
using System.Security.Cryptography;
using Skyglow.CursorManager.Cursors;

namespace Skyglow.CursorManager.Tests;

public class PreviewTests
{
    [Fact]
    public void CompareAllRolesAndFramesToOriginalDib()
    {
        var catalog = CursorCatalog.Load();
        var hashes = catalog.For(false).Append(catalog.For(true)[0]).Select(a => a.Sha256);
        var fingerprint = SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(string.Concat(hashes)));
        Assert.Equal("80879E6176FFA8A937C28D8C0A0E914A7E80377DEF7721AC74F0935E38D56AE4",
            Convert.ToHexString(fingerprint));
        string[] roles = "Arrow Help AppStarting Wait Crosshair IBeam NWPen No SizeNS SizeWE SizeNWSE SizeNESW SizeAll UpArrow Hand Pin Person".Split(' ');
        foreach (bool pulse in new[] { false, true })
        foreach (int size in new[] { 32, 48, 64 })
        {
            var items = catalog.For(pulse);
            Assert.Equal(roles,items.Select(a => a.Role));
            foreach (var asset in items)
            {
                string name = (pulse && asset.Role == "Arrow") ? "ArrowPulse" : asset.Role;
                int count = name switch { "ArrowPulse" => 18, "Wait" or "AppStarting" => 12, _ => 1 };
                Assert.Equal(name + (count == 1 ? ".cur" : ".ani"),asset.File);
                var data = File.ReadAllBytes(Path.Combine(CursorCatalog.Directory,asset.File));
                Assert.Equal(asset.Sha256,Convert.ToHexString(SHA256.HashData(data)));
                var frames = PreviewRenderer.Render(asset,size);
                Assert.Equal(count,frames.Count);
                // The supplied ANI files embed complete three-size CURs in LIST/fram.
                int offset = count == 1 ? 0 : 76;
                for (int frame=0;frame<count;frame++)
                {
                    int entry = offset + 6 + (size / 16 - 2) * 16;
                    Assert.Equal(size, data[entry]);
                    int pixels = offset + BitConverter.ToInt32(data,entry+12) + 40;
                    var actual = new byte[size*size*4];
                    frames[frame].CopyPixels(actual,size*4,0);
                    int mismatched = 0;
                    for(int y=0;y<size;y++)
                    for(int x=0;x<size;x++)
                    {
                        int src = pixels + ((size-1-y)*size+x)*4;
                        int dst = (y*size+x)*4;
                        int alpha = data[src+3];
                        if(alpha!=actual[dst+3]) mismatched++;
                        for (int channel=0;channel<3;channel++)
                        {
                            int premultiplied = (data[src+channel]*alpha+127)/255;
                            if (Math.Abs(premultiplied-actual[dst+channel]) > 1) mismatched++;
                        }
                    }
                    Assert.True(mismatched == 0, $"{name} {size}px frame {frame} mismatch {mismatched}");
                    if (count > 1) offset += BitConverter.ToInt32(data,offset-4)+8;
                }
            }
        }
    }

    [Fact]
    public void AnimationTimingAndTampering()
    {
        var pulse = CursorCatalog.Load().For(true)[0];
        Assert.Equal(0,pulse.FrameAt(99));
        Assert.Equal(1,pulse.FrameAt(100));
        Assert.Equal(0,pulse.FrameAt(1800));
        Assert.Throws<InvalidDataException>(() => PreviewRenderer.Render(pulse with { Sha256 = "invalid" },32));
    }
}
