# 发给 Windows 端 Antigravity Agent 的直接启动提示词

> **使用方式**：在 Windows 电脑打开本仓库目录（`antigravity-hub`），新建一个 Antigravity 对话，把下方整段提示词直接复制发给它即可开始开发！

---

```text
你好！我现在准备把开源项目 Antigravity Hub（当前 macOS 版已完整发布在 https://github.com/Xkongai/antigravity-hub）正式移植开发出原生 Windows 版本（放在本仓库的 windows/ 子目录下，不要改动现有的 hub/、router/、scripts/ macOS 代码）。

请按以下顺序推进，严格执行：

1. 先完整阅读本仓库根目录的 README.md、docs/WINDOWS_HANDOVER.md，以及 hub/ 下的核心 Swift 参考代码（尤其是 OfficialQuotaFetcher.swift、Models.swift、TokenMonitor.swift、HubViewModel.swift、FloatingHUDView.swift、ControlCenterView.swift、LaunchAgentManager.swift、HandoverExtractor.swift、ReportCardExporter.swift）。
2. 先在当前 Windows 真机上做一次快速环境与路径侦察（只读检查）：
   - 检查 dotnet / rust / node 等开发工具链版本；
   - 检查本机 Antigravity Desktop 的真实安装路径、用户数据目录、transcript.jsonl 路径，以及 agy.exe 的真实路径；
   - 实测一次官方非交互命令 `agy --print "/usage" --output-format json --print-timeout 18s`，验证 Windows 上能否直接零激活读取官方 5h/周额度与精确重置时间（0 Token 消耗、免 ConPTY、免弹出英文终端向导）。
3. 侦察完毕后，按 docs/WINDOWS_HANDOVER.md 的方案 A（优先 .NET 8 WPF 原生单文件 .exe，如无 .NET SDK 可说明原因并给出最优方案）向我汇报简明技术方案与排期，确认后分阶段开发并逐项在当前 Windows 真机上实测验证（包含：零激活官方额度与 2×2 下拉倒计时、Token 账本、顶部横幅/侧边面板/独立可拖动工作台、三态主题与复用 assets/brand-logo-*.png、无焦点滑入式低额度预警横幅与测试通知、本月 AI 算力战报导出、零额度无损交接、N 账号隔离多开与双模式卸载、用户级 HKCU 智能 OAuth 回调路由、开机自启）。
4. 严格红线：
   - 绝不修改官方 Antigravity 主程序文件、绝不探测未公开私有端口、绝不伪造官方状态文件绕过任何校验；
   - 所有公开代码、文档、截图中绝对禁止泄露任何个人真实邮箱、本机 Windows 用户名路径或 Token；
   - 后续提交 Git 时，本地仓库作者必须设置为 Xkongai <353240478+Xkongai@users.noreply.github.com>，新建分支 feat/windows-v1.5 开发并验证全部验收项后再合入 main 推送。

现在请先执行第 1 步和第 2 步的环境侦察，把检查结果汇报给我。
```
