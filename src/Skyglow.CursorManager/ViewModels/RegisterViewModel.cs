using System.ComponentModel;
using Skyglow.CursorManager.Operations;

namespace Skyglow.CursorManager.ViewModels;

public sealed class RegisterViewModel(RegisterScheme registration, Func<Task> refresh)
    : INotifyPropertyChanged
{
    private bool submitted;
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Name => registration.Name;
    public string Impact => "선택한 구성표의 17개 역할만 등록합니다. 현재 커서와 다른 구성표는 그대로 유지됩니다.";
    public bool Busy { get; private set; }
    public bool Succeeded { get; private set; }
    public bool CanConfirm => !submitted && registration.Allowed;
    public string CloseLabel => CanConfirm ? "취소" : "닫기";
    public string Message { get; private set; } = registration.Status switch
    {
        "등록됨" => "등록됨 · 같은 내용의 구성표가 있어 추가할 필요가 없습니다.",
        "미등록" when registration.Allowed => "미등록 → 등록됨",
        "미등록" => "미등록 · 읽기 전용 버전에서는 Windows에 등록할 수 없습니다.",
        "확인 필요" => "목록을 다시 읽고 등록 상태를 확인해 주세요.",
        var conflict => conflict + " · 기존 항목을 덮어쓰지 않습니다."
    };

    public async Task ConfirmAsync()
    {
        if (!CanConfirm) return;
        submitted = Busy = true;
        Message = "등록 결과를 확인하고 있습니다…";
        Notify();
        try
        {
            var result = await Task.Run(registration.Execute);
            Succeeded = result.Success;
            Message = result.Message;
        }
        catch (Exception e) when (ChangeCoordinator.Expected(e))
        {
            Message = "작업 잠금 또는 백업 확인 실패 · 권한과 작업 기록을 확인하고 다시 시도해 주세요.";
        }
        finally
        {
            try { await refresh(); }
            finally
            {
                Busy = false;
                Notify();
            }
        }
    }

    private void Notify() => PropertyChanged?.Invoke(this,new(null));
}
