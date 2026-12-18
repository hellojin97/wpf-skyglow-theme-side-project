using Skyglow.CursorManager.Operations;

namespace Skyglow.CursorManager.Storage;

public sealed record OperationJournal(string Owner, int Version = 1, long Generation = 0,
    Guid? FirstId = null, Guid? PreviousId = null, PendingOperation? Pending = null);
