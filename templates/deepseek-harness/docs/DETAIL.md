# Clawd In-App Pet (`@local/clawd-pet`)

Compact in-app coding companion built as a standard Cordis Web plugin for DeepSeek Harness.

## Behavior

- **Default placement (`conversation.input.dock`)**: walks calmly along the top edge of the Composer card at compact `2×` pixel scale (`72×64 px`), click-through container with pointer events enabled only on the sprite itself.
- **Alternative placement (`shell.overlay`)**: configurable in `cordis.patch.yml` (`placement: shell-overlay`), anchored cleanly to the bottom edge (`bottom: 8px`) so it never clips off-screen.
- **State mapping (`useSessionStatus`)**:
  - `running`: stops walking, plays one-shot pull-out laptop, loops steady typing with occasional blink.
  - `pendingInteraction`: stows laptop and enters waiting posture.
  - `completionUnread`: stows laptop and celebrates with a happy jump.
  - `completionFailed`: stows laptop and shows error posture.
- **Interactions**: hover to wave, click to jump, double-click for happy jump, drag horizontally along the rim, idle cursor gaze tracking with anti-flicker hysteresis, calm snooze & stretch wake-up.
- **Clean lifecycle**: disabling or uninstalling in **Plugins** automatically disposes all slot registrations, animation frames, and event listeners.
