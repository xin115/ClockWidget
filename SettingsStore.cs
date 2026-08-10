using System.Globalization;
using System.Text.Json;
using Microsoft.Win32;

namespace ClockWinUI;

internal sealed class SettingsStore
{
    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Win11BigClock", "settings.ini");
    private readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

    public string TimeFormat { get; set; } = "HH:mm:ss";
    public string DateFormat { get; set; } = "yyyy年M月d日 dddd";
    public string TimeFont { get; set; } = "Segoe UI Variable Display";
    public string DateFont { get; set; } = "Microsoft YaHei UI";
    public string CountdownFont { get; set; } = "Microsoft YaHei UI";
    public double TimeSize { get; set; } = 76;
    public double DateSize { get; set; } = 18;
    public double CountdownSize { get; set; } = 14;
    public double Transparency { get; set; } = 6;
    public double CornerRadius { get; set; } = 24;
    public string TimeColor { get; set; } = "#FFFFFFFF";
    public string DateColor { get; set; } = "#E6FFFFFF";
    public string BackgroundColor { get; set; } = "#E61B1D22";
    public string CountdownBackgroundColor { get; set; } = "#CC1B1D22";
    public double CountdownTransparency { get; set; } = 20;
    public bool ShowDate { get; set; } = true;
    public bool GlassEffect { get; set; } = true;
    public bool AlwaysOnTop { get; set; } = true;
    public bool Locked { get; set; }
    public bool Sound { get; set; } = true;
    public bool Flash { get; set; } = true;
    public string CountdownSound { get; set; } = "Windows Notify System Generic.wav";
    public string FlashStyle { get; set; } = "Border";
    public string FlashColor { get; set; } = "#FFFFB900";
    public int FlashInterval { get; set; } = 300;
    public int FlashCount { get; set; } = 6;
    public bool AutoSnap { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public string Language { get; set; } = "zh-CN";
    public string SecondaryTimeZone { get; set; } = "";
    public List<AdditionalTimeZone> AdditionalTimeZones { get; } = [];
    public int Left { get; set; } = -1;
    public int Top { get; set; } = -1;
    public bool PositionSaved { get; set; }
    public bool RelativePositionSaved { get; set; }
    public string PositionDisplay { get; set; } = "";
    public string HorizontalPositionMode { get; set; } = "Right";
    public string VerticalPositionMode { get; set; } = "Top";
    public double PositionOffsetX { get; set; } = 32;
    public double PositionOffsetY { get; set; } = 32;
    public double PositionRatioX { get; set; } = 1;
    public double PositionRatioY { get; set; }
    public double WindowWidth { get; set; } = 640;
    public double WindowHeight { get; set; } = 230;

    public void Load()
    {
        if (File.Exists(path))
        {
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    try { int split = line.IndexOf('='); if (split > 0) values[line[..split]] = Uri.UnescapeDataString(line[(split + 1)..]); }
                    catch { }
                }
            }
            catch (Exception exception) { LogNonFatal("Load settings", exception); }
        }
        TimeFormat = Get("TimeFormat", TimeFormat); DateFormat = Get("DateFormat", DateFormat);
        TimeFont = Get("TimeFontName", TimeFont); DateFont = Get("DateFontName", DateFont); CountdownFont = Get("CountdownFontName", CountdownFont);
        TimeSize = Number("TimeFontSize", TimeSize); DateSize = Number("DateFontSize", DateSize); CountdownSize = Number("CountdownFontSize", CountdownSize);
        Transparency = values.ContainsKey("TransparencyPercent") ? Number("TransparencyPercent", Transparency) : 100 - Number("OpacityPercent", 94); CornerRadius = Number("CornerRadius", CornerRadius);
        TimeColor = NormalizeColor(Get("TimeColor", TimeColor), TimeColor); DateColor = NormalizeColor(Get("DateColor", DateColor), DateColor); BackgroundColor = NormalizeColor(Get("PanelColor", BackgroundColor), BackgroundColor); CountdownBackgroundColor = NormalizeColor(Get("CountdownBackgroundColor", CountdownBackgroundColor), CountdownBackgroundColor); CountdownTransparency = Number("CountdownTransparency", CountdownTransparency);
        ShowDate = Flag("DisplayDate", ShowDate); GlassEffect = Flag("GlassEffect", GlassEffect); AlwaysOnTop = Flag("StayOnTop", AlwaysOnTop); Locked = Flag("LockPosition", Locked);
        Sound = Flag("CountdownSoundEnabled", Sound); Flash = Flag("CountdownFlashEnabled", Flash); Language = Get("LanguageCode", Language);
        CountdownSound = Get("CountdownSound", CountdownSound); FlashStyle = Get("CountdownFlashStyle", FlashStyle); FlashColor = NormalizeColor(Get("CountdownFlashColor", FlashColor), FlashColor); FlashInterval = Integer("CountdownFlashInterval", FlashInterval); FlashCount = Integer("CountdownFlashCount", FlashCount);
        AutoSnap = Flag("AutoSnapTaskbar", AutoSnap); StartWithWindows = Flag("StartWithWindows", StartWithWindows); SecondaryTimeZone = Get("SecondaryTimeZoneId", SecondaryTimeZone);
        try
        {
            AdditionalTimeZone[]? zones = JsonSerializer.Deserialize<AdditionalTimeZone[]>(Get("AdditionalTimeZones", "[]"));
            if (zones is not null) AdditionalTimeZones.AddRange(zones.Where(x => !string.IsNullOrWhiteSpace(x.Id)));
        }
        catch { }
        if (AdditionalTimeZones.Count == 0 && !string.IsNullOrWhiteSpace(SecondaryTimeZone))
            AdditionalTimeZones.Add(new AdditionalTimeZone { Id = SecondaryTimeZone, Label = "" });
        try { using RegistryKey? run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); StartWithWindows = run?.GetValue("Win11BigClock") is not null; }
        catch (Exception exception) { LogNonFatal("Read startup setting", exception); }
        Left = Integer("Left", Left); Top = Integer("Top", Top);
        PositionSaved = Flag("PositionSaved", values.ContainsKey("Left") && values.ContainsKey("Top"));
        RelativePositionSaved = Flag("RelativePositionSaved", false);
        PositionDisplay = Get("PositionDisplay", PositionDisplay);
        HorizontalPositionMode = Get("HorizontalPositionMode", HorizontalPositionMode);
        VerticalPositionMode = Get("VerticalPositionMode", VerticalPositionMode);
        PositionOffsetX = Number("PositionOffsetX", PositionOffsetX); PositionOffsetY = Number("PositionOffsetY", PositionOffsetY);
        PositionRatioX = Number("PositionRatioX", PositionRatioX); PositionRatioY = Number("PositionRatioY", PositionRatioY);
        WindowWidth = Number("WindowWidth", WindowWidth); WindowHeight = Number("WindowHeight", WindowHeight);
        Sanitize();
        Save();
    }

    public bool Save()
    {
        Sanitize();
        values["TimeFormat"] = TimeFormat; values["DateFormat"] = DateFormat;
        values["TimeFontName"] = TimeFont; values["DateFontName"] = DateFont; values["CountdownFontName"] = CountdownFont;
        values["TimeFontSize"] = TimeSize.ToString(CultureInfo.InvariantCulture); values["DateFontSize"] = DateSize.ToString(CultureInfo.InvariantCulture); values["CountdownFontSize"] = CountdownSize.ToString(CultureInfo.InvariantCulture);
        values["TransparencyPercent"] = Transparency.ToString(CultureInfo.InvariantCulture); values["CornerRadius"] = CornerRadius.ToString(CultureInfo.InvariantCulture);
        values["TimeColor"] = TimeColor; values["DateColor"] = DateColor; values["PanelColor"] = BackgroundColor; values["CountdownBackgroundColor"] = CountdownBackgroundColor; values["CountdownTransparency"] = CountdownTransparency.ToString(CultureInfo.InvariantCulture);
        values["DisplayDate"] = ShowDate.ToString(); values["GlassEffect"] = GlassEffect.ToString(); values["StayOnTop"] = AlwaysOnTop.ToString(); values["LockPosition"] = Locked.ToString();
        values["CountdownSoundEnabled"] = Sound.ToString(); values["CountdownFlashEnabled"] = Flash.ToString(); values["LanguageCode"] = Language;
        values["CountdownSound"] = CountdownSound; values["CountdownFlashStyle"] = FlashStyle; values["CountdownFlashColor"] = FlashColor; values["CountdownFlashInterval"] = FlashInterval.ToString(); values["CountdownFlashCount"] = FlashCount.ToString();
        values["AutoSnapTaskbar"] = AutoSnap.ToString(); values["StartWithWindows"] = StartWithWindows.ToString(); values["SecondaryTimeZoneId"] = SecondaryTimeZone;
        values["AdditionalTimeZones"] = JsonSerializer.Serialize(AdditionalTimeZones);
        values["Left"] = Left.ToString(); values["Top"] = Top.ToString(); values["PositionSaved"] = PositionSaved.ToString();
        values["RelativePositionSaved"] = RelativePositionSaved.ToString(); values["PositionDisplay"] = PositionDisplay;
        values["HorizontalPositionMode"] = HorizontalPositionMode; values["VerticalPositionMode"] = VerticalPositionMode;
        values["PositionOffsetX"] = PositionOffsetX.ToString(CultureInfo.InvariantCulture); values["PositionOffsetY"] = PositionOffsetY.ToString(CultureInfo.InvariantCulture);
        values["PositionRatioX"] = PositionRatioX.ToString(CultureInfo.InvariantCulture); values["PositionRatioY"] = PositionRatioY.ToString(CultureInfo.InvariantCulture);
        values["WindowWidth"] = WindowWidth.ToString(CultureInfo.InvariantCulture); values["WindowHeight"] = WindowHeight.ToString(CultureInfo.InvariantCulture);
        try
        {
            AtomicFile.WriteAllLines(path, values.OrderBy(x => x.Key).Select(x => x.Key + "=" + Uri.EscapeDataString(x.Value ?? "")));
            return true;
        }
        catch (Exception exception) { LogNonFatal("Save settings", exception); return false; }
    }

    private string Get(string key, string fallback) => values.TryGetValue(key, out string? value) ? value : fallback;
    private double Number(string key, double fallback) => double.TryParse(Get(key, ""), NumberStyles.Any, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : fallback;
    private int Integer(string key, int fallback) => int.TryParse(Get(key, ""), out int value) ? value : fallback;
    private bool Flag(string key, bool fallback) => bool.TryParse(Get(key, ""), out bool value) ? value : fallback;

    private static string NormalizeColor(string value, string fallback)
    {
        if (value.StartsWith("#") && (value.Length == 7 || value.Length == 9) && uint.TryParse(value[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return value;
        if (int.TryParse(value, out int argb)) return $"#{unchecked((uint)argb):X8}";
        return fallback;
    }

    private void Sanitize()
    {
        TimeFormat = ValidDateTimeFormat(TimeFormat, "HH:mm:ss");
        DateFormat = ValidDateTimeFormat(DateFormat, "yyyy年M月d日 dddd");
        TimeFont = ValidText(TimeFont, "Segoe UI Variable Display", 100);
        DateFont = ValidText(DateFont, "Microsoft YaHei UI", 100);
        CountdownFont = ValidText(CountdownFont, "Microsoft YaHei UI", 100);
        TimeSize = FiniteClamp(TimeSize, 76, 24, 160);
        DateSize = FiniteClamp(DateSize, 18, 10, 48);
        CountdownSize = FiniteClamp(CountdownSize, 14, 9, 48);
        Transparency = FiniteClamp(Transparency, 6, 0, 100);
        CountdownTransparency = FiniteClamp(CountdownTransparency, 20, 0, 100);
        CornerRadius = FiniteClamp(CornerRadius, 24, 0, 48);
        WindowWidth = FiniteClamp(WindowWidth, 640, 240, 2400);
        WindowHeight = FiniteClamp(WindowHeight, 230, 140, 1600);
        PositionDisplay = ValidText(PositionDisplay, "", 260);
        HorizontalPositionMode = HorizontalPositionMode is "Left" or "Right" or "Relative" ? HorizontalPositionMode : "Right";
        VerticalPositionMode = VerticalPositionMode is "Top" or "Bottom" or "Relative" ? VerticalPositionMode : "Top";
        PositionOffsetX = FiniteClamp(PositionOffsetX, 32, 0, 10000);
        PositionOffsetY = FiniteClamp(PositionOffsetY, 32, 0, 10000);
        PositionRatioX = FiniteClamp(PositionRatioX, 1, 0, 1);
        PositionRatioY = FiniteClamp(PositionRatioY, 0, 0, 1);
        TimeColor = NormalizeColor(TimeColor, "#FFFFFFFF");
        DateColor = NormalizeColor(DateColor, "#E6FFFFFF");
        BackgroundColor = NormalizeColor(BackgroundColor, "#E61B1D22");
        CountdownBackgroundColor = NormalizeColor(CountdownBackgroundColor, "#CC1B1D22");
        FlashColor = NormalizeColor(FlashColor, "#FFFFB900");
        FlashStyle = FlashStyle is "Background" or "Border" or "Text" ? FlashStyle : "Border";
        FlashInterval = Math.Clamp(FlashInterval, 80, 2000);
        FlashCount = Math.Clamp(FlashCount, 1, 20);
        Language = Language is "zh-CN" or "en-US" ? Language : "zh-CN";
        CountdownSound = ValidText(CountdownSound, "Windows Notify System Generic.wav", 260);
        SecondaryTimeZone = ValidText(SecondaryTimeZone, "", 200);
        foreach (AdditionalTimeZone zone in AdditionalTimeZones)
        {
            zone.Id = ValidText(zone.Id, "UTC", 200);
            zone.Label = ValidText(zone.Label, "", 120);
        }
    }

    private static double FiniteClamp(double value, double fallback, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : fallback;
    private static string ValidText(string? value, string fallback, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        string result = value.Trim(); return result.Length <= maximumLength ? result : result[..maximumLength];
    }
    private static string ValidDateTimeFormat(string? value, string fallback)
    {
        string candidate = ValidText(value, fallback, 100);
        try { _ = DateTime.Now.ToString(candidate, CultureInfo.CurrentCulture); return candidate; }
        catch { return fallback; }
    }

    private static void LogNonFatal(string source, Exception exception)
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Win11BigClock");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "nonfatal.log"), $"{DateTime.Now:O} [{source}] {exception}\r\n");
        }
        catch { }
    }
}

internal sealed class AdditionalTimeZone
{
    public string Id { get; set; } = "UTC";
    public string Label { get; set; } = "";
    public bool ShowSeconds { get; set; } = true;
}
