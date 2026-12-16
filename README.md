<p align="center"><img src="docs/icon.svg" width="88" height="88" alt="OinkStatus icon"></p>

# OinkStatus

**简体中文** | [English](README.en.md)

Oink 网络状态的桌面实时提示小工具（Windows / .NET 8 WPF）。只读 Oink 的日志与探测对端端口，在鼠标旁或桌面固定位置实时显示「直连 / 重连中 / 已断开 / 已暂停 / 未运行」，断线时第一时间可见。

> 非 Oink 官方项目，不修改、不注入 Oink，只做旁路观测。已针对 Oink 0.3.7 验证。

## 界面示意

> 以下均为**测试数据示意图**，不是真实桌面截图。

跟随鼠标模式（默认）：小胶囊跟在鼠标右下方，平时只有「绿点 + 毫秒数」，不占桌面。

![跟随鼠标模式示意](docs/preview-cursor.svg)

固定悬浮模式（可在托盘菜单切换）：显示状态、延迟、今日断线次数与 60 秒延迟曲线，可拖动、调透明度、调大小。

![固定悬浮模式示意](docs/preview-fixed.svg)

## 状态说明

| 状态 | 鼠标旁显示 | 含义 |
|---|---|---|
| 直连 / 在线 | 绿点 + `2.5 ms · 断线 2` | 链路正常，数字是到对端 47470 端口的 TCP 探测延迟 |
| 重连中 | 琥珀色呼吸 + `重连中 3s` | 链路断开，Oink 正在重新拨号（离线 20 秒内） |
| 链路异常 | 琥珀色呼吸 + `链路异常 3s` | 日志仍显示在线，但主动探测连续 2 次全部失败（提前预警） |
| 已断开 | 红色断链图标 + `已断开 8s` | 离线超过 20 秒仍未恢复 |
| 已暂停 | 灰色双竖杠 + `已暂停` | Oink 共享被暂停（暂停热键或界面暂停） |
| 未运行 | 灰点 + `Oink 未运行` | 本机没有 Oink 进程 |
| 未连接 / 等待中 | 灰点 | 拿不到日志事件且探测不到对端 |

## 功能

- **跟随鼠标**（默认）：无边框置顶胶囊跟着指针走，鼠标穿透、不抢焦点
- **固定悬浮**：可拖动到任意位置，重启后精确还原（含多显示器 / 高 DPI 场景）
- **托盘菜单**：显示模式、显示延迟毫秒、显示断线次数、透明度（40%–100%）、大小（0.8x / 1.0x / 1.25x）、始终置顶、锁定位置、鼠标穿透、重置位置、开机自启、退出
- **实时数据**：150ms 轮询增量读取 Oink 日志；每秒并发 TCP 探测候选地址（800ms 超时）；界面 10Hz 刷新
- **零配置定位 Oink**：自动识别 `%LOCALAPPDATA%\Oink`（兼容 `%APPDATA%\Oink`、`%ProgramData%\Oink`，也可用环境变量 `OINKSTATUS_OINK_DIR` 覆盖）
- **配置持久化**：`%LOCALAPPDATA%\OinkStatus\config.json`
- **自检命令**：`OinkStatus.exe --dump out.txt` 输出当前状态快照后退出

## 工作原理

```
Oink 日志 tail ──┐
                 ├─→ 状态聚合（状态机/去抖/计时）─→ 桌面悬浮窗
主动 TCP 探测 ───┤                              └─→ 托盘与设置
本机进程/网卡 ───┘
```

只读三类数据：

1. **Oink 日志** `%LOCALAPPDATA%\Oink\Logs\oink.YYYY-MM-DD.log`（文件名为 UTC 日期）
   - `kind="path_transition"`：`network_path=direct / establishing / offline` 与 `reason=ready / dial_failed / heartbeat_timeout`
   - `kind="link_lost"`：断线计数
   - `hotkey: toggle sharing enabled=false`：暂停共享；`NativeInputLifecycle ... kind: HookInstall`：恢复共享
2. **`%LOCALAPPDATA%\Oink\addresses.json`**：对端候选 `ipv4:port`，用于每秒 TCP 连接探测延迟与丢包
3. **进程 `oink`**：判断 Oink 是否在运行

## 运行方式

系统要求：64 位 Windows 10 (1809+) / Windows 11。

### 方式一：下载便携包（普通用户）

到 [Releases](../../releases) 下载 `OinkStatus-portable-win-x64.zip`，解压到任意目录，双击 `OinkStatus.exe` 即可。自包含单文件，**无需安装 .NET 运行时**。

### 方式二：从源码运行（需要 .NET 8 SDK）

前置：安装 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)（自带 .NET 8 Desktop Runtime）。

```powershell
git clone https://github.com/PepsiColaya/OinkStatus.git
cd OinkStatus

# 直接运行（首次会自动还原依赖并编译，随后弹出悬浮窗，无控制台窗口）
dotnet run -c Release

# 或发布成单个 exe（二选一）
# 1) 框架依赖版：约 200KB，目标机需已装 .NET 8 Desktop Runtime，内存占用更低
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish-fd

# 2) 自包含单文件版：约 66MB，免运行时
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

说明：项目没有任何第三方 NuGet 依赖，只用到 .NET 8 自带的 WPF / WinForms；首次 `restore` 和发布需要联网下载对应运行包，或本机 SDK 已有缓存。发布产物在 `publish-fd\OinkStatus.exe` 或 `publish\OinkStatus.exe`。

## 配置项（`%LOCALAPPDATA%\OinkStatus\config.json`）

| 字段 | 默认 | 说明 |
|---|---|---|
| `Mode` | `"cursor"` | `cursor` 跟随鼠标 / `fixed` 固定悬浮 |
| `Left` / `Top` | `null` | 固定模式位置（DIP），空则默认右上角 |
| `Opacity` | `0.85` | 0.2–1.0 |
| `Scale` | `1.0` | 0.5–3.0 |
| `Locked` | `false` | 固定模式锁定位置 |
| `ClickThrough` | `false` | 固定模式鼠标穿透 |
| `Topmost` | `true` | 始终置顶 |
| `ShowLatency` | `true` | 是否显示毫秒数 |
| `ShowDisconnects` | `true` | 是否显示今日断线次数 |
| `Autostart` | `true` | 开机自启（HKCU Run） |

## 相关项目

- [oinkvm/oink](https://github.com/oinkvm/oink) — 本工具为其编写的非官方辅助工具，只读其日志与端口探测，不修改 Oink。

## 许可证

[MIT](LICENSE)

## 兼容性与注意事项

- Oink 升级若改变日志文案或 `addresses.json` 结构，状态识别可能降级（读不到日志会退回纯探测模式，不会崩溃）；届时调整 `LogTailer.cs` / `ProbeService.cs` 的匹配规则即可。
- 跟随鼠标的胶囊只能显示在本机屏幕；当鼠标被 Oink 切到对端机器操作时，对端屏幕上不会出现。
- 程序未做代码签名，首次运行可能遇到 SmartScreen「未知发布者」提示，点「更多信息 → 仍要运行」即可。
- 运行本工具的 Windows 用户需与运行 Oink 的用户一致（才能读到同一个 `%LOCALAPPDATA%`）。

## 目录结构

```
OinkStatus/
├─ App.xaml / App.xaml.cs      入口、单实例、--dump 自检
├─ MainWindow.xaml / .xaml.cs  悬浮窗（鼠标跟随 / 固定悬浮）、菜单、位置与样式
├─ TrayController.cs           托盘图标与菜单
├─ StatusEngine.cs             状态机：日志 + 探测 + 进程 → Snapshot
├─ LogTailer.cs                Oink 日志增量解析
├─ ProbeService.cs             候选地址 TCP 延迟探测
├─ OinkLocator.cs              Oink 数据目录自动定位
├─ ConfigStore.cs              配置读写
├─ Models.cs / Native.cs / Sparkline.cs
├─ OinkStatus.csproj / app.manifest
└─ docs/                       README 示意图（测试数据）
```
