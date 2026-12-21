---
name: install-clawd-pet
description: Install Clawd desktop pet v2.0 for ChatGPT Work (Dot), Google Antigravity (standalone hook plugin or Wlaeg v3 resource pack), or DeepSeek Harness (Cordis in-app plugin) directly from this repository's packs/ directory, or package a user-supplied 1536x2288 atlas.
---

# Install Clawd Pet

Read [platform installation details](../../../docs/INSTALL.md) before acting. Keep installation direct, verifiable, and honest about platform boundaries.

## Step 1: Select the Right Pack in `packs/`

This repository includes four ready-to-install v2.0 packages under `packs/`:
- `packs/clawd-chatgpt-dot-v2.zip` — ChatGPT Work / Dot (`v2` `1536×2288` atlas, steady typing loop)
- `packs/clawd-antigravity-standalone-plugin.zip` — Google Antigravity standalone minimal hook plugin v2.0 (default for Antigravity; cloud entrance, top-right input-rim roaming, Newtonian drag flights, multi-session 3-ball juggling, 0.3s broom/headphones compaction, aligned pixel status bar)
- `packs/clawd-antigravity-wlaeg-v3.zip` — Google Antigravity resource pack for third-party `Wlaeg/antigravity-pet`
- `packs/clawd-deepseek-harness-plugin.zip` — DeepSeek Harness Cordis in-app plugin v2.0 (`@local/clawd-pet`, strictly within Composer top edge, top-right home, cloud entrance, Newtonian drag flights, multi-session juggling, broom/headphones cleanup, pixel status bar)

If the user supplied their own custom transparent `1536×2288` (`8×11`) PNG instead of Clawd, run zero-dependency `python .agents/skills/install-clawd-pet/scripts/pack.py --help` (Python 3.8+ stdlib only, no Pillow needed) to build fresh platform packs.

## Step 2: Detect Active Platform & Install

1. **ChatGPT Work / Dot** (host exposes Pets capability or user asks for ChatGPT Work / Dot):
   - Extract `clawd/atlas.png` from `packs/clawd-chatgpt-dot-v2.zip`. Never pass Antigravity's `pet.json` to Dot.
   - Use the host's Pets capability to validate and import `atlas.png`. Do not replace the user's active pet without asking.
   - If the current session lacks Pets upload capability, return the path to `atlas.png` and leave one clear manual step: upload it in a Pets-enabled ChatGPT Work session.

2. **Google Antigravity** (detected by `~/.gemini/config/plugins`, Antigravity App/CLI, or user request):
   - Never call either option "Google native pet adoption".
   - **Default — Standalone Minimal Clawd Plugin v2.0 (`packs/clawd-antigravity-standalone-plugin.zip`)**:
     - Extract to `%USERPROFILE%\.gemini\config\plugins\clawd-pet` (Windows) or `~/.gemini/config/plugins/clawd-pet` (macOS).
     - Build and launch once:
       - Windows PowerShell: `cd "$env:USERPROFILE\.gemini\config\plugins\clawd-pet"; .\build.ps1 -Launch`
       - macOS: `cd ~/.gemini/config/plugins/clawd-pet && chmod +x build.sh && ./build.sh --launch`
     - Verify `GET http://127.0.0.1:47831/health` returns HTTP 200 with `"pet":"clawd"` and `"version":"2.0.1"`. Provide `[Clawd Desktop Pet](customization://clawd-pet)` (never `plugin://`) so the user can view or toggle the plugin in Customizations, and remind them of `Win + Alt + C` (Windows) / `⌥ + ⌘ + C` (macOS) plus `Shift + Drag` (or right-click **Anchor Position → Nudge ±4px**) to calibrate the input-rim position while normal drags play the throw/glide physics.
   - **Alternative — Wlaeg v3 Resource Pack (`packs/clawd-antigravity-wlaeg-v3.zip`)** (use when the user already runs Wlaeg or explicitly asks for Wlaeg):
     - If `%USERPROFILE%\.antigravity-pet\pets` or `~/.antigravity-pet/pets` exists, extract `clawd/` there and call `POST http://127.0.0.1:47821/reload`, or tell the user the single manual click: choose `packs/clawd-antigravity-wlaeg-v3.zip` in Wlaeg **Desktop Pet Settings → Import .zip**.

3. **DeepSeek Harness** (detected by `DSH_PROFILE` / `DSH_PROFILE_DIR`, `plugin_manager` tool, or user request):
   - Extract `packs/clawd-deepseek-harness-plugin.zip` into a clean workspace directory (e.g., `<workspace>/.local-plugins/clawd-pet`). Never hand-edit `$DSH_HOME` profile files.
   - If `plugin_manager` tool is available, call `plugin_manager` with `action: "install_bundle"` and `target: "<absolute path to extracted clawd-pet folder>"`, then verify `application` / `warnings` (and `cordis_inspect` when available).
   - If `plugin_manager` is unavailable, leave one clear manual step: open **Plugins → Add plugin** in DeepSeek Harness and pick that extracted folder.

## Step 3: Verify & Report

Report in plain language:
- Which platform and ZIP from `packs/` were installed,
- What verification check passed (`health` endpoint, `install_bundle` response, or archive check),
- Any single manual click left for the user (if required by the host).
