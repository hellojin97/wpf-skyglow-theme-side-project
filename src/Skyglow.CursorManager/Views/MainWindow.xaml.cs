using System.Windows;
using System.Windows.Media;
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
        vm = model;
        DataContext = vm;
        void Tick(object? sender,EventArgs e) => vm.Tick();
        void Changed(object? sender,System.ComponentModel.PropertyChangedEventArgs e) => UpdateControls();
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
                ReviewApply.Focus();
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
                ReviewRestore.Focus();
            }
            finally { inspecting = false; }
        };
        Loaded += async (_,_) =>
        {
            await vm.SetScaleAsync(VisualTreeHelper.GetDpi(this).DpiScaleX);
            if (!IsVisible) return;
            if (vm.Tiles.Count == 0) await vm.RefreshAsync();
            if (IsVisible && vm.Locked) await InspectAsync();
        };
        DpiChanged += async (_,e) => await vm.SetScaleAsync(e.NewDpi.DpiScaleX);
        Classic.Click += async (_,_) => await vm.SelectAsync(false);
        Pulse.Click += async (_,_) => await vm.SelectAsync(true);
        Playback.Click += (_,_) => vm.TogglePlayback();
        Retry.Click += async (_,_) => await vm.RefreshAsync();
        ReviewRegistration.Click += (_,_) =>
        {
            if (vm.CanReview)
                new ConfirmChange(vm.Review(store)) { Owner = this }.ShowDialog();
        };
        Details.Click += (_,_) => MessageBox.Show(this, string.Join(Environment.NewLine,vm.ActiveRoles),
            vm.ActiveName, MessageBoxButton.OK,MessageBoxImage.Information);
        StateChanged += (_,_) => UpdateControls();
        Closed += (_,_) =>
        {
            timer.Stop();
            timer.Tick -= Tick;
            vm.PropertyChanged -= Changed;
            vm.Dispose();
            DataContext = null;
        };
        UpdateControls();
    }

    private void UpdateControls()
    {
        timer.IsEnabled = vm.Playing && WindowState != WindowState.Minimized;
        Details.IsEnabled = vm.ActiveRoles.Count > 0;
        Retry.IsEnabled = !vm.Busy;
        Classic.Background = Pulse.Background = Brushes.White;
        Classic.Foreground = Pulse.Foreground = Brushes.MidnightBlue;
        Classic.Content = "Classic";
        Pulse.Content = "Blue Pulse";
        var selected = vm.Pulse ? Pulse : Classic;
        selected.Background = new SolidColorBrush(Color.FromRgb(35,86,211));
        selected.Foreground = Brushes.White;
        selected.Content = "✓  " + selected.Content;
    }
}
