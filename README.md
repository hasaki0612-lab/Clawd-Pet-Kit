# Clawd Pet Kit

<p align="center">
  <img src="docs/preview.gif" width="156" alt="Clawd 敲键盘" />
  &nbsp;&nbsp;&nbsp;
  <img src="docs/preview-actions.gif" width="156" alt="Clawd 互动预览" />
</p>

<p align="center">
  把 Claude Code 里的像素小宠物 <b>Clawd</b> 带到三个平台，守在输入框右上角陪你写代码！<br/>
  <a href="#怎么装">怎么装</a> · <a href="#她能干什么">她能干什么</a> · <a href="#仓库里的-4-个包">4 个安装包</a> · <a href="docs/INSTALL.md">手动安装</a> · <a href="#english">English</a>
</p>

## 怎么装

把本仓库链接发给任意平台的 Agent，直接说一句：

```text
按这个仓库里的 install-clawd-pet Skill 帮我装 Clawd，自动识别我的平台并确认已加载。
```

全部 4 个安装包和安装 Skill 都在仓库里备齐了；如果平台要求手动点一下（比如上传图片或点确认），Agent 也只会留那一步告诉你点哪里。

## 她能干什么

- **贴合输入框陪伴**：打开客户端时踩着小云朵落到输入框右上角，平时偶尔在输入框边缘溜达一会儿，逛完自己走回原位，不挡视线也不抢焦点。
- **跟着任务实时变身**：
  - 处理任务时掏出迷你笔记本认真敲键盘，完成后收起电脑开心蹦跳
  - 同时跑多个会话时会切换成**三球杂耍**
  - 清理 / 压缩上下文时会拿出**小扫把**（或耳机）打扫
  - 待机发呆时还会轮流上演小彩蛋：**原地堆雪人**、**拆圣诞礼盒蹦出迷你小 Clawd**、**空中翻电脑写代码**、戴耳机听歌摇摆或举小哑铃
  - 等待权限审批、提问或报错时，头顶会亮起像素风小状态条提醒你
- **趣味桌面互动**：支持悬停打招呼、点击小跳、右键扒边探头；把她拖起来松手，还会根据高度和距离触发小跳、降落伞、喷气背包或小翅膀飞回原位。

## 仓库里的 4 个包（`packs/`）

- **DeepSeek Harness** → [`packs/clawd-deepseek-harness-plugin.zip`](packs/clawd-deepseek-harness-plugin.zip)
  标准 Cordis 应用内插件，支持上述全部互动，插件管理器里随时开关或卸载。
- **Google Antigravity**（非官方原生领养，提供两套社区方案）：
  - **独立轻量插件（推荐）** → [`packs/clawd-antigravity-standalone-plugin.zip`](packs/clawd-antigravity-standalone-plugin.zip)
    支持 Windows / macOS，包含完整互动与输入框右上角锚定（`Win + Alt + C` / `⌥ + ⌘ + C` 一键显隐）。
  - **Wlaeg v3 资源包** → [`packs/clawd-antigravity-wlaeg-v3.zip`](packs/clawd-antigravity-wlaeg-v3.zip)
    如果你已经装了社区的 `Wlaeg/antigravity-pet`，直接导入这个外观包即可。
- **ChatGPT Work / Dot** → [`packs/clawd-chatgpt-dot-v2.zip`](packs/clawd-chatgpt-dot-v2.zip)
  标准 `v2` 图集包（`1536×2288`），导入即用。

> 想自己改源码或换皮，模板都在 `templates/`，零依赖图集打包脚本在 `.agents/skills/install-clawd-pet/scripts/pack.py`。代码与脚本按 MIT-0 开源；`Clawd` 角色形象归 Anthropic 所有，本项目为非官方开源粉丝桌宠。

---

## English

Bring Claude Code's pixel mascot **Clawd** to **DeepSeek Harness**, **Google Antigravity**, and **ChatGPT Work / Dot**.

Clawd perches neatly along the top-right edge of your input box, opens her mini laptop while tasks run, juggles three balls across concurrent sessions, sweeps during context compaction, plays playful idle animations (building a snowman in place, unwrapping a Christmas mini-Clawd gift, flipping her laptop to code, grooving with headphones), and returns with hops, parachute, jetpack, or wings whenever you drag her around.

**Quick install:** share this repository URL with your Agent and ask:

```text
Follow install-clawd-pet in this repo to install Clawd for my current platform and confirm it loaded.
```

Ready-to-install packages in `packs/`:
- `clawd-deepseek-harness-plugin.zip` — DeepSeek Harness Cordis in-app plugin, cleanly toggleable and uninstallable from Plugin Manager.
- `clawd-antigravity-standalone-plugin.zip` — Google Antigravity lightweight standalone plugin (Windows / macOS, community plugin) with full interactions and input-rim anchoring.
- `clawd-antigravity-wlaeg-v3.zip` — Appearance resource pack for third-party `Wlaeg/antigravity-pet`.
- `clawd-chatgpt-dot-v2.zip` — ChatGPT Work / Dot `v2` (`1536×2288`) atlas pack.

See [docs/INSTALL.md](docs/INSTALL.md) for manual installation steps. Source code & scripts are released under MIT-0; Clawd character design belongs to Anthropic (unofficial fan project).
