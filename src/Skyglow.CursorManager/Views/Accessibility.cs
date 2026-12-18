using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Skyglow.CursorManager.Views;

internal static class Accessibility
{
    internal static void Connect(Window window)
    {
        void Refresh()
        {
            bool dark;
            try
            {
                dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme",1) is 0;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
            {
                dark = false;
            }
            SetPalette(window,dark);
        }

        void Changed(object sender,UserPreferenceChangedEventArgs args) => window.Dispatcher.InvokeAsync(Refresh);
        Refresh();
        window.Loaded += (_,_) => SystemEvents.UserPreferenceChanged += Changed;
        window.Closed += (_,_) => SystemEvents.UserPreferenceChanged -= Changed;
        window.AddHandler(System.Windows.Data.Binding.TargetUpdatedEvent,
            new EventHandler<System.Windows.Data.DataTransferEventArgs>((_,e) =>
            {
                if (e.TargetObject is TextBlock { Text.Length: > 0 } label &&
                    AutomationProperties.GetLiveSetting(label) != AutomationLiveSetting.Off &&
                    AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                    UIElementAutomationPeer.CreatePeerForElement(label)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }));
    }

    internal static void SetPalette(Window window,bool dark)
    {
        void Set(string key,string value)
        {
            if (dark) window.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            else window.Resources.Remove(key);
        }
        Set("Page","#111A2B");
        Set("Surface","#203250");
        Set("Ink","#F5F8FF");
        Set("Muted","#C4D3EA");
        Set("Accent","#A9CAFF");
        Set("ErrorInk","#FFBDAE");
        Set("Edge","#9FB2D2");
    }

    internal static void ReturnFocus(Window owner,Control caller)
    {
        if (!owner.IsVisible || !caller.IsEnabled) return;
        FocusManager.SetFocusedElement(owner,caller);
        caller.Focus();
        caller.BringIntoView();
    }
}
