# 栖光工作台 · DawnWorkbench

**简体中文** · [English](README.en.md)

按下 `Win + D`，左边看下一节课和今天的待办，右边打开项目和常用目录。中间留给壁纸。

**[下载免安装版 Dawn.exe](https://github.com/haunted-pickle-orbit/DawnWorkbench/releases/download/v1.0.0/Dawn.exe)**　·　**[下载安装版 Setup.exe](https://github.com/haunted-pickle-orbit/DawnWorkbench/releases/download/v1.0.0/Setup.exe)**　·　[版本说明](https://github.com/haunted-pickle-orbit/DawnWorkbench/releases/tag/v1.0.0)　·　[SHA-256](docs/SHA256SUMS.txt)

Windows 11 x64　·　[.NET 10 桌面运行时 x64](https://dotnet.microsoft.com/download/dotnet/10.0)　·　简体中文界面　·　v1.0.0

![栖光工作台 15 秒演示。鼠标滑过 Dock，勾选待办，开始专注，拖动番茄钟，再切换到极简布局。](docs/demo.gif)

15 秒看完一次桌面操作。演示由 WPF 界面逐帧渲染，课程、待办与项目使用独立示例数据。[查看高清静态图](docs/desktop.jpg)

## 第一次使用

1. 确认电脑已安装 **.NET 10 Desktop Runtime** 的 Windows x64 版本。下载上面两个程序中的一个即可。
2. 想先试试，直接运行 `Dawn.exe`。想从开始菜单启动，运行 `Setup.exe` 并选择「安装到本机」。安装包未签名，也可以[从源码构建](#从源码构建)。
3. 把一个文件夹拖到右侧「常用文件夹」。栖光只保存路径，移除快捷方式也会保留原文件夹。
4. 在左上角切换「学习 / 科研 / 编程 / 极简」。点铅笔拖动卡片，拉右下角缩放，再点「完成布局」。点齿轮可更换壁纸、主题和玻璃效果。

**想看原来的桌面？** 按 `Ctrl + Alt + D` 临时切换。点底部「返回工作台」、双击托盘图标或重新打开栖光，都能回来。要完全退出，右键托盘图标，选「退出并恢复原桌面」。

## 日常操作

| 想做什么 | 怎么做 |
| --- | --- |
| 找到文件 | 按 `Ctrl + Alt + E` 或点 Dock 蓝色文件夹，打开栖光文件窗口。`Win + E` 仍打开 Windows 资源管理器。 |
| 快速搜索 | 按 `Alt + 空格` 搜索应用、常用目录下的文件和浏览器书签，也能算算式。用 ↑ ↓ 选择，回车打开。可选接入 Everything 的 `es.exe`。 |
| 安排一天 | 添加重复课程和提醒，拖动待办调整顺序。开始番茄钟后可回看每天的专注时间，也能给考试设置倒计时。 |
| 继续项目 | 给项目关联本地目录，查看 Git 分支和最近提交，打开 VS Code 或终端。进度按完成任务计算，也能手动设置。没有依据时显示「未设置」。 |
| 切换应用 | 将应用固定到 Dock，拖动排序。鼠标靠近时图标放大，点击可以切回已运行的窗口。 |
| 查看系统状态 | 查看资源曲线，控制支持 Windows 媒体会话的播放器。NVIDIA 显存和温度取决于驱动，读不到时显示不可用。 |

### 常用文件夹与 GPU（源码版 1.0.2）

常用文件夹超过两排时，移入列表会显示可拖动的细滑块，也可直接使用滚轮。滑块不会挤压图标。

独显占用率优先读取 NVIDIA NVML。驱动缺少占用率时，程序通过 DXGI 核对独显型号与设备标识，使用对应 Windows GPU 引擎中最高的负载。两种统计口径可能不同，悬停到百分比可查看当前来源。两种来源都没有有效读数时显示「—」。显卡温度和显存独立读取。

### CPU 温度

上方下载链接仍指向 1.0.0。新版本在「系统性能」中显示 CPU 温度来源。程序优先通过 [LibreHardwareMonitorLib 0.9.6](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.6) 获取处理器温度，联想部分机型可改用固件接口，也兼容原有的 HWiNFO64 传感器导出。

如果没有读数，点「系统性能 → 启用 CPU 测温」。Windows 会请求授权，仅启动本次会话的只读测温助手。主程序仍以普通权限运行，退出栖光后助手随之结束。程序不会安装驱动。LibreHardwareMonitor 在部分设备上需要已安装的 PawnIO。若硬件或驱动未提供有效数据，即使授权也可能没有读数。

[第三方组件及来源](docs/third-party.md)

若搜索快捷键被其他程序占用，可点顶栏放大镜。栖光使用 C#、WPF 和 Win32 挂接到桌面，保留 Windows 任务栏和资源管理器，默认不开机自启。

## 数据、卸载与反馈

- **本地存储**　两个版本共用 `%LOCALAPPDATA%\DawnWorkbench`。在设置的「数据与备份」中导入或导出 JSON。备份含路径、日程等个人信息，不包含文件夹里的实际文件。
- **联网范围**　天气默认关闭。查找城市时向 [Open-Meteo](https://open-meteo.com/) 发送搜索词，选择后用城市坐标请求天气。打开网址和网页搜索使用系统浏览器。
- **卸载**　退出后，在 Windows「设置 → 应用 → 安装的应用」中卸载。免安装版只需移除程序文件。两种方式都会保留本地数据。
- **兼容性**　Windows 更新可能改变 Explorer 的窗口结构。多屏、不同缩放比例及长时间运行仍需更多验证。[报告问题](https://github.com/haunted-pickle-orbit/DawnWorkbench/issues/new?template=bug.yml)时，请注明系统版本、屏幕缩放和重现步骤，隐去个人信息。

如果栖光让你更快回到手头的任务，欢迎点右上角的 **Star** 收藏，或[告诉我你最常用的布局](https://github.com/haunted-pickle-orbit/DawnWorkbench/issues/new)。

## 从源码构建

在 Windows 上安装 .NET 10 SDK，用 PowerShell 7 执行以下命令。首次构建会从 NuGet 获取依赖。

```powershell
git clone https://github.com/haunted-pickle-orbit/DawnWorkbench.git
cd DawnWorkbench
./Build.ps1
./dist/Dawn.exe
```

[构建细节、测试方法与源码导航](docs/testing.md)

## 摄影作品

内置壁纸为 Handy Wicaksono 的[优胜美地半圆顶](https://unsplash.com/photos/half-dome-in-yosemite-national-park--c6fD6meQzU)和 Ian Liberry 的[湖面晚霞](https://unsplash.com/photos/reflection-of-trees-on-body-of-water-BmJsm994-ps)，按 [Unsplash License](https://unsplash.com/license) 使用。
