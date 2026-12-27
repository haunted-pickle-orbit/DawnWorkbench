# DawnWorkbench · 栖光工作台

[简体中文](README.md) · **English**

Press `Win + D` to check your next class on the left and jump back into a project on the right. Keep the center of your Windows desktop clear for your wallpaper.

**[Download portable · Dawn.exe](https://github.com/haunted-pickle-orbit/DawnWorkbench/releases/download/v1.0.0/Dawn.exe)**　·　**[Download installer · Setup.exe](https://github.com/haunted-pickle-orbit/DawnWorkbench/releases/download/v1.0.0/Setup.exe)**　·　[Release notes](https://github.com/haunted-pickle-orbit/DawnWorkbench/releases/tag/v1.0.0)　·　[SHA-256](docs/SHA256SUMS.txt)

Windows 11 x64 · [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0) · Simplified Chinese UI · v1.0.0

![15-second demo showing dock magnification, checking off a task, starting a Pomodoro timer, moving the timer and switching layouts](docs/demo.gif)

This 15-second sequence was rendered frame by frame from the WPF interface with sample classes, tasks and project data. [View the full-size screenshot](docs/desktop.jpg)

## Try it

1. Install the **.NET 10 Desktop Runtime** for Windows x64 if needed. Choose one of the two downloads above.
2. Run `Dawn.exe` directly, or run `Setup.exe` and choose **安装到本机** (Install) to add a Start menu entry for your account. The installer is unsigned. You can also [build from source](#build-from-source).
3. Drag a folder onto **常用文件夹** (Favorite folders). Removing the shortcut leaves the original folder in place.
4. Select **学习** (Study), **科研** (Research), **编程** (Coding) or **极简** (Minimal) at the top left. Click the pencil, move or resize a widget, then select **完成布局** (Done). The gear opens wallpaper, theme and glass settings.

**To see the original desktop**, press `Ctrl + Alt + D`. Click **返回工作台** (Return), double-click the tray icon or launch the app again to come back. To quit, right-click the tray icon and choose **退出并恢复原桌面** (Exit and restore desktop).

## Everyday use

| Task | How it works |
| --- | --- |
| Browse files | Click the blue folder in the dock or press `Ctrl + Alt + E` for the built-in browser. `Win + E` still opens Windows File Explorer. |
| Search | Press `Alt + Space` to find apps, files in common folders and browser bookmarks, or calculate an expression. Use ↑ and ↓ to select, then Enter to open. Everything integration via `es.exe` is optional. |
| Plan your day | Schedule recurring classes, set reminders, reorder tasks, count down to exams and review daily focus time. |
| Resume a project | Choose a local directory, check its Git branch and latest commit, then open VS Code or a terminal. Use completed tasks or a manual percentage for progress. With neither, progress stays unset. |
| Switch apps | Pin and reorder dock items. Icons grow as the pointer approaches. Click to switch to a running window. |
| Check system activity | View resource graphs and control compatible Windows media sessions. NVIDIA temperature and VRAM readings depend on driver support. Missing readings are marked unavailable. |

### Folders and GPU (source build 1.0.2)

The folder card keeps its two columns when it overflows. Use the mouse wheel or drag the slim overlay thumb that appears on hover.

The GPU meter uses NVIDIA NVML when available and the busiest Windows engine on the same, uniquely matched adapter when NVML utilization is missing. These metrics can differ. Hover over the percentage to check its source. A dash means no valid sample. Temperature and VRAM are independent.

### CPU temperature

The links above still point to 1.0.0. The new build tries LibreHardwareMonitor first, followed by supported Lenovo firmware interfaces and existing HWiNFO64 exports. Open **系统性能 → 启用 CPU 测温** to authorize a read-only helper for this session if needed. The dashboard stays unelevated. The helper exits with the dashboard. Some devices need PawnIO for LibreHardwareMonitor readings. No drivers are installed automatically. Hardware support varies. See [third-party notices](docs/third-party.md).

If another app uses the search shortcut, click the magnifying glass in the top bar. DawnWorkbench uses C#, WPF and Win32 to attach to the desktop. It keeps Explorer and the taskbar in place and leaves startup disabled.

## Data, removal and feedback

- **Storage.** Both versions share `%LOCALAPPDATA%\DawnWorkbench`. Import or export JSON under **数据与备份** (Data & Backup). Exports can include personal paths and schedules. Back up the files in those folders separately.
- **Network.** Weather is off by default. City searches send the query to [Open-Meteo](https://open-meteo.com/). Selecting a city uses its coordinates to request forecasts. Web searches and URLs open in your browser.
- **Removal.** Exit first. Uninstall through Windows Settings → Apps → Installed apps, or remove the portable executable. Your local data stays in place.
- **Compatibility.** Windows updates may change the Explorer window hierarchy. Mixed-DPI displays and extended sessions need more testing. [Report an issue](https://github.com/haunted-pickle-orbit/DawnWorkbench/issues/new?template=bug.yml) with your Windows version, display scaling and reproduction steps. Please redact personal details.

If the app helps you pick up where you left off, a **Star** helps others discover it. I'd also love to hear [which layout you use most](https://github.com/haunted-pickle-orbit/DawnWorkbench/issues/new).

## Build from source

Use PowerShell 7 and the .NET 10 SDK on Windows. The first build fetches dependencies from NuGet.

```powershell
git clone https://github.com/haunted-pickle-orbit/DawnWorkbench.git
cd DawnWorkbench
./Build.ps1
./dist/Dawn.exe
```

For a test run with isolated state, execute `./dist/Dawn.exe --test` and check `dist/test-data` for the log and preview. Check images for private content before sharing. [Build and test notes in Chinese](docs/testing.md)

## Photography

[Half Dome](https://unsplash.com/photos/half-dome-in-yosemite-national-park--c6fD6meQzU) by Handy Wicaksono and [Lake at sunset](https://unsplash.com/photos/reflection-of-trees-on-body-of-water-BmJsm994-ps) by Ian Liberry are included under the [Unsplash License](https://unsplash.com/license).
