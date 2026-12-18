using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Skyglow.CursorManager.ViewModels;
using Skyglow.CursorManager.Views;

namespace Skyglow.CursorManager.Tests;

public sealed class AccessibilityTests : ApplyFixture
{
    [Fact]
    public async Task ReducedMotionDoesNotReplayAfterSwitchingScheme()
    {
        using var vm = new BrowseViewModel(fake,true,store);
        await vm.SelectAsync(true);
        Assert.False(vm.Playing);
        Assert.Equal(new[] {"Arrow","AppStarting","Wait"},vm.Tiles.Where(t => t.Animated).Select(t => t.Asset.Role));
        vm.TogglePlayback();
        Assert.True(vm.Playing);
        await vm.SelectAsync(false);
        Assert.False(vm.Playing);
        await vm.SelectAsync(true);
        Assert.False(vm.Playing);
        vm.TogglePlayback();
        vm.TogglePlayback();
        Assert.False(vm.Playing);
        Assert.Equal(0,fake.Writes);
    }

    [Fact]
    public Task KeyboardOrderNamesAndSelection() => InWindow((window,vm) =>
    {
        var schemes = Assert.IsType<ListBox>(window.FindName("Schemes"));
        var roles = Assert.IsType<ListBox>(window.FindName("Roles"));
        Assert.Equal("Windows에 등록된 구성표",AutomationProperties.GetName(schemes));
        Assert.Equal("공통 커서",AutomationProperties.GetName(roles));
        Assert.Equal(16,roles.Items.Count);
        var item = Assert.IsType<ListBoxItem>(roles.ItemContainerGenerator.ContainerFromIndex(0));
        Assert.Contains("도움말 선택",AutomationProperties.GetName(item));
        Assert.Equal(AutomationLiveSetting.Assertive,AutomationProperties.GetLiveSetting(window.FindName("Warning") as TextBlock));
        Assert.Contains("선택됨",AutomationProperties.GetName(window.Classic));
        Assert.Same(window.Classic,FocusManager.GetFocusedElement(window));
        Assert.True(window.Classic.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
        Assert.Same(window.Pulse,FocusManager.GetFocusedElement(window));
        Assert.True(window.Pulse.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous)));
        Assert.Same(window.Classic,FocusManager.GetFocusedElement(window));
        var firstScheme = Assert.IsType<ListBoxItem>(schemes.ItemContainerGenerator.ContainerFromIndex(0));
        foreach (var target in new Control[] { window.Pulse,window.Playback,window.ReviewRegistration,
                     item,window.Details,firstScheme,window.ReviewApply,window.ReviewRestore,window.Retry,window.Classic })
        {
            var current = Assert.IsAssignableFrom<Control>(FocusManager.GetFocusedElement(window));
            Assert.True(current.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)),current.Name);
            Assert.Same(target,FocusManager.GetFocusedElement(window));
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task LightAndDarkPalettesKeepReadableContrast() => InWindow((window,vm) =>
    {
        double Luminance(string key)
        {
            var color = Assert.IsType<SolidColorBrush>(window.FindResource(key)).Color;
            return 0.2126*color.ScR + 0.7152*color.ScG + 0.0722*color.ScB;
        }
        foreach (bool dark in new[] { false,true })
        {
            Views.Accessibility.SetPalette(window,dark);
            Assert.Equal(dark,Luminance("Page") < Luminance("Ink"));
            foreach (string background in new[] { "Page","Surface" })
            foreach (string foreground in new[] { "Ink","Muted","Accent","ErrorInk" })
            {
                double a = Luminance(foreground), b = Luminance(background);
                Assert.True((Math.Max(a,b)+0.05)/(Math.Min(a,b)+0.05) >= 4.5,foreground);
            }
        }
        vm.TogglePlayback();
        vm.SetReducedMotion(true);
        Assert.False(vm.Playing);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ScaleChangePreservesSelectionAndHitTarget() => InWindow(async (window,vm) =>
    {
        var roles = Assert.IsType<ListBox>(window.FindName("Roles"));
        roles.SelectedIndex = 6;
        var selected = Assert.IsType<ListBoxItem>(roles.ItemContainerGenerator.ContainerFromIndex(6));
        FocusManager.SetFocusedElement(window,selected);
        foreach (double scale in new[] { 1.5,1.0 })
        {
            window.Viewport.LayoutTransform = new ScaleTransform(scale,scale);
            await vm.SetScaleAsync(scale);
            window.UpdateLayout();
            Assert.Equal(32*scale,vm.Pointer!.Image!.PixelWidth);
            Assert.Equal(6,roles.SelectedIndex);
            Assert.Same(selected,roles.ItemContainerGenerator.ContainerFromIndex(6));
            Assert.Same(selected,FocusManager.GetFocusedElement(window));
            selected.BringIntoView();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var center = selected.TranslatePoint(new Point(selected.ActualWidth/2,selected.ActualHeight/2),window);
            Assert.True(selected.IsAncestorOf((DependencyObject)window.InputHitTest(center)));
        }
        window.Width = 520;
        window.Height = 400;
        window.UpdateLayout();
        var scroll = Assert.IsType<ScrollViewer>(window.FindName("Viewport"));
        Assert.True(scroll.ScrollableWidth > 0 && scroll.ScrollableHeight > 0);
    });

    [Fact]
    public Task ArrowKeysChangeOnlyThePreview() => InWindow(async (window,vm) =>
    {
        foreach (var key in new[] { Key.Right,Key.Left })
        {
            var button = key == Key.Right ? window.Classic : window.Pulse;
            var input = new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            button.RaiseEvent(input);
            Assert.True(input.Handled);
            while (vm.Busy) await Task.Delay(10);
            Assert.Equal(key == Key.Right,vm.Pulse);
            Assert.Same(vm.Pulse ? window.Pulse : window.Classic,FocusManager.GetFocusedElement(window));
            Assert.False(vm.Playing);
            Assert.Equal(0,fake.Writes);
        }
    });

    [Fact]
    public Task RegistrationCancelReturnsToCaller() => InWindow((window,vm) =>
    {
        bool opened = false;
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            foreach (Window child in window.OwnedWindows)
            {
                opened = child is ConfirmChange && FocusManager.GetFocusedElement(child) is Button { IsCancel:true };
                child.Close();
            }
        }));
        window.ReviewRegistration.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(opened);
        Assert.Same(window.ReviewRegistration,FocusManager.GetFocusedElement(window));
        Assert.Equal(0,fake.Writes);
        return Task.CompletedTask;
    });

    private Task InWindow(Func<MainWindow,BrowseViewModel,Task> check)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    using var vm = new BrowseViewModel(fake,true,store);
                    await vm.RefreshAsync();
                    var window = new MainWindow(vm,store) { ShowActivated=false, ShowInTaskbar=false,
                        WindowStartupLocation=WindowStartupLocation.Manual, Left=-20000, Top=-20000 };
                    try
                    {
                        window.Show();
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        await check(window,vm);
                    }
                    finally { window.Close(); }
                    done.SetResult();
                }
                catch (Exception ex) { done.SetException(ex); }
                finally { dispatcher.InvokeShutdown(); }
            });
            Dispatcher.Run();
        }) { IsBackground=true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }
}
