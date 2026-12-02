# Antigravity Hub — Windows V1.5 跨平台开发交接与架构规范（最新全自动 JSON 引擎版）

> **交接对象**：Windows 端 Google Antigravity Agent  
> **目标仓库**：`https://github.com/Xkongai/antigravity-hub`（分支建议：`feat/windows-v1.5`）  
> **基准版本**：macOS 最新主线（已含：零激活官方 JSON 额度引擎、顶部悬浮条展开 2×2 倒计时、原生无焦点右上角滑入式预警横幅、冷启动退避自动重连、孤儿沙盒过滤与双模式卸载）  
> **核心底线**：与 macOS 版保持**视觉一致、功能对等、100% 本地零遥测、绝不修改官方 Antigravity 主程序本体、绝不探测未公开私有端口或伪造状态文件、零个人隐私硬编码**。

---

## 一、先读仓库内的 macOS 最新权威参考代码

在动手写 Windows 代码前，请先通读仓库根目录与以下核心文件，确保计算口径、配色、交互与 macOS 版 1:1 对齐：

1. [README.md](../README.md) — 完整产品定位、全部功能清单与视觉截图参考
2. [hub/OfficialQuotaFetcher.swift](../hub/OfficialQuotaFetcher.swift) — **🔥 最新零激活官方 JSON 额度引擎**（直接调用官方非交互 `agy --print "/usage" --output-format json`，0 Token 消耗、免 ConPTY、免英文 CLI 首次向导！）
3. [hub/Models.swift](../hub/Models.swift) — 官方 4 项额度模型、配速/续航公式 `quotaPacing()`、三态主题色板 `HubPalette`、Token 统计结构（自然日 / 自然月 / 累计 / 近 7 天 / 缓存命中率 / 模型族占比）
4. [hub/TokenMonitor.swift](../hub/TokenMonitor.swift) — `transcript.jsonl` 增量 `mtime + byteOffset` 扫描算法（极低 CPU）
5. [hub/HubViewModel.swift](../hub/HubViewModel.swift) — 冷启动 `4s → 10s → 20s` 自动退避重连、刷新抖动保留缓存不闪白、双模式沙盒卸载逻辑
6. [hub/FloatingHUDView.swift](../hub/FloatingHUDView.swift) — 顶部精简横幅 + 点击下拉 **2×2 官方四项额度与精确重置倒计时** + 侧边面板 + 双可见策略（窗口跟随 vs 全局置顶）
7. [hub/ControlCenterView.swift](../hub/ControlCenterView.swift) — 独立可拖动工作台（实时监控 / 外观与位置 / 按需扩展三大 Tab、📌 置顶、`Esc` 隐藏）
8. [hub/LaunchAgentManager.swift](../hub/LaunchAgentManager.swift) — 开机自启管理 + **原生无焦点滑入式 HUD 预警横幅 + 提示音**（不依赖容易被静默拦截的系统 Toast）
9. [hub/HandoverExtractor.swift](../hub/HandoverExtractor.swift) — **零额度无损交接引擎**（离线直读本地 `transcript.jsonl` + `.md` 产物 + `git status`，0 Token 直出接棒包）
10. [hub/ReportCardExporter.swift](../hub/ReportCardExporter.swift) — **本月 AI 算力战报** 2x PNG 卡片导出与等效 API 价值保守估算公式
11. [assets/brand-logo-dark.png](../assets/brand-logo-dark.png) & [assets/brand-logo-light.png](../assets/brand-logo-light.png) — 创作者「小孔的AI奇异点」深浅双色透明底 Logo（**必须完整复用，工作台底部常驻居中**）

---

## 二、Windows V1.5 技术选型建议

请先在 Windows 真机检查环境（`dotnet --version` / `rustc --version` / `node -v`），推荐在以下两套方案中二选一（**强烈首选方案 A**）：

### 方案 A（强烈推荐）：C# WPF / WinUI 3（.NET 8，原生单文件 `.exe`）
- **优势**：和 macOS SwiftUI 一样**纯原生、极轻（内存 ~30–50MB）、无需打包 Chromium 内核**；对 Win32 无焦点置顶悬浮窗（`WS_EX_NOACTIVATE` + `Topmost`）、高 DPI 感知、系统托盘（`NotifyIcon`）、Win32 前台窗口追踪（`GetForegroundWindow` + `GetWindowRect`）、注册表开机自启（`HKCU\...\Run`）与协议路由（`HKCU\Software\Classes\antigravity`）支持最丝滑。
- **单文件打包**：
  ```powershell
  dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
  ```
- 可直接接入 `.github/workflows/build-windows.yml` 云端自动构建发 GitHub Release `.exe`。

### 方案 B（备选）：Tauri v2（Rust + React / Tailwind）
- 利用系统自带 WebView2，体积极小、UI 还原度高；需借助 `windows` crate 处理 `WS_EX_NOACTIVATE`、前台窗口坐标与系统托盘。

> **目录规范**：所有 Windows 代码统一放在仓库的 **`windows/`** 子目录下，不修改或破坏现有的 `hub/`、`router/`、`scripts/`（macOS 代码）。

---

## 三、Windows 核心模块 1:1 映射清单（对照最新 macOS 主线）

| 核心模块 | macOS 最新主线实现 | Windows V1.5 对应实现要点 |
| :--- | :--- | :--- |
| **1. 官方实时额度同步（🔥重大升级：免 ConPTY、免激活 CLI！）** | 直接调用官方非交互 `agy --print "/usage" --output-format json --print-timeout 18s`（`num_turns: 0`，**0 Token 消耗**），直接反序列化官方 JSON 的 `remaining_fraction` 与 ISO-8601 UTC `reset_time` | **无需折腾复杂的 ConPTY！** 直接用普通无窗口子进程（`CreateNoWindow = true`、`RedirectStandardOutput = true`、`RedirectStandardError = true`）执行 `agy.exe --print "/usage" --output-format json --print-timeout 18s`，环境变量设置 `USERPROFILE=<sandboxHome>`（如需要同时传 `HOME=<sandboxHome>`）。<br>• 直接解析 JSON `command.data.groups[].buckets[]` 的 `remaining_fraction`（浮点百分比）与 `reset_time`（UTC 时间戳动态算 `2h 38m后重置` / `3d 21h后重置`；`1970-` 或 `>=99.95%` 显示 `随时可用`）。<br>• **零激活体验**：即便是从未打开过 `agy` 的新沙盒也能直接秒读额度！仅当 stdout/stderr 出现 `Authentication required` 时，才提示「该客户端尚未登录 Google 账号」，点按钮直接唤起对应的 Antigravity 客户端窗口正常登录，**绝不把用户丢进全英文终端**。<br>• 冷启动偶发超时自动按 `4s → 10s → 20s` 退避重试，刷新抖动时保留旧额度不闪白。 |
| **2. 本地 Token 账本** | 增量扫描 `~/.gemini/antigravity/brain/*/.system_generated/logs/transcript.jsonl` | 先在 Windows 真机确认实际目录（通常为 `%USERPROFILE%\.gemini\antigravity\brain\*\.system_generated\logs\transcript.jsonl`）。保持 `mtime + byteOffset` 增量扫描；严格按**本地自然日 (`00:00`)**、**自然月 (`1日 00:00`)**、**近 7 天**、**Prompt 缓存命中率**与**模型家族占比**统计。 |
| **3. 进程与前台窗口跟踪** | `ps` + `CGWindowListCopyWindowInfo` | 用 WMI / `NtQueryInformationProcess` 读取运行中 `Antigravity.exe` 命令行参数（`--user-data-dir=` 等）匹配对应沙盒；用 Win32 `GetForegroundWindow` + `GetWindowThreadProcessId` + `GetWindowRect` 实时追踪前台窗口。<br>• 支持 **「跟随 Antigravity 窗口（切走自动隐藏）」** 与 **「全局始终置顶（`WS_EX_NOACTIVATE` 不抢焦点）」** 双模式。<br>• **孤儿沙盒过滤**：仅显示启动器快捷方式/程序仍存在（或进程运行中）的隔离沙盒，已移除的备份目录立即隐藏。 |
| **4. 顶部悬浮横幅（含下拉 2×2 倒计时）与侧边面板** | `FloatingHUDView.swift`（顶部单行精简 + 下拉 2×2 四项完整额度与精确刷新时间 + 侧边面板 + 仅菜单栏） | 顶部横幅保持极简（等级徽章 + 打码邮箱/实例名 + Gemini 5h/周 + Claude 周 + 今日/本月 Token + 展开箭头）；<br>• 点击展开箭头后以 **2×2 网格** 完整展示 `Gemini 5h`、`Gemini 周`、`Claude/GPT 5h`、`Claude/GPT 周` 的百分比进度条**以及各自的精准重置倒计时**（和官方 Usage 弹窗完全一致），兼容仅返回周额度、无单独 5h 桶的账号。 |
| **5. 独立可拖动工作台** | `ControlCenterPanel`（三 Tab、📌 置顶、`Esc` 隐藏、三态主题） | 无边框圆角自定义标题栏窗口，自由拖动记位置、📌 置顶、`Esc` 隐藏、多屏 WorkArea 钳制、**跟随系统 / 深色 / 浅色三态主题**（同步切换 `brand-logo-dark.png` 与 `brand-logo-light.png`）。 |
| **6. 低额度预警横幅（🔥 100% 必弹 + 固定重置周期持久化去重）** | `LaunchAgentManager.swift`（原生无焦点右上角滑入式 `AlertBannerPanel` + 系统提示音 + `测试通知` 按钮 + 按固定 UTC 重置时间戳持久化去重） | Windows 未签名 `.exe` 或开启专注助手时原生 Toast 常被静默吞掉。请复刻 macOS 方案：用**无焦点置顶圆角滑入式 HUD 预警窗口**（在鼠标当前所在显示器的右上角或右下角滑入）+ `SystemSounds.Asterisk / Hand` 提示音 + 手动 `×` 关闭 + 5.5 秒自动淡出；设置页提供 **「测试通知」** 按钮。**去重关键**：按官方 JSON 固定的 UTC `reset_time`（15 分钟量化）持久化去重，**切勿用跳动的倒计时字符串做 Key**，确保同一重置周期内 `≤15%` / `≤5%` 各仅提醒 1 次，多项同时触发合并为 1 条横幅。 |
| **6.5 周额度燃尽预测、7 日标准线 & 每日可用预算** | `Models.swift` + `ControlCenterView.swift`（仅作用在周额度，5h 保持简洁） | 1:1 复刻周额度仪表盘：柱状条画 **7 日等分刻度（每日 14.3%）** + **剩余时间标准线竖针（`标准线 XX%`）**；下方显示按当前进度预计用完时间（含早于重置的时刻、30 分钟防刚重置误报保护）、右侧 `实耗 X%/天` 徽章，以及 `剩余日均可用 Y%/天` + `较标准 +/-Z%` 预算条。 |
| **7. 零额度无损交接助手** | `HandoverExtractor.swift` | 1:1 复刻本地直提逻辑：扫描各沙盒最近 8 条会话，离线读取 `transcript.jsonl` + `.md` 产物 + `git status`，保存快照到 `%USERPROFILE%\.antigravity-hub\handovers\` 并复制接棒提示词到 Windows 剪贴板。 |
| **8. 本月 AI 算力战报** | `ReportCardExporter.swift`（2x PNG + 剪贴板） | 导出 2x 高清深色玻璃质感 PNG 到 `%USERPROFILE%\Desktop\Antigravity_AI算力战报_YYYYMM.png` 并同步写入剪贴板（`Clipboard.SetImage`），底部印「小孔的AI奇异点」Logo 与 `github.com/Xkongai/antigravity-hub`。保守估算口径：Input `$1.25/M`、Output `$10.0/M`、Cache Read `$0.15/M`。 |
| **9. N 账号多开沙盒隔离 & 双模式卸载** | `install-instance.sh` / `uninstall-instance.sh` + 双模式卸载弹窗 | **⚠️ Windows 真机必测重点！** 为副号创建独立目录 `%USERPROFILE%\.antigravity-<slug>-home`，生成桌面/开始菜单快捷方式（`.lnk`）或轻量启动脚本，启动时隔离 `--user-data-dir` 与 `USERPROFILE` / `APPDATA` / `LOCALAPPDATA`。<br>• **务必真机实测** Windows Credential Manager / DPAPI 凭据是否隔离不串号！如官方客户端共享凭据存储，需实测官方 `--user-data-dir` 等合规隔离参数确认双号同时在线不互踢。<br>• 移除弹窗提供双选项：**「仅移除启动器（保留数据）」** 与 **「彻底删除（含沙盒数据）」**。 |
| **10. 智能 OAuth 回调路由 & 开机自启 & Skills/MCP 同步** | `AntigravityRouter.swift` + `LaunchAgent` + 安全同步 | 协议路由写当前用户级注册表 `HKCU\Software\Classes\antigravity\shell\open\command`（免管理员权限！）指向轻量 `AntigravityRouter.exe`，面板提供三态检测与「一键激活 / 恢复官方默认」；开机自启写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`；Skills 同步用目录联接或安全复制，MCP 同步前自动 `.bak` 备份，绝不触碰登录凭据。 |

---

## 四、Windows 真机必过验收清单（上线前逐条核验）

1. [ ] **零激活官方 JSON 额度读取**：实测在主号及全新未跑过交互式 `agy` 的副号上，`agy.exe --print "/usage" --output-format json` 均全自动直出精确剩余额度与重置倒计时，**0 Token 消耗、全程不弹英文终端**。
2. [ ] **顶部横幅展开 2×2 倒计时 + 侧边面板 + 三态主题**：在 100% / 125% / 150% / 200% Windows DPI 缩放下文字清晰、零截断、不抢焦点，浅色/深色主题自动切换双色「小孔的AI奇异点」Logo。
3. [ ] **滑入式预警横幅 + 测试通知 + 开机自启 + 算力战报**：点击「测试通知」必弹滑入横幅并响提示音；导出桌面战报 PNG 可直接粘贴到微信；开机自启注册表写入与关闭清理干净。
4. [ ] **零额度无损交接**：实测离线提取真实本地会话快照并一键复制到剪贴板。
5. [ ] **多开隔离 + 智能 OAuth 回调路由 + 双模式卸载（重点！）**：新建 `Antigravity Pro 2` 实测双号同时登录不同 Google 账号不串号、不互踢，OAuth 浏览器回调精准回到对应窗口；移除后 Hub 立即隐藏且不再残留孤儿实例。
6. [ ] **GitHub CI 自动构建 & 零隐私泄露审计**：
   - 新增 `.github/workflows/build-windows.yml` 自动产出单文件 `.exe`；
   - 全仓扫描确保**零个人真实邮箱、零本地 Windows 用户名路径（如 `C:\Users\<真实用户名>`）、零 Token/凭据**；
   - Git 提交作者严格配置为：`Xkongai <353240478+Xkongai@users.noreply.github.com>`；
   - 同步更新根目录 [README.md](../README.md)、[README.en.md](../README.en.md) 与 [skills/antigravity-hub/SKILL.md](../skills/antigravity-hub/SKILL.md) 补充 Windows 安装使用说明，打 tag 发 Release（例如 `v1.5.0`）。
