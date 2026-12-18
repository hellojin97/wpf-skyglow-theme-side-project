using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Operations;

internal static class CheckpointPolicy
{
    public static OperationJournal Complete(OperationJournal state, bool keep = false)
    {
        var op = state.Pending ?? throw new InvalidOperationException();
        return state with
        {
            Pending = null,
            FirstId = op.Kind == "Apply" ? state.FirstId ?? op.BeforeId : state.FirstId,
            PreviousId = !keep && op.Kind is ("Apply" or "Restore") ? op.BeforeId : state.PreviousId
        };
    }
}
