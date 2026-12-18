using System.IO;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Windows;

internal sealed class SchemeRegistration : ICursorSettings, ICursorRegistration
{
    private readonly CursorReader reader = new();
    public CursorState Read() => reader.Read();

    public void Register(Scheme scheme) => Update(scheme,false);
    public void RemoveIfUnchanged(Scheme expected) => Update(expected,true);

    private static void Update(Scheme scheme,bool remove)
    {
        var store = UserStore.Current;
        var pending = new JournalStore(store).Read().Pending;
        var catalog = CursorCatalog.Load();
        bool pulse = scheme.Name == catalog.Candidate(true).Name;
        var assets = catalog.For(pulse);
        if (pending is not { Kind:"Register", Backup:{ Existed:false } backup } ||
            backup.Name != scheme.Name || scheme.Origin != Source.User ||
            scheme.Name != catalog.Candidate(pulse).Name || pending.Items.Length != 18 ||
            pending.Items[^1].Key != scheme.Name || (!remove && pending.Items[^1].Status != Operations.Progress.Writing))
            throw new InvalidOperationException("승인된 등록 작업이 없습니다.");

        var folder = "v1-" + pending.Id.ToString("N");
        var paths = assets.Select(a => store.AssetFile(folder,a.File)).ToArray();
        var raw = string.Join(",",paths);
        if (!paths.SequenceEqual(backup.NewFiles) || pending.Items[^1].Expected != raw ||
            paths.Any(p => p.Contains(',') || Environment.ExpandEnvironmentVariables(p) != p) ||
            !scheme.Roles.Select(r => r.Raw).SequenceEqual(paths) ||
            scheme.Roles.Any(r => r.Kind != RegistryValueKind.ExpandString) ||
            !scheme.SameRoles(catalog.Candidate(pulse)))
            throw new InvalidDataException("등록 대상 불일치");
        for (int i=0; i<paths.Length; i++)
            SnapshotStore.Verify(paths[i],assets[i].Sha256,assets[i].Role);

        CursorTransaction.Update(true,key =>
        {
            var existing = key.GetValue(scheme.Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (remove)
            {
                if (existing is not string value || value != raw ||
                    key.GetValueKind(scheme.Name) != RegistryValueKind.ExpandString)
                    throw new IOException("외부 변경 보존");
                key.DeleteValue(scheme.Name);
            }
            else
            {
                if (existing != null || key.GetValueNames().Contains(scheme.Name,StringComparer.OrdinalIgnoreCase))
                    throw new IOException("등록 이름 충돌");
                key.SetValue(scheme.Name,raw,RegistryValueKind.ExpandString);
            }
        });
    }
}
