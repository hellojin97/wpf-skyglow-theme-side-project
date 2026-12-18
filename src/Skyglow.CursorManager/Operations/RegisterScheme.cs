using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.Operations;

public sealed class RegisterScheme
{
    private readonly ICursorSettings reader;
    private readonly UserStore store;
    private readonly string approvedState;
    private readonly Scheme candidate;
    private readonly CursorAsset[] assets;
    private readonly Guid id = Guid.NewGuid();
    public string Name => candidate.Name;
    public string Status { get; }
    public bool Allowed => Status == "미등록" && reader is ICursorRegistration;
    public bool IsLive => store.IsLive;

    public static string Describe(CursorState state, Scheme candidate)
    {
        var matches = Named(state,candidate.Name);
        if (matches.Length == 0) return state.Warning == null ? "미등록" : "확인 필요";
        var conflicts = matches.SelectMany(s => s.Roles.Zip(candidate.Roles)
            .Where(p => p.First.Error != null || p.First.Sha256 != p.Second.Sha256)
            .Select(p => p.First.Key)).Distinct().ToArray();
        if (conflicts.Length > 0) return "이름 충돌 · " + string.Join(", ",conflicts);
        return matches.All(s => s.SameRoles(candidate)) ? "등록됨" : "확인 필요";
    }

    private static Scheme[] Named(CursorState state,string name) => state.Registered
        .Where(s => s.Name.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();

    internal static string Fingerprint(CursorState state) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(state)));

    internal RegisterScheme(ICursorSettings reader, UserStore store, CursorState state,
        Scheme candidate, CursorAsset[] assets)
    {
        this.reader = App.Connect(reader,store);
        this.store = store;
        this.candidate = candidate;
        this.assets = assets.ToArray();
        approvedState = Fingerprint(state);
        Status = Describe(state,candidate);
    }

    public ChangeResult Execute()
    {
        if (!Allowed || reader is not ICursorRegistration changes) return new(false,"등록할 수 없습니다.");
        var version = "v1-" + id.ToString("N");
        var paths = assets.Select(a => store.AssetFile(version,a.File)).ToArray();
        if (paths.Any(p => p.Contains(','))) return new(false,"저장 경로에 쉼표가 있습니다.");
        // Windows saves even fully qualified, literal cursor paths as REG_EXPAND_SZ.
        if (paths.Any(p => Environment.ExpandEnvironmentVariables(p) != p))
            return new(false,"환경 변수 해석으로 저장 경로가 달라집니다.");
        var entry = new Scheme(Source.User,Name,candidate.Roles.Select((r,i) =>
            r with { Kind = RegistryValueKind.ExpandString, Raw = paths[i] }));
        var backup = new RegistrationBackup(Guid.NewGuid(),Name,false,null,null,paths);
        var steps = assets.Select((asset,i) => CopyStep(asset,paths[i],version)).ToList();
        bool Unchanged() => Fingerprint(reader.Read()) == approvedState;
        bool attemptedRegistration = false;

        steps.Add(new ChangeStep(new ChangeItem(Name,string.Join(",",paths)),
            () =>
            {
                if (!steps.Take(assets.Length).All(s => s.Verify()) || !Unchanged())
                    throw new IOException("승인 이후 변경");
                attemptedRegistration = true;
                changes.Register(entry);
            },
            () =>
            {
                var current = reader.Read();
                var registered = Named(current,Name);
                return registered.Length == 1 && Exact(registered[0],entry)
                    && Fingerprint(current with { Registered = current.Registered.Except(registered).ToArray() }) == approvedState;
            },
            () =>
            {
                if (!attemptedRegistration) return;
                var named = Named(reader.Read(),Name);
                if (named.Length == 0) return;
                if (named.Length != 1 || !Exact(named[0],entry)) throw new IOException("외부 변경");
                changes.RemoveIfUnchanged(entry);
                if (Named(reader.Read(),Name).Length != 0) throw new IOException("등록 복구 실패");
            }));

        var operation = new PendingOperation(id,"Register",approvedState,backup.Id,backup,
            steps.Select(s => s.Item).ToArray());
        return new ChangeCoordinator(new JournalStore(store),new CopyCleanup(store,reader)).Run(operation,Unchanged,steps.ToArray());
    }

    private static bool Exact(Scheme actual,Scheme expected) =>
        actual.Origin == expected.Origin && actual.Error == null && actual.Roles.SequenceEqual(expected.Roles);

    internal static bool MayBeInUse(CursorState state,string path)
    {
        if (state.Warning != null) return true;
        foreach (var scheme in state.Registered.Append(state.Active))
        {
            if (scheme.Error != null) return true;
            foreach (var role in scheme.Roles)
            {
                if (string.IsNullOrEmpty(role.Raw)) continue;
                var expanded = Environment.ExpandEnvironmentVariables(role.Raw);
                if (!Path.IsPathFullyQualified(expanded) ||
                    string.Equals(Path.GetFullPath(expanded),path,StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    private ChangeStep CopyStep(CursorAsset asset,string path,string version)
    {
        bool created = false;
        bool Matches()
        {
            using var file = File.OpenRead(store.AssetFile(version,asset.File));
            return Convert.ToHexString(SHA256.HashData(file)) == asset.Sha256;
        }
        void Copy()
        {
            var source = File.ReadAllBytes(Path.Combine(CursorCatalog.Directory,asset.File));
            if (Convert.ToHexString(SHA256.HashData(source)) != asset.Sha256)
                throw new InvalidDataException(asset.Role);
            Directory.CreateDirectory(store.Asset(version));
            using var stream = new FileStream(store.AssetFile(version,asset.File),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            created = true;
            stream.Write(source);
            stream.Flush(true);
        }
        void Undo()
        {
            if (!created || !File.Exists(path)) return;
            if (MayBeInUse(reader.Read(),path) || !Matches()) throw new IOException("보존 대상 파일");
            File.Delete(path);
            if (File.Exists(path)) throw new IOException("사본 복구 실패");
            var directory = store.Asset(version);
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory,false);
        }
        return new(new ChangeItem(asset.File,asset.Sha256),Copy,Matches,Undo);
    }
}
