# 第三方组件说明

本项目原创代码采用 MIT License（见 `LICENSE`）。下列第三方组件不由本项目所有，遵循其各自许可：

| 组件 | 版本 | 用途 | 许可 / 来源 |
|---|---|---|---|
| LibreHardwareMonitorLib | 0.9.6 | 读取 Super I/O 风扇、温度、GPU 与系统传感器；在受支持硬件上加载底层驱动 | MPL-2.0，https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| WinRing0 驱动（由 LibreHardwareMonitor 在运行时释放/加载） | 随 LHM 0.9.6 发行包 | 访问主板 Super I/O 寄存器 | 许可信息见 LibreHardwareMonitor 发行包；本项目未修改驱动文件 |
| LHM 发行包中的其他运行库（Aga.Controls、HidSharp、DiskInfoToolkit、RAMSPDToolkit-NDD、Microsoft.Win32.TaskScheduler、OxyPlot、System.* 等） | 随 LHM 0.9.6 发行包 | 运行 LibreHardwareMonitorLib 所需依赖 | 各自原有许可，详见各组件发布包 |

`tools/LibreHardwareMonitor/` 与 `dist/LocalFanControl/` 中包含上述第三方二进制文件，仅用于构建与运行本项目，未修改其内容。再分发本项目发布包时，请一并保留本说明及第三方组件自带的许可文件。
