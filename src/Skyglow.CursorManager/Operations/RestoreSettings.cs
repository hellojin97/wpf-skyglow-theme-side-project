using System.IO;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.Operations;

public sealed class RestoreSettings
{
    private readonly ICursorSettings reader;
    private readonly UserStore store;
    private readonly CursorState approved;
    private readonly long generation;
    private readonly SnapshotStore snapshots;
    private readonly Scheme target;
    public Guid Id { get; }
    public string Label { get; }
    public string Difference { get; }
    public string? Blocked { get; }

    internal RestoreSettings(ICursorSettings reader,UserStore store,CursorState current,
        OperationJournal state,Guid id,string title)
    {
        this.reader = App.Connect(reader,store);
        this.store = store;
        approved = current;
        generation = state.Generation;
        Id = id;
        snapshots = new SnapshotStore(store);
        var saved = snapshots.Read(id);
        target = Resolve(saved);
        var name = string.IsNullOrWhiteSpace(saved.Name) ? "사용자 지정" : saved.Name;
        Label = $"{title}  ·  {saved.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}  ·  {name}";
        var copied = saved.Roles.Zip(target.Roles).Where(x => x.First.Raw != x.Second.Raw)
            .Select(x => x.First.Key).ToArray();
        var changed = current.Active.Roles.Zip(target.Roles).Where(x => x.First != x.Second)
            .Select(x => x.First.Key).ToArray();
        Difference = "다른 역할  " + (changed.Length == 0 ? "없음" : string.Join(", ",changed)) +
            (copied.Length == 0 ? "" : "\n원본 대신 백업 사본 사용  " + string.Join(", ",copied)) +
            "\n" + ApplyScheme.Describe(current.Active,target);
        Blocked = current.Active.Error != null ? "현재 설정을 확인해 주세요."
            : ApplyScheme.Values(current.Active).SequenceEqual(ApplyScheme.Values(target)) ? "현재 설정과 같습니다."
            : reader is not ICursorChanges ? "읽기 전용 · Windows 복원이 잠겨 있습니다." : null;
    }

    private Scheme Resolve(Snapshot saved) =>
        new(Source.Active,saved.Name,saved.Roles.Select(snapshots.Resolve),
            nameKind:saved.NameKind,schemeSource:saved.SchemeSource);

    internal ChangeResult Execute()
    {
        if (Blocked != null || reader is not ICursorChanges writer) return new(false,Blocked ?? "복원 잠금");
        void VerifyTarget()
        {
            var latest = Resolve(snapshots.Read(Id));
            if (!ApplyScheme.Values(latest).SequenceEqual(ApplyScheme.Values(target)))
                throw new InvalidDataException("복원 대상이 바뀌었습니다.");
        }
        return new ActiveChange(reader,store,approved,target,writer).Execute("Restore",VerifyTarget,generation);
    }
}
