using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Win32;
using Windows.Graphics;
using WinRT.Interop;

namespace ClockWinUI;

internal static class SettingsEditor
{
    private static Window? currentEditor;

    internal static Task ShowAsync(SettingsStore settings, Action apply, Action openCountdownCreator, Action previewSound, Action previewFlash)
    {
        if (currentEditor is not null) { currentEditor.Activate(); return Task.CompletedTask; }
        LanguageCatalog language = LanguageCatalog.Load(settings.Language);
        string L(string key) => language[key];

        ComboBox languageCode = Combo(["zh-CN", "en-US"], settings.Language);
        ComboBox timeFormat = Combo(["HH:mm:ss", "HH:mm", "hh:mm:ss tt", "hh:mm tt"], settings.TimeFormat);
        ComboBox dateFormat = Combo(["yyyy年M月d日 dddd", "yyyy-MM-dd dddd", "dddd, MMMM d, yyyy", "yyyy/MM/dd"], settings.DateFormat);
        ComboBox timeFont = Combo(["Segoe UI Variable Display", "Segoe UI", "Arial", "Consolas", "Microsoft YaHei UI"], settings.TimeFont);
        ComboBox dateFont = Combo(["Microsoft YaHei UI", "Segoe UI Variable Text", "Segoe UI", "Arial"], settings.DateFont);
        ComboBox countdownFont = Combo(["Microsoft YaHei UI", "Segoe UI Variable Text", "Segoe UI", "Consolas"], settings.CountdownFont);
        NumberBox timeSize = Number(settings.TimeSize, 24, 160), dateSize = Number(settings.DateSize, 10, 48), countdownSize = Number(settings.CountdownSize, 9, 48);
        Slider transparency = Slider(settings.Transparency), radius = Slider(settings.CornerRadius, 0, 48), timerTransparency = Slider(settings.CountdownTransparency);
        ToggleSwitch showDate = Toggle(L("ShowDate"), settings.ShowDate), glass = Toggle(L("EnableGlass"), settings.GlassEffect);
        ToggleSwitch locked = Toggle(L("LockClickThrough"), settings.Locked), topmost = Toggle(L("AlwaysOnTop"), settings.AlwaysOnTop);
        ToggleSwitch snap = Toggle(L("AutoSnap"), settings.AutoSnap), startup = Toggle(L("StartWithWindows"), settings.StartWithWindows);
        ToggleSwitch sound = Toggle(L("CountdownSound"), settings.Sound), flash = Toggle(L("FlashOnFinish"), settings.Flash);
        SoundOption[] soundOptions = [new("Windows Notify System Generic.wav", "Windows Notify"), new("Windows Notify Messaging.wav", "Windows Message"), new("Windows Notify Calendar.wav", "Windows Calendar"), new("Windows Ding.wav", "Windows Ding"), new("Alarm01.wav", "Windows Alarm 01"), new("chimes.wav", "Windows Chimes")];
        ComboBox soundChoice = new() { ItemsSource = soundOptions, HorizontalAlignment = HorizontalAlignment.Stretch }; soundChoice.SelectedItem = soundOptions.FirstOrDefault(x => x.FileName == settings.CountdownSound) ?? soundOptions[0];
        FlashOption[] flashOptions = [new("Background", L("FlashBackground")), new("Border", L("FlashBorder")), new("Text", L("FlashText"))];
        ComboBox flashStyle = new() { ItemsSource = flashOptions, HorizontalAlignment = HorizontalAlignment.Stretch }; flashStyle.SelectedItem = flashOptions.FirstOrDefault(x => x.Id == settings.FlashStyle) ?? flashOptions[1];
        SpeedOption[] speedOptions = [new(600, L("Slow")), new(300, L("Normal")), new(150, L("Fast"))];
        ComboBox flashSpeed = new() { ItemsSource = speedOptions, HorizontalAlignment = HorizontalAlignment.Stretch }; flashSpeed.SelectedItem = speedOptions.OrderBy(x => Math.Abs(x.Interval - settings.FlashInterval)).First();
        NumberBox flashCount = Number(settings.FlashCount, 1, 20);
        ColorChoice timeColor = ColorButton(L("TimeColor"), Parse(settings.TimeColor));
        ColorChoice dateColor = ColorButton(L("DateTimerColor"), Parse(settings.DateColor));
        ColorChoice backgroundColor = ColorButton(L("BackgroundColor"), Parse(settings.BackgroundColor));
        ColorChoice timerBackground = ColorButton(L("TimerBackgroundColor"), Parse(settings.CountdownBackgroundColor));
        ColorChoice flashColor = ColorButton(L("FlashColor"), Parse(settings.FlashColor));

        TimeZoneOption[] zoneOptions = TimeZoneInfo.GetSystemTimeZones().Select(x => new TimeZoneOption(x.Id, x.DisplayName)).ToArray();
        StackPanel zoneRows = new() { Spacing = 8 };
        List<ZoneEditor> zoneEditors = [];
        bool ready = false;
        bool updatingStartup = false;

        void ApplyLive()
        {
            if (!ready || updatingStartup) return;
            bool previousStartup = settings.StartWithWindows;
            bool startupChanged = settings.StartWithWindows != startup.IsOn;
            settings.Language = Selected(languageCode, settings.Language);
            settings.TimeFormat = Selected(timeFormat, settings.TimeFormat); settings.DateFormat = Selected(dateFormat, settings.DateFormat);
            settings.TimeFont = Selected(timeFont, settings.TimeFont); settings.DateFont = Selected(dateFont, settings.DateFont); settings.CountdownFont = Selected(countdownFont, settings.CountdownFont);
            settings.TimeSize = ValidNumber(timeSize.Value, settings.TimeSize, 24, 160); settings.DateSize = ValidNumber(dateSize.Value, settings.DateSize, 10, 48); settings.CountdownSize = ValidNumber(countdownSize.Value, settings.CountdownSize, 9, 48);
            settings.Transparency = ValidNumber(transparency.Value, settings.Transparency, 0, 100); settings.CornerRadius = ValidNumber(radius.Value, settings.CornerRadius, 0, 48); settings.CountdownTransparency = ValidNumber(timerTransparency.Value, settings.CountdownTransparency, 0, 100);
            settings.TimeColor = Hex(timeColor.Color); settings.DateColor = Hex(dateColor.Color); settings.BackgroundColor = Hex(backgroundColor.Color); settings.CountdownBackgroundColor = Hex(timerBackground.Color);
            settings.ShowDate = showDate.IsOn; settings.GlassEffect = glass.IsOn; settings.Locked = locked.IsOn; settings.AlwaysOnTop = topmost.IsOn; settings.AutoSnap = snap.IsOn; settings.StartWithWindows = startup.IsOn; settings.Sound = sound.IsOn; settings.Flash = flash.IsOn;
            if (soundChoice.SelectedItem is SoundOption selectedSound) settings.CountdownSound = selectedSound.FileName;
            if (flashStyle.SelectedItem is FlashOption selectedStyle) settings.FlashStyle = selectedStyle.Id;
            if (flashSpeed.SelectedItem is SpeedOption selectedSpeed) settings.FlashInterval = selectedSpeed.Interval;
            settings.FlashCount = (int)Math.Round(ValidNumber(flashCount.Value, settings.FlashCount, 1, 20)); settings.FlashColor = Hex(flashColor.Color);
            settings.AdditionalTimeZones.Clear();
            foreach (ZoneEditor row in zoneEditors)
                if (row.Zone.SelectedItem is TimeZoneOption option) settings.AdditionalTimeZones.Add(new AdditionalTimeZone { Id = option.Id, Label = row.Label.Text.Trim(), ShowSeconds = row.ShowSeconds.IsChecked == true });
            settings.SecondaryTimeZone = settings.AdditionalTimeZones.FirstOrDefault()?.Id ?? "";
            if (startupChanged && !SetStartup(settings.StartWithWindows))
            {
                settings.StartWithWindows = previousStartup;
                updatingStartup = true;
                startup.IsOn = previousStartup;
                updatingStartup = false;
            }
            settings.Save();
            try { apply(); } catch (Exception exception) { LogNonFatal("Apply settings", exception); }
        }

        void AddZoneRow(AdditionalTimeZone entry)
        {
            TextBox label = new() { PlaceholderText = L("TimeZoneDescription"), Text = entry.Label, MinWidth = 0, MinHeight = 40, VerticalAlignment = VerticalAlignment.Center };
            ComboBox zone = new() { ItemsSource = zoneOptions, HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = L("SelectTimeZone"), MinWidth = 160, MinHeight = 40, VerticalAlignment = VerticalAlignment.Center };
            zone.SelectedItem = zoneOptions.FirstOrDefault(x => x.Id == entry.Id) ?? zoneOptions.FirstOrDefault(x => x.Id == "UTC") ?? zoneOptions.FirstOrDefault();
            CheckBox showSeconds = new() { Content = L("ShowSeconds"), IsChecked = entry.ShowSeconds, VerticalAlignment = VerticalAlignment.Center, MinWidth = 96 };
            Button remove = new() { Content = new SymbolIcon(Symbol.Delete), Width = 44, Height = 44, Padding = new Thickness(10), VerticalAlignment = VerticalAlignment.Center };
            ToolTipService.SetToolTip(remove, L("Remove"));
            Grid row = new() { ColumnSpacing = 10, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) }); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            Grid.SetColumn(zone, 1); Grid.SetColumn(showSeconds, 2); Grid.SetColumn(remove, 3); row.Children.Add(label); row.Children.Add(zone); row.Children.Add(showSeconds); row.Children.Add(remove);
            ZoneEditor editor = new(row, label, zone, showSeconds); zoneEditors.Add(editor); zoneRows.Children.Add(row);
            label.TextChanged += (_, _) => ApplyLive(); zone.SelectionChanged += (_, _) => ApplyLive(); showSeconds.Checked += (_, _) => ApplyLive(); showSeconds.Unchecked += (_, _) => ApplyLive();
            remove.Click += (_, _) => { zoneEditors.Remove(editor); zoneRows.Children.Remove(row); ApplyLive(); };
        }
        foreach (AdditionalTimeZone entry in settings.AdditionalTimeZones) AddZoneRow(entry);
        StackPanel addZoneContent = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        addZoneContent.Children.Add(new FontIcon { Glyph = "\uE710" }); addZoneContent.Children.Add(new TextBlock { Text = L("AddTimeZone"), VerticalAlignment = VerticalAlignment.Center });
        Button addZone = new() { Content = addZoneContent, HorizontalAlignment = HorizontalAlignment.Left };
        addZone.Click += (_, _) => { AddZoneRow(new AdditionalTimeZone { Id = "UTC", ShowSeconds = true }); ApplyLive(); };

        StackPanel timePage = Page();
        timePage.Children.Add(Heading(L("TimeAndDate"))); timePage.Children.Add(Labeled(L("Language"), languageCode)); timePage.Children.Add(Labeled(L("TimeFormat"), timeFormat)); timePage.Children.Add(Labeled(L("DateFormat"), dateFormat)); timePage.Children.Add(showDate);
        timePage.Children.Add(Heading(L("ExtraTimeZones"))); timePage.Children.Add(zoneRows); timePage.Children.Add(addZone);
        timePage.Children.Add(Heading(L("Fonts"))); timePage.Children.Add(Labeled(L("TimeFont"), timeFont)); timePage.Children.Add(Labeled(L("TimeSize"), timeSize)); timePage.Children.Add(Labeled(L("DateFont"), dateFont)); timePage.Children.Add(Labeled(L("DateSize"), dateSize));

        StackPanel appearancePage = Page();
        appearancePage.Children.Add(Heading(L("Background"))); appearancePage.Children.Add(glass); appearancePage.Children.Add(Labeled(L("Transparency"), transparency)); appearancePage.Children.Add(Labeled(L("CornerRadius"), radius)); appearancePage.Children.Add(backgroundColor.Button);
        appearancePage.Children.Add(Heading(L("TextColors"))); appearancePage.Children.Add(timeColor.Button); appearancePage.Children.Add(dateColor.Button);

        StackPanel behaviorPage = Page();
        behaviorPage.Children.Add(Heading(L("WindowBehavior"))); behaviorPage.Children.Add(locked); behaviorPage.Children.Add(topmost); behaviorPage.Children.Add(snap); behaviorPage.Children.Add(startup);
        StackPanel countdownPage = Page();
        Button newCountdown = new() { Content = L("NewCountdown"), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 160 }; newCountdown.Click += (_, _) => openCountdownCreator();
        countdownPage.Children.Add(newCountdown); countdownPage.Children.Add(Heading(L("CountdownAppearance"))); countdownPage.Children.Add(Labeled(L("CountdownFont"), countdownFont)); countdownPage.Children.Add(Labeled(L("CountdownSize"), countdownSize)); countdownPage.Children.Add(Labeled(L("TimerBackgroundTransparency"), timerTransparency)); countdownPage.Children.Add(timerBackground.Button);
        Button soundPreview = new() { Content = L("PreviewSound"), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 140 }; soundPreview.Click += (_, _) => { ApplyLive(); previewSound(); };
        Button flashPreview = new() { Content = L("PreviewFlash"), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 140 }; flashPreview.Click += (_, _) => { ApplyLive(); previewFlash(); };
        countdownPage.Children.Add(Heading(L("CountdownAlerts"))); countdownPage.Children.Add(sound); countdownPage.Children.Add(Labeled(L("SoundChoice"), soundChoice)); countdownPage.Children.Add(soundPreview);
        countdownPage.Children.Add(flash); countdownPage.Children.Add(Labeled(L("FlashStyle"), flashStyle)); countdownPage.Children.Add(flashColor.Button); countdownPage.Children.Add(Labeled(L("FlashSpeed"), flashSpeed)); countdownPage.Children.Add(Labeled(L("FlashCount"), flashCount)); countdownPage.Children.Add(flashPreview);

        StackPanel aboutPage = Page();
        Image appIcon = new() { Width = 112, Height = 112, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 8) };
        if (File.Exists(AppIcon.PngFilePath)) appIcon.Source = new BitmapImage(new Uri(AppIcon.PngFilePath));
        string version = typeof(SettingsEditor).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        aboutPage.Children.Add(appIcon);
        aboutPage.Children.Add(new TextBlock { Text = L("AppName"), FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        aboutPage.Children.Add(new TextBlock { Text = $"{L("Version")} {version}", Opacity = 0.72, FontSize = 14 });
        aboutPage.Children.Add(new TextBlock { Text = L("AboutDescription"), TextWrapping = TextWrapping.Wrap, MaxWidth = 620, Margin = new Thickness(0, 16, 0, 8) });
        aboutPage.Children.Add(Heading(L("TechnicalInformation")));
        aboutPage.Children.Add(new TextBlock { Text = "WinUI 3  ·  .NET 10  ·  Windows App SDK 2.3", IsTextSelectionEnabled = true });
        aboutPage.Children.Add(Heading(L("InstallLocation")));
        aboutPage.Children.Add(new TextBlock { Text = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap, Opacity = 0.78 });
        aboutPage.Children.Add(new TextBlock { Text = "© 2026 Big Clock", Opacity = 0.62, Margin = new Thickness(0, 24, 0, 0) });

        ScrollViewer timeScroll = Scroll(timePage), appearanceScroll = Scroll(appearancePage), behaviorScroll = Scroll(behaviorPage), countdownScroll = Scroll(countdownPage), aboutScroll = Scroll(aboutPage);
        NavigationViewItem timeItem = Nav(L("TimeAndDate"), "\uE823"), appearanceItem = Nav(L("Appearance"), "\uE790"), behaviorItem = Nav(L("BehaviorAndTimers"), "\uE8B7"), countdownItem = Nav(L("Countdown"), "\uE916"), aboutItem = Nav(L("About"), "\uE946");
        NavigationView navigation = new() { IsSettingsVisible = false, IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed, PaneDisplayMode = NavigationViewPaneDisplayMode.Left, OpenPaneLength = 190, IsPaneOpen = true, Content = timeScroll };
        navigation.MenuItems.Add(timeItem); navigation.MenuItems.Add(appearanceItem); navigation.MenuItems.Add(behaviorItem); navigation.MenuItems.Add(countdownItem); navigation.SelectedItem = timeItem;
        navigation.FooterMenuItems.Add(aboutItem);
        navigation.SelectionChanged += (_, e) => navigation.Content = ReferenceEquals(e.SelectedItem, appearanceItem) ? appearanceScroll : ReferenceEquals(e.SelectedItem, behaviorItem) ? behaviorScroll : ReferenceEquals(e.SelectedItem, countdownItem) ? countdownScroll : ReferenceEquals(e.SelectedItem, aboutItem) ? aboutScroll : timeScroll;

        Window editorWindow = new() { Title = L("BigClockSettings"), Content = navigation }; currentEditor = editorWindow;
        editorWindow.Closed += (_, _) => { if (ReferenceEquals(currentEditor, editorWindow)) currentEditor = null; };
        editorWindow.Activate();
        nint hwnd = WindowNative.GetWindowHandle(editorWindow);
        AppWindow app = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(hwnd));
        AppIcon.Apply(app);
        ApplyTitleBarTheme(app, navigation.ActualTheme);
        navigation.Loaded += (_, _) => ApplyTitleBarTheme(app, navigation.ActualTheme);
        navigation.ActualThemeChanged += (_, _) => ApplyTitleBarTheme(app, navigation.ActualTheme);
        DisplayArea area = DisplayArea.GetFromWindowId(app.Id, DisplayAreaFallback.Nearest); RectInt32 work = area.WorkArea; uint dpi = GetDpiForWindow(hwnd);
        int width = Math.Min((int)(860 * dpi / 96d), work.Width - 32), height = Math.Min((int)(760 * dpi / 96d), work.Height - 32); app.Resize(new SizeInt32(width, height)); app.Move(new PointInt32(work.X + (work.Width - width) / 2, work.Y + (work.Height - height) / 2));

        void WireColor(ColorChoice choice, string title)
        {
            choice.Button.Click += async (_, _) =>
            {
                Windows.UI.Color original = choice.Color;
                ColorPicker picker = Picker(choice.Color);
                picker.ColorChanged += (_, e) => { choice.SetColor(e.NewColor); ApplyLive(); };
                ContentDialog dialog = new() { Title = title, Content = picker, PrimaryButtonText = L("Done"), CloseButtonText = L("Cancel"), DefaultButton = ContentDialogButton.Primary, XamlRoot = choice.Button.XamlRoot };
                ContentDialogResult result = await dialog.ShowAsync();
                if (result != ContentDialogResult.Primary) { choice.SetColor(original); ApplyLive(); }
            };
        }
        WireColor(timeColor, L("TimeColor")); WireColor(dateColor, L("DateTimerColor")); WireColor(backgroundColor, L("BackgroundColor")); WireColor(timerBackground, L("TimerBackgroundColor")); WireColor(flashColor, L("FlashColor"));

        languageCode.SelectionChanged += (_, _) =>
        {
            if (!ready) return;
            string selectedLanguage = Selected(languageCode, settings.Language);
            if (selectedLanguage == settings.Language) return;
            ApplyLive();
            currentEditor = null;
            editorWindow.Close();
            _ = ShowAsync(settings, apply, openCountdownCreator, previewSound, previewFlash);
        };
        timeFormat.SelectionChanged += (_, _) => ApplyLive(); dateFormat.SelectionChanged += (_, _) => ApplyLive(); timeFont.SelectionChanged += (_, _) => ApplyLive(); dateFont.SelectionChanged += (_, _) => ApplyLive(); countdownFont.SelectionChanged += (_, _) => ApplyLive(); soundChoice.SelectionChanged += (_, _) => ApplyLive(); flashStyle.SelectionChanged += (_, _) => ApplyLive(); flashSpeed.SelectionChanged += (_, _) => ApplyLive();
        timeSize.ValueChanged += (_, _) => ApplyLive(); dateSize.ValueChanged += (_, _) => ApplyLive(); countdownSize.ValueChanged += (_, _) => ApplyLive(); transparency.ValueChanged += (_, _) => ApplyLive(); radius.ValueChanged += (_, _) => ApplyLive(); timerTransparency.ValueChanged += (_, _) => ApplyLive(); flashCount.ValueChanged += (_, _) => ApplyLive();
        showDate.Toggled += (_, _) => ApplyLive(); glass.Toggled += (_, _) => ApplyLive(); locked.Toggled += (_, _) => ApplyLive(); topmost.Toggled += (_, _) => ApplyLive(); snap.Toggled += (_, _) => ApplyLive(); startup.Toggled += (_, _) => ApplyLive(); sound.Toggled += (_, _) => ApplyLive(); flash.Toggled += (_, _) => ApplyLive();
        ready = true;
        return Task.CompletedTask;
    }

    private sealed record ZoneEditor(Grid Root, TextBox Label, ComboBox Zone, CheckBox ShowSeconds);
    private sealed record TimeZoneOption(string Id, string DisplayName) { public override string ToString() => DisplayName; }
    private sealed record SoundOption(string FileName, string DisplayName) { public override string ToString() => DisplayName; }
    private sealed record FlashOption(string Id, string DisplayName) { public override string ToString() => DisplayName; }
    private sealed record SpeedOption(int Interval, string DisplayName) { public override string ToString() => DisplayName; }
    private sealed class ColorChoice
    {
        private readonly Border swatch;
        public Button Button { get; }
        public Windows.UI.Color Color { get; private set; }
        public ColorChoice(string label, Windows.UI.Color color)
        {
            Color = color; swatch = new Border { Width = 36, Height = 24, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Colors.Gray), Background = new SolidColorBrush(color) };
            StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 12 }; content.Children.Add(swatch); content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, MinHeight = 48 };
        }
        public void SetColor(Windows.UI.Color color) { Color = color; swatch.Background = new SolidColorBrush(color); }
    }

    private static ColorChoice ColorButton(string label, Windows.UI.Color color) => new(label, color);
    private static StackPanel Page() => new() { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(28, 16, 28, 32) };
    private static ScrollViewer Scroll(object content) => new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private static NavigationViewItem Nav(string text, string glyph) => new() { Content = text, Icon = new FontIcon { Glyph = glyph } };
    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) };
    private static FrameworkElement Labeled(string label, FrameworkElement control) { control.MinHeight = Math.Max(control.MinHeight, 40); control.VerticalAlignment = VerticalAlignment.Center; Grid grid = new() { ColumnSpacing = 16, MinHeight = 44 }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); TextBlock text = new() { Text = label, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(control, 1); grid.Children.Add(text); grid.Children.Add(control); return grid; }
    private static ComboBox Combo(IEnumerable<string> values, string selected) { ComboBox c = new() { HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 40, VerticalAlignment = VerticalAlignment.Center }; foreach (string value in values) c.Items.Add(value); c.SelectedItem = selected; if (c.SelectedIndex < 0) { c.Items.Insert(0, selected); c.SelectedIndex = 0; } return c; }
    private static NumberBox Number(double value, double min, double max)
    {
        NumberBox box = new() { Value = ValidNumber(value, min, min, max), Minimum = min, Maximum = max, MinHeight = 40, VerticalAlignment = VerticalAlignment.Center, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten };
        box.Loaded += (_, _) => AlignNumberSpinner(box);
        return box;
    }
    private static void AlignNumberSpinner(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is RepeatButton button) { button.Width = 48; button.HorizontalContentAlignment = HorizontalAlignment.Center; }
            AlignNumberSpinner(child);
        }
    }
    private static Slider Slider(double value, double min = 0, double max = 100) => new() { Value = value, Minimum = min, Maximum = max, StepFrequency = 1 };
    private static ToggleSwitch Toggle(string header, bool value) => new() { Header = header, IsOn = value };
    private static void ApplyTitleBarTheme(AppWindow app, ElementTheme theme)
    {
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;

        bool dark = theme == ElementTheme.Dark;
        Windows.UI.Color background = dark ? ColorHelper.FromArgb(255, 32, 32, 32) : ColorHelper.FromArgb(255, 243, 243, 243);
        Windows.UI.Color foreground = dark ? Colors.White : ColorHelper.FromArgb(255, 26, 26, 26);
        Windows.UI.Color inactiveForeground = dark ? ColorHelper.FromArgb(255, 160, 160, 160) : ColorHelper.FromArgb(255, 96, 96, 96);
        Windows.UI.Color hover = dark ? ColorHelper.FromArgb(255, 56, 56, 56) : ColorHelper.FromArgb(255, 229, 229, 229);
        Windows.UI.Color pressed = dark ? ColorHelper.FromArgb(255, 64, 64, 64) : ColorHelper.FromArgb(255, 218, 218, 218);

        AppWindowTitleBar titleBar = app.TitleBar;
        titleBar.BackgroundColor = background;
        titleBar.InactiveBackgroundColor = background;
        titleBar.ForegroundColor = foreground;
        titleBar.InactiveForegroundColor = inactiveForeground;
        titleBar.ButtonBackgroundColor = background;
        titleBar.ButtonInactiveBackgroundColor = background;
        titleBar.ButtonForegroundColor = foreground;
        titleBar.ButtonInactiveForegroundColor = inactiveForeground;
        titleBar.ButtonHoverBackgroundColor = hover;
        titleBar.ButtonHoverForegroundColor = foreground;
        titleBar.ButtonPressedBackgroundColor = pressed;
        titleBar.ButtonPressedForegroundColor = foreground;
    }
    private static ColorPicker Picker(Windows.UI.Color color) => new() { Color = color, IsAlphaEnabled = false, IsColorChannelTextInputVisible = true, IsHexInputVisible = true, IsMoreButtonVisible = true };
    private static string Selected(ComboBox box, string fallback) => box.SelectedItem?.ToString() ?? fallback;
    private static Windows.UI.Color Parse(string value) { try { string hex = value.TrimStart('#'); if (!uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out uint n)) return Colors.White; if (hex.Length == 6) n |= 0xFF000000; return ColorHelper.FromArgb((byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n); } catch { return Colors.White; } }
    private static string Hex(Windows.UI.Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
    private static double ValidNumber(double value, double fallback, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : Math.Clamp(fallback, minimum, maximum);
    private static bool SetStartup(bool enabled)
    {
        try
        {
            string processPath = Environment.ProcessPath ?? throw new InvalidOperationException("The application path is unavailable.");
            if (enabled)
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run") ?? throw new InvalidOperationException("The startup registry key could not be opened.");
                key.SetValue("Win11BigClock", $"\"{processPath}\"");
            }
            else
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
                key?.DeleteValue("Win11BigClock", false);
            }
            return true;
        }
        catch (Exception exception) { LogNonFatal("Startup setting", exception); return false; }
    }
    private static void LogNonFatal(string source, Exception exception) { try { string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Win11BigClock"); Directory.CreateDirectory(folder); File.AppendAllText(Path.Combine(folder, "nonfatal.log"), $"{DateTime.Now:O} [{source}] {exception}\r\n"); } catch { } }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
}
