using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Graphics;
using WinRT.Interop;

namespace ClockWinUI;

internal static class WinUiTrayMenu
{
    private static Window? menuWindow;

    internal static void Show(LanguageCatalog language, bool locked, Action openSettings, Action addCountdown, Action center, Action toggleLock, Action exit)
    {
        if (menuWindow is not null) { menuWindow.Activate(); return; }
        Window window = new() { Title = language["AppName"] }; menuWindow = window;
        bool dark = Application.Current.RequestedTheme == ApplicationTheme.Dark;
        StackPanel items = new() { Spacing = 2, Padding = new Thickness(6) };
        Border root = new()
        {
            CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(dark ? ColorHelper.FromArgb(90, 255, 255, 255) : ColorHelper.FromArgb(36, 0, 0, 0)),
            Background = new SolidColorBrush(dark ? ColorHelper.FromArgb(255, 44, 44, 44) : ColorHelper.FromArgb(255, 249, 249, 249)),
            Child = items
        };
        window.Content = root;

        Button settingsItem = Item(language["Settings"], "\uE713"); settingsItem.Click += (_, _) => Invoke(window, openSettings);
        Button countdownItem = Item(language["AddCountdown"], "\uE916"); countdownItem.Click += (_, _) => Invoke(window, addCountdown);
        Button centerItem = Item(language["CenterOnScreen"], "\uF5A0"); centerItem.Click += (_, _) => Invoke(window, center);
        Button lockItem = Item(locked ? language["UnlockPosition"] : language["LockPosition"], locked ? "\uE72E" : "\uE785"); lockItem.Click += (_, _) => Invoke(window, toggleLock);
        Button exitItem = Item(language["Exit"], "\uE8BB"); exitItem.Click += (_, _) => Invoke(window, exit);
        items.Children.Add(settingsItem); items.Children.Add(countdownItem); items.Children.Add(centerItem); items.Children.Add(lockItem);
        items.Children.Add(new Rectangle { Height = 1, Margin = new Thickness(8, 5, 8, 5), Fill = new SolidColorBrush(dark ? ColorHelper.FromArgb(45, 255, 255, 255) : ColorHelper.FromArgb(30, 0, 0, 0)) });
        items.Children.Add(exitItem);

        nint hwnd = WindowNative.GetWindowHandle(window);
        AppWindow app = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(hwnd)); AppIcon.Apply(app); app.IsShownInSwitchers = false;
        if (app.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false); presenter.IsResizable = false; presenter.IsMaximizable = false; presenter.IsMinimizable = false; presenter.IsAlwaysOnTop = true;
        }
        GetCursorPos(out POINT cursor);
        DisplayArea area = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest);
        app.Move(new PointInt32(cursor.X, cursor.Y));
        uint dpi = GetDpiForWindow(hwnd); int width = (int)Math.Round(264 * dpi / 96d), height = (int)Math.Round(260 * dpi / 96d);
        RectInt32 work = area.WorkArea; int x = Math.Clamp(cursor.X, work.X, work.X + work.Width - width), y = Math.Clamp(cursor.Y, work.Y, work.Y + work.Height - height);
        app.Resize(new SizeInt32(width, height)); app.Move(new PointInt32(x, y));
        int corner = 2; DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));
        window.Closed += (_, _) => { if (ReferenceEquals(menuWindow, window)) menuWindow = null; };
        window.Activated += (_, e) => { if (e.WindowActivationState == WindowActivationState.Deactivated) TryClose(window); };
        window.Activate();
        BringToFront(hwnd);
        Microsoft.UI.Dispatching.DispatcherQueueTimer raiseTimer = window.DispatcherQueue.CreateTimer();
        raiseTimer.Interval = TimeSpan.FromMilliseconds(80); raiseTimer.IsRepeating = false;
        raiseTimer.Tick += (_, _) => { raiseTimer.Stop(); if (ReferenceEquals(menuWindow, window)) BringToFront(hwnd); };
        raiseTimer.Start();
    }

    private static Button Item(string text, string glyph)
    {
        Grid content = new() { ColumnSpacing = 13 }; content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) }); content.ColumnDefinitions.Add(new ColumnDefinition());
        FontIcon icon = new() { Glyph = glyph, FontSize = 17, VerticalAlignment = VerticalAlignment.Center };
        TextBlock label = new() { Text = text, FontSize = 15, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(label, 1); content.Children.Add(icon); content.Children.Add(label);
        return new Button { Content = content, Height = 42, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 0, 10, 0) };
    }

    private static void Invoke(Window window, Action action) { TryClose(window); action(); }
    private static void TryClose(Window window) { try { window.Close(); } catch { } }
    private static void BringToFront(nint hwnd)
    {
        SetWindowPos(hwnd, new nint(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
        SetForegroundWindow(hwnd);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int width, int height, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
