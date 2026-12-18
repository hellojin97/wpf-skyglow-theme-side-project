using System.Windows;
using Skyglow.CursorManager.ViewModels;

namespace Skyglow.CursorManager.Views;

public partial class ConfirmChange : Window
{
    public ConfirmChange(RegisterViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        System.Windows.Input.FocusManager.SetFocusedElement(this,CancelAction);
        Loaded += (_,_) => CancelAction.Focus();
        Closing += (_,e) => e.Cancel = model.Busy;
        Approve.Click += async (_,_) =>
        {
            CancelAction.IsEnabled = false;
            try { await model.ConfirmAsync(); }
            finally
            {
                CancelAction.IsEnabled = true;
                CancelAction.Focus();
            }
        };
    }
}
