# 构建与测试

在 Windows 11 上使用 PowerShell 7 和 .NET 10 SDK。仓库不包含编译输出。首次构建需要从 NuGet 获取对应 Windows SDK 引用和单文件发布工具。执行根目录的 Build.ps1 会生成主程序，自动把它压缩到 Setup/payload.zip，再构建安装器。离线环境可用 `-PackageSource` 指向已准备的本地 NuGet 源。

## 检查工作台

运行 `Dawn.exe --gpu-check` 可独立采集 60 次 NVIDIA 占用率状态、实际来源、温度与显存。使用标准输出重定向保存结果。退出码 0 表示没有缺样，4 表示有缺样。Windows 计数器首次采集建立基线，此时 NVML 也无读数就会记录一次缺样。相同型号无法唯一匹配时不启用备用计数器。

常规自检覆盖四个及五个文件夹的布局、滚轮、滑块拖动、滚到末尾和独显引擎筛选。测试模式只在独立的测试数据里临时切换文件夹。

单独执行 `Dawn.exe --cpu-check` 可在当前权限下验证温度筛选和真实传感器读数，不启动桌面或请求授权。退出码 0 表示取得有效读数，4 表示没有有效数据，8 表示筛选测试失败。常规的 `--test` 也会验证普通权限下的本机测温通信。真实温度应以测温自检或授权后的读数为准。

需要测温授权时，在「系统性能」中点击「启用 CPU 测温」。测试时核对温度来源、重新采样、取消授权和退出。助手每 3 秒采样一次，连续 3 次失败就断开。程序不使用通用 ACPI 热区、GPU 温度或 CPU 温度上限代替当前处理器读数。

```powershell
./Build.ps1
$p = Start-Process ./dist/Dawn.exe -ArgumentList '--test' -Wait -PassThru
$p.ExitCode
Get-Content ./dist/test-data/运行记录.txt -Tail 20
```

测试模式将自己的存档、测试目录和画面输出到程序旁的 test-data。测试覆盖布局、日历和任务、截止日期的选择与保存、项目管理、搜索、媒体和性能接口、Dock 动画、文件导航、存档重读。图像中可能出现本机应用图标或当前媒体信息，分享前须检查内容。

真实桌面测试需先退出工作台。`--probe` 将测试窗口临时接入当前桌面，检查返回入口和重新显示，结束后退出。`--measure` 对正常初始化后的 CPU 和内存短时采样。测试结果与设备、驱动、显示刷新率和窗口遮挡状态有关。

## 检查安装器

下面的测试使用独立构建目录和模拟注册表，检查安装、重复安装、无关文件保留、卸载与退出后清理。请使用新的空输出目录。

```powershell
Copy-Item ./Setup/payload.zip ./SetupCheck/payload.zip -Force
dotnet publish ./SetupCheck -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o ./test-build
./test-build/Setup.exe
```

## 主要模块

| 文件 | 用途 |
| --- | --- |
| AppHost.cs、Native.cs | 入口、单实例、托盘、快捷键、桌面挂接、自动降频 |
| Canvas.cs、Top.cs、Theme.cs、Preferences.cs | 工作区、壁纸、玻璃效果和设置 |
| Browser.cs、Places*.cs | 文件窗口、项目与本地 Git 元数据 |
| Planner*.cs | 日程、待办、专注时钟和倒计时 |
| Launcher*.cs | Dock、应用枚举和搜索 |
| Monitor*.cs、Climate.cs | 系统性能、媒体会话、声音与天气 |
| Verify.cs | 独立测试入口 |
