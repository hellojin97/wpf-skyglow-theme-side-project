using System.ComponentModel;
using System.IO;
using Skyglow.CursorManager.Cursors;
using Skyglow.CursorManager.Operations;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager.ViewModels;

public sealed class ApplyViewModel : INotifyPropertyChanged
{
    private readonly ICursorSettings reader;
    private readonly UserStore store;
    private readonly Scheme candidate;
    private ApplyScheme? apply;
    private RecoveryService? recovery;
    private bool closed;
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool Busy { get; private set; }
    public bool Locked { get; private set; }
    public bool Succeeded { get; private set; }
    public bool CanConfirm => !closed && !Busy && !Locked && apply is { Blocked:null };
    public bool CanRecover => !closed && !Busy && recovery is { CanResolve:true };
    public bool CanAct => CanConfirm || CanRecover;
    public string Message { get; private set; } = "";
    public string Difference { get; private set; } = "";
    public string Title => Succeeded ? "작업 결과" : Locked ? "미완료 작업 확인" : candidate.Name + " 적용";
    public string ActionLabel => Locked ? "작업 전 상태로 복구" : "적용";
    public string CancelLabel => Succeeded ? "닫기" : Locked ? "나중에 결정" : "취소";
    private bool registrationPending;
    public string Impact => Scope + (Succeeded ? "" : CopyCleanup.Notice);
    private string Scope => Succeeded ? "닫기를 누르면 현재 설정을 다시 읽습니다." : registrationPending
        ? "등록 복구는 이번에 추가한 구성표와 사용하지 않는 설치 파일만 정리합니다. 활성 커서는 바뀌지 않습니다."
        : Locked
        ? "새 변경이 잠겼습니다. 현재 상태 유지는 설정을 쓰지 않고 작업을 종료합니다. 첫 적용 중단 시 작업 전 백업을 최초 설정으로 보존합니다. 복구는 현재 설정과 개인 커서 파일을 계정 전용으로 백업하고 아래 대상만 되돌립니다. 보류하면 조회와 미리보기만 가능합니다."
        : "현재 계정의 커서 구성표 이름과 출처, 17개 역할을 변경합니다. 사용 중인 커서 파일은 이 계정에만 백업하며 등록 목록은 유지합니다. 실패하면 앱이 바꾼 값만 되돌립니다.";

    public ApplyViewModel(ICursorSettings reader,UserStore store,Scheme candidate)
    {
        this.reader = App.Connect(reader,store);
        this.store = store;
        this.candidate = candidate;
        Review();
    }

    private void Review()
    {
        apply = null;
        recovery = null;
        registrationPending = false;
        Difference = "";
        Locked = true;
        try
        {
            var state = new JournalStore(store).Inspect();
            var current = reader.Read();
            Locked = state.Pending != null;
            registrationPending = state.Pending?.Kind == "Register";
            if (Locked)
            {
                var pending = new RecoveryService(reader,store,state,current);
                Difference = pending.Describe();
                recovery = pending;
                Message = "미복구 항목을 확인한 뒤 유지하거나 복구를 다시 시도해 주세요.";
            }
            else
            {
                apply = new ApplyScheme(reader,store,current,candidate);
                Difference = apply.Difference;
                Message = apply.Blocked ?? "적용할 구성표와 변경 범위를 확인해 주세요.";
            }
        }
        catch (Exception e) when (ChangeCoordinator.Expected(e))
        {
            Message = "작업 기록이나 백업을 확인할 수 없습니다. 접근 권한과 파일을 확인한 후 다시 읽어 주세요.";
        }
    }

    public void Cancel() { if (!Busy) closed = true; }
    public Task ConfirmAsync() => CanConfirm ? RunAsync(apply!.Execute) : Task.CompletedTask;
    public Task RecoverAsync() => CanRecover ? RunAsync(() => recovery!.Resolve(false,Difference)) : Task.CompletedTask;
    public Task KeepAsync() => CanRecover ? RunAsync(() => recovery!.Resolve(true,Difference)) : Task.CompletedTask;

    private async Task RunAsync(Func<ChangeResult> action)
    {
        Busy = true;
        Message = "백업과 변경 결과를 확인하고 있습니다…";
        PropertyChanged?.Invoke(this,new(null));
        try
        {
            ChangeResult result;
            try { result = await Task.Run(action); }
            catch (Exception e) when (ChangeCoordinator.Expected(e))
            {
                var reason = e switch
                {
                    UnauthorizedAccessException => "권한 부족",
                    InvalidDataException invalid => invalid.Message,
                    _ => "작업 잠금 또는 파일 확인 실패"
                };
                result = new(false,reason + " · 백업과 미복구 항목을 확인하고 다시 시도해 주세요.");
            }
            Succeeded = result.Success;
            if (!Succeeded) Review();
            else { closed = true; Locked = false; Difference = result.Message; }
            Message = result.Message;
        }
        finally
        {
            Busy = false;
            PropertyChanged?.Invoke(this,new(null));
        }
    }
}
