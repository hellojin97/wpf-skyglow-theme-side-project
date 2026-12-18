using Skyglow.CursorManager.Operations;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.ViewModels;

public sealed class RestoreViewModel
{
    public IReadOnlyList<RestoreSettings> Options { get; } = [];
    public string Message { get; }
    public RestoreViewModel(ICursorSettings reader, UserStore store)
    {
        App.Connect(reader,store);
        try
        {
            var state = new JournalStore(store).Inspect();
            if (state.Pending != null)
            {
                Message = "미완료 작업을 먼저 확인해 주세요.";
                return;
            }
            var current = reader.Read();
            var choices = new List<RestoreSettings>();
            var notes = new List<string>();
            void Add(Guid? id,string title)
            {
                if (id == null) { notes.Add(title + " 기록 없음"); return; }
                try { choices.Add(new RestoreSettings(reader,store,current,state,id.Value,title)); }
                catch (UnauthorizedAccessException) { notes.Add(title + " 접근 권한 부족"); }
                catch (Exception e) when (ChangeCoordinator.Expected(e))
                { notes.Add(title + " 백업 손상 또는 누락 · 복원할 수 없습니다."); }
            }
            if (state.FirstId != null && state.FirstId == state.PreviousId)
                Add(state.FirstId,"최초ㆍ직전 (동일 시점)");
            else
            {
                Add(state.FirstId,"최초");
                Add(state.PreviousId,"직전");
            }
            Options = choices;
            Message = notes.Count == 0 ? "복원할 시점을 선택해 주세요." : string.Join("  /  ",notes);
        }
        catch (UnauthorizedAccessException) { Message = "복원 기록에 접근할 권한이 없습니다."; }
        catch (Exception e) when (ChangeCoordinator.Expected(e))
        { Message = "현재 설정 또는 복원 기록을 확인할 수 없습니다. 다시 읽어 주세요."; }
    }

    public ChangeConfirmation Review(RestoreSettings choice)
    {
        if (!Options.Contains(choice)) throw new InvalidOperationException();
        return new("복원",choice.Label,choice.Blocked == null,choice.Execute,() => Task.CompletedTask,
            "구성표 이름과 출처, 역할별 지정 상태를 복원합니다. 등록 목록은 유지하고 현재 설정은 새 직전 시점으로 보관합니다.",
            "현재 커서 파일을 이 계정에 백업합니다. 실패하면 앱이 바꾼 값만 되돌립니다. 원본은 덮어쓰지 않습니다." + CopyCleanup.Notice,
            choice.Blocked ?? choice.Difference);
    }
}
