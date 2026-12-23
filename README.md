# LocalFanControl — Windows 本机机箱风扇控制

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

Windows 桌面软件（C# / WinForms，.NET Framework 4.8，x64）：根据可选温度源，用自定义温度曲线或固定占空比调节机箱风扇；支持多风扇识别、定时测试、开机自启、实时监控与本地 MCP 服务。

> 本项目只开源并维护 Windows 版本。Linux 端脚本不属于本项目范围。

![主界面](assets/screenshots/01-overview.png)

## 功能

- **实时监控**：温度源读数、CPU 使用率、物理内存、显卡显存、目标占空比、历史曲线与运行日志。
- **识别全部风扇**：点击“识别全部风扇”重新扫描，显示主板 Super I/O 的 7 路风扇通道与显卡风扇的转速、占空比、控制模式、状态。
- **选择风扇测试**：勾选参与温控/测试的机箱风扇，设置测试占空比与时长（5–120 秒）；可随时停止，到期、退出时自动交还 BIOS。
- **温控策略**：温度曲线（默认 `30:30 45:40 55:50 65:70 75:90 85:100`，附安静/均衡/性能预设）或固定占空比。
- **温度源可选**：列出 LibreHardwareMonitor 枚举的全部温度源；可在显卡 `GPU Core`、`GPU Memory Junction`、显卡 VR SoC、CPU、主板等传感器之间选择（默认优先 `GPU Core`）。
- **安全参数**：降温滞回、刷新间隔、传感器失败/启动时的安全占空比；温度读取失败时保持安全占空比。
- **开机自启**：写入当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，可选开机自启后自动开始温控；最小化时收起到系统托盘，关闭窗口时恢复 BIOS 并退出。
- **本地 MCP**：HTTP 仅监听 `127.0.0.1`（默认 `18765`），另有 `--mcp` stdio 桥接，提供 13 个工具供 AI 客户端查询和控制。

## 界面预览

以下截图使用模拟演示数据，不涉及真实机器读数。

### 监控总览

![监控总览](assets/screenshots/01-overview.png)

### 温度曲线温控运行中

![温度曲线温控](assets/screenshots/02-curve-control.png)

### 风扇测试运行中

![风扇测试](assets/screenshots/03-fan-test.png)

## 安全边界（重要）

实测平台：**ASUS TUF GAMING B650M-PLUS WIFI**（Nuvoton NCT6799D）+ **NVIDIA GeForce RTX 5060 Ti**。

| LHM 风扇索引 | 名称 | 分组 | 是否可写 |
|---:|---|---|---|
| 0 | Chassis Fan 1 | 机箱 | 可写 |
| 1 | CPU Fan | CPU | 只读，受保护 |
| 2 | Chassis Fan 2 | 机箱 | 可写 |
| 3 | Chassis Fan 3 | 机箱 | 可写 |
| 4 | CPU OPT | CPU | 只读，受保护 |
| 5 | 预留通道 6 | 预留 | 只读，受保护 |
| 6 | AIO Pump | 水泵 | 只读，受保护 |
| — | 显卡风扇 | 显卡 | 只读 |

- 代码中 `FanPolicy.ControllableChannels` 固定为 `{ 0, 2, 3 }`；任何写入包含受保护通道都会抛出 `ArgumentException`，界面与 MCP 都无法绕过。
- 程序默认仅监控；只有点击“启动温控”/“测试所选风扇”（或对应 MCP 工具）才写入已选机箱风扇。
- 停止温控、停止测试、测试到期、退出程序（正常关闭窗口）都会停止写入并把所选通道交还 BIOS 自动模式；启动时先写入安全占空比。
- 访问 Super I/O 依赖 LibreHardwareMonitor 加载 WinRing0 驱动；若普通权限下无法写入或风扇通道显示不可用，请以管理员身份运行。
- **仅保证上述实测主板映射正确**。其他主板的 Super I/O 通道编号可能不同，请先确认映射后再启用写入，避免误控 CPU 风扇或水泵。

## 运行

1. 保持 `dist/LocalFanControl/` 整个目录完整（EXE、依赖 DLL、`config.xml`），不要只拷贝单个 EXE。
2. 双击 `dist/LocalFanControl/LocalFanControl.exe`；需要时右键“以管理员身份运行”。
3. 运行环境：Windows 10/11 x64，已安装 .NET Framework 4.8。
4. 配置文件与日志：
   - `config.xml`：与 EXE 同目录，首次运行自动生成/补齐默认值；
   - `logs/fan_control.log`：运行日志（界面底部同步显示）。

## 配置项（config.xml v2）

```xml
<config>
  <version>2</version>
  <curve>30:30 45:40 55:50 65:70 75:90 85:100</curve>
  <hysteresis>3</hysteresis>
  <intervalSeconds>2</intervalSeconds>
  <failsafeDuty>70</failsafeDuty>
  <autoStart>0</autoStart>
  <autoControl>0</autoControl>
  <temperatureSource>/gpu-nvidia/0/temperature/0</temperatureSource>
  <controlMode>curve</controlMode>
  <fixedDuty>50</fixedDuty>
  <enabledChannels>0,2,3</enabledChannels>
  <mcpEnabled>1</mcpEnabled>
  <mcpPort>18765</mcpPort>
</config>
```

| 字段 | 说明 | 合法范围 / 取值 |
|---|---|---|
| `curve` | 温度曲线节点 `温度:占空比`，空格分隔，温度严格递增 | 至少 2 个节点，占空比 0–100 |
| `hysteresis` | 降温滞回（°C），升温立即响应，降温超过滞回才降档 | 0–15 |
| `intervalSeconds` | 温控刷新/监控间隔（秒） | 1–30 |
| `failsafeDuty` | 启动/温度源失败时的安全占空比（%） | 30–100 |
| `autoStart` | 开机自启 | `0` / `1` |
| `autoControl` | 开机自启后自动开始温控 | `0` / `1` |
| `temperatureSource` | 温度源 ID（来自 `list_temperature_sources`）；为空时程序自动选择默认源 | LHM sensor identifier |
| `controlMode` | 温控方式 | `curve`（温度曲线）/ `fixed`（固定占空比） |
| `fixedDuty` | 固定占空比模式占空比（%） | 0–100 |
| `enabledChannels` | 参与温控/测试的机箱风扇通道 | `0,2,3` 的非空子集 |
| `mcpEnabled` | 启用本地 MCP HTTP 服务 | `0` / `1` |
| `mcpPort` | MCP HTTP 端口（仅绑定 `127.0.0.1`） | 1024–65535 |

旧版 v1 配置（无 `temperatureSource`/`controlMode`/`enabledChannels`/`mcpEnabled`/`mcpPort`）可直接加载：默认选择三路机箱风扇、曲线模式、启用 MCP（端口 18765），温度源由程序自动识别并写回。

## 本地 MCP 服务

### 接入方式

- **HTTP（需界面运行）**：默认 `http://127.0.0.1:18765/mcp`（`POST`，JSON-RPC 2.0）；健康检查 `GET /health`。只监听回环地址，不对外网开放。可在界面“启动与 MCP”卡片开关或修改端口；端口变化即时重启监听。
- **stdio（推荐给 MCP 客户端）**：客户端启动 `LocalFanControl.exe --mcp` 即可，按行读写 JSON-RPC。桥接默认转发到 `config.xml` 中的端口，也可加 `--port 18765` 指定。界面未运行时仍会响应 `initialize`、`tools/list`，写入/读取状态类工具调用会返回明确错误，提示先启动 `LocalFanControl.exe`。

MCP 客户端配置示例（stdio）：

```json
{
  "mcpServers": {
    "local-fan-control": {
      "command": "E:\\path\\to\\LocalFanControl\\LocalFanControl.exe",
      "args": ["--mcp"]
    }
  }
}
```

支持协议版本 `2024-11-05`、`2025-03-26`、`2025-06-18`；服务名 `local-fan-control`。工具结果同时返回文本 JSON（`content`）与 `structuredContent`；工具错误以 `isError: true` 返回。

健康检查：

```bash
curl --noproxy '*' http://127.0.0.1:18765/health
```

### 工具列表（13 个）

| 工具 | 参数 | 说明 |
|---|---|---|
| `get_status` | 无 | 读取温度源、全部风扇转速/占空比/模式/状态、温控与测试状态、CPU/内存/显存占用、MCP 状态和配置。 |
| `identify_fans` | 无 | 重新扫描全部风扇与温度源；温控或测试运行中不可用。 |
| `list_temperature_sources` | 无 | 列出全部温度源 ID、名称、当前值与选中项。 |
| `set_temperature_source` | `sourceId`（必填） | 切换温度源；运行中切换立即生效。 |
| `set_control_mode` | `mode`: `curve`/`fixed`；`fixed` 时 `duty` 必填（0–100） | 设置温控方式。 |
| `set_curve` | `curve`（必填，如 `30:30 45:40 55:50 65:70 75:90 85:100`） | 设置温度曲线；温度必须严格递增、占空比 0–100。 |
| `set_fan_selection` | `channels`（必填，`0`/`2`/`3` 的非空子集） | 设置参与温控/测试的机箱风扇；运行或测试中不可修改。 |
| `update_settings` | `hysteresis`、`intervalSeconds`、`failsafeDuty`（至少一项） | 更新安全参数；任一参数越界则整体回滚。 |
| `start_control` | 无 | 按当前配置启动温控（先写安全占空比，再按温度计算目标）。 |
| `stop_control` | 无 | 停止温控并交还 BIOS。 |
| `test_fans` | `duty`（必填，0–100）、`durationSeconds`（默认 20，5–120）、`channels`（可选，默认当前所选） | 定时占空比测试；温控运行中拒绝。 |
| `stop_test` | 无 | 停止测试并交还 BIOS。 |
| `restore_bios` | 无 | 停止温控/测试，将全部三路可控制机箱风扇交还 BIOS 自动模式。 |

常用调用示例：

```bash
curl --noproxy '*' -sS -X POST http://127.0.0.1:18765/mcp \
  -H 'Content-Type: application/json' \
  --data-binary '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"get_status","arguments":{}}}'
```

## 构建

环境要求：Windows x64、.NET SDK（实测 dotnet 10）、.NET Framework 4.8 运行环境。项目为 SDK-style `net48` 工程，使用本地引用的 LibreHardwareMonitorLib 0.9.6（位于 `tools/LibreHardwareMonitor/`）。

```powershell
dotnet build src\LocalFanControl.csproj -c Release
Copy-Item src\bin\Release\net48\LocalFanControl.exe dist\LocalFanControl\ -Force
```

`dist/LocalFanControl/` 已包含 LibreHardwareMonitor 运行所需依赖 DLL；替换 EXE 即可更新。MCP 使用 .NET 框架自带的 `System.Web.Extensions`（`JavaScriptSerializer`），无需额外 NuGet 包。

## 测试

```powershell
# 单元测试：曲线、滞回、通道策略、配置读写、MCP 协议/HTTP/stdio（14 组，不需要管理员权限）
dotnet run --project tests\CurveTests.csproj -c Release

# 硬件冒烟测试：重新识别、保护通道拒绝、写入与恢复（仅适用于当前实测主板；会短暂写入风扇并自动恢复 BIOS）
dotnet run --project tests\HardwareSmoke.csproj -c Release

# 在线 MCP 端到端回归：需先启动界面；会短暂测试风扇并在结束时恢复默认配置
py -X utf8 tests\mcp_e2e.py
```

`HardwareSmoke.csproj` 会把测试 EXE 输出到 `dist/LocalFanControl/`，测试完成后可删除 `HardwareSmoke.*`（已在 `.gitignore` 中忽略）。`mcp_e2e.py` 使用 8 路风扇/3 路可控的实测主板假设，可用环境变量 `LOCAL_FAN_CONTROL_PORT` 覆盖端口。

## 目录结构

```
local_fan_app/
├─ src/                     Windows 程序源码（C# WinForms）
├─ tests/                   单元测试、硬件冒烟测试、MCP 在线回归脚本
├─ assets/                  图标与界面截图
├─ tools/LibreHardwareMonitor/  第三方 LibreHardwareMonitorLib 0.9.6 及依赖
├─ dist/LocalFanControl/    可直接运行的发布目录（EXE + 依赖 DLL + config.xml）
├─ release/                 同步的完整发布包（与 dist/LocalFanControl 一致）
├─ VERSION                  版本标记（v1.3.0）
├─ CHANGELOG.md             更新记录
└─ THIRD-PARTY-NOTICES.md   第三方组件许可说明
```

## 版本与许可

- 当前版本：`v1.3.0`（2026-12-23），详见 [CHANGELOG.md](CHANGELOG.md)。
- 本项目原创代码采用 [MIT License](LICENSE)。
- 第三方组件（LibreHardwareMonitor 0.9.6 等）遵循各自许可，见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
- 使用本软件写入主板风扇通道存在硬件风险；请先在受支持主板上确认通道映射，并自行承担使用风险。
