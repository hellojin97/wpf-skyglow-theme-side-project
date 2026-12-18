using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Skyglow.CursorManager.Storage;

public sealed class UserStore
{
    private readonly string root;
    private readonly string owner;
    public bool IsLive { get; }
    public string Root => Path.GetDirectoryName(Resolve("", "state.json"))!;
    internal string Owner => owner;
    internal string JournalFile(string file) => Resolve("",file);
    internal string AssetFile(string version,string file) => Resolve(Path.Combine("assets",Segment(version)),file);

    private static string Account()
    {
        using var user = WindowsIdentity.GetCurrent();
        return user.User?.Value ?? throw new UnauthorizedAccessException();
    }

    private UserStore(string location, bool live)
    {
        owner = Account();
        IsLive = live;
        root = Path.GetFullPath(location);
    }

    public static UserStore Current => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify), "Skyglow", "CursorManager"), true);

    public static UserStore ForTest(string name) =>
        new(Path.Combine(Path.GetTempPath(), "Skyglow.Tests", Account(), Segment(name)), false);

    private static string Segment(string value) =>
        value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? value : throw new ArgumentException("잘못된 저장 이름");

    internal string SnapshotFile(Guid id) => Resolve("snapshots",id.ToString("N") + ".json");

    internal void EnsurePrivateRoot()
    {
        if (IsLive) throw new UnauthorizedAccessException();
        var directory = Directory.CreateDirectory(Root);
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(owner),FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,AccessControlType.Allow));
        directory.SetAccessControl(acl);
    }

    public string Asset(string version) => Resolve("assets", Segment(version));
    internal string CopyMarker(string hash,string extension) =>
        Resolve("copies",Path.GetFileName(Copy(hash,extension)) + ".owned");

    public string Copy(string hash, string extension)
    {
        if (hash.Length != 64 || !hash.All(Uri.IsHexDigit) || extension is not ("cur" or "ani"))
            throw new ArgumentException("잘못된 커서 참조");
        return Resolve("copies", hash + "." + extension);
    }

    private string Resolve(string folder, string file)
    {
        if (owner != Account()) throw new UnauthorizedAccessException();
        var path = Path.GetFullPath(Path.Combine(root, folder, file));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException();
        for (string? part = path; part != null; part = Path.GetDirectoryName(part))
        {
            try
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new UnauthorizedAccessException("연결된 경로는 사용할 수 없습니다.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return path;
    }
}
