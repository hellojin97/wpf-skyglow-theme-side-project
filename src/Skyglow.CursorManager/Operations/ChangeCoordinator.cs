using System.IO;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Operations;

public sealed record ChangeResult(bool Success, string Message);

internal sealed record ChangeStep(ChangeItem Item, Action Write, Func<bool> Verify, Action Undo);

internal sealed class ChangeCoordinator(JournalStore journal, CopyCleanup cleanup)
{
    public ChangeResult Run(PendingOperation operation, Func<bool> approved, ChangeStep[] steps)
    {
        if (operation.Kind != "Register") throw new InvalidOperationException();
        using var lease = journal.AcquireChange();
        var state = journal.Read();
        if (state.Pending != null) return new(false,"미완료 작업이 있어 등록할 수 없습니다.");
        if (!approved()) return new(false,"설정이 변경되었습니다. 다시 읽고 확인해 주세요.");

        return RunLocked(state,operation,steps);
    }

    internal ChangeResult RunLocked(OperationJournal state, PendingOperation operation, ChangeStep[] steps,
        Action? verifyAll = null, Action? verifyRollback = null)
    {
        // The verified backup must be durable before even the first file is copied.
        state = journal.Save(state with { Pending = operation });
        void Record(int index, Progress status)
        {
            var pending = state.Pending!;
            var items = pending.Items.ToArray();
            items[index] = items[index] with { Status = status };
            state = journal.Save(state with { Pending = pending with { Items = items } });
        }

        int attempted = -1;
        string stage = "변경 준비";
        try
        {
            for (int i=0; i<steps.Length; i++)
            {
                var step = steps[i];
                stage = step.Item.Key;
                Record(i,Progress.Writing);
                attempted = i;
                step.Write();
                if (!step.Verify()) throw new IOException("결과 불일치");
                Record(i,Progress.Verified);
            }
            stage = "다시 읽기 및 결과 확인";
            verifyAll?.Invoke();
            journal.Save(CheckpointPolicy.Complete(state));
            return cleanup.AfterSuccess(operation.Kind switch
            {
                "Apply" => "적용 완료",
                "Restore" => "복원 완료 · 복원 직전 설정을 새 직전 시점으로 보관했습니다.",
                _ => "등록 완료 · 현재 커서는 그대로 유지됩니다."
            });
        }
        catch (Exception ex) when (Expected(ex))
        {
            var remaining = new List<string>();
            bool journalFailure = false;
            for (int i=attempted; i>=0; i--)
            {
                var status = Progress.Restored;
                try { steps[i].Undo(); }
                catch (Exception e) when (Expected(e))
                {
                    status = Progress.Unresolved;
                    remaining.Add(steps[i].Item.Key);
                }
                try { Record(i,status); }
                catch (Exception e) when (Expected(e)) { journalFailure = true; }
            }
            if (attempted >= 0 && verifyRollback != null)
            {
                try { verifyRollback(); }
                catch (Exception e) when (Expected(e)) { remaining.Add("다시 읽기 및 결과 확인"); }
            }
            if (ex is UnauthorizedAccessException) stage += " 권한";
            if (!journalFailure && remaining.Count == 0)
            {
                try { journal.Save(state with { Pending = null }); }
                catch (Exception e) when (Expected(e)) { journalFailure = true; }
            }
            if (journalFailure) remaining.Add("작업 기록");
            return remaining.Count == 0
                ? new(false,$"{stage} 실패 · 변경 사항을 되돌렸습니다. 다시 읽고 확인해 주세요.")
                : new(false,$"{stage} 실패 · 미복구 항목 {string.Join(", ",remaining)}. 백업을 보존했습니다. 외부 변경은 보존됩니다. 복구를 다시 시도해 주세요.");
        }
    }

    internal static bool Expected(Exception e) => e is IOException or InvalidDataException
        or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException
        or NotSupportedException or ArgumentException or DllNotFoundException or EntryPointNotFoundException;
}
