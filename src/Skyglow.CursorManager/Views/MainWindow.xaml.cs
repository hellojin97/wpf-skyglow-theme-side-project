using System.Windows;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;
using Skyglow.CursorManager.ViewModels;
using Skyglow.CursorManager.Storage;

namespace Skyglow.CursorManager.Views;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly BrowseViewModel vm;

    public MainWindow(BrowseViewModel model, UserStore store)
    {
        InitializeComponent();
        Accessibility.Connect(this);
        vm = model;
        DataContext = vm;
        void Tick(object? sender,EventArgs e) => vm.Tick();
        void Changed(object? sender,System.ComponentModel.PropertyChangedEventArgs e) => UpdateControls();
        void MotionChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
                vm.SetReducedMotion(!SystemParameters.ClientAreaAnimation);
        }
        SystemParameters.StaticPropertyChanged += MotionChanged;
        timer.Tick += Tick;
        vm.PropertyChanged += Changed;
        bool inspecting = false;
        async Task InspectAsync()
        {
            if (!vm.CanInspect || inspecting) return;
            inspecting = true;
            try
            {
                var review = await vm.ReviewApplyAsync(store);
                if (!IsVisible) return;
                new RecoveryView(review) { Owner = this }.ShowDialog();
                await vm.RefreshRegistrationAsync();
                Accessibility.ReturnFocus(this,ReviewApply);
            }
            finally { inspecting = false; }
        }
        ReviewApply.Click += async (_,_) => await InspectAsync();
        ReviewRestore.Click += async (_,_) =>
        {
            if (!vm.CanRestore || inspecting) return;
            inspecting = true;
            try
            {
                var restore = await vm.RestoreAsync(store);
                if (!IsVisible) return;
                new RestoreView(restore) { Owner = this }.ShowDialog();
                await vm.RefreshRegistrationAsync();
                Accessibility.ReturnFocus(this,ReviewRestore.IsEnabled ? ReviewRestore : ReviewApply);
            }
            finally { inspecting = false; }
        };
        Loaded += async (_,_) =>
        {
            Accessibility.ReturnFocus(this,vm.Pulse ? Pulse : Classic);
            await vm.SetScaleAsync(VisualTreeHelper.GetDpi(this).DpiScaleX);
            if (!IsVisible) return;
            if (vm.Tiles.Count == 0) await vm.RefreshAsync();
            if (IsVisible && vm.Locked) await InspectAsync();
        };
        DpiChanged += async (_,e) =>
        {
            await vm.SetScaleAsync(e.NewDpi.DpiScaleX);
            if (IsKeyboardFocusWithin && Keyboard.FocusedElement is FrameworkElement focus)
                focus.BringIntoView();
        };
        Classic.PreviewKeyDown += ChooseScheme;
        Pulse.PreviewKeyDown += ChooseScheme;
        Classic.Click += async (_,_) => await vm.SelectAsync(false);
        Pulse.Click += async (_,_) => await vm.SelectAsync(true);
        Playback.Click += (_,_) => vm.TogglePlayback();
        Retry.Click += async (_,_) =>
        {
            await vm.RefreshAsync();
            Accessibility.ReturnFocus(this,Retry);
        };
        ReviewRegistration.Click += (_,_) =>
        {
            if (!vm.CanReview) return;
            new ConfirmChange(vm.Review(store)) { Owner = this }.ShowDialog();
            Accessibility.ReturnFocus(this,ReviewRegistration.IsEnabled ? ReviewRegistration : ReviewApply);
        };
        Details.Click += (_,_) => MessageBox.Show(this, string.Join(Environment.NewLine,vm.ActiveRoles),
            vm.ActiveName, MessageBoxButton.OK,MessageBoxImage.Information);
        StateChanged += (_,_) => UpdateControls();
        Closed += (_,_) =>
        {
            SystemParameters.StaticPropertyChanged -= MotionChanged;
            timer.Stop();
            timer.Tick -= Tick;
            vm.PropertyChanged -= Changed;
            vm.Dispose();
            DataContext = null;
        };
        UpdateControls();
    }

    private async void ChooseScheme(object sender,KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right) || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        bool pulse = e.Key == Key.Right;
        Accessibility.ReturnFocus(this,pulse ? Pulse : Classic);
        if (pulse != vm.Pulse) await vm.SelectAsync(pulse);
    }

    private void UpdateControls()
    {
        timer.IsEnabled = vm.Playing && WindowState != WindowState.Minimized;
        Details.IsEnabled = vm.ActiveRoles.Count > 0;
        Retry.IsEnabled = !vm.Busy;
        var inactive = vm.Pulse ? Classic : Pulse;
        inactive.ClearValue(BackgroundProperty);
        inactive.ClearValue(ForegroundProperty);
        Classic.Content = "Classic";
        Pulse.Content = "Blue Pulse";
        var selected = vm.Pulse ? Pulse : Classic;
        selected.Background = new SolidColorBrush(Color.FromRgb(35,86,211));
        selected.Foreground = Brushes.White;
        AutomationProperties.SetName(inactive,inactive.Content.ToString()!);
        AutomationProperties.SetName(selected,selected.Content + " 선택됨");
        selected.Content = "✓  " + selected.Content;
    }
}
