using Microsoft.UI.Xaml;
using Microsoft.UI.Windowing;
using Microsoft.UI;
using WinRT.Interop;

namespace ClockWinUI;

public partial class App : Application
{
    private readonly Mutex singleInstanceMutex;
    private readonly bool isPrimaryInstance;
    private NativeClockWindow? window;
    private Window? lifetimeWindow;

    public App()
    {
        singleInstanceMutex = new Mutex(true, @"Local\Win11BigClock.WinUI3", out isPrimaryInstance);
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            try
            {
                string folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Win11BigClock");
                System.IO.Directory.CreateDirectory(folder);
                System.IO.File.AppendAllText(System.IO.Path.Combine(folder, "nonfatal.log"), $"{DateTime.Now:O} [Unhandled UI exception] {e.Exception}\r\n");
            }
            catch { }
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (!isPrimaryInstance)
        {
            Exit();
            return;
        }
        lifetimeWindow = new Window { Title = "Win11 Big Clock Lifetime" };
        nint lifetimeHwnd = WindowNative.GetWindowHandle(lifetimeWindow);
        AppWindow lifetimeAppWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(lifetimeHwnd));
        AppIcon.Apply(lifetimeAppWindow);
        lifetimeAppWindow.IsShownInSwitchers = false;
        lifetimeWindow.Activate();
        lifetimeAppWindow.Hide();
        window = new NativeClockWindow();
    }
}
