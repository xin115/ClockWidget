using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ClockWinUI;

internal sealed class NativeClockWindow : NativeWindow, IDisposable
{
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_LAYERED = 0x00080000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20, WS_EX_APPWINDOW = 0x00040000;
    private const int GWL_EXSTYLE = -20, SW_SHOWNOACTIVATE = 4, SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;
    private const int WM_DESTROY = 2, WM_NCHITTEST = 0x84, WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205, WM_MOVE = 3, WM_SIZE = 5, WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E, WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232, WM_DPICHANGED = 0x02E0;
    private const int SPI_SETWORKAREA = 0x2F;
    private const int HTTRANSPARENT = -1, HTCLIENT = 1, HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
    private static readonly nint HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);
    private readonly SettingsStore settings = new();
    private LanguageCatalog language = null!;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    private readonly List<CountdownEntry> countdowns = [];
    private int countdownRowsInWindow;
    private readonly NotifyIcon tray = new();
    private Icon? applicationIcon;
    private Rectangle gearBounds;
    private readonly Dictionary<CountdownEntry, Rectangle> countdownDeleteBounds = [];
    private bool disposed, clickThrough, userMovingOrSizing;
    private string trayLanguageCode = "";
    private bool trayLocked;
    private DateTime flashStarted;
    private bool flashActive;
    private readonly HashSet<CountdownEntry> flashingCountdowns = [];
    private System.Media.SoundPlayer? activeSoundPlayer;

    internal NativeClockWindow()
    {
        settings.Load();
        language = LanguageCatalog.Load(settings.Language);
        LoadCountdowns();
        uint dpi = GetDpiForSystem();
        int width = Math.Max(240, (int)Math.Round(settings.WindowWidth * dpi / 96d));
        int baseHeight = Math.Max(Scale(140, dpi), (int)Math.Round(settings.WindowHeight * dpi / 96d));
        int height = baseHeight + countdowns.Count * Scale(44, dpi);
        countdownRowsInWindow = countdowns.Count;
        Screen targetScreen = FindRestoreScreen();
        Rectangle initialBounds = RestoreBounds(targetScreen.WorkingArea, width, height, dpi);
        CreateHandle(new CreateParams
        {
            Caption = "Win11 Big Clock", Style = WS_POPUP,
            ExStyle = WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | (settings.AlwaysOnTop ? WS_EX_TOPMOST : 0),
            X = initialBounds.X, Y = initialBounds.Y, Width = width, Height = height
        });
        uint windowDpi = GetDpiForWindow(Handle);
        int correctedWidth = Math.Max(240, (int)Math.Round(settings.WindowWidth * windowDpi / 96d));
        int correctedBaseHeight = Math.Max(Scale(140, windowDpi), (int)Math.Round(settings.WindowHeight * windowDpi / 96d));
        int correctedHeight = correctedBaseHeight + countdowns.Count * Scale(44, windowDpi);
        Rectangle correctedBounds = RestoreBounds(targetScreen.WorkingArea, correctedWidth, correctedHeight, windowDpi);
        SetWindowPos(Handle, 0, correctedBounds.X, correctedBounds.Y, correctedBounds.Width, correctedBounds.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        ShowWindow(Handle, SW_SHOWNOACTIVATE);
        EnsureHiddenFromTaskbar(); ApplyTopmost(); Render();
        SaveBounds();
        timer.Tick += (_, _) => Tick(); timer.Start();
        ConfigureTray();
    }

    private void ConfigureTray()
    {
        applicationIcon ??= File.Exists(AppIcon.FilePath)
            ? new Icon(AppIcon.FilePath)
            : Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.Icon = applicationIcon ?? SystemIcons.Application;
        tray.Text = language["AppName"];
        tray.Visible = true;
        tray.DoubleClick -= TrayDoubleClick;
        tray.DoubleClick += TrayDoubleClick;
        tray.MouseUp -= TrayMouseUp;
        tray.MouseUp += TrayMouseUp;
        trayLanguageCode = settings.Language; trayLocked = settings.Locked;
    }

    private void TrayDoubleClick(object? sender, EventArgs e) { ShowWindow(Handle, SW_SHOWNOACTIVATE); Render(); }
    private void TrayMouseUp(object? sender, MouseEventArgs e) { if (e.Button == MouseButtons.Right) ShowContextMenu(); }
    private void ShowContextMenu() => WinUiTrayMenu.Show(language, settings.Locked, OpenSettings, OpenCountdownCreator, CenterWindow, ToggleLock, Dispose);

    private void Tick()
    {
        try { TickCore(); }
        catch (Exception exception) { LogNonFatal("Clock tick", exception); }
    }

    private void TickCore()
    {
        if (disposed) return;
        UpdateClickThrough();
        DateTime now = DateTime.Now; bool changed = false;
        if (flashActive && IsFlashSequenceFinished())
        {
            flashActive = false;
            flashingCountdowns.Clear();
        }
        foreach (CountdownEntry item in countdowns.Where(x => !x.Paused && !x.Finished && x.End <= now).ToArray())
        {
            item.Finished = true;
            changed = true;
            if (settings.Sound) PreviewCountdownSound();
            if (settings.Flash) StartCountdownFlash(item);
        }
        if (changed) { SaveCountdowns(); ResizeForCountdowns(); }
        Render();
    }

    private void Render()
    {
        try { RenderCore(); }
        catch (Exception exception) { LogNonFatal("Clock rendering", exception); }
    }

    private void RenderCore()
    {
        if (!GetWindowRect(Handle, out RECT wr)) return;
        int width = Math.Max(1, wr.Right - wr.Left), height = Math.Max(1, wr.Bottom - wr.Top);
        uint dpi = GetDpiForWindow(Handle); float scale = dpi / 96f;
        int rowHeight = Scale(44, dpi), mainHeight = Math.Max(Scale(130, dpi), height - countdowns.Count * rowHeight), gap = Scale(6, dpi);
        int radius = Math.Clamp(Scale((int)Math.Round(settings.CornerRadius), dpi), 0, Math.Min(width, mainHeight) / 2);
        using Bitmap bitmap = new(width, height, PixelFormat.Format32bppPArgb); bitmap.SetResolution(dpi, dpi);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        bool flashFrame = IsFlashFrame(); Color flashColor = ParseColor(settings.FlashColor);
        using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, width, mainHeight), radius))
        {
            using SolidBrush brush = new(BackgroundColor()); g.FillPath(brush, path);
            if (settings.GlassEffect)
            {
                double visibleBackground = (100 - Math.Clamp(settings.Transparency, 0, 100)) / 100d;
                int highlightAlpha = (int)Math.Round(48 * visibleBackground);
                int borderAlpha = (int)Math.Round(58 * visibleBackground);
                if (highlightAlpha > 0 || borderAlpha > 0)
                {
                    using LinearGradientBrush glassBrush = new(new Rectangle(0, 0, width, Math.Max(1, mainHeight)), Color.FromArgb(highlightAlpha, 255, 255, 255), Color.FromArgb(Math.Min(3, highlightAlpha), 255, 255, 255), LinearGradientMode.Vertical);
                    using Pen glassBorder = new(Color.FromArgb(borderAlpha, 255, 255, 255), Math.Max(1, Scale(1, dpi)));
                    g.FillPath(glassBrush, path);
                    g.DrawPath(glassBorder, path);
                }
            }
            if (flashFrame && settings.FlashStyle == "Background") { using SolidBrush flashBrush = new(Color.FromArgb(150, flashColor.R, flashColor.G, flashColor.B)); g.FillPath(flashBrush, path); }
            if (flashFrame && settings.FlashStyle == "Border") { using Pen flashPen = new(flashColor, Math.Max(2, Scale(4, dpi))); g.DrawPath(flashPen, path); }
        }

        int gearSize = Scale(44, dpi);
        gearBounds = new Rectangle(width - gearSize - Scale(10, dpi), Scale(9, dpi), gearSize, gearSize);
        using (Font gearFont = SafeFont("Segoe MDL2 Assets", 19 * scale))
        using (SolidBrush gearBrush = new(WithAlpha(ParseColor(settings.DateColor), 220)))
        using (StringFormat center = CenterFormat()) g.DrawString("\uE713", gearFont, gearBrush, gearBounds, center);

        float configuredTimeSize = double.IsFinite(settings.TimeSize) ? (float)(settings.TimeSize * scale) : 76 * scale;
        float timeSize = Math.Min(configuredTimeSize, mainHeight * .49f);
        using Font timeFont = SafeFont(settings.TimeFont, timeSize);
        using SolidBrush timeBrush = new(flashFrame && settings.FlashStyle == "Text" ? flashColor : ParseColor(settings.TimeColor));
        using StringFormat centered = CenterFormat();
        int timeTop = Scale(18, dpi), timeHeight = Math.Max(Scale(55, dpi), (int)(timeSize * 1.3f));
        g.DrawString(SafeTimeText(DateTime.Now), timeFont, timeBrush, new Rectangle(Scale(24, dpi), timeTop, width - Scale(48, dpi), timeHeight), centered);

        int textY = Math.Min(mainHeight - Scale(58, dpi), timeTop + timeHeight - Scale(4, dpi));
        if (settings.ShowDate || settings.AdditionalTimeZones.Count > 0)
        {
            using Font dateFont = SafeFont(settings.DateFont, (float)(settings.DateSize * scale));
            using SolidBrush dateBrush = new(flashFrame && settings.FlashStyle == "Text" ? flashColor : ParseColor(settings.DateColor));
            if (settings.ShowDate)
            {
                g.DrawString(SafeDateText(DateTime.Now), dateFont, dateBrush, new Rectangle(Scale(16, dpi), textY, width - Scale(32, dpi), Scale(32, dpi)), centered);
                textY += Scale(30, dpi);
            }
            foreach (AdditionalTimeZone zone in settings.AdditionalTimeZones)
            {
                g.DrawString(AdditionalTimeText(zone), dateFont, dateBrush, new Rectangle(Scale(16, dpi), textY, width - Scale(32, dpi), Scale(30, dpi)), centered);
                textY += Scale(30, dpi);
            }
        }

        countdownDeleteBounds.Clear();
        int y = mainHeight;
        foreach (CountdownEntry item in countdowns.OrderBy(x => x.Remaining))
        {
            y += gap; Rectangle row = new(0, y, width, Math.Max(1, rowHeight - gap));
            using GraphicsPath rowPath = RoundedRect(row, Math.Min(radius, row.Height / 2));
            using SolidBrush rowBrush = new(CountdownBackgroundColor()); g.FillPath(rowBrush, rowPath);
            bool flashThisRow = flashFrame && flashingCountdowns.Contains(item);
            if (flashThisRow && settings.FlashStyle == "Background")
            {
                using SolidBrush flashBrush = new(Color.FromArgb(150, flashColor.R, flashColor.G, flashColor.B));
                g.FillPath(flashBrush, rowPath);
            }
            if (flashThisRow && settings.FlashStyle == "Border")
            {
                using Pen flashPen = new(flashColor, Math.Max(2, Scale(4, dpi)));
                g.DrawPath(flashPen, rowPath);
            }
            if (item.Finished && !flashThisRow)
            {
                using SolidBrush finishedBrush = new(Color.FromArgb(34, flashColor.R, flashColor.G, flashColor.B));
                using Pen finishedPen = new(Color.FromArgb(115, flashColor.R, flashColor.G, flashColor.B), Math.Max(1, Scale(1, dpi)));
                g.FillPath(finishedBrush, rowPath); g.DrawPath(finishedPen, rowPath);
            }
            using Font rowFont = SafeFont(settings.CountdownFont, (float)(settings.CountdownSize * scale));
            using SolidBrush rowText = new(flashThisRow && settings.FlashStyle == "Text" ? flashColor : ParseColor(settings.DateColor));
            int deleteAreaWidth = item.Finished ? Scale(48, dpi) : 0;
            Rectangle textRect = new(row.X + Scale(8, dpi), row.Y, Math.Max(1, row.Width - Scale(16, dpi) - deleteAreaWidth), row.Height);
            g.DrawString(item.Name + "    " + (item.Finished ? language["Finished"] : FormatDuration(item.Remaining)), rowFont, rowText, textRect, centered);
            if (item.Finished)
            {
                int buttonSize = Math.Min(Scale(32, dpi), row.Height - Scale(6, dpi));
                Rectangle deleteButton = new(row.Right - buttonSize - Scale(8, dpi), row.Y + (row.Height - buttonSize) / 2, buttonSize, buttonSize);
                countdownDeleteBounds[item] = deleteButton;
                using GraphicsPath buttonPath = RoundedRect(deleteButton, Math.Min(Scale(7, dpi), buttonSize / 2));
                using SolidBrush buttonBrush = new(Color.FromArgb(42, 255, 255, 255)); g.FillPath(buttonBrush, buttonPath);
                using Font deleteFont = SafeFont("Segoe MDL2 Assets", 12 * scale);
                using SolidBrush deleteBrush = new(WithAlpha(ParseColor(settings.DateColor), 235));
                g.DrawString("\uE74D", deleteFont, deleteBrush, deleteButton, centered);
            }
            y += rowHeight - gap;
        }
        UpdateLayer(bitmap, wr.Left, wr.Top);
    }

    private string SafeDateText(DateTime value) { try { return value.ToString(settings.DateFormat); } catch { return value.ToString("yyyy年M月d日 dddd"); } }
    private string SafeTimeText(DateTime value) { try { return value.ToString(settings.TimeFormat); } catch { return value.ToString("HH:mm:ss"); } }
    private string AdditionalTimeText(AdditionalTimeZone entry)
    {
        try { TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(entry.Id); DateTime value = TimeZoneInfo.ConvertTime(DateTime.Now, zone); string label = string.IsNullOrWhiteSpace(entry.Label) ? zone.DisplayName : entry.Label; bool twelveHour = settings.TimeFormat.Contains("hh", StringComparison.Ordinal); string format = entry.ShowSeconds ? (twelveHour ? "hh:mm:ss tt" : "HH:mm:ss") : (twelveHour ? "hh:mm tt" : "HH:mm"); return label + "  " + value.ToString(format); }
        catch { return ""; }
    }
    private Color BackgroundColor()
    {
        Color c = ParseColor(settings.BackgroundColor); if (c.A == 0) c = Color.FromArgb(255, 27, 29, 34);
        double transparency = double.IsFinite(settings.Transparency) ? Math.Clamp(settings.Transparency, 0, 100) : 6;
        int alpha = (int)Math.Round(c.A * (100 - transparency) / 100d);
        return Color.FromArgb(Math.Clamp(alpha, 0, 255), c.R, c.G, c.B);
    }
    private Color CountdownBackgroundColor()
    {
        Color c = ParseColor(settings.CountdownBackgroundColor); double transparency = double.IsFinite(settings.CountdownTransparency) ? Math.Clamp(settings.CountdownTransparency, 0, 100) : 20; int alpha = (int)Math.Round(c.A * (100 - transparency) / 100d);
        return Color.FromArgb(Math.Clamp(alpha, 0, 255), c.R, c.G, c.B);
    }

    private void UpdateLayer(Bitmap bitmap, int x, int y)
    {
        nint screenDc = GetDC(0), memoryDc = CreateCompatibleDC(screenDc), hBitmap = bitmap.GetHbitmap(Color.FromArgb(0)), old = SelectObject(memoryDc, hBitmap);
        try { SIZE size = new(bitmap.Width, bitmap.Height); POINT source = new(0, 0), destination = new(x, y); BLENDFUNCTION blend = new() { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 }; UpdateLayeredWindow(Handle, screenDc, ref destination, ref size, memoryDc, ref source, 0, ref blend, 2); }
        finally { SelectObject(memoryDc, old); DeleteObject(hBitmap); DeleteDC(memoryDc); ReleaseDC(0, screenDc); }
    }

    private void UpdateClickThrough()
    {
        bool desired = false;
        if (settings.Locked && GetCursorPos(out POINT p) && GetWindowRect(Handle, out RECT wr)) desired = !IsInteractivePoint(p.X - wr.Left, p.Y - wr.Top);
        SetClickThrough(desired);
    }

    private void SetClickThrough(bool desired)
    {
        if (desired == clickThrough) return;
        clickThrough = desired; long value = GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64();
        value = desired ? value | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE : value & ~WS_EX_TRANSPARENT;
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new nint(value));
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WM_NCHITTEST:
                if (settings.Locked)
                {
                    if (GetWindowRect(Handle, out RECT lockedRect))
                    {
                        int lockedX = (short)(m.LParam.ToInt64() & 0xffff) - lockedRect.Left;
                        int lockedY = (short)((m.LParam.ToInt64() >> 16) & 0xffff) - lockedRect.Top;
                        if (IsInteractivePoint(lockedX, lockedY)) m.Result = HTCLIENT;
                        else m.Result = HTTRANSPARENT;
                    }
                    else m.Result = HTTRANSPARENT;
                    return;
                }
                if (GetWindowRect(Handle, out RECT wr))
                {
                    int x = (short)(m.LParam.ToInt64() & 0xffff) - wr.Left, y = (short)((m.LParam.ToInt64() >> 16) & 0xffff) - wr.Top;
                    if (IsInteractivePoint(x, y)) { m.Result = HTCLIENT; return; }
                    int edge = Scale(8, GetDpiForWindow(Handle)); bool left = x < edge, right = x >= wr.Right - wr.Left - edge, top = y < edge, bottom = y >= wr.Bottom - wr.Top - edge;
                    m.Result = left && top ? HTTOPLEFT : right && top ? HTTOPRIGHT : left && bottom ? HTBOTTOMLEFT : right && bottom ? HTBOTTOMRIGHT : left ? HTLEFT : right ? HTRIGHT : top ? HTTOP : bottom ? HTBOTTOM : HTCAPTION; return;
                }
                break;
            case WM_LBUTTONUP:
                Point clickPoint = PointFromLParam(m.LParam);
                if (gearBounds.Contains(clickPoint)) { OpenSettings(); return; }
                CountdownEntry? deleteItem = countdownDeleteBounds.FirstOrDefault(x => x.Value.Contains(clickPoint)).Key;
                if (deleteItem is not null) { DeleteCountdown(deleteItem); return; }
                break;
            case WM_RBUTTONUP: ShowContextMenu(); return;
            case WM_MOVE:
            case WM_SIZE: Render(); break;
            case WM_ENTERSIZEMOVE: userMovingOrSizing = true; break;
            case WM_EXITSIZEMOVE: userMovingOrSizing = false; SnapAndSave(); Render(); break;
            case WM_DISPLAYCHANGE:
                RestoreAfterDisplayChange(); Render(); break;
            case WM_SETTINGCHANGE:
                if (m.WParam.ToInt64() == SPI_SETWORKAREA) { RestoreAfterDisplayChange(); Render(); }
                break;
            case WM_DPICHANGED:
                RECT recommended = Marshal.PtrToStructure<RECT>(m.LParam);
                uint newDpi = (uint)(m.WParam.ToInt64() & 0xffff);
                Rectangle proposed = Rectangle.FromLTRB(recommended.Left, recommended.Top, recommended.Right, recommended.Bottom);
                Screen dpiScreen = Screen.FromRectangle(proposed);
                Rectangle dpiBounds = userMovingOrSizing ? ClampToWorkArea(proposed, dpiScreen.WorkingArea) : RestoreBounds(dpiScreen.WorkingArea, proposed.Width, proposed.Height, newDpi);
                SetWindowPos(Handle, 0, dpiBounds.X, dpiBounds.Y, dpiBounds.Width, dpiBounds.Height, SWP_NOZORDER | SWP_NOACTIVATE);
                SaveBounds(); Render(); return;
            case WM_DESTROY: Dispose(); return;
        }
        base.WndProc(ref m);
    }

    private void OpenSettings()
    {
        try
        {
            _ = SettingsEditor.ShowAsync(settings, () =>
            {
                bool rebuildTray = trayLanguageCode != settings.Language || trayLocked != settings.Locked;
                language = LanguageCatalog.Load(settings.Language); ApplyTopmost(); ResizeForCountdowns();
                if (rebuildTray) RebuildTray();
                Render();
            }, OpenCountdownCreator, PreviewCountdownSound, PreviewCountdownFlash);
        }
        catch (Exception exception)
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "settings-error.txt"), exception.ToString());
        }
    }
    private void OpenCountdownCreator() => CountdownEditor.Show(language, AddCountdown);
    private void AddCountdown(string name, DateTime end)
    {
        countdowns.Add(new CountdownEntry { Name = name, End = end });
        SaveCountdowns(); ResizeForCountdowns(); Render();
    }
    private void DeleteCountdown(CountdownEntry item)
    {
        if (!countdowns.Remove(item)) return;
        flashingCountdowns.Remove(item); SaveCountdowns(); ResizeForCountdowns(); Render();
    }
    private void PreviewCountdownSound()
    {
        try
        {
            string media = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", Path.GetFileName(settings.CountdownSound));
            if (!File.Exists(media)) { System.Media.SystemSounds.Exclamation.Play(); return; }
            activeSoundPlayer?.Stop(); activeSoundPlayer?.Dispose(); activeSoundPlayer = new System.Media.SoundPlayer(media); activeSoundPlayer.Play();
        }
        catch { System.Media.SystemSounds.Exclamation.Play(); }
    }
    private void PreviewCountdownFlash() { flashStarted = DateTime.Now; flashActive = true; Render(); }
    private void StartCountdownFlash(CountdownEntry item)
    {
        flashingCountdowns.Add(item); flashStarted = DateTime.Now; flashActive = true;
    }
    private bool IsFlashSequenceFinished()
    {
        int interval = Math.Clamp(settings.FlashInterval, 80, 2000), count = Math.Clamp(settings.FlashCount, 1, 20);
        return (DateTime.Now - flashStarted).TotalMilliseconds >= interval * count * 2d;
    }
    private bool IsFlashFrame()
    {
        if (!flashActive) return false;
        int interval = Math.Clamp(settings.FlashInterval, 80, 2000), count = Math.Clamp(settings.FlashCount, 1, 20);
        int phase = (int)((DateTime.Now - flashStarted).TotalMilliseconds / interval);
        if (phase >= count * 2) return false;
        return phase % 2 == 0;
    }
    private void ToggleLock() { settings.Locked = !settings.Locked; settings.Save(); RebuildTray(); UpdateClickThrough(); }
    private void RebuildTray() => ConfigureTray();
    private void EnsureHiddenFromTaskbar()
    {
        long style = GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64();
        style = (style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new nint(style));
        try
        {
            ITaskbarList taskbar = (ITaskbarList)new TaskbarList();
            taskbar.HrInit();
            taskbar.DeleteTab(Handle);
            Marshal.FinalReleaseComObject(taskbar);
        }
        catch { }
    }
    private void ApplyTopmost() => SetWindowPos(Handle, settings.AlwaysOnTop ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    private void CenterWindow()
    {
        if (!GetWindowRect(Handle, out RECT wr)) return; Rectangle work = Screen.FromHandle(Handle).WorkingArea; int width = wr.Right - wr.Left, height = wr.Bottom - wr.Top;
        SetWindowPos(Handle, 0, work.Left + (work.Width - width) / 2, work.Top + (work.Height - height) / 2, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE); SaveBounds(); Render();
    }
    private void SnapAndSave()
    {
        if (!GetWindowRect(Handle, out RECT wr)) return; Rectangle work = Screen.FromHandle(Handle).WorkingArea; int x = wr.Left, y = wr.Top, distance = Scale(18, GetDpiForWindow(Handle));
        if (settings.AutoSnap)
        {
            if (Math.Abs(wr.Left - work.Left) <= distance) x = work.Left; if (Math.Abs(wr.Right - work.Right) <= distance) x = work.Right - (wr.Right - wr.Left);
            if (Math.Abs(wr.Top - work.Top) <= distance) y = work.Top; if (Math.Abs(wr.Bottom - work.Bottom) <= distance) y = work.Bottom - (wr.Bottom - wr.Top);
            SetWindowPos(Handle, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        }
        SaveBounds();
    }
    private void SaveBounds()
    {
        if (!GetWindowRect(Handle, out RECT wr)) return; uint dpi = GetDpiForWindow(Handle); settings.Left = wr.Left; settings.Top = wr.Top; settings.PositionSaved = true;
        Rectangle window = Rectangle.FromLTRB(wr.Left, wr.Top, wr.Right, wr.Bottom); Screen screen = Screen.FromRectangle(window); Rectangle work = screen.WorkingArea;
        Rectangle safe = ClampToWorkArea(window, work);
        SaveRelativePosition(safe, work, screen.DeviceName, dpi);
        settings.WindowWidth = (wr.Right - wr.Left) * 96d / dpi; settings.WindowHeight = Math.Max(140, (wr.Bottom - wr.Top - countdowns.Count * Scale(44, dpi)) * 96d / dpi); settings.Save();
    }
    private Screen FindRestoreScreen()
    {
        if (settings.RelativePositionSaved && !string.IsNullOrWhiteSpace(settings.PositionDisplay))
        {
            Screen? saved = Screen.AllScreens.FirstOrDefault(x => string.Equals(x.DeviceName, settings.PositionDisplay, StringComparison.OrdinalIgnoreCase));
            if (saved is not null) return saved;
        }
        if (settings.PositionSaved) return Screen.FromPoint(new Point(settings.Left, settings.Top));
        return Screen.PrimaryScreen ?? Screen.AllScreens.First();
    }
    private Rectangle RestoreBounds(Rectangle work, int width, int height, uint dpi)
    {
        int x, y;
        if (settings.RelativePositionSaved)
        {
            int horizontalSpace = Math.Max(0, work.Width - width), verticalSpace = Math.Max(0, work.Height - height);
            int offsetX = ScaleDip(settings.PositionOffsetX, dpi), offsetY = ScaleDip(settings.PositionOffsetY, dpi);
            x = settings.HorizontalPositionMode switch
            {
                "Left" => work.Left + offsetX,
                "Right" => work.Right - width - offsetX,
                _ => work.Left + (int)Math.Round(horizontalSpace * settings.PositionRatioX)
            };
            y = settings.VerticalPositionMode switch
            {
                "Top" => work.Top + offsetY,
                "Bottom" => work.Bottom - height - offsetY,
                _ => work.Top + (int)Math.Round(verticalSpace * settings.PositionRatioY)
            };
        }
        else if (settings.PositionSaved)
        {
            x = settings.Left; y = settings.Top;
        }
        else
        {
            x = work.Right - width - Scale(32, dpi); y = work.Top + Scale(32, dpi);
        }
        return ClampToWorkArea(new Rectangle(x, y, width, height), work);
    }
    private void RestoreAfterDisplayChange()
    {
        if (!GetWindowRect(Handle, out RECT wr)) return;
        Screen target = FindRestoreScreen(); uint dpi = GetDpiForWindow(Handle);
        Rectangle bounds = RestoreBounds(target.WorkingArea, wr.Right - wr.Left, wr.Bottom - wr.Top, dpi);
        SetWindowPos(Handle, 0, bounds.X, bounds.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        SaveBounds();
    }
    private void SaveRelativePosition(Rectangle window, Rectangle work, string displayName, uint dpi)
    {
        int leftGap = Math.Max(0, window.Left - work.Left), rightGap = Math.Max(0, work.Right - window.Right);
        int topGap = Math.Max(0, window.Top - work.Top), bottomGap = Math.Max(0, work.Bottom - window.Bottom);
        int anchorDistance = Scale(96, dpi);
        settings.HorizontalPositionMode = leftGap <= anchorDistance && leftGap <= rightGap ? "Left" : rightGap <= anchorDistance ? "Right" : "Relative";
        settings.VerticalPositionMode = topGap <= anchorDistance && topGap <= bottomGap ? "Top" : bottomGap <= anchorDistance ? "Bottom" : "Relative";
        settings.PositionOffsetX = (settings.HorizontalPositionMode == "Left" ? leftGap : rightGap) * 96d / dpi;
        settings.PositionOffsetY = (settings.VerticalPositionMode == "Top" ? topGap : bottomGap) * 96d / dpi;
        settings.PositionRatioX = Math.Clamp((window.Left - work.Left) / (double)Math.Max(1, work.Width - window.Width), 0, 1);
        settings.PositionRatioY = Math.Clamp((window.Top - work.Top) / (double)Math.Max(1, work.Height - window.Height), 0, 1);
        settings.PositionDisplay = displayName; settings.RelativePositionSaved = true;
    }
    private static Rectangle ClampToWorkArea(Rectangle window, Rectangle work)
    {
        int x = window.Width <= work.Width ? Math.Clamp(window.X, work.Left, work.Right - window.Width) : work.Left;
        int y = window.Height <= work.Height ? Math.Clamp(window.Y, work.Top, work.Bottom - window.Height) : work.Top;
        return new Rectangle(x, y, window.Width, window.Height);
    }
    private static int ScaleDip(double value, uint dpi) => (int)Math.Round(value * dpi / 96d);
    private void ResizeForCountdowns()
    {
        if (!GetWindowRect(Handle, out RECT wr)) return; uint dpi = GetDpiForWindow(Handle);
        int rowHeight = Scale(44, dpi);
        int currentMainHeight = Math.Max(Scale(140, dpi), wr.Bottom - wr.Top - countdownRowsInWindow * rowHeight);
        int targetHeight = currentMainHeight + countdowns.Count * rowHeight;
        if (targetHeight != wr.Bottom - wr.Top)
        {
            Rectangle proposed = new(wr.Left, wr.Top, wr.Right - wr.Left, targetHeight);
            Rectangle safe = ClampToWorkArea(proposed, Screen.FromHandle(Handle).WorkingArea);
            SetWindowPos(Handle, 0, safe.X, safe.Y, safe.Width, safe.Height, SWP_NOZORDER | SWP_NOACTIVATE);
            SaveBounds();
        }
        countdownRowsInWindow = countdowns.Count;
    }

    private string CountdownPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Win11BigClock", "timers.winui");
    private void LoadCountdowns()
    {
        if (!File.Exists(CountdownPath)) return;
        foreach (string line in File.ReadAllLines(CountdownPath)) try { string[] p = line.Split('|'); if (p.Length >= 4) countdowns.Add(new CountdownEntry { Name = Encoding.UTF8.GetString(Convert.FromBase64String(p[0])), End = DateTime.FromBinary(long.Parse(p[1])), PausedRemaining = TimeSpan.FromTicks(long.Parse(p[2])), Paused = bool.Parse(p[3]), Finished = p.Length >= 5 && bool.Parse(p[4]) }); } catch { }
    }
    private void SaveCountdowns()
    {
        try { AtomicFile.WriteAllLines(CountdownPath, countdowns.Select(x => Convert.ToBase64String(Encoding.UTF8.GetBytes(x.Name)) + "|" + x.End.ToBinary() + "|" + x.PausedRemaining.Ticks + "|" + x.Paused + "|" + x.Finished)); }
        catch (Exception exception) { LogNonFatal("Save countdowns", exception); }
    }

    public void Dispose()
    {
        if (disposed) return; disposed = true; if (Handle != 0) SaveBounds(); timer.Stop(); activeSoundPlayer?.Stop(); activeSoundPlayer?.Dispose(); tray.Visible = false; tray.Dispose(); applicationIcon?.Dispose(); if (Handle != 0) DestroyHandle(); Microsoft.UI.Xaml.Application.Current.Exit();
    }
    private static Color ParseColor(string value) { try { string h = value.TrimStart('#'); uint n = Convert.ToUInt32(h, 16); if (h.Length == 6) n |= 0xff000000; return Color.FromArgb((int)n); } catch { return Color.White; } }
    private static Color WithAlpha(Color c, int a) => Color.FromArgb(a, c.R, c.G, c.B);
    private static Font SafeFont(string family, float size)
    {
        float safeSize = float.IsFinite(size) ? Math.Clamp(size, 7, 512) : 14;
        try { return new Font(string.IsNullOrWhiteSpace(family) ? "Segoe UI" : family, safeSize, FontStyle.Regular, GraphicsUnit.Pixel); }
        catch { try { return new Font("Segoe UI", safeSize, FontStyle.Regular, GraphicsUnit.Pixel); } catch { Font? systemFont = SystemFonts.MessageBoxFont; return systemFont is not null ? (Font)systemFont.Clone() : new Font(FontFamily.GenericSansSerif, 14, GraphicsUnit.Pixel); } }
    }
    private static void LogNonFatal(string source, Exception exception)
    {
        try { string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Win11BigClock"); Directory.CreateDirectory(folder); File.AppendAllText(Path.Combine(folder, "nonfatal.log"), $"{DateTime.Now:O} [{source}] {exception}\r\n"); }
        catch { }
    }
    private static StringFormat CenterFormat() => new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        GraphicsPath p = new(); if (radius <= 0) { p.AddRectangle(r); return p; } int d = radius * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    private static int Scale(int value, uint dpi) => (int)Math.Round(value * dpi / 96d);
    private static Point PointFromLParam(nint value) => new((short)(value.ToInt64() & 0xffff), (short)((value.ToInt64() >> 16) & 0xffff));
    private bool IsInteractivePoint(int x, int y) => gearBounds.Contains(x, y) || countdownDeleteBounds.Values.Any(bounds => bounds.Contains(x, y));
    private static string FormatDuration(TimeSpan value) { if (value < TimeSpan.Zero) value = TimeSpan.Zero; return value.TotalDays >= 1 ? $"{(int)value.TotalDays}:{value:hh\\:mm\\:ss}" : value.ToString("hh\\:mm\\:ss"); }
    private sealed class CountdownEntry { public string Name { get; set; } = "Timer"; public DateTime End { get; set; } public TimeSpan PausedRemaining { get; set; } public bool Paused { get; set; } public bool Finished { get; set; } public TimeSpan Remaining => Finished ? TimeSpan.Zero : Paused ? PausedRemaining : End - DateTime.Now; }

    [StructLayout(LayoutKind.Sequential)] private struct POINT(int x, int y) { public int X = x; public int Y = y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE(int cx, int cy) { public int CX = cx; public int CY = cy; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)] private struct FLASHWINFO { public uint cbSize; public nint hwnd; public uint dwFlags, uCount, dwTimeout; }
    [ComImport, Guid("56FDF342-FD6D-11D0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList
    {
        void HrInit();
        void AddTab(nint hwnd);
        void DeleteTab(nint hwnd);
        void ActivateTab(nint hwnd);
        void SetActiveAlt(nint hwnd);
    }
    [ComImport, Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    private class TaskbarList { }
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(nint hwnd, nint screenDc, ref POINT destination, ref SIZE size, nint sourceDc, ref POINT source, int colorKey, ref BLENDFUNCTION blend, int flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, int flags);
    [DllImport("user32.dll")] private static extern bool FlashWindowEx(ref FLASHWINFO info);
}
