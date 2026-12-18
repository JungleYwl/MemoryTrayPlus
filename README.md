<p align="center"><img src="docs/logo.png" width="86" alt=""></p>

<h1 align="center">MemoryTray Plus</h1>

<p align="center">See which apps use the most RAM, right on your Windows desktop or taskbar.</p>

<p align="center">
  <a href="https://github.com/JungleYwl/MemoryTrayPlus/releases/download/v1.1.0/MemoryTrayPlus.exe"><img src="docs/download.svg" width="316" alt="Download MemoryTrayPlus.exe for Windows · v1.1.0"></a>
</p>

<p align="center">
  <a href="https://github.com/JungleYwl/MemoryTrayPlus/releases/tag/v1.1.0">Release notes &amp; SHA-256</a> ·
  <a href="README.zh-CN.md">简体中文</a> ·
  <a href="https://github.com/JungleYwl/MemoryTrayPlus/discussions">Discussions</a>
</p>

**Windows 10/11 x64 · .NET Framework 4.8 · English and Simplified Chinese.** Download the single EXE and run it from a folder you want to keep. No installer or server is required.

<p align="center">
  <img src="docs/overview.gif" width="436" alt="The capsule cycles through Chrome, Code and Spotify. The expanded view shows each app’s memory usage and its share of installed RAM.">
  <br><sub>Top three apps and the growth preview, shown together with sample data. <a href="docs/fly.png">Still image</a></sub>
</p>

## First minute

The app uses Simplified Chinese on Chinese-language Windows and English elsewhere. Right-click the widget or tray icon and choose **Language / 语言** to switch immediately. Your choice is saved. To upgrade, exit the previous version from the tray and replace the EXE in the same folder.

1. Look for the percentage in the system tray. Click it to hide or restore the desktop widget.
2. Hover over the capsule to see available memory, CPU load and the top three apps. Each row shows the app’s working set and its share of physical RAM. The capsule rotates every three seconds by default.
3. Click the app name for the full ranking. Right-click the widget to change the layout, check growth or prepare for a game. Click outside a panel to dismiss it.

The v1.1.0 EXE is unsigned. Windows may show a security warning. You can compare its SHA-256 with the [release checksum](https://github.com/JungleYwl/MemoryTrayPlus/releases/tag/v1.1.0) or build from source. Windows may prompt for administrator access at startup. You can decline and keep monitoring with limited access to some processes.

## Pick a view

![Five desktop layouts and horizontal and vertical taskbar previews](docs/modes.png)

| Menu item | What it does |
| --- | --- |
| 显示模式 · Display mode | Switch between five sizes. Drag the widget to move it, or choose a desktop corner. |
| 在任务栏显示 · Show on taskbar | Use free space on the primary taskbar. The widget follows the existing orientation and falls back to the tray when space is tight. |
| 内存排行 · Memory ranking | Compare apps by working set. Processes with the same name are grouped, so shared pages can be counted more than once. |
| 增长排行 · Growth | See which apps gained the most memory over the last ten minutes, or since sampling began. |
| 历史记录与异常 · History and alerts | Review past readings and events. Pop-up alerts are off by default. |
| 设置 · Settings | Adjust scale, opacity, animation, rotation and alert thresholds. |
| 退出 · Exit | Quit the widget and tray monitor. |

<p align="center">
  <img src="docs/rank-sample.png" width="49%" alt="App ranking with process counts, RAM and CPU">
  <img src="docs/growth.png" width="43%" alt="Memory changes over ten minutes">
</p>

## Before a game

Open **Cleanup** (一键清理) and choose a game from the selector at the top. Auto-detection picks the largest running game it recognizes. The [25 profiles](Games.cs) include Delta Force, VALORANT, League of Legends, Counter-Strike 2 and PUBG.

The first estimate uses a per-game budget. Later estimates account for the current session, up to three recent peaks, the memory already in use by the game and 1–2 GiB of extra headroom. Recommendations start with media players and browsers. If enough memory is available, the automatic list stays empty.

<p align="center">
  <img src="docs/games.png" width="40%" alt="Game selector and search">
  <img src="docs/cleanup.png" width="49%" alt="Example Delta Force memory budget and two selected apps">
</p>

**Save your work before confirming.** Review the selected apps and use **Set default** to remember choices for just this game. The saved list still requires confirmation. Windowed apps receive a normal close request. Manually selected background processes may be forcibly stopped and lose unsaved data. The estimate cannot guarantee how much memory will be released.

## Sensors and local data

- **Temperature** shows the sensor name and the change after a minute of continuous samples from that source. CPU and GPU readings can come from LibreHardwareMonitor or OpenHardwareMonitor via WMI. Windows thermal zones and NVMe drives may provide other readings. Some systems expose none.
- **History** and settings live in `%LOCALAPPDATA%\MemoryTrayPlus\`. Review `settings.json`, `history.txt`, `events.txt` and `games-clean.json` before sharing them. They can contain app names and file paths.
- **Network latency** uses Ping to the default gateway unless you specify another host. The optional start-at-login setting uses the current user's Windows Run key.

## Build and test

[Code signing policy](CODE_SIGNING_POLICY.md) · [Privacy policy](PRIVACY.md) · [SignPath setup](docs/signpath.md)

For maintainers, see the [Windows signing guide](docs/signing.md).

Run these commands from the repository root in PowerShell on a 64-bit Windows desktop. The build uses the .NET Framework C# compiler and Windows Forms.

```powershell
.\build.ps1
.\artifacts\MemoryTrayPlus.exe
```

For the full test suite, exit the build you just launched and run `.\build.ps1 -Test` in an interactive desktop session. Tests cover temperature changes, taskbar layout, scrolling, panel dismissal, game recommendations and process identity checks. Close tests only target sample programs started by the suite. Temporary previews may show local app names and are removed after the test run.

[Report a bug](https://github.com/JungleYwl/MemoryTrayPlus/issues/new) · [Suggest a feature](https://github.com/JungleYwl/MemoryTrayPlus/discussions/categories/ideas)

[MIT License](LICENSE)
