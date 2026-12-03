<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="./assets/brand-logo-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="./assets/brand-logo-light.png">
  <img alt="小孔的AI奇异点" src="./assets/brand-logo-light.png" height="44">
</picture>

# Antigravity Hub

**macOS 原生 Google Antigravity 官方额度工作台 · 悬浮监控条 · 零额度无损交接 · N 账号沙盒隔离多开**

[![Platform: macOS 14+](https://img.shields.io/badge/macOS-14.0%2B%20Native%20SwiftUI-0F172A?style=for-the-badge&logo=apple&logoColor=white)](https://github.com/Xkongai/antigravity-hub)
[![Zero Telemetry](https://img.shields.io/badge/Privacy-100%25%20Local%20%26%20Zero%20Telemetry-16A34A?style=for-the-badge&logo=shield&logoColor=white)](#安全与隐私承诺)
[![License: MIT](https://img.shields.io/badge/License-MIT-6366F1?style=for-the-badge)](./LICENSE)
[![爱发电赞赏](https://img.shields.io/badge/爱发电-请小孔喝杯奶茶-946CE6?style=for-the-badge)](https://afdian.com/a/XkongAi)
[![Windows Roadmap](https://img.shields.io/badge/Windows-V1.5%20Roadmap-0284C7?style=for-the-badge&logo=windows&logoColor=white)](#路线图与常见问题-faq)

**简体中文** · [English](./README.en.md)

<br>

<img src="./assets/hero-banner.png" alt="Antigravity Hub Hero Banner" width="100%" />

</div>

---

## 为什么做 Antigravity Hub？

重度使用 **Google Antigravity** 写代码、跑 Agent 的同学，一定会遇到这 5 个高频痛点：

| 痛点场景 | 传统用法 | **Antigravity Hub 解决方案** |
| :--- | :--- | :--- |
| **看不见真实剩余额度** | 干到一半突然撞墙限流，不知道 5h / 周额度还剩多少、多久用完 | 零激活直连官方 `agy --print "/usage" --output-format json`（0 Token 消耗），实时同步 **4 项精准余量 + 重置倒计时 + 周额度 7 日标准线 / 每日可用预算 / 预计用完时间** |
| **Token 账本一片空白** | 不知道今天和这个月到底烧了多少算力、缓存省了多少 | 增量扫描本地日志，毫秒级统计 **今日 Token (自然日) / 本月 Token (自然月) / 近 7 天柱状图 / 缓存命中率 / 模型占比**，还能一键生成 **本月 AI 算力战报图** |
| **旧号 0% 额度交接瘫痪** | 额度用完旧窗口已经说不了话，根本没法让旧 AI 写交接文档 | **独家「零额度无损交接引擎」**：直接离线读取本地 `transcript.jsonl` + 改过的文件 + `git` 状态，**0 Token 直出接棒包**，切新号 `Cmd+V` 无缝续跑 |
| **多号切换串号、回调跳错窗** | 切号反复重新登录，或浏览器授权点「打开 Antigravity」永远跳回主窗口 | 面板内 **一键可视化创建隔离多开客户端**（256 位随机独立钥匙串 + 自动加程序坞），搭配 **智能 OAuth 回调路由**精准跳回发起授权的窗口 |
| **悬浮栏挡操作 / 刺眼** | 固定写死在顶栏拉不下来、切到其他软件还挡视线、只有暗色 | **独立可拖动工作台（支持 📌 置顶）** + **跟随窗口 / 全局始终置顶双模式** + **跟随系统 / 深色 / 浅色三态换肤** + MacBook 刘海安全避让 |

---

## 实机高清界面一览（深浅双主题 + 算力战报）

### 1. 独立可拖动工作台（深色模式 vs 浅色模式，自动同步双色品牌标）

<table>
  <tr>
    <td align="center" width="50%">
      <img src="./assets/preview-control-center-dark.png" alt="深色模式工作台" width="100%" /><br/>
      <b>深色模式 · 实时监控（单号一屏全景）</b>
    </td>
    <td align="center" width="50%">
      <img src="./assets/preview-control-center-light.png" alt="浅色模式工作台" width="100%" /><br/>
      <b>浅色模式 · 实时监控（通透瓷白卡片）</b>
    </td>
  </tr>
</table>

### 2. 悬浮监控框（顶部横幅 · 下拉 2×2 倒计时 · 侧边面板）+ 顶部菜单栏随切窗联动

<table>
  <tr>
    <td align="center" width="60%">
      <img src="./assets/preview-top-banner-light.png" alt="顶部横幅悬浮条" width="100%" /><br/>
      <b>可自由拖动顶部横幅</b>（对称展示 <code>Gemini 5h / 周</code> + <code>Claude 5h / 周</code>，支持「跟随窗口」与「全局置顶」）<br/><br/>
      <img src="./assets/preview-top-banner-expanded-dark.png" alt="顶部横幅下拉2x2倒计时" width="100%" /><br/>
      <b>点击右侧箭头展开 2×2 完整倒计时</b>（对齐官方 Usage 弹窗，一览全部 4 项重置时间）<br/><br/>
      <img src="./assets/preview-settings-light.png" alt="外观与位置设置页" width="78%" /><br/>
      <b>外观与位置（实时跟随系统 · 双显示策略 · 开机自启 · 滑入式低额度预警）</b>
    </td>
    <td align="center" width="40%">
      <img src="./assets/preview-side-panel-light.png" alt="侧边面板悬浮框" width="90%" /><br/>
      <b>侧边悬浮面板</b>（完整 4 条官方进度条与重置倒计时 + 自然日/月 Token）<br/><br/>
      <img src="./assets/preview-modules-light.png" alt="按需扩展面板" width="100%" /><br/>
      <b>按需扩展（可视化多开 · 零额度交接 · 智能 OAuth 路由 · Skills/MCP 同步）</b>
    </td>
  </tr>
</table>

### 3. 一键生成「本月 AI 算力战报」分享图

<div align="center">
  <img src="./assets/preview-report-card.png" alt="本月 AI 算力战报" width="560" />
  <br/>
  <sub>点击工作台右上角「本月战报」即可 2x 高清导出至桌面并自动复制到剪贴板，隐私邮箱自动脱敏，支持直接粘贴分享。</sub>
</div>

---

## 全部功能与设置项详解

### 1. 官方实时额度与 Token 深度监控（零激活开箱即用）
- **4 项官方精准额度（零激活全自动）**：通过官方非交互 `agy --print "/usage" --output-format json`（`num_turns: 0`，0 Token 消耗）自动拉取 `Gemini 5-hour`、`Gemini Weekly`、`Claude/GPT 5-hour`、`Claude/GPT Weekly` 真实余量与精确 UTC 重置倒计时，**全程免开终端、免英文 CLI 向导**；顶部悬浮条下拉即可 2×2 一览全部 4 项余量与重置倒计时。
- **周额度燃尽预测、7 日标准线 & 每日可用预算（对标 Claude / CodexBar）**：
  - 周额度柱状条内置 **7 日等分刻度（每日 14.3%）** 与 **此刻剩余时间亮色标准线标针（`标准线 XX%`）**，进度条在右侧宽裕、左侧超速一眼即辨；
  - 实时计算 **按当前进度预计多久用完**（早于重置时精准提示到点时刻，如 `预计 3h 42m 后用完 · 约今天 16:18`；宽裕时显示预计重置时仍剩余百分比）、**实耗速率（`实耗 X%/天`）**、以及 **剩余日均可用预算（`剩余日均可用 Y%/天`）与 `较标准 +/-Z%`**，帮你把周额度精准花在刀刃上。
- **明确时间口径的 Token 账本**：
  - **今日 Token `(自然日)`**：本地系统时区 `00:00` 至今的总 Token（输入 + 输出），下方标明输出量与缓存命中率；
  - **本月 Token `(自然月)`**：当月 1 日 `00:00` 至今汇总；
  - **累计 Token `(历史总计)`**：全历史累计总 Token 与对话轮次；
  - **近 7 天趋势柱状图 + 今日模型占比（Gemini / Claude）+ Prompt 缓存命中率**。
- **动态账号识别 & 会员等级缓存**：自动读取你给 `.app` 取的真实名称、账号邮箱与官方会员等级（`Google AI Ultra / Pro / Plus / Team / Free`），并做本地缓存避免启动闪烁；只展示**当前正在运行**的窗口，开几个显几个。

### 2. 外观、悬浮策略与系统体验
- **独立可拖动工作台**：彻底告别粘死在顶栏的 Popover；支持按住顶部任意拖到桌面任何角落、支持 **📌 一键置顶**、支持 `Esc` 快速收起、自动避开 MacBook 刘海。
- **三态主题切换**：`跟随系统` / `深色模式` / `浅色模式`，工作台、顶部横幅、侧边面板三端同步换肤。
- **悬浮展示样式**：`顶部横幅` / `侧边面板` / `仅菜单栏` 三种形态随心切换；顶部菜单栏显示精简实时额度（如 `ULTRA 95%`），并在多开切换窗口时**与悬浮框同步自动切号**。
- **双显示策略（自由选择）**：
  - **跟随 Antigravity 窗口**：仅在操作 Antigravity 时浮现并随切换多开窗口自动切额度，切去浏览器/微信等其他软件自动隐藏；
  - **全局始终置顶**：像桌面最顶层 HUD 图层一样常驻在你指定的屏幕位置，切任何软件都能一眼看到额度且不抢焦点。
- **开机自启动 + 原生滑入式低额度预警（同周期绝不刷屏）+ 隐私打码模式**：标准 macOS `LaunchAgent` 开机自启；5h 或周额度跌破 `15%` / `5%` 时自动在鼠标所在屏幕右上角滑出原生无焦点 HUD 预警横幅并播放提示音（附「测试通知」按钮），按固定 UTC 重置周期持久化去重（同周期同档位仅提醒 1 次、多项合并为 1 条），绝不反复打扰；一键打码邮箱方便录屏与截图。

### 3. 按需扩展模块（单号零打扰，按需开启）
- **➕ 可视化一键多开（自动加程序坞）**：输入任意中英文名称（如 `Pro 2`、`Work`、`副号`），一键生成独立沙盒 `~/.antigravity-<id>-home`、256 位随机密钥独立钥匙串、`/Applications` 启动图标并自动固定至 macOS 底部程序坞 (Dock)；未启动的隔离沙盒也支持二次确认安全移除启动器（默认保留历史数据）。
- **⚡ 零额度无损交接助手（0% 额度救急王牌）**：
  - 旧账号彻底限流、发不出任何消息也没关系！选择来源对话（默认自动定位当前活跃窗口最新对话），点一下 **「零额度直出交接包」**；
  - 纯本地离线毫秒级提取最近需求脉络、最新进度摘要、改动过的文件列表与 `git` 工作区状态，自动写入 `~/.antigravity-hub/handovers/` 快照并复制可直接发给新窗口 B 的接棒提示词，切新号 `Cmd + V` 秒级无缝续跑。
- **🧭 智能 OAuth 回调路由**：双信号无弹窗精准识别发起登录的隔离窗口，浏览器授权点「打开 Antigravity」不再误跳主号；面板内置三态检测与 **「一键激活 / 暂停路由」**，官方更新重置协议后点一下即可秒恢复。
- **⚡ 多开协作增强（默认关闭）**：开启后在多开运行时显示每个后台窗口的实时干活状态（`⚡ 活跃生成中` / `✓ Xm前完成` / `空闲`）与最高余量账号的 `推荐主力` 标签。
- **🔄 Skills 与 MCP 跨沙盒安全同步**：手动按需一键同步主号 Skills（软链接，一次更新全号生效）或 `mcp_config.json`（先自动 `.bak` 备份旧配置），**绝不触碰任何登录凭据与钥匙串**。

---

## 1 分钟快速安装

> 前置要求：**macOS 14.0+**、已安装官方 `Antigravity.app` 与 Xcode Command Line Tools（系统自带或执行 `xcode-select --install`）。

### 方式一：终端一键安装（推荐）

```bash
git clone https://github.com/Xkongai/antigravity-hub.git
cd antigravity-hub

# 1. 安装核心工作台与悬浮监控条（单号即刻可用）
bash scripts/install-hub.sh
open -a "Antigravity Hub"

# 2.（按需可选）如果你需要双开 / 三开 / N 开多账号隔离，也可直接在 Hub 面板内可视化一键创建：
bash scripts/install-instance.sh --id pro2 --name "Antigravity Pro 2"

# 3.（多开推荐）安装智能 OAuth 回调路由：
bash scripts/install-router.sh
```

### 方式二：安装为 Antigravity Agent Skill（交互式向导）

仓库内已按需拆分好 **2 个独立 Skill**，复制到 `~/.gemini/config/skills/` 即可在 Antigravity 里通过自然语言随时调用：

- **主力全能 Skill（工作台 + 悬浮框 + 按需多开引导）**：`skills/antigravity-hub/SKILL.md`
- **纯多开轻量 Skill（仅双开/三开隔离 + OAuth 路由）**：`skills/antigravity-multi-instance/SKILL.md`

```bash
mkdir -p ~/.gemini/config/skills
cp -R skills/antigravity-hub ~/.gemini/config/skills/
# 如只需纯多开轻量版，可单独复制：
# cp -R skills/antigravity-multi-instance ~/.gemini/config/skills/
```

### 干净卸载

```bash
bash scripts/uninstall-hub.sh                                       # 卸载工作台与开机自启
bash scripts/uninstall-router.sh                                    # 卸载回调路由并恢复官方默认协议
bash scripts/uninstall-instance.sh --id pro2 --name "Antigravity Pro 2"  # 移除多开启动器（加 --purge 同步清理数据）
```

---

## 安全与隐私承诺

1. **100% 纯本地运行、零网络遥测**：除调用官方本地 `agy` CLI 同步你自己的额度外，本工具不连接任何第三方服务器，不收集、不上传任何账号邮箱、对话内容或 Token 记录。
2. **绝不篡改官方应用本体**：不修改 `/Applications/Antigravity.app` 内部任何二进制或资源文件，官方自动更新无冲突、不破坏 macOS 代码签名。
3. **256 位随机密钥沙盒隔离**：每个多开实例动态生成专属随机密码（`chmod 600`）与独立钥匙串，绝不覆盖宿主机默认钥匙串。
4. **完全开源透明**：所有 SwiftUI 源码与 Shell 脚本均在本仓库明文公开，欢迎随时审计。

---

## 路线图与常见问题 (FAQ)

- **Q：Windows 可以用吗？**  
  A：当前 V1.0 为 **macOS 原生 SwiftUI 版**；**Windows 跨平台版已列入 V1.5 重点开发路线图**，欢迎在 Issues 留言反馈需求！
- **Q：需要手动在终端「激活 CLI」或敲命令吗？**  
  A：**完全不需要！** Hub 通过官方 `agy --print "/usage" --output-format json` 非交互接口直接同步（0 Token 消耗），只要你的 Antigravity 客户端（含任意第 2 / 第 3 个新建隔离沙盒）已登录 Google 账号，安装打开 Hub 即全自动读取 5h / 周剩余额度与精准刷新倒计时，全程免打开终端、免英文交互。
- **Q：项目包含 Antigravity Desktop 界面汉化补丁吗？**  
  A：出于安全与稳定性考虑，本项目坚持**100% 零侵入、绝不篡改 `/Applications/Antigravity.app` 内部签名文件**（拆包替换 `app.asar` 会破坏 macOS 代码签名且每次官方更新均会被覆盖，存在闪退与掉登录风险）。Antigravity Desktop 当前官方原生界面以英文为主，建议通过官方文档支持的全局规则（Rules）固定 AI 全程使用简体中文回复与思考；如需桌面界面汉化，请自行评估并谨慎选用社区独立的汉化方案。

---

## 作者与支持（请喝杯奶茶）

<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="./assets/brand-logo-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="./assets/brand-logo-light.png">
  <img alt="小孔的AI奇异点" src="./assets/brand-logo-light.png" height="34">
</picture>

由 **小孔的AI奇异点**（抖音同名）开源打造。  
如果 **Antigravity Hub** 帮你省下了大量算力与折腾时间，欢迎点一颗免费的 **⭐ Star**，或者通过 **爱发电** 请我喝一杯奶茶，支持项目持续迭代（含后续 Windows 跨平台版）！

<br>

<a href="https://afdian.com/a/XkongAi" target="_blank">
  <img src="./assets/afdian-sponsor-card.png" alt="爱发电赞赏 - 小孔的AI奇异点" width="760" />
</a>

<br><br>

[![前往爱发电主页赞赏](https://img.shields.io/badge/🧋_前往爱发电请小孔喝杯奶茶-afdian.com%2Fa%2FXkongAi-946CE6?style=for-the-badge)](https://afdian.com/a/XkongAi)

<sub>* 爱发电仅单次支付，无自动续费功能，支持微信与支付宝 · MIT License · 本项目为社区开源效率工具，与 Google 官方无隶属关系。*</sub>

</div>
