# Clawd Desktop Companion (`@local/clawd-pet` v2.0.4)

Official-style pixel-art **Clawd** companion inside DeepSeek Harness (`conversation.input.overlay`, anchored directly to the Composer input card's flat top border and strictly within its left/right edges, defaulting to the top-right corner).

- **Startup Cloud Entrance** (original pixel tween) plays once on app launch and lands softly on the top-right rim of the input box (persisted across session switches).
- **Natural Drag & Release Physics**: short-distance parabolic hop return, or brief freefall into striped parachute (with collapsed canopy on landing), twin jetpack (parallel dotted smoke trails + air-brake + thruster drop-off), or aviator-goggles wing-flapping glide. Active work/waiting/error resumes ~0.7s after landing.
- **Live Session & Multi-Session Sync**: driven by DSH's public standard slot hooks (`useSessions`, `useSession`, `useSessionStatus`, `useSessionPendingInteraction`, `useTrajectory`). 1 running session (even in background) keeps Clawd typing on her mini laptop; 2+ concurrent sessions smoothly stow the laptop (0.3s) and switch to 3-ball juggling. Compatible with DSH 0.1.x and 0.3.0-rc.4+.
- **Context Compaction & Idle Chill**: detects live compaction requests and smoothly transitions (0.3s) into broom sweep (or headphones), idle headphones groove with music notes, right-click input-rim peek-a-boo, and an aligned soft-pastel 8-bit pixel status bar.
- **100% Reversible Cordis Plugin**: `inject: ['slots']` only; disable or uninstall cleanly in Plugin Manager with zero DOM or timer leaks.
