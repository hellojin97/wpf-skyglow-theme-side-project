using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Operations;

public enum Progress { Planned, Writing, Verified, Restored, Unresolved }

public sealed record ChangeItem(string Key, string Expected, Progress Status = Progress.Planned);

public sealed record PendingOperation(Guid Id, string Kind, string ApprovedDiff, Guid BeforeId,
    RegistrationBackup? Backup, ChangeItem[] Items, Guid? RecoveryId = null);
