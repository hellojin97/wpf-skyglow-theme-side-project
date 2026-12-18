using System.IO;
using Skyglow.CursorManager.Operations;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.Storage;

internal sealed class CopyCleanup(UserStore store, ICursorSettings reader)
{
    public const string Notice = " 성공 후 이 계정에서 앱이 만든 미사용 커서 사본만 정리합니다. 이전에 정리하지 못한 사본도 다시 확인합니다.";

    private static string Identity(UserStore store,string path) =>
        $"{store.Owner}/{File.GetCreationTimeUtc(path).Ticks}/{Path.GetFileName(path)}";

    // A matching filename alone does not establish that Skyglow created a file.
    internal static void Track(UserStore store,string path)
    {
        var marker = store.CopyMarker(Path.GetFileNameWithoutExtension(path),Path.GetExtension(path)[1..]);
        File.WriteAllText(marker,Identity(store,path));
    }

    public ChangeResult AfterSuccess(string message)
    {
        if (store.IsLive) return new(true,message);
        // Called with the account lease held, strictly after the completion record is committed.
        bool incomplete = false;
        try
        {
            var directory = Path.GetDirectoryName(store.Copy(new string('0',64),"cur"))!;
            if (!Directory.Exists(directory)) return new(true,message);
            var state = new JournalStore(store).Read();
            if (state.Pending != null) throw new InvalidOperationException();
            var retained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var snapshots = new SnapshotStore(store);
            foreach (var id in new[] { state.FirstId,state.PreviousId }.OfType<Guid>().Distinct())
            {
                foreach (var role in snapshots.Read(id).Roles.Where(r => !string.IsNullOrEmpty(r.Raw)))
                    retained.Add(snapshots.CopyPath(role));
            }

            foreach (var entry in Directory.EnumerateFiles(directory,"*.owned"))
            {
                try
                {
                    string file = Path.GetFileNameWithoutExtension(entry);
                    string hash = Path.GetFileNameWithoutExtension(file);
                    string extension = Path.GetExtension(file).TrimStart('.');
                    string marker = store.CopyMarker(hash,extension);
                    string path = store.Copy(hash,extension);
                    if (retained.Contains(path) || !File.Exists(path)) continue;
                    if (File.ReadAllText(marker) != Identity(store,path)) throw new InvalidDataException();
                    SnapshotStore.Verify(path,hash,"사본");
                    if (InUse(path)) continue;
                    File.Delete(path);
                    File.Delete(marker);
                }
                catch (Exception e) when (ChangeCoordinator.Expected(e)) { incomplete = true; }
            }
        }
        catch (Exception e) when (ChangeCoordinator.Expected(e)) { incomplete = true; }
        return new(true,incomplete ? message + " · 사본 정리 미완료. 다음 승인 작업 성공 후 다시 확인합니다." : message);
    }

    private bool InUse(string path)
    {
        var current = reader.Read();
        if (current.Warning != null) throw new InvalidDataException();
        foreach (var scheme in current.Registered.Append(current.Active))
        {
            if (scheme.Error != null) throw new InvalidDataException();
            foreach (var role in scheme.Roles)
            {
                if (string.IsNullOrEmpty(role.Raw)) continue;
                string raw = Environment.ExpandEnvironmentVariables(role.Raw);
                if (!Path.IsPathFullyQualified(raw)) throw new InvalidDataException();
                if (string.Equals(Path.GetFullPath(raw),path,StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }
}
