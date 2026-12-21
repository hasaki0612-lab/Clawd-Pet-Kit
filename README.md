# Clawd Pet Kit

<p align="center">
  <img src="docs/preview.gif" width="156" alt="Clawd 掏笔记本敲键盘" />
  &nbsp;&nbsp;&nbsp;
  <img src="docs/preview-actions.gif" width="156" alt="Clawd v2.0 驾云入场、杂耍、耳机扫把与花式归位" />
</p>

<p align="center">
  把 Claude Code 里的 <b>Clawd</b> 带到三个平台当桌宠——平时乖乖蹲在输入框右上角，偶尔晃一圈再自己走回来，来活就掏迷你笔记本敲键盘，同时开两个任务还会丢三球杂耍。<br/>
  <a href="#怎么装">怎么装</a> · <a href="#v20-新玩法">v2.0 新玩法</a> · <a href="#仓库里的-4-个包">4 个安装包</a> · <a href="docs/INSTALL.md">手动安装</a> · <a href="#english">English</a>
</p>

## 怎么装

把这个仓库链接丢给任意平台的 Agent，直接说一句：

```text
按这个仓库里的 install-clawd-pet Skill 帮我装 Clawd。
自动识别我当前平台，用 packs/ 里对应的包走官方或已验证入口装好，最后确认已加载。
```

全部 4 个现成安装包和安装 Skill 都已经在仓库里备齐了；如果平台要求你自己点一下（比如手动上传或点确认），Agent 也只会留那一步告诉你点哪里。

## v2.0 新玩法（DeepSeek Harness & Antigravity 独立版）

- **乖乖蹲右上角＋驾云入场**：启动时踩着小云朵飘到输入框右上角（驾云入场为原创像素补间），平时只在输入框左右边缘内散步，逛完自己慢慢走回右上角。
- **拖拽不会吸铁石瞬移**：短距离松手是自然小跳归位；往高处或远处一甩，先自由落体再视高度开**降落伞**（落地收伞欢呼）、**双喷气背包**（带平行点状灰烟与落地脱包）或**护目镜小翅膀**滑回来；干活时被拖走，落地 0.7 秒会自动接着干。
- **多任务杂耍 & 清理上下文**：后台只有 1 个任务时稳稳敲键盘，2 个及以上任务并行会先收电脑、停 0.3 秒开始三球杂耍；清理/压缩上下文时自然掏出小扫把（或耳机），待机偶尔也会自己戴耳机摇摆；右键/中键可看扒边探头。
- **淡色 8-bit 像素状态栏**：正对身体居中、紧贴头顶，开心跳和杂耍时自动避让绝不挡脸。

## 仓库里的 4 个包（`packs/`）

- **ChatGPT Work / Dot** → [`packs/clawd-chatgpt-dot-v2.zip`](packs/clawd-chatgpt-dot-v2.zip)
  标准 `v2` 图集（`1536×2288`），干活稳态敲键盘，不会鬼畜循环。
- **Google Antigravity**（非 Google 原生领养，提供两套社区方案）：
  - **独立极简插件 v2.0（推荐）** → [`packs/clawd-antigravity-standalone-plugin.zip`](packs/clawd-antigravity-standalone-plugin.zip)
    完整支持上面的全部 v2.0 互动、输入框右上角锚定（按住 `Shift` 拖拽或右键菜单可微调高度），`Win + Alt + C` 一键显隐。
  - **Wlaeg v3 资源包** → [`packs/clawd-antigravity-wlaeg-v3.zip`](packs/clawd-antigravity-wlaeg-v3.zip)
    如果你已经装了社区的 `Wlaeg/antigravity-pet`，直接导入这个包就行。
- **DeepSeek Harness** → [`packs/clawd-deepseek-harness-plugin.zip`](packs/clawd-deepseek-harness-plugin.zip)
  标准 Cordis 应用内插件 v2.0，默认挂在输入框上边缘，完整支持全部 v2.0 互动，插件管理器里随时开关或卸载。

> 想自己改源码或换皮，模板都在 `templates/`，零依赖图集打包脚本在 `.agents/skills/install-clawd-pet/scripts/pack.py`。代码与脚本按 MIT-0 开源；`Clawd` 角色形象归 Anthropic 所有，本项目为非官方开源粉丝桌宠。

---

## English

Bring Claude Code's **Clawd** to three platforms—perched neatly at the top-right edge of your input box, pulling out a mini laptop when working, juggling 3 balls across concurrent tasks, sweeping with a mini broom during context compaction, and gliding back with natural Newtonian physics (short hops, parachute, twin jetpack, or aviator-goggle wings) whenever you toss her around.

**One-line install:** send this repo URL to your Agent and say:

```text
Follow install-clawd-pet in this repo to install Clawd for my current platform using the matching ZIP in packs/, and confirm it loaded.
```

Ready-to-install packages in `packs/`:
- `clawd-chatgpt-dot-v2.zip` — ChatGPT Work / Dot `v2` (`1536×2288`) atlas with a steady typing loop.
- `clawd-antigravity-standalone-plugin.zip` — Google Antigravity minimal hook plugin v2.0 (community plugin, not Google-native): cloud-riding entrance (original pixel tween), top-right input-rim roaming, Newtonian drag/release flights, multi-session juggling, broom/headphones cleanup, and aligned pixel status bar.
- `clawd-antigravity-wlaeg-v3.zip` — Resource pack for third-party `Wlaeg/antigravity-pet` (not Google-native).
- `clawd-deepseek-harness-plugin.zip` — DeepSeek Harness Cordis in-app plugin v2.0 perched along the Composer top-right edge, cleanly toggleable and uninstallable from Plugin Manager.

See [docs/INSTALL.md](docs/INSTALL.md) for manual steps. Source code & scripts are MIT-0; Clawd character design belongs to Anthropic (unofficial open-source fan project).
