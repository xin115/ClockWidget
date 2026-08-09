# ClockWidget

A customizable Windows 11 desktop clock widget built with WinUI 3.

ClockWidget provides a large, always-visible clock without occupying the taskbar or Alt+Tab switcher. It supports a transparent desktop overlay, multiple time zones, independent countdowns, click-through locking, and Chinese/English interfaces.

## Screenshots

### Desktop clock

<img src="docs/screenshots/desktop-clock.png" alt="ClockWidget desktop clock with an extra time zone" width="468">

### Multiple countdowns

<img src="docs/screenshots/multiple-countdowns.png" alt="ClockWidget showing multiple independent countdowns" width="420">

### Windows 11 settings

<img src="docs/screenshots/settings-appearance.png" alt="ClockWidget Windows 11 appearance settings" width="900">

## Features

- Large customizable time and date display
- Multiple time zones with editable labels and optional seconds
- Multiple independent countdowns
- Configurable countdown sounds and flash alerts
- Finished-alert history with manual removal
- Adjustable fonts, colors, transparency, glass effect, and corner radius
- Always-on-top, edge snapping, position locking, and mouse click-through
- Start with Windows
- Chinese and English interfaces
- Native Windows 11-style settings and context menus
- Multi-monitor and per-monitor DPI support

## Requirements

- Windows 11 x64
- [.NET SDK 10.0.302](https://dotnet.microsoft.com/download/dotnet/10.0)
- Visual Studio 2022/2026 with Windows application development tools, or the .NET CLI

The project targets `net10.0-windows10.0.26100.0` and uses Microsoft Windows App SDK 2.3.1.

## Build

Run:

```powershell
dotnet restore
dotnet build ClockWinUI.csproj -c Release
```

Create a self-contained x64 build:

```powershell
dotnet publish ClockWinUI.csproj -c Release -r win-x64 --self-contained true -o publish
```

You can also run `build.cmd`. The script uses `dotnet` from `PATH` and automatically recognizes the local portable SDK layout used by the original development environment.

## Run

After publishing, run:

```text
publish\ClockWinUI.exe
```

Application settings and countdown data are stored under `%LOCALAPPDATA%\Win11BigClock` and are not part of the repository.

## License

ClockWidget is available under the [MIT License](LICENSE).

---

## 中文说明

ClockWidget 是使用 WinUI 3 构建的 Windows 11 桌面大时钟，支持多时区、多个独立倒计时、锁定鼠标穿透、透明背景、开机启动及中英文界面。

构建项目需要 .NET SDK 10.0.302。执行 `build.cmd` 或上面的 `dotnet publish` 命令即可生成独立运行版本。
