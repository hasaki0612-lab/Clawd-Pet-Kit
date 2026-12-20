# Clawd Pet Kit

<p align="center">
  <img src="docs/preview.gif" width="168" alt="Clawd 掏出笔记本敲键盘演示" />
</p>

<p align="center">
  把 Claude Code 里的 <b>Clawd</b> 带到三个平台当桌宠：来活就掏出迷你笔记本敲键盘，干完收起来蹦一下。<br/>
  <a href="#怎么装">怎么装</a> · <a href="#仓库里的-4-个包">4 个安装包</a> · <a href="docs/INSTALL.md">手动安装说明</a> · <a href="#english">English</a>
</p>

## 怎么装

把这个仓库链接丢给任意平台的 Agent，直接说一句：

```text
按这个仓库里的 install-clawd-pet Skill 帮我装 Clawd。
自动识别我当前平台，用 packs/ 里对应的包走官方或已验证入口装好，最后确认已加载。
```

仓库里已经自带全部 4 个安装包和完整的安装 Skill，不需要自己翻找或折腾命令行；如果平台规定必须你自己点一下（比如手动上传或点审批），Agent 也只会留那一步明确告诉你点哪里。

## 仓库里的 4 个包（`packs/`）

- **ChatGPT Work / Dot** → [`packs/clawd-chatgpt-dot-v2.zip`](packs/clawd-chatgpt-dot-v2.zip)
  标准 `v2` 图集（`1536×2288`），干活时稳稳敲键盘，不会鬼畜循环。
- **Google Antigravity**（非 Google 原生领养，提供两套社区方案）：
  - **独立极简插件（推荐）** → [`packs/clawd-antigravity-standalone-plugin.zip`](packs/clawd-antigravity-standalone-plugin.zip)
    默认踩在输入框上边缘活动，支持「只播一次掏笔记本 → 敲键盘 → 收起笔记本」、悬停挥手、点击小跳、贴边探头、可切回任务栏，`Win + Alt + C` 一键显隐。
  - **Wlaeg v3 资源包** → [`packs/clawd-antigravity-wlaeg-v3.zip`](packs/clawd-antigravity-wlaeg-v3.zip)
    如果你已经装了社区的 `Wlaeg/antigravity-pet`，直接导入这个资源包就行。
- **DeepSeek Harness** → [`packs/clawd-deepseek-harness-plugin.zip`](packs/clawd-deepseek-harness-plugin.zip)
  标准 Cordis 应用内插件，踩在输入框上边缘小巧走动、干活掏笔记本，插件管理器里随时开关或卸载。

> 想自己改代码或换皮，源码都在 `templates/`，零依赖打包脚本在 `.agents/skills/install-clawd-pet/scripts/pack.py`。代码与脚本按 MIT-0 开源；`Clawd` 角色形象归 Anthropic 所有，本项目为非官方开源粉丝桌宠。

---

## English

Bring Claude Code's **Clawd** to three platforms as a compact desktop companion—pulls out a mini laptop when your agent works, types steadily, and tucks it away when done.

**One-line install:** send this repo URL to your Agent and say:

```text
Follow install-clawd-pet in this repo to install Clawd for my current platform using the matching ZIP in packs/, and confirm it loaded.
```

Included in `packs/`:
- `clawd-chatgpt-dot-v2.zip` — ChatGPT Work / Dot `v2` (`1536×2288`) atlas with a steady typing loop.
- `clawd-antigravity-standalone-plugin.zip` — Google Antigravity minimal hook plugin (perches along the input-box top rim, one-shot pull-out/stow laptop).
- `clawd-antigravity-wlaeg-v3.zip` — Resource pack for third-party `Wlaeg/antigravity-pet` (not Google-native).
- `clawd-deepseek-harness-plugin.zip` — DeepSeek Harness Cordis in-app plugin perched along the Composer top rim, cleanly toggleable and uninstallable from Plugin Manager.

See [docs/INSTALL.md](docs/INSTALL.md) for manual steps. Source code & scripts are MIT-0; Clawd character design belongs to Anthropic (unofficial open-source fan project).
