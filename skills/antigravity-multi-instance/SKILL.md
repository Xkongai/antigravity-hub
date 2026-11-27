---
name: antigravity-multi-instance
description: 轻量级 Google Antigravity macOS 独立多开沙盒隔离与智能 OAuth 回调路由 Skill（出品：小孔的AI奇异点 / github.com/Xkongai/antigravity-hub）。当用户只需要纯粹的双开/三开/N 开 Antigravity 隔离客户端与修复浏览器授权回调跳回主客户端的问题、不需要安装桌面悬浮监控工作台时使用。
---

# Antigravity Multi-Instance — 轻量级纯多开隔离与 OAuth 回调路由

> 出品：**小孔的AI奇异点**（抖音同名） · 开源仓库：`https://github.com/Xkongai/antigravity-hub`  
> 如需完整的官方实时额度监控、悬浮横幅、本月 AI 算力战报与零额度交接助手，请改用同仓库主 Skill `skills/antigravity-hub/SKILL.md`。

---

## 核心特性

1. **无限 N 账号物理级沙盒隔离**：每个实例独立目录 `~/.antigravity-<slug>-home`，仅软链接 `Desktop / Documents / Downloads`；
2. **256 位随机动态钥匙串**：每个沙盒自动生成 `openssl rand -hex 32` 独立密钥（`chmod 600`）与独立 `login.keychain-db`（关闭自动锁定，**绝不篡改宿主机默认钥匙串**），杜绝串号与频繁弹窗；
3. **原生程序坞 (Dock) 图标**：自动生成 `/Applications/<自定义名称>.app` 并固定到 macOS 程序坞（支持 `--no-dock` 跳过）；
4. **智能 OAuth 回调路由**：修复多开窗口在浏览器授权成功后点击「打开 Antigravity」总是错误跳回主客户端的痛点，零弹窗精准路由回发起登录的对应窗口。

---

## 使用步骤

### 1. 创建隔离多开客户端
根据用户想创建的账号数量与自定义名称执行（`--id` 需为小写字母/数字/连字符，`--name` 支持任意中英文名称）：

```bash
# 示例：创建第 2 个客户端
bash "<REPO_DIR>/scripts/install-instance.sh" --id pro2 --name "Antigravity Pro 2"

# 示例：创建第 3 个客户端
bash "<REPO_DIR>/scripts/install-instance.sh" --id ultra --name "Antigravity Ultra"

# 如不想自动添加到程序坞 (Dock)，追加 --no-dock
bash "<REPO_DIR>/scripts/install-instance.sh" --id work --name "Antigravity Work" --no-dock
```

### 2. 安装智能 OAuth 回调路由（强烈推荐）
```bash
bash "<REPO_DIR>/scripts/install-router.sh"
```
验证路由状态：
```bash
"/Applications/Antigravity Router.app/Contents/MacOS/AntigravityRouter" --status
```

### 3. 安全卸载
```bash
# 移除智能路由并恢复官方默认 antigravity:// 协议
bash "<REPO_DIR>/scripts/uninstall-router.sh"

# 移除某个多开启动器（默认保留 ~/.antigravity-<id>-home 数据；加 --purge 则彻底删除数据）
bash "<REPO_DIR>/scripts/uninstall-instance.sh" --id pro2 --name "Antigravity Pro 2"
```
