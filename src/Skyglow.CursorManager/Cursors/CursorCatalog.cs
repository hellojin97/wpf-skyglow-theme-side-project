using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Skyglow.CursorManager.Cursors;

public record CursorAsset(string Role, string File, string Sha256, int Frames, int Jiffies)
{
    public int FrameAt(long milliseconds) =>
        Frames == 1 ? 0 : (int)(milliseconds * 60 / (1000 * Jiffies) % Frames);
}

public sealed class CursorCatalog
{
    public static string Directory => Path.Combine(AppContext.BaseDirectory,"assets","cursors");
    private readonly CursorAsset[] items;
    private CursorCatalog(CursorAsset[] assets) => items = assets;

    public static CursorCatalog Load()
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Directory,"manifest.json")));
        var assets = doc.RootElement.GetProperty("Items").Deserialize<CursorAsset[]>();
        if (assets is not {Length:18}) throw new InvalidDataException("원본 목록 오류");
        for (int i=0;i<assets.Length;i++)
        {
            var a = assets[i];
            string role = RoleBinding.Keys[i % 17];
            (string file, int frames, int rate) = i switch {
                17 => ("ArrowPulse.ani",18,6),
                2 or 3 => (role + ".ani",12,5),
                _ => (role + ".cur",1,0)
            };
            if (a == null || a.Role != role || a.File != file || a.Frames != frames ||
                a.Jiffies != rate || a.Sha256 is not {Length:64}) throw new InvalidDataException(role);
        }
        return new CursorCatalog(assets);
    }

    public CursorAsset[] For(bool pulse)
    {
        var result = items[..17];
        if (pulse) result[0] = items[17];
        return result;
    }

    public Scheme Candidate(bool pulse) => new(Source.BuiltIn,
        pulse ? "Skyglow (Blue Pulse)" : "Skyglow (Classic)",
        For(pulse).Select(asset => new RoleBinding(asset.Role, RegistryValueKind.String,asset.File,asset.Sha256)));
}
