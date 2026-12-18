using System.IO;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.Operations;

internal sealed class RecoveryService(ICursorSettings reader, UserStore store, OperationJournal review, CursorState current)
{
    private readonly SnapshotStore snapshots = new(store);
    private readonly PendingOperation pending = review.Pending!;
    public bool CanResolve => pending.Kind == "Register"
        ? reader is ICursorRegistration
        : reader is ICursorChanges;

    private IEnumerable<ChangeItem> Targets => pending.Items.Where(i =>
        i.Status is Progress.Writing or Progress.Verified or Progress.Unresolved);

    private Scheme Desired()
    {
        var before = snapshots.Read(pending.BeforeId);
        bool Target(string key) => Targets.Any(i => i.Key == key);
        return new Scheme(Source.Active,Target("Name") ? before.Name : current.Active.Name,
            current.Active.Roles.Select((role,i) => Target(role.Key) ? snapshots.Resolve(before.Roles[i]) : role),
            nameKind:Target("Name") ? before.NameKind : current.Active.NameKind,
            schemeSource:Target("Scheme Source") ? before.SchemeSource : current.Active.SchemeSource);
    }

    public string Describe()
    {
        string items = "미완료 항목  " + string.Join(", ",Targets.Select(t => t.Key));
        if (pending.Backup is { } backup)
            return $"{items}\n{backup.Name} · 이번 등록과 사용하지 않는 설치 파일만 제거합니다.";
        var desired = Desired();
        var copies = desired.Roles.Where(r => r.Raw != null &&
            r.Raw.StartsWith(Path.Combine(store.Root,"copies") + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
        string note = copies.Any() ? "\n백업 사본 사용  " + string.Join(", ",copies.Select(r => r.Key)) : "";
        return items + note + "\n" + ApplyScheme.Describe(current.Active,desired);
    }

    public ChangeResult Resolve(bool keep, string approvedDiff)
    {
        if (!CanResolve) return new(false,"읽기 전용");
        var journal = new JournalStore(store);
        var cleanup = new CopyCleanup(store,reader);
        using var lease = journal.AcquireChange();
        var state = journal.Inspect();
        bool Unchanged() => RegisterScheme.Fingerprint(reader.Read()) == RegisterScheme.Fingerprint(current);
        if (state.Generation != review.Generation || state.Pending?.Id != pending.Id ||
            !Unchanged() || Describe() != approvedDiff)
            return new(false,"상태가 바뀌었습니다. 차이를 다시 확인해 주세요.");

        journal.Inspect(confirmed:true);
        if (keep)
        {
            journal.Save(CheckpointPolicy.Complete(state,keep:true));
            return cleanup.AfterSuccess("현재 설정을 유지했습니다.");
        }

        if (pending.Backup is { } registration)
        {
            UndoRegistration(registration,(ICursorRegistration)reader);
            journal.Save(state with { Pending = null });
            return cleanup.AfterSuccess("등록 전 상태로 복구했습니다.");
        }

        if (reader is not ICursorChanges writer) return new(false,"적용 및 복원 잠금");
        var backup = snapshots.Capture(current.Active);
        state = journal.Save(state with { Pending = pending with { RecoveryId = backup.Id } });
        if (!Unchanged() || Describe() != approvedDiff)
            return new(false,"백업 도중 변경되었습니다. 다시 확인해 주세요.");
        SnapshotStore.VerifySources(backup);

        var desired = Desired();
        var attempted = new Stack<(RoleBinding Old,RoleBinding Next)>();
        try
        {
            foreach (var item in Targets.Reverse())
            {
                var old = ApplyScheme.Value(current.Active,item.Key);
                var next = ApplyScheme.Value(desired,item.Key);
                if (old == next) continue;
                if (writer.ReadActiveValue(item.Key) != old)
                    throw new IOException("외부 변경");
                attempted.Push((old,next));
                writer.Replace(old,next);
                if (writer.ReadActiveValue(item.Key) != next)
                    throw new IOException("복구 확인 실패");
            }
            writer.Reload(Targets.Any(t => t.Key == "Person") ? ApplyScheme.Value(desired,"Person") : null);
            var actual = reader.Read();
            if (!ApplyScheme.Values(actual.Active).SequenceEqual(ApplyScheme.Values(desired)) ||
                RegisterScheme.Fingerprint(actual with { Active = current.Active }) != RegisterScheme.Fingerprint(current))
                throw new IOException("복구 결과 불일치");
            journal.Save(state with { Pending = null });
            return cleanup.AfterSuccess("작업 전 상태로 복구했습니다.");
        }
        catch (Exception e) when (ChangeCoordinator.Expected(e))
        {
            // Keep the original operation pending. Compensate only this retry's writes.
            var unresolved = new List<string>();
            foreach (var (old,next) in attempted)
            {
                try
                {
                    var value = writer.ReadActiveValue(old.Key);
                    if (value == old) continue;
                    if (value != next) throw new IOException();
                    var restore = snapshots.Resolve(old);
                    writer.Replace(next,restore);
                    if (writer.ReadActiveValue(old.Key) != restore) throw new IOException();
                }
                catch (Exception ex) when (ChangeCoordinator.Expected(ex)) { unresolved.Add(old.Key); }
            }
            try
            {
                var person = attempted.FirstOrDefault(t => t.Old.Key == "Person").Old;
                writer.Reload(person == null ? null : snapshots.Resolve(person));
                var reloaded = reader.Read().Active;
                foreach (var (old,_) in attempted)
                    if (ApplyScheme.Value(reloaded,old.Key) != snapshots.Resolve(old) && !unresolved.Contains(old.Key))
                        unresolved.Add(old.Key);
            }
            catch (Exception ex) when (ChangeCoordinator.Expected(ex)) { unresolved.Add("다시 읽기"); }
            string detail = unresolved.Count > 0 ? " · 미복구 " + string.Join(", ",unresolved) : "";
            return new(false,"복구 실패" + detail + " · 백업을 보존했습니다. 차이를 확인하고 다시 시도해 주세요.");
        }
    }

    private void UndoRegistration(RegistrationBackup backup,ICursorRegistration writer)
    {
        var version = "v1-" + pending.Id.ToString("N");
        var files = backup.NewFiles;
        if (backup.Existed || files.Length != 17 || pending.Items.Length != 18)
            throw new InvalidDataException();
        var names = reader.Read().Registered.Where(s => s.Name.Equals(backup.Name,StringComparison.OrdinalIgnoreCase)).ToArray();
        if (names.Length != 0)
        {
            if (!Targets.Contains(pending.Items[^1]) || names.Length != 1 || names[0].Origin != Source.User ||
                !names[0].Roles.Select(r => r.Raw).SequenceEqual(files) ||
                !names[0].Roles.Select(r => r.Sha256).SequenceEqual(pending.Items.Take(17).Select(i => i.Expected)))
                throw new IOException("다른 등록 보존");
            writer.RemoveIfUnchanged(names[0]);
        }
        for (int i = files.Length-1; i >= 0; i--)
        {
            var item = pending.Items[i];
            if (!Targets.Contains(item) || !File.Exists(files[i])) continue;
            var path = store.AssetFile(version,Path.GetFileName(files[i]));
            if (path != files[i] || RegisterScheme.MayBeInUse(reader.Read(),path))
                throw new IOException("참조 파일 보존");
            SnapshotStore.Verify(path,item.Expected,item.Key);
            File.Delete(path);
        }
        if (reader.Read().Registered.Any(s => s.Name.Equals(backup.Name,StringComparison.OrdinalIgnoreCase)))
            throw new IOException("등록 복구 실패");
    }
}
