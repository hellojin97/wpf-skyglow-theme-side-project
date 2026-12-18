using System.Windows;
using System.Windows.Input;
using Skyglow.CursorManager.Operations;
using Skyglow.CursorManager.ViewModels;

namespace Skyglow.CursorManager.Views;

public partial class RestoreView : Window
{
    public RestoreView(RestoreViewModel model)
    {
        InitializeComponent();
        Accessibility.Connect(this);
        DataContext = model;
        FocusManager.SetFocusedElement(this,CancelAction);
        Empty.Visibility = model.Options.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Choices.SelectionChanged += (_,_) => Review.IsEnabled = Choices.SelectedItem is RestoreSettings { Blocked:null };
        Loaded += (_,_) =>
        {
            if (model.Options.Count > 0) Choices.SelectedIndex = 0;
            CancelAction.Focus();
        };
        Review.Click += (_,_) =>
        {
            if (Choices.SelectedItem is not RestoreSettings choice) return;
            var confirm = model.Review(choice);
            new ConfirmChange(confirm) { Owner = this }.ShowDialog();
            if (confirm.Attempted) Close();
            else Accessibility.ReturnFocus(this,Review);
        };
    }
}
