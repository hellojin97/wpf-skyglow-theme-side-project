using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Skyglow.CursorManager.Windows;

internal static class CursorTransaction
{
    // Keep comparison and write together. Never fall back to an unconditional write.
    internal static void Update(bool registration,Action<RegistryKey> change)
    {
        using var transaction = CreateTransaction(0,0,0,0,0,0,0);
        if (transaction.IsInvalid) throw new IOException("커서 트랜잭션 시작 실패");
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,RegistryView.Default);
        const int queryAndSet = 0x0001 | 0x0002;
        SafeRegistryHandle handle;
        int error = registration
            ? RegCreateKeyTransactedW(hive.Handle,CursorReader.ActivePath + @"\Schemes",0,0,0,queryAndSet,0,
                out handle,out _,transaction,0)
            : RegOpenKeyTransactedW(hive.Handle,CursorReader.ActivePath,0,queryAndSet,out handle,transaction,0);
        if (error == 5) throw new UnauthorizedAccessException();
        if (error != 0) throw new IOException($"커서 키 열기 실패 ({error})");
        using (handle)
        using (var key = RegistryKey.FromHandle(handle))
        {
            change(key);
        }
        if (!CommitTransaction(transaction)) throw new IOException("커서 변경 확정 실패");
    }

    [DllImport("ktmw32.dll",SetLastError=true)]
    private static extern SafeFileHandle CreateTransaction(nint attributes,nint id,uint options,
        uint isolation,uint flags,uint timeout,nint description);

    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int RegOpenKeyTransactedW(SafeRegistryHandle hive,string path,uint options,
        int access,out SafeRegistryHandle key,SafeFileHandle transaction,nint extended);

    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int RegCreateKeyTransactedW(SafeRegistryHandle hive,string path,uint reserved,
        nint className,uint options,int access,nint security,out SafeRegistryHandle key,
        out uint disposition,SafeFileHandle transaction,nint extended);

    [DllImport("ktmw32.dll",SetLastError=true)]
    private static extern bool CommitTransaction(SafeFileHandle transaction);
}
