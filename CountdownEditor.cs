using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace ClockWinUI;

internal static class CountdownEditor
{
    private static Window? currentWindow;

    internal static void Show(LanguageCatalog language, Action<string, DateTime> startCountdown)
    {
        if (currentWindow is not null) { currentWindow.Activate(); return; }
        string L(string key) => language[key];
        Window window = new() { Title = L("NewCountdown") }; currentWindow = window;
        TextBox name = new() { Header = L("CountdownName"), PlaceholderText = L("TimerDefaultName"), HorizontalAlignment = HorizontalAlignment.Stretch };
        ComboBox mode = new() { Header = L("CountdownMode"), HorizontalAlignment = HorizontalAlignment.Stretch };
        mode.Items.Add(L("ByDuration")); mode.Items.Add(L("UntilDateTime")); mode.SelectedIndex = 0;
        NumberBox minutes = new() { Header = L("DurationMinutes"), Value = 15, Minimum = 1, Maximum = 525600, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten, HorizontalAlignment = HorizontalAlignment.Stretch };
        CalendarDatePicker date = new() { Header = L("TargetDate"), Date = new DateTimeOffset(DateTime.Today), HorizontalAlignment = HorizontalAlignment.Stretch };
        TimePicker time = new() { Header = L("TargetTime"), Time = DateTime.Now.AddMinutes(15).TimeOfDay, HorizontalAlignment = HorizontalAlignment.Stretch, ClockIdentifier = "24HourClock" };
        StackPanel durationPanel = new() { Spacing = 10 }; durationPanel.Children.Add(minutes);
        TextBlock quickLabel = new() { Text = L("QuickStart"), Margin = new Thickness(0, 4, 0, 0) }; durationPanel.Children.Add(quickLabel);
        StackPanel quick = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (int value in new[] { 5, 15, 25, 60 }) { Button preset = new() { Content = value + " min", MinWidth = 68 }; preset.Click += (_, _) => minutes.Value = value; quick.Children.Add(preset); }
        durationPanel.Children.Add(quick);
        StackPanel targetPanel = new() { Spacing = 10, Visibility = Visibility.Collapsed }; targetPanel.Children.Add(date); targetPanel.Children.Add(time);
        mode.SelectionChanged += (_, _) => { durationPanel.Visibility = mode.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed; targetPanel.Visibility = mode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed; };
        TextBlock error = new() { Foreground = new SolidColorBrush(Colors.OrangeRed), Visibility = Visibility.Collapsed, Text = L("TargetMustBeFuture") };
        Button cancel = new() { Content = L("Cancel"), MinWidth = 110 }, start = new() { Content = L("StartCountdown"), MinWidth = 150 };
        StackPanel actions = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10 }; actions.Children.Add(cancel); actions.Children.Add(start);
        StackPanel content = new() { Spacing = 14, Margin = new Thickness(28) };
        content.Children.Add(new TextBlock { Text = L("NewCountdown"), FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }); content.Children.Add(name); content.Children.Add(mode); content.Children.Add(durationPanel); content.Children.Add(targetPanel); content.Children.Add(error); content.Children.Add(actions);
        window.Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        cancel.Click += (_, _) => window.Close();
        start.Click += (_, _) =>
        {
            DateTime end;
            if (mode.SelectedIndex == 0)
            {
                if (!double.IsFinite(minutes.Value) || minutes.Value < 1 || minutes.Value > 525600) { error.Visibility = Visibility.Visible; return; }
                try { end = DateTime.Now.AddMinutes(minutes.Value); }
                catch { error.Visibility = Visibility.Visible; return; }
            }
            else
            {
                DateTime targetDate = date.Date?.LocalDateTime.Date ?? DateTime.Today;
                end = targetDate + time.Time;
                if (end <= DateTime.Now) { error.Visibility = Visibility.Visible; return; }
            }
            string timerName = string.IsNullOrWhiteSpace(name.Text) ? L("TimerDefaultName") : name.Text.Trim();
            startCountdown(timerName, end); window.Close();
        };
        window.Closed += (_, _) => { if (ReferenceEquals(currentWindow, window)) currentWindow = null; };
        window.Activate();
        nint hwnd = WindowNative.GetWindowHandle(window); AppWindow app = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(hwnd)); AppIcon.Apply(app); app.IsShownInSwitchers = false;
        DisplayArea area = DisplayArea.GetFromWindowId(app.Id, DisplayAreaFallback.Nearest); uint dpi = GetDpiForWindow(hwnd); int width = (int)(540 * dpi / 96d), height = (int)(570 * dpi / 96d); RectInt32 work = area.WorkArea;
        app.Resize(new SizeInt32(Math.Min(width, work.Width - 32), Math.Min(height, work.Height - 32))); app.Move(new PointInt32(work.X + (work.Width - Math.Min(width, work.Width - 32)) / 2, work.Y + (work.Height - Math.Min(height, work.Height - 32)) / 2));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
}
