# 手动安装与卸载说明 / Manual Install & Uninstall

四个现成安装包（v2.0）都直接放在仓库的 `packs/` 目录下。

---

## 1. ChatGPT Work / Dot

- **安装包**：`packs/clawd-chatgpt-dot-v2.zip`（解压后取 `clawd/atlas.png`，`1536×2288` 透明 PNG，`Row 7` 稳态敲键盘、`Row 8` 独立查看态）。
- **安装**：在支持 Pets 能力的 ChatGPT Work 会话里上传 `clawd/atlas.png`，按提示校验导入为自定义 Pet。不要把 Antigravity 的 `pet.json` 传给 Dot。

---

## 2. Google Antigravity

Google Antigravity 目前没有官方原生宠物导入入口，仓库提供两套社区方案：

### 方案 A（推荐）：独立极简 Clawd 插件 v2.0（`packs/clawd-antigravity-standalone-plugin.zip`）
- 默认通过系统只读窗口坐标跟踪 Antigravity 主窗口（零注入），启动时**驾云入场**（原创像素补间）落到**输入框右上角**，只在输入框左右两边缘内散步并自动归位；Antigravity 最小化时自动落回任务栏。
- 支持「只播一次掏笔记本 → 敲键盘＋偶发眨眼 → 收起笔记本 → 开心跳 `^ ^`」、多会话并发 3 球杂耍、0.3 秒衔接清理上下文（小扫把/耳机）、待机耳机摇摆、不吸铁石的自然拖拽抛投物理（短距小跳、高空降落伞、低/侧双喷气背包、护目镜翅膀，干活被拖落地 0.7 秒自动续干）、扒边探头、淡色像素状态栏与全屏避让。
- **校准输入框高度**：默认拖拽用来和 Clawd 玩抛投；如需校准你的 Antigravity 输入框上沿高度，按住 `Shift` 拖拽松手即可记住高度，或在右键菜单里点 **Anchor Position → Nudge Input Rim ±4px**。
- **Windows 安装（PowerShell）**：
  ```powershell
  Expand-Archive packs/clawd-antigravity-standalone-plugin.zip "$env:USERPROFILE\.gemini\config\plugins\clawd-pet" -Force
  cd "$env:USERPROFILE\.gemini\config\plugins\clawd-pet"
  powershell -ExecutionPolicy Bypass -File .\build.ps1 -Launch
  ```
- **macOS 安装**：
  ```bash
  unzip -o packs/clawd-antigravity-standalone-plugin.zip -d ~/.gemini/config/plugins/clawd-pet
  cd ~/.gemini/config/plugins/clawd-pet && chmod +x build.sh && ./build.sh --launch
  ```
- **验证**：访问 `http://127.0.0.1:47831/health` 返回 `{"ok":true,"pet":"clawd","version":"2.1.0",...}`；显隐快捷键 `Win + Alt + C`（Windows）/ `⌥ + ⌘ + C`（macOS）。
- **卸载**：右键 Clawd → **Quit Clawd**，删除 `~/.gemini/config/plugins/clawd-pet` 即可。

### 方案 B：Wlaeg 社区宠物资源包（`packs/clawd-antigravity-wlaeg-v3.zip`）
- 适用于已安装第三方 [Wlaeg/antigravity-pet](https://github.com/Wlaeg/antigravity-pet) 的用户。
- **导入**：打开 Wlaeg 的 **Desktop Pet Settings → Import .zip** 选择 `packs/clawd-antigravity-wlaeg-v3.zip`（会自动启用）；或解压 `clawd/` 到 `%USERPROFILE%\.antigravity-pet\pets\clawd\`（Windows）/ `~/.antigravity-pet/pets/clawd/`（macOS）后点 **Reload**（或 `POST http://127.0.0.1:47821/reload`）。
- 注：受 Wlaeg 上游状态机限制，此包循环播放第 7 行敲键盘，无一次性掏/收电脑过场及扩展互动。

---

## 3. DeepSeek Harness

- **安装包**：`packs/clawd-deepseek-harness-plugin.zip`（标准 Cordis 应用内插件 `@local/clawd-pet` v2.0.4，兼容 DSH `0.3.0-rc.4+` 的 `exports["./client"]` 与 `useSessionStatus` 协议）。
- **效果**：默认挂在官方 `conversation.input.overlay`（直接贴合输入框卡片上边缘，严格限制在输入框左右边缘内、常驻右上角，零多余垂直留白），启动驾云入场一次，监听公开标准钩子（`useSessions` / `useSession` / `useSessionStatus` / `useSessionPendingInteraction` / `useTrajectory`）自动驱动一次性掏/收笔记本、权限审批卡片无缝接管蹲守、多对话并发三球杂耍、实时清理上下文小扫把/耳机（可在 `cordis.patch.yml` 里设 `compactStyle: broom` 或 `headphones`，或将 `placement` 切换为 `shell-overlay`）、待机耳机摇摆、右键扒边探头、自然拖拽抛投物理与淡色 8-bit 像素状态栏。纯应用内 UI，零 DOM 注入、零抓日志。
- **安装**：解压 ZIP 到本地目录（例如 `./.local-plugins/clawd-pet`），让 Agent 调 `plugin_manager` `install_bundle` 安装该绝对路径，或在 DeepSeek Harness 里打开 **Plugins → Add plugin** 选这个目录。
- **停用 / 卸载**：直接在 **Plugins** 页面开关或移除，Cordis 会自动清理全部槽位、监听与计时器。

---

## 4. 用自己的图集重新打包（可选）

仓库里的 `pack.py` 只需 Python 3.8+（**无需 Pillow 等任何第三方依赖**），喂给它任意一张 `1536×2288` 透明 PNG 即可重新打包：

```bash
python .agents/skills/install-clawd-pet/scripts/pack.py \
  --atlas /path/to/your-v2-atlas.png \
  --out ./build/my-pet \
  --id my-pet \
  --name "My Pet" \
  --accent '#D87656'
```
