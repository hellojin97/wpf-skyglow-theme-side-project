using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using static Skyglow.CursorManager.Operations.ApplyScheme;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.Operations;

internal sealed class ApplyScheme(ICursorSettings reader, UserStore store, CursorState approved, Scheme candidate)
{
    private readonly Scheme? target = Find(approved,candidate);

    private static Scheme? Find(CursorState state, Scheme candidate)
    {
        var named = state.Registered.Where(s => s.Name.Equals(candidate.Name,StringComparison.OrdinalIgnoreCase)).ToArray();
        if (named.Length != 1 || named[0].Origin != Source.User || !named[0].SameRoles(candidate)) return null;
        // The Windows pointer UI writes expandable paths even for older REG_SZ registrations.
        return new Scheme(Source.Active,named[0].Name,
            named[0].Roles.Select(r => r with { Kind = RegistryValueKind.ExpandString }),schemeSource:1);
    }

    internal static RoleBinding[] Values(Scheme scheme) =>
        [new("Name",scheme.NameKind,scheme.NameKind.HasValue ? scheme.Name : null),
         new("Scheme Source",scheme.SchemeSource.HasValue ? RegistryValueKind.DWord : null,
             scheme.SchemeSource?.ToString(System.Globalization.CultureInfo.InvariantCulture)), ..scheme.Roles];

    internal static RoleBinding Value(Scheme scheme,string key) =>
        Values(scheme).Single(r => r.Key == key);

    public string? Blocked => target == null ? RegisterScheme.Describe(approved,candidate) switch
    {
        "미등록" => "미등록 · 먼저 등록해 주세요.",
        var status => status + " · 등록 이름과 역할을 확인해 주세요."
    } : approved.Active.Error != null ? "현재 설정을 확인해 주세요."
        : Values(approved.Active).SequenceEqual(Values(target)) ? "이미 적용된 구성표입니다."
        : reader is not ICursorChanges ? "읽기 전용 · Windows 적용이 잠겨 있습니다." : null;

    public string Difference => Describe(approved.Active,target ?? candidate);

    internal static string Describe(Scheme current,Scheme desired) =>
        string.Join(Environment.NewLine,Values(current).Zip(Values(desired),(a,b) =>
            $"{(a.Key switch { "Name" => "구성표", "Scheme Source" => "구성표 출처", _ => a.Key })}   {Display(a)} → {Display(b)}"));

    private static string Display(RoleBinding role) =>
        role.Error != null ? "확인 불가" : (role.Key,role.Raw) switch
        {
            (_,null) => "미지정", ("Scheme Source","1") => "사용자", ("Scheme Source","2") => "Windows",
            ("Name","") => "사용자 지정", (_,"") => "기본값", _ => role.Raw
        };

    private void CheckFiles()
    {
        foreach (var (asset,role) in candidate.Roles.Zip(target!.Roles))
        {
            SnapshotStore.Verify(Path.Combine(CursorCatalog.Directory,asset.Raw!),asset.Sha256,asset.Key);
            SnapshotStore.Verify(role.Raw ?? "",asset.Sha256,role.Key);
        }
    }

    public ChangeResult Execute()
    {
        if (Blocked != null || reader is not ICursorChanges writer) return new(false,Blocked ?? "변경 잠금");
        return new ActiveChange(reader,store,approved,target!,writer).Execute("Apply",CheckFiles);
    }
}

internal sealed class ActiveChange(ICursorSettings reader, UserStore store, CursorState approved,
    Scheme target, ICursorChanges writer)
{
    public ChangeResult Execute(string kind,Action verifyFiles,long? generation = null)
    {
        var journal = new JournalStore(store);
        using var lease = journal.AcquireChange();
        var state = journal.Read();
        var stamp = RegisterScheme.Fingerprint(approved);
        if (state.Pending != null || generation.HasValue && state.Generation != generation || RegisterScheme.Fingerprint(reader.Read()) != stamp)
            return new(false,"설정이 바뀌었습니다. 다시 확인해 주세요.");

        verifyFiles();
        var snapshots = new SnapshotStore(store);
        var before = snapshots.Capture(approved.Active);
        var steps = Values(approved.Active).Zip(Values(target))
            .Where(pair => pair.First != pair.Second)
            .Select(pair => Step(pair.First,pair.Second,snapshots)).ToArray();
        if (steps.Length == 0) return new(false,"현재 설정과 같습니다.");
        var operation = new PendingOperation(Guid.NewGuid(),kind,stamp,before.Id,null,
            steps.Select(s => s.Item).ToArray());
        if (RegisterScheme.Fingerprint(reader.Read()) != stamp)
            return new(false,"백업 도중 설정이 바뀌었습니다. 다시 확인해 주세요.");
        SnapshotStore.VerifySources(before);
        verifyFiles();

        void VerifyResult()
        {
            writer.Reload(Value(target,"Person"));
            verifyFiles();
            var actual = reader.Read();
            if (!Values(actual.Active).SequenceEqual(Values(target)) ||
                RegisterScheme.Fingerprint(actual with { Active = approved.Active }) != stamp)
                throw new IOException();
        }

        void VerifyRollback()
        {
            writer.Reload(steps.Any(s => s.Item.Key == "Person") ? snapshots.Resolve(Value(approved.Active,"Person")) : null);
            var active = reader.Read().Active;
            foreach (var step in steps)
            {
                var old = Value(approved.Active,step.Item.Key);
                if (Value(active,old.Key) != snapshots.Resolve(old))
                    throw new IOException();
            }
        }

        return new ChangeCoordinator(journal,new CopyCleanup(store,reader)).RunLocked(state,operation,steps,VerifyResult,VerifyRollback);
    }

    private ChangeStep Step(RoleBinding old,RoleBinding next,SnapshotStore snapshots)
    {
        RoleBinding Current() => writer.ReadActiveValue(next.Key);
        bool attempted = false;
        void Write()
        {
            if (Current() != old) throw new IOException("외부 변경");
            attempted = true;
            writer.Replace(old,next);
        }
        void Undo()
        {
            if (!attempted) return;
            var current = Current();
            var restore = snapshots.Resolve(old);
            if (current == restore) return;
            if (current != next) throw new IOException("외부 변경");
            writer.Replace(next,restore);
            if (Current() != restore) throw new IOException("복구 실패");
        }
        return new(new(next.Key,JsonSerializer.Serialize(next)),Write,() => Current() == next,Undo);
    }
}
