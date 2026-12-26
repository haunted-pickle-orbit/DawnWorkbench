# 栖光工作台 · DawnWorkbench

一个为 Windows 11 编写的中文桌面工作台。把日程、待办和专注时钟放在左边，常用目录、项目和系统状态放在右边，中央留给风景。基于 C#、WPF 和 Win32。

![工作台运行预览](docs/desktop.jpg)

## 开始使用

需要 Windows 11 x64 和 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)。从源码构建时安装 .NET 10 SDK，在 PowerShell 7 中执行以下命令。

```powershell
git clone https://github.com/haunted-pickle-orbit/DawnWorkbench.git
cd DawnWorkbench
./Build.ps1
./dist/Dawn.exe
```

也可以用生成的 `dist/Setup.exe` 安装到当前账户。安装包未签名。应用不替换 Windows Shell，不设置开机自启。首次启动会读取本机的系统目录和已安装应用，项目由你自行添加。

## 日常操作

| 想做的事 | 操作 |
| --- | --- |
| 显示工作台 | 按 `Win + D` 显示桌面。已有实例时，重新打开程序可唤回工作台。 |
| 临时查看 Windows 桌面 | 按 `Ctrl + Alt + D`，点底部「返回工作台」即可回来。 |
| 浏览文件 | 点击 Dock 的蓝色文件夹或按 `Ctrl + Alt + E`。系统资源管理器仍使用 `Win + E`。 |
| 搜索应用、文件或书签 | 按 `Alt + 空格`。若热键被占用，点击顶栏放大镜。 |
| 换布局和壁纸 | 左上角切换学习、科研、编程和极简模式。点击铅笔调整组件位置和大小，齿轮里可选本地照片。 |
| 回到原桌面 | 从托盘菜单退出工作台。已安装版本可在 Windows 的「安装的应用」中卸载。 |

## 功能

- **日程和专注**　重复日程、课程提醒、任务排序、延期、番茄钟历史和倒计时。
- **项目与文件**　文件夹映射、项目任务进度、本地 Git 元数据、VS Code 和终端入口。未录入任务时不会生成虚构进度。
- **性能与媒体**　系统曲线、可用的 NVIDIA 温度及显存、Windows 媒体会话和音量。硬件或播放器未提供的数据会标记为不可用。
- **Dock**　固定和排序应用、窗口切换、按鼠标距离平滑放大。动画停止时移除逐帧回调，窗口遮挡桌面时降低采样频率。

## 数据与兼容性

布局、目录映射和任务保存在本机的 `%LOCALAPPDATA%\DawnWorkbench` 中。设置中心可以导入或导出 JSON。导出的数据可能含私人路径和日程，请勿提交到仓库。天气默认关闭，主动选择城市时才会向 [Open-Meteo](https://open-meteo.com/) 请求天气。网页搜索和打开网址使用系统浏览器。

工作台依赖 Explorer 的桌面窗口结构，Windows 更新可能影响挂接。多显示器和长时间运行仍需在更多设备上验证。详见[构建和测试](docs/testing.md)。

## 摄影作品

内置实拍壁纸为 Handy Wicaksono 的[优胜美地半圆顶](https://unsplash.com/photos/half-dome-in-yosemite-national-park--c6fD6meQzU) 和 Ian Liberry 的[湖面晚霞](https://unsplash.com/photos/reflection-of-trees-on-body-of-water-BmJsm994-ps)，按 [Unsplash License](https://unsplash.com/license) 使用。
