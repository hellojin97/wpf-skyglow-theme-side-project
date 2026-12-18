using System.Windows;
using System.Windows.Input;
using Skyglow.CursorManager.ViewModels;

namespace Skyglow.CursorManager.Views;

public partial class RecoveryView : Window
{
    public RecoveryView(ApplyViewModel model)
    {
        InitializeComponent();
        Accessibility.Connect(this);
        DataContext = model;
        FocusManager.SetFocusedElement(this,CancelAction);
        Loaded += (_,_) => CancelAction.Focus();
        Closing += (_,e) =>
        {
            e.Cancel = model.Busy;
            if (!e.Cancel) model.Cancel();
        };
        Keep.Click += async (_,_) => await Submit(model.KeepAsync);
        Approve.Click += async (_,_) => await Submit(model.Locked ? model.RecoverAsync : model.ConfirmAsync);
    }

    private async Task Submit(Func<Task> command)
    {
        CancelAction.IsEnabled = false;
        try { await command(); }
        finally
        {
            CancelAction.IsEnabled = true;
            CancelAction.Focus();
        }
    }
}
