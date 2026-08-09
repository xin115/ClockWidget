using Microsoft.UI.Windowing;

namespace ClockWinUI;

internal static class AppIcon
{
    internal static string FilePath => Path.Combine(AppContext.BaseDirectory, "assets", "app-icon.ico");
    internal static string PngFilePath => Path.Combine(AppContext.BaseDirectory, "assets", "app-icon.png");

    internal static void Apply(AppWindow window)
    {
        if (File.Exists(FilePath)) window.SetIcon(FilePath);
    }
}
