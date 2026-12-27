# CPU 温度模块的第三方组件

[LibreHardwareMonitorLib 0.9.6](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.6) 由 LibreHardwareMonitor 项目提供，以未修改的二进制库形式使用。可查阅[对应版本源码](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701)和 [Mozilla Public License 2.0](https://www.mozilla.org/MPL/2.0/)。

联想机型的温度采集使用本地 WMI 的只读接口。可参考 [Lenovo Legion Toolkit 的温度编号定义](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit/blob/master/LenovoLegionToolkit.Lib/Enums.cs)和 [Linux 的 GameZone WMI 接口说明](https://github.com/torvalds/linux/blob/master/Documentation/wmi/devices/lenovo-wmi-gamezone.rst)。

本程序不附带 PawnIO 驱动，也不安装 HWiNFO64。LibreHardwareMonitor 和其他 NuGet 依赖沿用各自许可证，具体版本及许可证见对应软件包。
