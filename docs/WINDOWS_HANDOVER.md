# Antigravity Hub — Windows V1.5 跨平台开发交接与架构规范

> **交接对象**：Windows 端 Google Antigravity Agent  
> **目标仓库**：`https://github.com/Xkongai/antigravity-hub`（分支建议：`feat/windows-v1.5`）  
> **核心原则**：与已完成的 macOS V1.0（见 `hub/` 与 `scripts/`）保持**视觉一致、功能对等、100% 本地零遥测、绝不修改官方 Antigravity 主程序本体、零个人隐私硬编码**。

---

## 一、已有 macOS V1.0 资产与基准参考

在动手写 Windows 代码之前，请先通读仓库根目录及以下核心参考文件，确保口径、配色、字段完全一致：
- [README.md](../README.md) — 完整产品定位、全部功能清单与 UI 视觉标准
- [hub/Models.swift](../hub/Models.swift) — 官方 4 项额度模型、配速/续航公式 `quotaPacing()`、三态主题色板 `HubPalette`、Token 统计结构（自然日/自然月/累计/近 7 天/缓存命中率/模型族占比）
- [hub/OfficialQuotaFetcher.swift](../hub/OfficialQuotaFetcher.swift) — 官方 `agy` CLI (`/usage`) 伪终端调用与文本解析正则
- [hub/TokenMonitor.swift](../hub/TokenMonitor.swift) — `transcript.jsonl` 增量 `mtime + byteOffset` 扫描算法（< 1ms CPU）
- [hub/HandoverExtractor.swift](../hub/HandoverExtractor.swift) — **零额度无损交接引擎**（本地直读 `transcript.jsonl` + `.md` 产物 + `git status`，0 Token 直出接棒包）
- [hub/ReportCardExporter.swift](../hub/ReportCardExporter.swift) — **本月 AI 算力战报** 2x PNG 卡片渲染规范与等效 API 价值保守估算公式
- [assets/brand-logo-dark.png](../assets/brand-logo-dark.png) & [assets/brand-logo-light.png](../assets/brand-logo-light.png) — 创作者「小孔的AI奇异点」深浅双色透明底 Logo（**必须完整复用，工作台底部常驻居中**）

---

## 二、Windows V1.5 技术选型建议（推荐顺序）

请在 Windows 真机上先检查已装环境（`dotnet --version` / `rustc --version` / `node -v`），推荐在以下两个方案中二选一（**首选方案 A**）：

### 方案 A（强烈推荐）：C# WPF / WinUI 3（.NET 8，原生单文件 `.exe`）
- **优势**：像 macOS SwiftUI 版一样**纯原生、极轻（内存 ~30–50MB）、无需打包 Chromium 浏览器内核**，对 Win32 置顶悬浮窗（`WS_EX_NOACTIVATE` + `Topmost`）、DPI 感知、系统托盘（`NotifyIcon`）、Win32 窗口跟踪（`GetForegroundWindow` + `GetWindowRect`）、Toast 通知、开机自启（`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`）支持最完美；
- **打包**：`dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true`，可无缝对接 `.github/workflows/build-windows.yml` 云端自动发 Release `.exe`！

### 方案 B（备选）：Tauri v2（Rust + React/Tailwind）
- 同样轻量（利用 Windows 自带 WebView2），跨平台视觉还原度极高，可复用 `assets/brand-logo-*.png`。

> 目录统一规划在仓库的 **`windows/`** 子目录下，不破坏现有的 `hub/`、`router/`、`scripts/`（macOS 目录）。

---

## 三、Windows 核心技术映射清单（对照 macOS 逐项实现）

| 核心模块 | macOS V1.0 实现 | Windows V1.5 对应实现要点 |
| :--- | :--- | :--- |
| **1. 官方实时额度同步** | `/usr/bin/script` 分配 PTY 运行 `agy` + 发送 `/usage\r` | 使用 Windows **ConPTY (`CreatePseudoConsole`)** 启动 `agy.exe`（定位 `%USERPROFILE%\.local\bin\agy.exe` 或 `PATH` 中的 `agy`），等待 `(Google AI ...)` 或 `shortcuts` 后写入 `/usage\r\n`，剥离 ANSI 转义序列并用与 `OfficialQuotaFetcher.swift` 一致的正则解析 4 项余量、倒计时、邮箱与会员等级。**首次向导绝不自动同意条款**，改为弹出 Windows Terminal / PowerShell 引导用户一次性确认并自动监听完成。 |
| **2. 本地 Token 账本** | 增量扫描 `~/.gemini/antigravity/brain/*/.system_generated/logs/transcript.jsonl` | 扫描 `%SANDBOX_HOME%\.gemini\antigravity\brain\*\.system_generated\logs\transcript.jsonl`（请先在 Windows 真机确认实际目录是否为 `%USERPROFILE%\.gemini\antigravity\brain\`）。保持 `mtime + byteOffset` 增量缓存；严格按**本地自然日 (`00:00`)**、**自然月 (`1日 00:00`)**、**近 7 自然日**、**Prompt 缓存命中率**与**模型占比**计算。 |
| **3. 进程与前台窗口跟踪** | `ps` + `CGWindowListCopyWindowInfo` | 用 WMI / `NtQueryInformationProcess` 读取运行中 `Antigravity.exe` 主进程命令行中的 `--user-data-dir=` 参数匹配对应沙盒；用 Win32 `GetForegroundWindow` + `GetWindowThreadProcessId` + `GetWindowRect` 实时跟踪当前活跃 Antigravity 窗口，实现**顶部横幅 & 系统托盘随切窗自动切号**，支持**「跟随 Antigravity 窗口（切走自动隐藏）」**与**「全局始终置顶（固定顶层不抢焦点 `WS_EX_NOACTIVATE`）」**双模式。 |
| **4. 独立可拖动工作台** | `ControlCenterPanel`（可拖动、📌 置顶、Esc 隐藏、三态主题） | 无边框圆角自定义标题栏窗口，支持拖动记忆位置、**📌 置顶切换**、`Esc` 隐藏、多显示器 WorkArea 安全钳制、**跟随系统 / 深色 / 浅色三态主题**（自动切换 `brand-logo-dark.png` 与 `brand-logo-light.png`）。 |
| **5. 零额度无损交接助手** | `HandoverExtractor.swift` | 1:1 复刻本地直提逻辑：扫描各沙盒最近 8 条会话，点击后离线读取 `transcript.jsonl` + `.md` 产物 + `git status`，保存快照到 `%USERPROFILE%\.antigravity-hub\handovers\` 并复制可直接粘贴给新号 B 的接棒提示词到 Windows 剪贴板。 |
| **6. 本月 AI 算力战报** | `ReportCardExporter.swift`（2x PNG + 剪贴板） | 导出 2x 高清深色玻璃质感 PNG 到 `%USERPROFILE%\Desktop\Antigravity_AI算力战报_YYYYMM.png` 并同步写入剪贴板（`Clipboard.SetImage`），底部印「小孔的AI奇异点」Logo 与 `github.com/Xkongai/antigravity-hub`。保守估算公式保持一致：Input `$1.25/M`、Output `$10.0/M`、Cache Read `$0.15/M`。 |
| **7. N 账号多开沙盒隔离** | `install-instance.sh`（独立 `HOME` + 256-bit 独立钥匙串 + Dock） | **⚠️ Windows 真机必测重点！** 为每个副号创建独立目录 `%USERPROFILE%\.antigravity-<slug>-home`，生成桌面/开始菜单快捷方式（`.lnk`）或轻量启动脚本，启动时传入独立 `--user-data-dir="%SANDBOX%\AppData\Roaming\Antigravity"` 并重映射 `USERPROFILE` / `APPDATA` / `LOCALAPPDATA`。**务必实测确认 Windows Credential Manager / DPAPI 凭据是否隔离不串号**；若官方客户端把凭据写入共享 Windows Credential Manager，需调研官方 `--user-data-dir` + `--password-store` 等合规隔离参数并在实机验证双号同时在线不互踢！ |
| **8. 智能 OAuth 回调路由** | `AntigravityRouter.swift`（接管 `antigravity://`） | 注册当前用户级协议 `HKCU\Software\Classes\antigravity\shell\open\command`（无需管理员权限！）指向轻量路由程序 `AntigravityRouter.exe`，记录最近活跃的 Antigravity 进程/窗口并把 `antigravity://` 精准转发给发起登录的实例，面板内置「一键激活 / 恢复官方默认」。 |
| **9. 开机自启 & 低额度预警 & Skills/MCP 同步** | `LaunchAgent` + `UNUserNotificationCenter` + 软链/备份同步 | 开机自启写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`；低额度提醒用 Windows 原生 Toast 通知（≤15% / ≤5% 去重）；Skills 用目录联接（Junction / Symlink）或安全复制，MCP 同步前自动 `.bak` 备份，绝不触碰凭据。 |

---

## 四、Windows 真机必过验收清单（上线前逐条核验）

1. [ ] **单号核心体验**：安装后自动识别当前运行中的 Antigravity 主账号，精准显示真实邮箱（支持隐私打码）、官方会员等级（ULTRA/PRO）、4 项官方剩余额度与配速续航、自然日/自然月 Token、7 天柱状图、缓存命中率。
2. [ ] **悬浮框双模式 & 三态主题**：测试「顶部横幅 / 侧边面板 / 仅托盘」、「跟随窗口 / 全局始终置顶」、「跟随系统 / 深色 / 浅色（含双色 Logo）」在 100% / 125% / 150% / 200% Windows DPI 缩放下零模糊、零截断、不抢焦点。
3. [ ] **本月 AI 算力战报 & 低额度预警 & 开机自启**：实测导出桌面 PNG 并可直接粘贴到微信；测试低额度通知弹出；测试开机自启注册表写入与卸载清理。
4. [ ] **零额度无损交接**：实测扫描真实本地会话、离线提取快照与接棒提示词。
5. [ ] **双开隔离 & OAuth 回调路由（重点！）**：新建 `Antigravity Pro 2` 实测同时打开 2 个账号、分别登录不同 Google 账号验证**不串号、不互踢**，且浏览器 OAuth 回调准确返回对应窗口，切换窗口时顶部横幅与系统托盘同步切换额度。
6. [ ] **CI 自动构建 & 隐私零泄露扫描**：配置 `.github/workflows/build-windows.yml` 自动产出单文件 `.exe`；全仓库扫描确保**零个人真实邮箱、零本地用户名路径、零 Token 泄露**；提交作者使用 `Xkongai <353240478+Xkongai@users.noreply.github.com>`；同步更新根目录 `README.md`、`README.en.md` 和 `skills/antigravity-hub/SKILL.md` 补充 Windows 安装与使用说明！
