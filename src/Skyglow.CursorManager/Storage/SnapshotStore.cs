using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Skyglow.CursorManager.Cursors;

namespace Skyglow.CursorManager.Storage;

public sealed class SnapshotStore(UserStore store)
{
    private sealed record Envelope(Snapshot Data, string Digest);
    private static string Digest(Snapshot data) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));

    private static string LocalPath(string raw)
    {
        var path = Environment.ExpandEnvironmentVariables(raw);
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new InvalidDataException("로컬 파일 확인 필요");
        return Path.GetFullPath(path);
    }

    internal static void Verify(string path, string? expected, string role)
    {
        try
        {
            using var file = File.OpenRead(LocalPath(path));
            if (Convert.ToHexString(SHA256.HashData(file)) != expected) throw new InvalidDataException();
        }
        catch (Exception e) when (Operations.ChangeCoordinator.Expected(e))
        {
            throw new InvalidDataException($"{role} 파일 확인 실패",e);
        }
    }

    internal string CopyPath(RoleBinding role) =>
        store.Copy(role.Sha256 ?? throw new InvalidDataException(role.Key),
            Path.GetExtension(role.Raw!).TrimStart('.').ToLowerInvariant());

    private static bool HasFile(RoleBinding role)
    {
        if (role.Error != null || role.Kind.HasValue != (role.Raw != null))
            throw new InvalidDataException(role.Key);
        return !string.IsNullOrEmpty(role.Raw);
    }

    public Snapshot Capture(Scheme active)
    {
        if (active.Error != null) throw new InvalidDataException("활성 설정 확인 실패");
        store.EnsurePrivateRoot();
        var data = new Snapshot(Guid.NewGuid(),store.Owner,DateTimeOffset.UtcNow,active.Name,active.Roles.ToArray(),
            active.NameKind,active.SchemeSource);
        foreach (var role in data.Roles.Where(HasFile))
        {
            var path = LocalPath(role.Raw!);
            Verify(path,role.Sha256,role.Key);
            var copy = CopyPath(role);
            if (!File.Exists(copy))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                var temporary = store.JournalFile($"copy-{Guid.NewGuid():N}.tmp");
                try
                {
                    using (var source = File.OpenRead(path))
                    using (var output = new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        source.CopyTo(output);
                        output.Flush(true);
                    }
                    Verify(temporary,role.Sha256,role.Key);
                    File.Move(temporary,copy);
                    CopyCleanup.Track(store,copy);
                }
                finally { File.Delete(temporary); }
            }
            Verify(copy,role.Sha256,role.Key);
            Verify(path,role.Sha256,role.Key);
        }
        var file = store.SnapshotFile(data.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using (var output = new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(output,new Envelope(data,Digest(data)));
            output.Flush(true);
        }
        var verified = Read(data.Id);
        VerifySources(verified);
        return verified;
    }

    internal static void VerifySources(Snapshot data)
    {
        foreach (var role in data.Roles.Where(HasFile))
            Verify(role.Raw!,role.Sha256,role.Key);
    }

    public Snapshot Read(Guid id)
    {
        try
        {
            var record = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(store.SnapshotFile(id)));
            if (record?.Data is not { } data || data.Id != id || data.Owner != store.Owner ||
                record.Digest != Digest(data) || data.Name == null || data.Roles == null ||
                !RoleBinding.Keys.SequenceEqual(data.Roles.Select(r => r?.Key)))
                throw new InvalidDataException("백업 손상");
            foreach (var role in data.Roles.Where(HasFile)) Verify(CopyPath(role),role.Sha256,role.Key);
            return data;
        }
        catch (JsonException e) { throw new InvalidDataException("백업 손상",e); }
    }

    public RoleBinding Resolve(RoleBinding role)
    {
        if (role.Key is "Name" or "Scheme Source") return role;
        if (!HasFile(role)) return role;
        try { Verify(role.Raw!,role.Sha256,role.Key); return role; }
        catch (InvalidDataException)
        {
            string copy = CopyPath(role);
            Verify(copy,role.Sha256,role.Key);
            return role with { Raw = copy };
        }
    }
}
