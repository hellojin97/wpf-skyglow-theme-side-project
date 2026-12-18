using System.Windows;
using Skyglow.CursorManager.Storage;
using Skyglow.CursorManager.Windows;

namespace Skyglow.CursorManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var store = UserStore.Current;
        var reader = Connect(new CursorReader(), store);
        var vm = new ViewModels.BrowseViewModel(reader, !SystemParameters.ClientAreaAnimation,store);
        MainWindow = new Views.MainWindow(vm,store);
        MainWindow.Show();
    }

    public static bool CanWrite => false;

    public static ICursorSettings Connect(ICursorSettings reader, UserStore store)
    {
        if (store.IsLive != (reader is CursorReader) || store.IsLive && reader is ICursorChanges)
            throw new InvalidOperationException("실제 설정과 시험 저장소를 함께 사용할 수 없습니다.");
        return reader;
    }
}
