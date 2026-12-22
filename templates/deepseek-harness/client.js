// SPDX-License-Identifier: MIT-0
// Official DeepSeek Harness Client Plugin (@local/clawd-pet v2.1.0).
// Architecture (zero-jitter, zero-clobber):
// - Registers a 0-height invisible anchor marker inside `conversation.input.overlay` (`.overlayAnchor`
//   at top=0 of `[data-composer-card]`), so Clawd NEVER adds children, height, overflow, or scrollbars
//   inside `.scrollBody` / `.composerSeat` (eliminating scroll/ResizeObserver feedback loops completely).
// - Mounts the visual actor, pixel status bar, hitbox, and particle canvas in a single click-through
//   `position: fixed` overlay on `document.body`, positioned purely via GPU `translate3d(x, y, 0)` and
//   controlled imperatively — immune to React re-render style overwrites and sticky-compositor clipping.
// - Uses Pointer Events with `setPointerCapture` + `pointercancel` / `lostpointercapture` / `blur` guards
//   for rock-solid 1:1 dragging across the entire window without ever dropping or snapping back.
// - Driven strictly by DSH's public standard slot hooks (`useSessions`, `useSession`,
//   `useSessionPendingInteraction`, `useTrajectory`, with legacy `useSessionStatus` fallback);
//   `inject: ['slots']` only, 100% reversible on plugin disable/uninstall.
window.__ModuleLoader__.load({
  id: '@local/clawd-pet',
  factory(require) {
    const React = require('react');
    const h = React.createElement;

    // Replaced by production packager with 48x44 v4 sprite frames, OR by pack.py with a user's 8x11 atlas PNG data URL.
    const SPRITE_DATA = /*__SPRITE_DATA_PLACEHOLDER__*/ null;
    const ATLAS_DATA_URL = /*__ATLAS_DATA_URL_PLACEHOLDER__*/ null;

    const ATLAS_ROW_MAP = {
      idle: [0, 6],
      walk_right: [1, 8],
      walk_left: [2, 8],
      wave: [3, 4],
      jump: [4, 5],
      blocked: [5, 8],
      waiting: [6, 6],
      typing: [7, 6],
      typing_blink: [7, 6],
      enter_laptop: [7, 1],
      exit_laptop: [0, 1],
      ready: [8, 6],
      lurk: [0, 1],
      snooze: [0, 6],
      stretch: [0, 6],
      look16: [9, 16],
    };

    let cachedAtlasImg = null;
    if (ATLAS_DATA_URL && typeof Image !== 'undefined') {
      cachedAtlasImg = new Image();
      cachedAtlasImg.src = ATLAS_DATA_URL;
    }

    const PALETTE = {
      '1': '#D87656',
      '2': '#BE684D',
      '3': '#000000',
      '4': '#8B8B8B',
      '5': '#F5EFE6',
      '6': '#D6D2CA',
      '7': '#52565E',
      '8': '#F59E0B',
      '9': '#FDE047',
      'a': '#A87852',
      'b': '#E6C286',
      'c': '#7EC99E',
      'd': '#ECC46E',
      'e': '#EB9274',
      'f': '#C49C64',
      'g': '#D84A4A',
      'h': '#A63438',
      'i': '#4F9A66',
      'j': '#326E47',
      'k': '#F08CA8',
      'l': '#7CC5E8',
      'm': '#CAD4E0',
      'n': '#F6FAFF',
      'o': '#A6B8CE',
      'p': '#F28438',
    };

    const SPINNER = ['\u00B7', '\u2722', '\u2733', '\u2736', '\u273B', '\u273D', '\u273B', '\u2736', '\u2733', '\u2722'];
    const VERBS = ['Thinking\u2026', 'Cogitating\u2026', 'Clauding\u2026', 'Baking\u2026', 'Mulling\u2026', 'Pondering\u2026'];
    const READY_LIFT = [0, 8, 9, 8, 0, 0];
    const JUMP_LIFT = [0, 8, 9, 4, 0];

    const GRID_W = (SPRITE_DATA && SPRITE_DATA.w) ? SPRITE_DATA.w : 48;
    const GRID_H = (SPRITE_DATA && SPRITE_DATA.h) ? SPRITE_DATA.h : 44;
    const CENTER_X = (SPRITE_DATA && SPRITE_DATA.centerX) ? SPRITE_DATA.centerX : 22;
    const HEAD_TOP_Y = (SPRITE_DATA && SPRITE_DATA.headTopY) ? SPRITE_DATA.headTopY : 22;
    const FEET_Y = (SPRITE_DATA && SPRITE_DATA.feetY) ? SPRITE_DATA.feetY : 36;

    function clamp(v, lo, hi) { return Math.max(lo, Math.min(hi, v)); }

    function calcThrowVelocity(samples, now) {
      const recent = samples.filter((s) => now - s.t <= 85);
      if (recent.length < 2) return { vx: 0, vy: 0 };
      const a = recent[0];
      const b = recent[recent.length - 1];
      const dt = (b.t - a.t) / 1000;
      if (dt < 0.008 || (now - b.t) > 65) return { vx: 0, vy: 0 };
      return {
        vx: clamp(((b.x - a.x) / dt) * 0.44, -320, 320),
        vy: clamp(((b.y - a.y) / dt) * 0.44, -340, 260),
      };
    }

    function makeBallisticHop(sx, sy, ex, ey, g) {
      const grav = g || 1180;
      const dx = ex - sx;
      const dy = ey - sy;
      const dist = Math.hypot(dx, dy);
      const dur = clamp(0.32 + dist / 460, 0.32, 0.56);
      const vy0 = (dy - 0.5 * grav * dur * dur) / dur;
      const minPeakY = Math.min(sy, ey) - clamp(26 + dist * 0.14, 26, 56);
      const reqVyUp = -Math.sqrt(Math.max(0, 2 * grav * (sy - minPeakY)));
      if (vy0 > reqVyUp) {
        const tUp = -reqVyUp / grav;
        const tDown = Math.sqrt(Math.max(0.01, (2 * (ey - minPeakY)) / grav));
        const totalT = clamp(tUp + tDown, 0.34, 0.68);
        return { sx, sy, ex, ey, vx: dx / totalT, vy: reqVyUp, g: grav, t: 0, dur: totalT };
      }
      return { sx, sy, ex, ey, vx: dx / dur, vy: vy0, g: grav, t: 0, dur };
    }

    function drawAtlasFrame(ctx, animName, idx, width, height, flipX) {
      if (!cachedAtlasImg || !cachedAtlasImg.complete || !cachedAtlasImg.naturalWidth) return false;
      const spec = ATLAS_ROW_MAP[animName] || ATLAS_ROW_MAP.idle;
      let row = spec[0];
      let col = idx % spec[1];
      if (animName === 'look16') {
        row = col < 8 ? 9 : 10;
        col = col % 8;
      }
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      if (flipX) {
        ctx.translate(width, 0);
        ctx.scale(-1, 1);
      }
      ctx.drawImage(cachedAtlasImg, col * 192, row * 208, 192, 208, 0, 0, width, height);
      ctx.restore();
      return true;
    }

    function drawSpriteFrame(ctx, grid, scale, flipX, animName, idx) {
      if (!grid && ATLAS_DATA_URL) {
        if (drawAtlasFrame(ctx, animName || 'idle', idx || 0, Math.round(GRID_W * scale), Math.round(GRID_H * scale), flipX)) {
          return;
        }
      }
      if (!grid) {
        ctx.fillStyle = '#D87656';
        ctx.fillRect(14 * scale, 22 * scale, 16 * scale, 12 * scale);
        ctx.fillStyle = '#000000';
        ctx.fillRect(17 * scale, 25 * scale, 2 * scale, 2 * scale);
        ctx.fillRect(25 * scale, 25 * scale, 2 * scale, 2 * scale);
        return;
      }
      const rows = grid.length;
      const cols = grid[0].length;
      for (let y = 0; y < rows; y++) {
        const line = grid[y];
        for (let x = 0; x < cols; x++) {
          const ch = line[x];
          if (ch === '.') continue;
          const fill = PALETTE[ch];
          if (!fill) continue;
          ctx.fillStyle = fill;
          const dx = flipX ? (cols - 1 - x) : x;
          ctx.fillRect(dx * scale, y * scale, scale, scale);
        }
      }
    }

    function readLegacySessionStatus(snapshot, sessionId) {
      const out = { runningCount: 0, curRunning: false, pending: false, pendingKind: '', failed: false, completed: false, compacting: false };
      if (!snapshot) return out;
      const records = [];
      if (typeof snapshot.entries === 'function') {
        for (const entry of snapshot.entries()) records.push(entry);
      } else if (typeof snapshot === 'object') {
        for (const key of Object.keys(snapshot)) records.push([key, snapshot[key]]);
      }
      for (let i = 0; i < records.length; i++) {
        const key = records[i][0];
        const rec = records[i][1];
        if (!rec || typeof rec !== 'object') continue;
        if (rec.running) out.runningCount++;
        if (sessionId && String(key) === String(sessionId)) {
          if (rec.running) out.curRunning = true;
          if (rec.compacting || rec.phase === 'compacting' || rec.status === 'compacting') out.compacting = true;
          if (rec.pendingInteraction) {
            out.pending = true;
            const pi = rec.pendingInteraction;
            if (typeof pi === 'object' && pi.kind) out.pendingKind = String(pi.kind);
            else if (typeof pi === 'string') out.pendingKind = pi;
            else out.pendingKind = 'waiting';
          }
          if (rec.completionFailed) out.failed = true;
          if (rec.completionUnread && !rec.completionFailed) out.completed = true;
        }
      }
      return out;
    }

    function isDarkUi() {
      try {
        if (document.documentElement.classList.contains('dark')) return true;
        const themeAttr = document.documentElement.getAttribute('data-theme') || document.body.getAttribute('data-theme') || '';
        if (themeAttr.toLowerCase().indexOf('dark') >= 0) return true;
        const bg = window.getComputedStyle(document.body).backgroundColor || '';
        const m = bg.match(/\d+/g);
        if (m && m.length >= 3) {
          const lum = 0.299 * Number(m[0]) + 0.587 * Number(m[1]) + 0.114 * Number(m[2]);
          return lum < 120;
        }
        return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches;
      } catch (e) {
        return false;
      }
    }

    // Stable anchor style hoisted outside render -> React NEVER mutates or reflows the slot DOM!
    const ANCHOR_OVERLAY_STYLE = {
      position: 'absolute',
      left: 0,
      right: 0,
      top: 0,
      height: '1px',
      opacity: 0,
      pointerEvents: 'none',
    };

    const ANCHOR_DOCK_STYLE = {
      position: 'relative',
      width: 'calc(100% - 2 * var(--dsh-composer-side-clearance, 16px))',
      maxWidth: 'var(--dsh-composer-card-max-width, 740px)',
      margin: '0 auto calc(0px - var(--dsh-composer-stack-gap, 6px))',
      height: '1px',
      opacity: 0,
      pointerEvents: 'none',
    };

    const ANCHOR_SHELL_STYLE = {
      position: 'fixed',
      left: 0,
      right: 0,
      bottom: '8px',
      height: '1px',
      opacity: 0,
      pointerEvents: 'none',
    };

    function createClawdComponent(pluginConfig, shared) {
      const rawPlacement = pluginConfig && pluginConfig.placement ? String(pluginConfig.placement) : 'input-overlay';
      const placement = (rawPlacement === 'shell-overlay')
        ? 'shell-overlay'
        : (rawPlacement === 'composer-dock' ? 'composer-dock' : 'input-overlay');
      const roamEnabled = pluginConfig && typeof pluginConfig.roam === 'boolean' ? pluginConfig.roam : true;
      const showChip = pluginConfig && typeof pluginConfig.showStatusChip === 'boolean' ? pluginConfig.showStatusChip : true;
      const compactProp = (pluginConfig && pluginConfig.compactStyle === 'headphones') ? 'headphones' : 'broom';
      const scale = clamp(Number(pluginConfig && pluginConfig.scale) || 2, 1.5, 3);

      const spriteW = Math.round(GRID_W * scale);
      const spriteH = Math.round(GRID_H * scale);
      const anchorStyle = placement === 'shell-overlay'
        ? ANCHOR_SHELL_STYLE
        : (placement === 'composer-dock' ? ANCHOR_DOCK_STYLE : ANCHOR_OVERLAY_STYLE);

      function computeTrackMetrics(anchorEl) {
        if (!anchorEl) {
          return { visible: false, takeover: false, takeoverKind: '', rect: { left: 0, right: 0, top: 0, bottom: 0, width: 0 }, minX: 0, maxX: 0, homeX: 0, topY: 0 };
        }
        let rect = anchorEl.getBoundingClientRect();
        let vis = rect.width > 60 && rect.top > 20 && rect.top <= window.innerHeight + 24;
        let takeover = false;
        let takeoverKind = '';
        if (vis && anchorEl.parentElement && typeof window.getComputedStyle === 'function') {
          try {
            const cs = window.getComputedStyle(anchorEl.parentElement);
            if (cs.visibility === 'hidden' || cs.display === 'none' || cs.opacity === '0') vis = false;
          } catch (e) {}
        }
        // When DSH elects ApprovalPanel / QuestionComposer / PlanReviewPanel in `conversation.composer`,
        // DSH sets `display: none` on `[data-chain-overlay-fallback="conversation.composer"]` (hiding InputBar).
        // Seamlessly perch Clawd directly on the active takeover card's top rim instead of vanishing!
        if (!vis && placement !== 'shell-overlay') {
          const seat = anchorEl.closest ? anchorEl.closest('[data-composer-seat]') : null;
          if (seat) {
            let card = null;
            const appr = seat.querySelector('[data-approval-key]');
            const plan = !appr ? seat.querySelector('[data-plan-review-key]') : null;
            const ques = (!appr && !plan) ? seat.querySelector('[data-question-key]') : null;
            if (appr) { card = appr.firstElementChild || appr; takeoverKind = 'approval'; }
            else if (plan) { card = plan.firstElementChild || plan; takeoverKind = 'plan-review'; }
            else if (ques) { card = ques.firstElementChild || ques; takeoverKind = 'question'; }
            if (!card) {
              const compSlot = seat.querySelector('[data-slot="conversation.composer"]');
              if (compSlot) {
                for (let i = 0; i < compSlot.children.length; i++) {
                  const ch = compSlot.children[i];
                  if (ch.hasAttribute && ch.hasAttribute('data-chain-overlay-fallback')) continue;
                  const inner = ch.firstElementChild || ch;
                  const cr = inner.getBoundingClientRect();
                  if (cr.width > 120 && cr.height > 24) { card = inner; takeoverKind = 'waiting'; break; }
                }
              }
            }
            if (card) {
              const cr = card.getBoundingClientRect();
              if (cr.width > 60 && cr.top > 20 && cr.top <= window.innerHeight + 24) {
                rect = cr;
                vis = true;
                takeover = true;
              }
            }
          }
        }
        const cornerInset = placement === 'shell-overlay' ? 14 : (takeover ? 22 : 24);
        const minLocalX = Math.round(cornerInset - 14 * scale);
        const maxLocalX = Math.max(minLocalX, Math.round(rect.width - (cornerInset + 2) - 30 * scale));
        const minX = rect.left + minLocalX;
        const maxX = rect.left + maxLocalX;
        const rimY = placement === 'shell-overlay' ? rect.bottom : rect.top;
        const topY = Math.round(rimY - FEET_Y * scale + 1);
        return { visible: vis, takeover, takeoverKind, rect, minX, maxX, homeX: maxX, topY };
      }

      return function ClawdPetView(props) {
        const propSessionId = props && props.sessionId ? String(props.sessionId) : '';
        const useSessionsHook = props && typeof props.useSessions === 'function' ? props.useSessions : null;
        const useSessionHook = props && typeof props.useSession === 'function' ? props.useSession : null;
        const usePendingHook = props && typeof props.useSessionPendingInteraction === 'function' ? props.useSessionPendingInteraction : null;
        const useStatusHook = props && typeof props.useSessionStatus === 'function' ? props.useSessionStatus : null;
        const useTrajectoryHook = props && typeof props.useTrajectory === 'function' ? props.useTrajectory : null;

        const sessionsKey = useSessionsHook ? useSessionsHook((s) => {
          if (!s || !s.byId) return '0||0';
          let running = 0;
          const ids = Array.isArray(s.ids) ? s.ids : Object.keys(s.byId);
          for (let i = 0; i < ids.length; i++) {
            const row = s.byId[ids[i]];
            if (row && row.running) running++;
          }
          const curId = propSessionId || (s.current ? String(s.current) : '');
          const curRow = curId ? s.byId[curId] : null;
          const curCompleted = (curRow && curRow.completed) ? 1 : 0;
          return running + '|' + curId + '|' + curCompleted;
        }) : null;

        const sessParts = sessionsKey ? sessionsKey.split('|') : ['0', propSessionId, '0'];
        const activeSid = propSessionId || sessParts[1] || '';

        const sessionKey = useSessionHook ? useSessionHook((s) => {
          if (!s) return '0|0';
          const run = s.running ? 1 : 0;
          const fail = (s.lastAgentError || s.promptError) ? 1 : 0;
          return run + '|' + fail;
        }) : null;

        // DSH 0.1.6-alpha.1 provides `useSessionPendingInteraction`; DSH 0.3.0-rc.4+ provides `useSessionStatus`.
        const directPendingKind = usePendingHook ? usePendingHook((m) => {
          if (!m || !activeSid) return '';
          let item = null;
          if (typeof m.get === 'function') item = m.get(activeSid);
          else if (typeof m.has === 'function' && m.has(activeSid)) item = { kind: 'waiting' };
          return item ? String(item.kind || 'waiting') : '';
        }) : '';

        const statusKey = useStatusHook ? useStatusHook((snap) => {
          const stSnap = readLegacySessionStatus(snap, activeSid);
          return stSnap.runningCount + '|' + (stSnap.curRunning ? 1 : 0) + '|' + (stSnap.pendingKind || (stSnap.pending ? 'waiting' : '')) + '|' + (stSnap.failed ? 1 : 0) + '|' + (stSnap.completed ? 1 : 0) + '|' + (stSnap.compacting ? 1 : 0);
        }) : null;

        const compactingCurrent = useTrajectoryHook ? useTrajectoryHook((t) => {
          if (!t || !Array.isArray(t.requests)) return false;
          for (let i = t.requests.length - 1; i >= 0; i--) {
            const req = t.requests[i];
            if (req && req.purpose === 'compaction' && req.status === 'running') return true;
          }
          return false;
        }) : false;

        let runningCount = Number(sessParts[0]) || 0;
        let curRunning = false;
        let failed = false;
        let pendingKind = directPendingKind || '';
        let compacting = Boolean(compactingCurrent);
        let completedFlag = sessParts[2] === '1';

        if (sessionKey) {
          const p = sessionKey.split('|');
          curRunning = p[0] === '1';
          failed = p[1] === '1';
          if (curRunning && runningCount === 0) runningCount = 1;
        } else if (useSessionsHook && activeSid) {
          curRunning = runningCount > 0;
        }

        if (statusKey) {
          const sp = statusKey.split('|');
          const stRunCount = Number(sp[0]) || 0;
          if (stRunCount > runningCount) runningCount = stRunCount;
          if (sp[1] === '1') curRunning = true;
          if (!pendingKind && sp[2]) pendingKind = sp[2];
          if (sp[3] === '1') failed = true;
          if (sp[4] === '1') completedFlag = true;
          if (sp[5] === '1') compacting = true;
        }
        const pending = Boolean(pendingKind);

        const anchorRef = React.useRef(null);
        const initialProp = shared.activeProp || 'none';
        const stRef = React.useRef({
          runningCount: runningCount,
          curRunning: curRunning,
          lastSid: activeSid,
          pending: pending,
          hookPending: pending,
          pendingKind: pendingKind || '',
          domTakeover: false,
          failed: failed,
          completed: false,
          completedTimer: null,
          compacting: compacting,
          wantIdleHeadphones: false,
          activeProp: initialProp,
          propBeatTimer: null,
          animPhase: !shared.cloudPlayed ? 'cloud_ride' : (initialProp !== 'none' ? (initialProp === 'laptop' ? 'typing' : initialProp === 'juggle' ? 'juggle' : initialProp === 'broom' ? 'sweep' : 'headphones') : 'idle'),
          nextPhase: 'idle',
          frameIdx: 0,
          forcedJumpFrame: -1,
          typingCycles: 0,
          isSnoozing: false,
          relX: typeof shared.relX === 'number' ? shared.relX : 1.0,
          roamState: shared.roamState || 'home',
          strollTargetRel: 1.0,
          midStopRel: -1,
          midStopMode: '',
          nextBeatSec: 15,
          didFirstBeat: false,
          didStrollShow: false,
          pendingIdleShow: '',
          lastIdleShow: '',
          codingLoops: 0,
          mouseStillSec: 0,
          lastActiveMouseX: -9999,
          lastActiveMouseY: -9999,
          chillTicks: 0,
          curX: 0,
          curY: 0,
          hasPos: false,
          dragging: false,
          dragPointerId: -1,
          dragTilt: 0,
          targetTilt: 0,
          lastDragX: 0,
          dragX: 0,
          dragY: 0,
          dragSamples: [],
          suppressClickUntil: 0,
          flight: null,
          suspendedWork: false,
          resumeTimer: null,
          mouseX: -9999,
          mouseY: -9999,
          lastLookIdx: -1,
          lastLookTs: 0,
          spinIdx: 0,
          verbIdx: 0,
        });

        function hasSprite(name) {
          return Boolean(SPRITE_DATA && SPRITE_DATA.anims && SPRITE_DATA.anims[name] && SPRITE_DATA.anims[name].length);
        }
        function propLoopPhase(p) {
          return p === 'laptop' ? 'typing' : p === 'juggle' ? 'juggle' : p === 'broom' ? 'sweep' : p === 'headphones' ? 'headphones' : 'idle';
        }
        function propEnterPhase(p) {
          return p === 'laptop' ? 'enter_laptop' : p === 'juggle' ? 'enter_juggle' : p === 'broom' ? 'enter_sweep' : p === 'headphones' ? 'enter_headphones' : 'idle';
        }
        function propExitPhase(p) {
          return p === 'laptop' ? 'exit_laptop' : p === 'juggle' ? 'exit_juggle' : p === 'broom' ? 'exit_sweep' : p === 'headphones' ? 'exit_headphones' : 'idle';
        }
        function setActiveProp(st, nextProp) {
          st.activeProp = nextProp;
          shared.activeProp = nextProp;
        }
        function desiredProp(st) {
          if (st.dragging || st.flight || st.suspendedWork) return 'none';
          if (st.compacting && hasSprite('sweep')) return compactProp;
          if (st.pending || st.failed || st.completed || st.isSnoozing) return 'none';
          if (st.runningCount >= 2 && hasSprite('juggle')) return 'juggle';
          if (st.runningCount >= 1) return 'laptop';
          if (st.wantIdleHeadphones && hasSprite('headphones')) return 'headphones';
          return 'none';
        }
        function desiredBarePhase(st) {
          if (st.pending) return 'waiting';
          if (st.failed) return 'blocked';
          if (st.completed) return 'ready';
          if (st.isSnoozing) return 'snooze';
          return 'idle';
        }
        function clearPropBeat(st) {
          if (st.propBeatTimer) { clearTimeout(st.propBeatTimer); st.propBeatTimer = null; }
        }
        function scheduleNextBeat(st, kind) {
          // Inspired by clawd-on-desk (src/idle-activity.js): shorter first beat after idle entry,
          // then calm steady spacing so she feels alive without ever being noisy or distracting!
          if (kind === 'pause') {
            st.nextBeatSec = 10 + Math.random() * 8; // 10-18s peaceful stop away from home
          } else if (kind === 'first' || !st.didFirstBeat) {
            st.nextBeatSec = 12 + Math.random() * 8; // 12-20s first lively beat
          } else {
            st.nextBeatSec = 24 + Math.random() * 18; // 24-42s calm companion cadence
          }
        }
        function cancelIdleShow(st) {
          st.pendingIdleShow = '';
          st.midStopRel = -1;
          st.midStopMode = '';
          st.codingLoops = 0;
          if (st.roamState === 'scoot_left') {
            st.roamState = st.relX >= 0.985 ? 'home' : 'stroll_pause';
          }
        }
        function pickShortStrollTarget(curRel, preferLeft) {
          // Balanced single-walk distance: 13%..40% of input-box width (never crosses edge-to-edge!)
          const dist = 0.13 + Math.random() * 0.27;
          let dir = preferLeft ? -1 : (Math.random() < 0.5 ? -1 : 1);
          if (curRel >= 0.92) dir = -1;
          else if (curRel <= 0.22) dir = 1;
          let tgt = clamp(curRel + dir * dist, 0.10, 0.95);
          if (Math.abs(tgt - curRel) < 0.11) tgt = clamp(curRel - dir * dist, 0.10, 0.95);
          return tgt;
        }
        function startShortWalk(st, targetRel, nextState, allowMidStop) {
          st.strollTargetRel = clamp(targetRel, 0.08, 1.0);
          // Cap any single walk segment strictly to <= 40% of composer width
          if (Math.abs(st.strollTargetRel - st.relX) > 0.40) {
            st.strollTargetRel = clamp(st.relX + Math.sign(st.strollTargetRel - st.relX) * 0.36, 0.08, 1.0);
          }
          st.midStopRel = -1;
          st.midStopMode = '';
          if (allowMidStop && Math.abs(st.strollTargetRel - st.relX) >= 0.15 && Math.random() < 0.35) {
            const frac = 0.42 + Math.random() * 0.20;
            st.midStopRel = st.relX + (st.strollTargetRel - st.relX) * frac;
            // Halfway stop: ~50% play an in-place idle animation, ~50% simply stop & chill quietly!
            st.midStopMode = (!st.didStrollShow && Math.random() < 0.50) ? 'show' : 'rest';
          }
          st.roamState = nextState;
          st.animPhase = (st.strollTargetRel < st.relX) ? 'walk_left' : 'walk_right';
          st.frameIdx = 0;
        }
        function pickIdleShow(st, inPlaceOnly) {
          const pool = [];
          if (hasSprite('build_snowman')) pool.push(['build_snowman', 26]);
          if ((!inPlaceOnly || st.relX <= 0.755) && hasSprite('laptop_coding') && hasSprite('enter_laptop_coding') && hasSprite('exit_laptop_coding')) pool.push(['laptop_coding', 23]);
          if ((!inPlaceOnly || st.relX <= 0.725) && hasSprite('christmas_gift')) pool.push(['christmas_gift', 21]);
          if (hasSprite('headphones')) pool.push(['headphones', 18]);
          if (hasSprite('weights')) pool.push(['weights', 12]);
          if (!pool.length) return '';
          const filtered = pool.length > 1 ? pool.filter((item) => item[0] !== st.lastIdleShow) : pool;
          const list = filtered.length ? filtered : pool;
          let total = 0;
          for (let i = 0; i < list.length; i++) total += list[i][1];
          let r = Math.random() * total;
          for (let i = 0; i < list.length; i++) {
            r -= list[i][1];
            if (r <= 0) return list[i][0];
          }
          return list[0][0];
        }
        function startIdleShow(st, kind) {
          if (!kind) return false;
          st.lastIdleShow = kind;
          st.didFirstBeat = true;
          st.midStopRel = -1;
          st.midStopMode = '';
          if (kind === 'headphones') {
            st.wantIdleHeadphones = true;
            st.chillTicks = 40;
            reconcile(st, true);
            return true;
          }
          if (kind === 'weights') {
            st.animPhase = 'weights';
            st.nextPhase = 'idle';
            st.frameIdx = 0;
            return true;
          }
          if (kind === 'build_snowman') {
            // Plays directly IN PLACE at any position on the input box — zero walk-left needed!
            st.pendingIdleShow = '';
            st.animPhase = 'build_snowman';
            st.nextPhase = 'idle';
            st.frameIdx = 0;
            return true;
          }
          if (kind === 'christmas_gift' || kind === 'laptop_coding') {
            const safeRel = kind === 'christmas_gift' ? 0.72 : 0.75;
            if (st.relX > safeRel + 0.015) {
              st.pendingIdleShow = kind;
              st.strollTargetRel = safeRel;
              st.didStrollShow = true;
              st.roamState = 'scoot_left';
              st.animPhase = 'walk_left';
              st.frameIdx = 0;
              return true;
            }
            st.pendingIdleShow = '';
            st.codingLoops = 0;
            st.animPhase = kind === 'christmas_gift' ? 'christmas_gift' : 'enter_laptop_coding';
            st.nextPhase = 'idle';
            st.frameIdx = 0;
            return true;
          }
          return false;
        }
        function reconcile(st, instant) {
          if (st.dragging || st.flight || st.suspendedWork) return;
          const want = desiredProp(st);
          if (st.activeProp === want) {
            clearPropBeat(st);
            const target = want === 'none' ? desiredBarePhase(st) : propLoopPhase(want);
            if (want !== 'none') {
              cancelIdleShow(st);
              if (st.animPhase !== propEnterPhase(want) && st.animPhase !== target) {
                st.animPhase = target; st.frameIdx = 0;
              }
            } else {
              if (target !== 'idle') cancelIdleShow(st);
              const playful = [
                'wave', 'jump', 'rim_duck', 'ta_da', 'jetpack_land', 'parachute_land', 'land_dust',
                'cloud_hop', 'walk_left', 'walk_right', 'weights', 'stretch',
                'build_snowman', 'christmas_gift', 'enter_laptop_coding', 'laptop_coding', 'exit_laptop_coding',
              ];
              if (!(target === 'idle' && playful.indexOf(st.animPhase) >= 0) && st.animPhase !== target) {
                st.animPhase = target; st.frameIdx = 0;
              }
            }
            return;
          }
          cancelIdleShow(st);
          clearPropBeat(st);
          if (st.activeProp !== 'none') {
            const ex = propExitPhase(st.activeProp);
            if (st.animPhase !== ex) { st.animPhase = ex; st.frameIdx = 0; }
            return;
          }
          if (st.isSnoozing || st.animPhase === 'snooze') {
            st.isSnoozing = false; st.animPhase = 'stretch'; st.nextPhase = 'idle'; st.frameIdx = 0;
            return;
          }
          if (instant) {
            setActiveProp(st, want);
            st.animPhase = propEnterPhase(want);
            st.frameIdx = 0;
          } else {
            st.animPhase = 'idle'; st.frameIdx = 0;
            st.propBeatTimer = setTimeout(() => {
              st.propBeatTimer = null;
              if (st.dragging || st.flight || st.suspendedWork) return;
              const lw = desiredProp(st);
              if (lw !== 'none' && st.activeProp === 'none') {
                setActiveProp(st, lw);
                st.animPhase = propEnterPhase(lw);
                st.frameIdx = 0;
              }
            }, 300);
          }
        }

        // Sync live DSH status into stRef (NEVER touches overlay DOM styles directly via React!)
        React.useEffect(() => {
          const st = stRef.current;
          const prevCount = st.runningCount;
          const prevCurRunning = st.curRunning;
          const sameSession = st.lastSid === activeSid;

          st.runningCount = runningCount;
          st.curRunning = curRunning;
          st.lastSid = activeSid;
          st.hookPending = pending;
          if (pendingKind) st.pendingKind = pendingKind;
          else if (!st.domTakeover) st.pendingKind = '';
          st.pending = Boolean(pending || st.domTakeover);
          st.failed = failed;
          st.compacting = compacting;

          if (runningCount > 0 || compacting || st.pending || failed) {
            st.wantIdleHeadphones = false;
            st.isSnoozing = false;
            st.mouseStillSec = 0;
            st.didFirstBeat = false;
            scheduleNextBeat(st, 'first');
            if (st.completedTimer) { clearTimeout(st.completedTimer); st.completedTimer = null; }
            st.completed = false;
            if (runningCount > prevCount) {
              st.verbIdx = (st.verbIdx + 1) % VERBS.length;
            }
          } else if (sameSession && prevCurRunning && !curRunning && !failed) {
            st.completed = true;
            if (st.completedTimer) clearTimeout(st.completedTimer);
            st.completedTimer = setTimeout(() => {
              st.completedTimer = null;
              st.completed = false;
              reconcile(st, false);
            }, 2600);
          } else if (completedFlag && !failed && !st.pending) {
            st.completed = true;
          }

          reconcile(st, prevCount === 0 && runningCount > 0 && st.activeProp === 'none');
        }, [runningCount, curRunning, activeSid, pending, pendingKind, failed, completedFlag, compacting]);

        // Imperative document.body fixed overlay -> 100% immune to React re-render clobber & .scrollBody reflow!
        React.useEffect(() => {
          if (typeof document === 'undefined' || !document.body) return undefined;

          const overlay = document.createElement('div');
          overlay.setAttribute('data-clawd-pet-overlay', '1');
          overlay.setAttribute('aria-hidden', 'true');
          overlay.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;pointer-events:none;overflow:hidden;z-index:8;visibility:hidden;contain:layout style;';

          const pCvs = document.createElement('canvas');
          pCvs.style.cssText = 'position:absolute;inset:0;width:100%;height:100%;pointer-events:none;image-rendering:pixelated;';
          overlay.appendChild(pCvs);
          const pCtx = pCvs.getContext('2d');

          const actor = document.createElement('div');
          actor.style.cssText = 'position:absolute;left:0;top:0;width:' + spriteW + 'px;height:' + spriteH + 'px;pointer-events:none;user-select:none;will-change:transform;';

          const chip = document.createElement('div');
          chip.style.cssText = [
            'position:absolute',
            'left:' + Math.round(CENTER_X * scale) + 'px',
            'bottom:' + Math.round((GRID_H - HEAD_TOP_Y) * scale + 11) + 'px',
            'transform:translateX(-50%) translateY(0px)',
            'padding:2px 7px',
            'border-radius:0px',
            'background:#FEF3ED',
            'color:#C56B4E',
            'font-family:ui-monospace,"Cascadia Mono",Consolas,monospace',
            'font-size:10.5px',
            'font-weight:600',
            'line-height:15px',
            'letter-spacing:0.02em',
            'white-space:nowrap',
            'pointer-events:none',
            'opacity:0',
            'transition:opacity 140ms ease,transform 95ms ease-out',
          ].join(';');
          const chipLabel = document.createElement('span');
          const chipTail = document.createElement('span');
          chipTail.style.cssText = 'position:absolute;left:50%;bottom:-4px;transform:translateX(-50%);width:4px;height:2px;background:#E8A68F;box-shadow:0 -2px 0 0 #FEF3ED;';
          chip.appendChild(chipLabel);
          chip.appendChild(chipTail);
          actor.appendChild(chip);

          const canvas = document.createElement('canvas');
          canvas.width = spriteW;
          canvas.height = spriteH;
          canvas.style.cssText = 'display:block;image-rendering:pixelated;width:' + spriteW + 'px;height:' + spriteH + 'px;pointer-events:none;transform-origin:46% 52%;';
          actor.appendChild(canvas);
          const ctx = canvas.getContext('2d');

          const hitbox = document.createElement('div');
          hitbox.style.cssText = [
            'position:absolute',
            'left:' + Math.round(10 * scale) + 'px',
            'top:' + Math.round(18 * scale) + 'px',
            'width:' + Math.round(25 * scale) + 'px',
            'height:' + Math.round(20 * scale) + 'px',
            'pointer-events:auto',
            'cursor:grab',
            'touch-action:none',
            'user-select:none',
            '-webkit-user-select:none',
          ].join(';');
          actor.appendChild(hitbox);
          overlay.appendChild(actor);
          document.body.appendChild(overlay);

          let rafId = 0;
          let lastMoveTs = performance.now();
          let lastAnimTs = 0;
          let lastSpinTs = 0;
          let particles = [];
          let lastOverlayVis = false;
          let lastOverlayZ = '8';

          function spawnParticle(x, y, size, color, life, vx, vy) {
            particles.push({ x, y, size, color, life, maxLife: life, vx: vx || 0, vy: vy || 0 });
          }

          function stepParticles(dt) {
            if (!pCtx) return;
            if (!particles.length) {
              if (pCvs.width > 1) pCtx.clearRect(0, 0, pCvs.width, pCvs.height);
              return;
            }
            const w = Math.max(1, window.innerWidth);
            const hgt = Math.max(1, window.innerHeight);
            if (pCvs.width !== w || pCvs.height !== hgt) { pCvs.width = w; pCvs.height = hgt; }
            pCtx.clearRect(0, 0, w, hgt);
            for (let i = particles.length - 1; i >= 0; i--) {
              const p = particles[i];
              p.life -= dt;
              if (p.life <= 0) { particles.splice(i, 1); continue; }
              p.x += p.vx * dt;
              p.y += p.vy * dt;
              pCtx.globalAlpha = clamp(p.life / p.maxLife, 0, 1) * 0.85;
              pCtx.fillStyle = p.color;
              pCtx.fillRect(Math.round(p.x), Math.round(p.y), p.size, p.size);
            }
            pCtx.globalAlpha = 1;
          }

          function getTrackMetrics() {
            return computeTrackMetrics(anchorRef.current);
          }

          function setChipLift(px) {
            chip.style.transform = 'translateX(-50%) translateY(' + (px ? ('-' + Math.round(px) + 'px') : '0px') + ')';
          }

          function applyChipTheme(tone) {
            const dark = isDarkUi();
            const map = dark ? {
              coral: ['#362723', '#D99982', '#F1B7A2', 'rgba(0,0,0,0.28)'],
              green: ['#22322A', '#8EC9A7', '#ADE2C3', 'rgba(0,0,0,0.28)'],
              red:   ['#362327', '#DF98A3', '#F1B3BD', 'rgba(0,0,0,0.28)'],
              amber: ['#342E21', '#DEC084', '#F0D6A0', 'rgba(0,0,0,0.28)'],
            } : {
              coral: ['#FEF3ED', '#E8A68F', '#C56B4E', 'rgba(216,118,86,0.12)'],
              green: ['#EFF9F2', '#97CFAF', '#3F8860', 'rgba(63,136,96,0.12)'],
              red:   ['#FDF0F2', '#E6A0AB', '#BE5665', 'rgba(190,86,101,0.12)'],
              amber: ['#FEF7E8', '#E3C280', '#A37224', 'rgba(163,114,36,0.12)'],
            };
            const pal = map[tone] || map.coral;
            chip.style.background = pal[0];
            chip.style.color = pal[2];
            chip.style.boxShadow = '0 -2px 0 0 ' + pal[1] + ', 0 2px 0 0 ' + pal[1] + ', -2px 0 0 0 ' + pal[1] + ', 2px 0 0 0 ' + pal[1] + ', 0 4px 0 0 ' + pal[3];
            chipTail.style.background = pal[1];
            chipTail.style.boxShadow = '0 -2px 0 0 ' + pal[0];
          }

          function updateChipUi() {
            const st = stRef.current;
            if (!showChip || st.dragging || st.flight || st.suspendedWork) {
              chip.style.opacity = '0';
              return;
            }
            if (st.compacting) {
              applyChipTheme('green');
              chipLabel.textContent = SPINNER[st.spinIdx % SPINNER.length] + ' Compacting\u2026';
              chip.style.opacity = '1';
            } else if (st.pending) {
              applyChipTheme('amber');
              const pk = st.pendingKind || '';
              chipLabel.textContent = pk === 'approval' ? '? Approval' : pk === 'plan-review' ? '? Plan' : pk === 'question' ? '? Question' : '? Waiting';
              chip.style.opacity = '1';
            } else if (st.failed) {
              applyChipTheme('red');
              chipLabel.textContent = '\u25AA Error';
              chip.style.opacity = '1';
            } else if (st.completed) {
              applyChipTheme('green');
              chipLabel.textContent = '\u25AA Done';
              chip.style.opacity = '1';
            } else if (st.runningCount >= 2) {
              applyChipTheme('coral');
              chipLabel.textContent = SPINNER[st.spinIdx % SPINNER.length] + ' Juggling \u00B7 ' + st.runningCount;
              chip.style.opacity = '1';
            } else if (st.runningCount === 1) {
              applyChipTheme('coral');
              chipLabel.textContent = SPINNER[st.spinIdx % SPINNER.length] + ' ' + VERBS[st.verbIdx % VERBS.length];
              chip.style.opacity = '1';
            } else {
              chip.style.opacity = '0';
            }
          }

          function scheduleWorkResume(st) {
            if (!st.suspendedWork) return;
            if (st.resumeTimer) clearTimeout(st.resumeTimer);
            st.resumeTimer = setTimeout(() => {
              st.resumeTimer = null;
              if (st.dragging || st.flight) return;
              st.suspendedWork = false;
              reconcile(st, true);
              updateChipUi();
            }, 700);
          }

          function applyActorPos() {
            const st = stRef.current;
            const tm = getTrackMetrics();
            // Sync DOM takeover card presence (ApprovalPanel / QuestionComposer / PlanReviewPanel) as reliable backup!
            const nextDomTakeover = Boolean(tm.takeover);
            if (nextDomTakeover !== st.domTakeover) {
              st.domTakeover = nextDomTakeover;
              if (nextDomTakeover && tm.takeoverKind && !st.pendingKind) st.pendingKind = tm.takeoverKind;
              if (!nextDomTakeover && !st.hookPending) st.pendingKind = '';
              const nextPending = Boolean(st.hookPending || st.domTakeover);
              if (nextPending !== st.pending) {
                st.pending = nextPending;
                if (nextPending) { st.wantIdleHeadphones = false; st.isSnoozing = false; }
                reconcile(st, false);
                updateChipUi();
              }
            }
            const activeAir = Boolean(st.dragging || st.flight || st.dragPointerId >= 0);
            const shouldShow = activeAir || tm.visible;
            if (shouldShow !== lastOverlayVis) {
              lastOverlayVis = shouldShow;
              overlay.style.visibility = shouldShow ? 'visible' : 'hidden';
            }
            const wantZ = activeAir ? '45' : '8';
            if (wantZ !== lastOverlayZ) {
              lastOverlayZ = wantZ;
              overlay.style.zIndex = wantZ;
            }
            if (!shouldShow) return;

            let x = st.curX;
            let y = st.curY;
            if (st.dragging) {
              x = st.dragX;
              y = st.dragY;
            } else if (st.flight) {
              x = st.flight.x;
              y = st.flight.y;
            } else {
              st.relX = clamp(st.relX, 0, 1);
              shared.relX = st.relX;
              shared.roamState = st.roamState;
              x = tm.minX + (tm.maxX - tm.minX) * st.relX;
              y = tm.topY;
            }
            st.curX = x;
            st.curY = y;
            st.hasPos = true;
            actor.style.transform = 'translate3d(' + Math.round(x) + 'px,' + Math.round(y) + 'px,0)';

            // Clip bottom below FEET_Y cleanly along the input-box top border ONLY during rim_duck!
            const wantClip = (!activeAir && st.animPhase === 'rim_duck')
              ? ('inset(0px 0px ' + Math.round((GRID_H - FEET_Y) * scale) + 'px 0px)')
              : '';
            if (canvas.style.clipPath !== wantClip) canvas.style.clipPath = wantClip;
          }

          function finishFlight(st, kind, landX) {
            const tm = getTrackMetrics();
            st.flight = null;
            st.forcedJumpFrame = -1;
            const fx = (landX !== undefined) ? clamp(landX, tm.minX, tm.maxX) : tm.homeX;
            const span = Math.max(1, tm.maxX - tm.minX);
            st.relX = clamp((fx - tm.minX) / span, 0, 1);
            if (Math.abs(fx - tm.homeX) > 16) {
              st.roamState = 'stroll_pause'; st.didStrollShow = false; scheduleNextBeat(st, 'pause');
            } else {
              st.relX = 1.0;
              st.roamState = 'home'; st.didStrollShow = false; st.didFirstBeat = false; scheduleNextBeat(st, 'first');
            }
            cancelIdleShow(st);
            st.mouseStillSec = 0;
            setChipLift(0);
            canvas.style.transform = '';
            applyActorPos();

            if (kind === 'cloud') {
              st.animPhase = hasSprite('cloud_hop') ? 'cloud_hop' : 'idle';
              st.nextPhase = 'idle'; st.frameIdx = 0;
            } else if (kind === 'short_hop') {
              st.animPhase = hasSprite('land_dust') ? 'land_dust' : 'idle';
              st.nextPhase = 'idle'; st.frameIdx = 0;
              if (st.suspendedWork) scheduleWorkResume(st);
            } else if (kind === 'parachute') {
              st.animPhase = hasSprite('parachute_land') ? 'parachute_land' : 'ta_da';
              st.nextPhase = 'idle'; st.frameIdx = 0;
              if (st.suspendedWork) scheduleWorkResume(st);
            } else if (kind === 'jetpack') {
              st.animPhase = hasSprite('jetpack_land') ? 'jetpack_land' : 'ta_da';
              st.nextPhase = 'idle'; st.frameIdx = 0;
              if (st.suspendedWork) scheduleWorkResume(st);
            } else {
              st.animPhase = hasSprite('ta_da') ? 'ta_da' : 'idle';
              st.nextPhase = 'idle'; st.frameIdx = 0;
              if (st.suspendedWork) scheduleWorkResume(st);
            }
            updateChipUi();
          }

          function stepFlight(st, dt) {
            const fl = st.flight;
            if (!fl) return;
            const tm = getTrackMetrics();
            const stageW = window.innerWidth;
            const stageH = window.innerHeight;
            const dark = isDarkUi();
            const smokeColor = dark ? '#AEB5C2' : '#9CA3AF';
            const cloudColor = dark ? '#EAE5DC' : '#DCD6CC';

            fl.t += dt;

            if (fl.kind === 'cloud') {
              const p = Math.min(1, fl.t / fl.dur);
              const e = 1 - Math.pow(1 - p, 3);
              fl.x = fl.sx + (tm.homeX - fl.sx) * e;
              fl.y = fl.sy + (tm.topY - 4 - fl.sy) * e + Math.sin(p * Math.PI * 3) * 5 * (1 - p);
              fl.tilt = 0;
              fl.smokeAcc += dt;
              if (fl.smokeAcc >= 0.085) {
                fl.smokeAcc = 0;
                spawnParticle(fl.x + 10 * scale, fl.y + 37 * scale + (Math.random() - 0.5) * 4, Math.max(3, Math.round(2 * scale)), cloudColor, 0.65, -18, 4);
              }
              st.animPhase = 'cloud_ride'; st.forcedJumpFrame = -1;
              if (p >= 1) finishFlight(st, 'cloud', tm.homeX);
              return;
            }

            if (fl.kind === 'rim_drop') {
              fl.vy += 1320 * dt;
              fl.vx *= Math.pow(0.035, dt);
              fl.x = clamp(fl.x + fl.vx * dt, tm.minX - 18, tm.maxX + 18);
              fl.y += fl.vy * dt;
              fl.tilt = clamp(fl.vx * 0.03, -10, 10);
              st.animPhase = fl.y < tm.topY - 6 ? 'freefall' : 'land_dust';
              st.forcedJumpFrame = -1;
              if (fl.y >= tm.topY) {
                fl.y = tm.topY; fl.x = clamp(fl.x, tm.minX, tm.maxX);
                fl.vx = 0; fl.vy = 0; fl.tilt = 0;
                const sz = Math.max(3, Math.round(1.6 * scale));
                spawnParticle(fl.x + 11 * scale, fl.y + 35 * scale, sz, smokeColor, 0.32, -26, -12);
                spawnParticle(fl.x + 32 * scale, fl.y + 35 * scale, sz, smokeColor, 0.32, 26, -12);
                if (Math.abs(fl.x - tm.homeX) <= 14) finishFlight(st, 'short_hop', fl.x);
                else { fl.kind = 'hop_pause'; fl.t = 0; fl.pauseDur = 0.16; }
              }
              return;
            }

            if (fl.kind === 'short_fall') {
              fl.vy += 1100 * dt;
              fl.x = clamp(fl.x + fl.vx * dt, 4, stageW - spriteW - 4);
              fl.y = clamp(fl.y + fl.vy * dt, 4, stageH - spriteH - 4);
              fl.tilt = clamp(fl.vx * 0.03, -12, 12);
              st.animPhase = 'freefall'; st.forcedJumpFrame = -1;
              if (fl.t >= fl.dur) {
                fl.kind = 'hop_arc'; fl.t = 0;
                fl.hop = makeBallisticHop(fl.x, fl.y, tm.homeX, tm.topY, 1220);
                st.animPhase = 'jump'; st.forcedJumpFrame = 0;
              }
              return;
            }

            if (fl.kind === 'hop_pause') {
              fl.tilt = 0; st.animPhase = 'land_dust'; st.forcedJumpFrame = -1;
              if (fl.t >= fl.pauseDur) {
                const rem = tm.homeX - fl.x;
                const stepX = Math.abs(rem) > 110 ? fl.x + Math.sign(rem) * Math.min(92, Math.abs(rem) * 0.52) : tm.homeX;
                fl.kind = 'hop_arc'; fl.t = 0;
                fl.hop = makeBallisticHop(fl.x, fl.y, stepX, tm.topY, 1220);
                st.animPhase = 'jump'; st.forcedJumpFrame = 0;
              }
              return;
            }

            if (fl.kind === 'hop_arc') {
              const hop = fl.hop;
              hop.t += dt;
              const tC = Math.min(hop.t, hop.dur);
              fl.x = hop.sx + hop.vx * tC;
              fl.y = hop.sy + hop.vy * tC + 0.5 * hop.g * tC * tC;
              const u = tC / hop.dur;
              st.animPhase = 'jump';
              st.forcedJumpFrame = u < 0.14 ? 0 : u < 0.45 ? 1 : u < 0.68 ? 2 : u < 0.92 ? 3 : 4;
              fl.tilt = clamp(hop.vx * 0.025, -8, 8) * (1 - u * 0.5);
              if (hop.t >= hop.dur) {
                fl.x = hop.ex; fl.y = hop.ey; fl.tilt = 0;
                const sz = Math.max(3, Math.round(1.6 * scale));
                spawnParticle(fl.x + 11 * scale, fl.y + 35 * scale, sz, smokeColor, 0.34, -26, -12);
                spawnParticle(fl.x + 32 * scale, fl.y + 35 * scale, sz, smokeColor, 0.34, 26, -12);
                if (Math.abs(fl.x - tm.homeX) > 12) {
                  fl.kind = 'hop_pause'; fl.t = 0; fl.pauseDur = 0.13;
                } else {
                  finishFlight(st, 'short_hop', tm.homeX);
                }
              }
              return;
            }

            if (fl.kind === 'freefall') {
              fl.vy += 1040 * dt;
              fl.vx *= Math.pow(0.28, dt);
              fl.x += fl.vx * dt;
              fl.y += fl.vy * dt;
              if (fl.x < 4) { fl.x = 4; fl.vx = Math.abs(fl.vx) * 0.4; }
              if (fl.x > stageW - spriteW - 4) { fl.x = stageW - spriteW - 4; fl.vx = -Math.abs(fl.vx) * 0.4; }
              if (fl.y < 4) { fl.y = 4; fl.vy = Math.abs(fl.vy) * 0.3; }
              if (fl.y > stageH - spriteH - 6) { fl.y = stageH - spriteH - 6; fl.vy = -Math.abs(fl.vy) * 0.25; }
              fl.tilt = clamp(fl.vx * 0.04, -14, 14);
              st.animPhase = 'freefall'; st.forcedJumpFrame = -1;

              const overRim = (fl.x >= tm.minX - 18 && fl.x <= tm.maxX + 18);
              if (overRim && fl.vy > 0 && fl.y >= tm.topY && fl.y <= tm.topY + 26) {
                fl.y = tm.topY; fl.x = clamp(fl.x, tm.minX, tm.maxX);
                fl.vx = 0; fl.vy = 0; fl.tilt = 0;
                if (Math.abs(fl.x - tm.homeX) <= 14) finishFlight(st, 'short_hop', fl.x);
                else { fl.kind = 'hop_pause'; fl.t = 0; fl.pauseDur = 0.16; }
                return;
              }

              if (fl.t >= 0.19 && (fl.vy >= 25 || fl.t >= 0.28)) {
                const strictlyHigh = fl.y < tm.topY - 58;
                const chosen = strictlyHigh
                  ? ['parachute', 'wings', 'jetpack'][shared.high++ % 3]
                  : ['jetpack', 'wings'][shared.low++ % 2];
                fl.kind = chosen; fl.t = 0; fl.phase = 'cruise'; fl.smokeAcc = 0;
                if (chosen === 'parachute') fl.vy = Math.min(fl.vy, 110);
                st.animPhase = chosen;
              }
              return;
            }

            if (fl.kind === 'parachute') {
              fl.vy += (86 - fl.vy) * Math.min(1, dt * 7.5);
              if (fl.vy < 24) fl.vy = 24;
              const dx = tm.homeX - fl.x;
              const steerGain = fl.t > 2.8 ? 2.3 : 1.35;
              const targetVx = clamp(dx * steerGain, -125, 125) + Math.sin(fl.t * 3.6) * 24;
              fl.vx += (targetVx - fl.vx) * Math.min(1, dt * 4.6);
              fl.x = clamp(fl.x + fl.vx * dt, 4, stageW - spriteW - 4);
              fl.y += fl.vy * dt;
              fl.tilt = clamp(-fl.vx * 0.075, -10, 10);
              st.animPhase = 'parachute'; st.forcedJumpFrame = -1;
              if (fl.y >= tm.topY) {
                fl.y = tm.topY; fl.tilt = 0;
                finishFlight(st, 'parachute', clamp(fl.x, tm.minX, tm.maxX));
              }
              return;
            }

            if (fl.kind === 'jetpack') {
              const overY = tm.topY - 46;
              if (fl.phase === 'cruise' && (Math.hypot(tm.homeX - fl.x, overY - fl.y) < 34 || fl.t > 2.3)) {
                fl.phase = 'approach';
              }
              const tx = tm.homeX;
              const ty = fl.phase === 'cruise' ? overY : (tm.topY - 3);
              const kP = fl.phase === 'cruise' ? 6.8 : 9.4;
              const kD = fl.phase === 'cruise' ? 4.4 : 6.0;
              const ax = clamp((tx - fl.x) * kP - fl.vx * kD, -860, 860);
              const ay = clamp((ty - fl.y) * (kP + 0.6) - fl.vy * (kD + 0.4), -860, 860);
              fl.vx = clamp(fl.vx + ax * dt, -360, 360);
              fl.vy = clamp(fl.vy + ay * dt, -360, 360);
              fl.x += fl.vx * dt; fl.y += fl.vy * dt;
              fl.tilt = clamp(fl.vx * 0.045, -15, 15);
              fl.smokeAcc += dt;
              if (fl.smokeAcc >= 0.036) {
                fl.smokeAcc = 0;
                const sz = Math.max(3, Math.round(1.8 * scale));
                spawnParticle(fl.x + 12 * scale - sz / 2, fl.y + 37 * scale, sz, smokeColor, 1.2, -fl.vx * 0.04, 5);
                spawnParticle(fl.x + 31 * scale - sz / 2, fl.y + 37 * scale, sz, smokeColor, 1.2, -fl.vx * 0.04, 5);
              }
              st.animPhase = 'jetpack'; st.forcedJumpFrame = -1;
              if ((fl.phase === 'approach' && Math.hypot(tm.homeX - fl.x, tm.topY - fl.y) < 20 && Math.hypot(fl.vx, fl.vy) < 165) || fl.t > 3.2) {
                fl.kind = 'jetpack_brake'; fl.t = 0; fl.brakeDur = 0.18; fl.tilt = 0;
                st.animPhase = 'jetpack_brake';
              }
              return;
            }

            if (fl.kind === 'jetpack_brake') {
              fl.x += (tm.homeX - fl.x) * Math.min(1, dt * 12);
              fl.y += (tm.topY - 3 - fl.y) * Math.min(1, dt * 10);
              fl.tilt = 0; st.animPhase = 'jetpack_brake'; st.forcedJumpFrame = -1;
              if (fl.t >= fl.brakeDur) finishFlight(st, 'jetpack', tm.homeX);
              return;
            }

            if (fl.kind === 'wings') {
              const overY = tm.topY - 32;
              if (fl.phase === 'cruise' && (Math.hypot(tm.homeX - fl.x, overY - fl.y) < 34 || fl.t > 2.4)) {
                fl.phase = 'approach';
              }
              const tx = tm.homeX;
              const ty = fl.phase === 'cruise' ? overY : tm.topY;
              const kP = fl.phase === 'cruise' ? 5.4 : 7.8;
              const kD = fl.phase === 'cruise' ? 4.0 : 5.5;
              const flapBeat = -Math.sin(fl.t * 14.0) * 50;
              const ax = clamp((tx - fl.x) * kP - fl.vx * kD, -640, 640);
              const ay = clamp((ty - fl.y) * (kP + 0.5) - fl.vy * kD + flapBeat, -640, 640);
              fl.vx = clamp(fl.vx + ax * dt, -290, 290);
              fl.vy = clamp(fl.vy + ay * dt, -290, 290);
              fl.x += fl.vx * dt; fl.y += fl.vy * dt;
              fl.tilt = clamp(fl.vx * 0.04, -13, 13);
              st.animPhase = 'wings'; st.forcedJumpFrame = -1;
              if (Math.hypot(tm.homeX - fl.x, tm.topY - fl.y) < 18 || fl.t > 3.4) {
                finishFlight(st, 'wings', tm.homeX);
              }
            }
          }

          function getGazeIdx(now) {
            const st = stRef.current;
            if (!st.hasPos) return -1;
            const dx = st.mouseX - (st.curX + CENTER_X * scale);
            const dy = st.mouseY - (st.curY + (HEAD_TOP_Y + 5) * scale);
            const dist = Math.hypot(dx, dy);
            if (dist < 22 || dist > 380) { st.lastLookIdx = -1; return -1; }
            let deg = Math.atan2(dy, dx) * 180 / Math.PI;
            if (deg < 0) deg += 360;
            const cand = Math.round(deg / 22.5) % 16;
            if (st.lastLookIdx >= 0 && cand !== st.lastLookIdx) {
              let diff = Math.abs(deg - st.lastLookIdx * 22.5);
              if (diff > 180) diff = 360 - diff;
              if (diff < 16.25 || (now - st.lastLookTs) < 60) return st.lastLookIdx;
            }
            if (cand !== st.lastLookIdx) { st.lastLookIdx = cand; st.lastLookTs = now; }
            return st.lastLookIdx;
          }

          function frameOf(name, idx) {
            if (!SPRITE_DATA || !SPRITE_DATA.anims) return null;
            const arr = SPRITE_DATA.anims[name] || SPRITE_DATA.anims.idle;
            if (!arr || !arr.length) return null;
            return arr[idx % arr.length];
          }

          function countOf(name) {
            if (SPRITE_DATA && SPRITE_DATA.anims && SPRITE_DATA.anims[name]) return SPRITE_DATA.anims[name].length;
            if (ATLAS_DATA_URL && ATLAS_ROW_MAP[name]) return ATLAS_ROW_MAP[name][1];
            return 1;
          }

          // Pointer-capture drag + click/hover/context-menu wired directly on imperative hitbox (zero React churn!)
          let dragOriginX = 0;
          let dragOriginY = 0;
          let dragStartPtrX = 0;
          let dragStartPtrY = 0;
          let dragMoved = false;

          function detachDragWinListeners() {
            window.removeEventListener('pointermove', onPointerMove);
            window.removeEventListener('pointerup', onPointerUp);
            window.removeEventListener('pointercancel', onPointerCancel);
          }

          function releaseDrag(cancelled) {
            const st = stRef.current;
            if (st.dragPointerId < 0) return;
            const pid = st.dragPointerId;
            st.dragPointerId = -1;
            detachDragWinListeners();
            hitbox.style.cursor = 'grab';
            try { if (hitbox.hasPointerCapture && hitbox.hasPointerCapture(pid)) hitbox.releasePointerCapture(pid); } catch (e) {}
            st.targetTilt = 0;
            if (dragMoved) {
              dragMoved = false;
              st.suppressClickUntil = performance.now() + 250;
              const tm = getTrackMetrics();
              const vel = cancelled ? { vx: 0, vy: 0 } : calcThrowVelocity(st.dragSamples, performance.now());
              const distHome = Math.hypot(st.dragX - tm.homeX, st.dragY - tm.topY);
              const overRim = (st.dragX >= tm.minX - 20 && st.dragX <= tm.maxX + 20);
              const speed = Math.hypot(vel.vx, vel.vy);

              st.dragging = false;
              if (overRim && st.dragY <= tm.topY + 14 && st.dragY >= tm.topY - 125 && distHome <= 200 && speed < 320) {
                st.flight = { kind: 'rim_drop', x: st.dragX, y: st.dragY, vx: vel.vx, vy: vel.vy, t: 0, smokeAcc: 0, tilt: 0 };
              } else if (distHome <= 165 && st.dragY >= tm.topY - 125 && st.dragY <= tm.topY + 95 && speed < 340) {
                st.flight = { kind: 'short_fall', x: st.dragX, y: st.dragY, vx: vel.vx, vy: vel.vy, t: 0, dur: 0.10, smokeAcc: 0, tilt: 0 };
              } else {
                st.flight = { kind: 'freefall', x: st.dragX, y: st.dragY, vx: vel.vx, vy: vel.vy, t: 0, smokeAcc: 0, tilt: 0 };
              }
              st.animPhase = 'freefall'; st.frameIdx = 0; st.forcedJumpFrame = -1;
              applyActorPos();
            } else {
              st.dragging = false;
            }
          }

          function onPointerDown(e) {
            if (e.button !== 0) return;
            e.preventDefault();
            e.stopPropagation();
            const st = stRef.current;
            if (st.dragPointerId >= 0) return;
            st.dragPointerId = e.pointerId;
            dragStartPtrX = e.clientX;
            dragStartPtrY = e.clientY;
            dragOriginX = st.curX;
            dragOriginY = st.curY;
            dragMoved = false;
            st.lastDragX = e.clientX;
            st.dragX = st.curX;
            st.dragY = st.curY;
            st.dragSamples = [{ x: st.curX, y: st.curY, t: performance.now() }];
            hitbox.style.cursor = 'grabbing';
            // If grabbed out of mid-air, immediately transition to drag so she never drifts away!
            if (st.flight) {
              dragMoved = true;
              st.dragging = true;
              st.flight = null;
              st.forcedJumpFrame = -1;
              st.animPhase = 'drag_dangle';
              st.frameIdx = 0;
              updateChipUi();
            }
            window.addEventListener('pointermove', onPointerMove);
            window.addEventListener('pointerup', onPointerUp);
            window.addEventListener('pointercancel', onPointerCancel);
            try { if (hitbox.setPointerCapture) hitbox.setPointerCapture(e.pointerId); } catch (err) {}
          }

          function onPointerMove(e) {
            const st = stRef.current;
            if (st.dragPointerId !== e.pointerId) return;
            const dx = e.clientX - dragStartPtrX;
            const dy = e.clientY - dragStartPtrY;
            if (!dragMoved && Math.hypot(dx, dy) > 5) {
              dragMoved = true;
              st.dragging = true;
              st.flight = null;
              st.forcedJumpFrame = -1;
              st.mouseStillSec = 0;
              st.isSnoozing = false;
              cancelIdleShow(st);
              clearPropBeat(st);
              if (st.resumeTimer) { clearTimeout(st.resumeTimer); st.resumeTimer = null; }
              if (st.runningCount > 0 || st.compacting || st.pending || st.failed) {
                st.suspendedWork = true;
              }
              setActiveProp(st, 'none');
              st.animPhase = 'drag_dangle';
              st.frameIdx = 0;
              updateChipUi();
            }
            if (dragMoved) {
              const stepVx = e.clientX - st.lastDragX;
              st.lastDragX = e.clientX;
              st.targetTilt = clamp(-stepVx * 1.15, -18, 18);
              st.dragX = clamp(dragOriginX + dx, -10, window.innerWidth - spriteW + 10);
              st.dragY = clamp(dragOriginY + dy, 4, window.innerHeight - spriteH - 6);
              st.dragSamples.push({ x: st.dragX, y: st.dragY, t: performance.now() });
              if (st.dragSamples.length > 8) st.dragSamples.shift();
              applyActorPos();
            }
          }

          function onPointerUp(e) {
            if (stRef.current.dragPointerId !== e.pointerId) return;
            releaseDrag(false);
          }

          function onPointerCancel(e) {
            if (stRef.current.dragPointerId !== e.pointerId) return;
            releaseDrag(true);
          }

          function onWindowBlur() {
            if (stRef.current.dragPointerId >= 0) releaseDrag(true);
          }

          function noteUserPresence(st, wakeDist) {
            st.mouseStillSec = 0;
            if (wakeDist && st.isSnoozing && !st.dragging && !st.flight && st.activeProp === 'none') {
              st.isSnoozing = false;
              st.animPhase = 'stretch'; st.nextPhase = 'idle'; st.frameIdx = 0;
              st.didFirstBeat = false;
              scheduleNextBeat(st, 'first');
            }
          }

          function onWinMouseMove(e) {
            const st = stRef.current;
            st.mouseX = e.clientX;
            st.mouseY = e.clientY;
            if (st.lastActiveMouseX < -9000) {
              st.lastActiveMouseX = e.clientX;
              st.lastActiveMouseY = e.clientY;
              return;
            }
            const moved = Math.hypot(e.clientX - st.lastActiveMouseX, e.clientY - st.lastActiveMouseY);
            if (moved >= 8) {
              st.lastActiveMouseX = e.clientX;
              st.lastActiveMouseY = e.clientY;
              noteUserPresence(st, moved >= 36);
            }
          }

          function onWinKeyDown() {
            noteUserPresence(stRef.current, true);
          }

          function onHover() {
            const st = stRef.current;
            if (st.dragging || st.flight || st.activeProp !== 'none') return;
            st.mouseStillSec = 0;
            if (st.isSnoozing) {
              st.isSnoozing = false; st.animPhase = 'stretch'; st.nextPhase = 'idle'; st.frameIdx = 0;
              st.didFirstBeat = false; scheduleNextBeat(st, 'first');
            } else if (st.runningCount === 0 && !st.pending && !st.failed && ['idle', 'walk_left', 'walk_right'].indexOf(st.animPhase) >= 0) {
              st.animPhase = 'wave'; st.nextPhase = 'idle'; st.frameIdx = 0;
            }
          }

          function onClick() {
            const st = stRef.current;
            if (performance.now() < st.suppressClickUntil) return;
            if (st.dragging || st.flight || st.activeProp !== 'none') return;
            st.mouseStillSec = 0;
            if (st.isSnoozing) {
              st.isSnoozing = false; st.animPhase = 'stretch'; st.nextPhase = 'idle'; st.frameIdx = 0;
              st.didFirstBeat = false; scheduleNextBeat(st, 'first');
              return;
            }
            if (st.runningCount === 0 && !st.pending) {
              cancelIdleShow(st);
              st.animPhase = 'jump'; st.nextPhase = 'idle'; st.frameIdx = 0;
            }
          }

          function onDoubleClick() {
            const st = stRef.current;
            if (performance.now() < st.suppressClickUntil) return;
            if (st.dragging || st.flight || st.runningCount > 0 || st.compacting) return;
            st.mouseStillSec = 0;
            st.isSnoozing = false;
            cancelIdleShow(st);
            st.wantIdleHeadphones = false; setActiveProp(st, 'none');
            st.animPhase = 'ready'; st.nextPhase = 'idle'; st.frameIdx = 0;
          }

          function onContextMenu(e) {
            e.preventDefault();
            const st = stRef.current;
            if (st.dragging || st.flight || !hasSprite('rim_duck')) return;
            st.mouseStillSec = 0;
            st.isSnoozing = false;
            cancelIdleShow(st);
            st.animPhase = 'rim_duck';
            st.nextPhase = st.activeProp === 'none' ? desiredBarePhase(st) : propLoopPhase(st.activeProp);
            st.frameIdx = 0;
          }

          hitbox.addEventListener('pointerdown', onPointerDown);
          hitbox.addEventListener('lostpointercapture', onPointerCancel);
          hitbox.addEventListener('mouseenter', onHover);
          hitbox.addEventListener('click', onClick);
          hitbox.addEventListener('dblclick', onDoubleClick);
          hitbox.addEventListener('contextmenu', onContextMenu);
          window.addEventListener('mousemove', onWinMouseMove, { passive: true });
          window.addEventListener('keydown', onWinKeyDown, { passive: true });
          window.addEventListener('blur', onWindowBlur);

          function maybeStartCloud(st) {
            if (shared.cloudPlayed) return;
            if (!hasSprite('cloud_ride')) {
              shared.cloudPlayed = true;
              if (st.animPhase === 'cloud_ride') st.animPhase = 'idle';
              return;
            }
            const tm0 = getTrackMetrics();
            if (tm0.visible && tm0.rect.width > 80 && tm0.rect.top > 60) {
              shared.cloudPlayed = true;
              const sx = Math.max(16, tm0.homeX - 220);
              const sy = Math.max(48, tm0.topY - 140);
              st.flight = { kind: 'cloud', sx, sy, ex: tm0.homeX, ey: tm0.topY - 4, x: sx, y: sy, t: 0, dur: 1.75, smokeAcc: 0, tilt: 0 };
              st.animPhase = 'cloud_ride';
            }
          }

          function loop(ts) {
            rafId = window.requestAnimationFrame(loop);
            const st = stRef.current;
            maybeStartCloud(st);
            const dt = Math.min(0.05, Math.max(0, (ts - lastMoveTs) / 1000));
            lastMoveTs = ts;
            stepParticles(dt);

            if (st.dragging) {
              st.dragTilt += (st.targetTilt - st.dragTilt) * Math.min(1, dt * 14);
              st.targetTilt *= Math.pow(0.08, dt);
              canvas.style.transform = 'rotate(' + st.dragTilt.toFixed(1) + 'deg)';
            } else if (st.flight) {
              st.dragTilt += ((st.flight.tilt || 0) - st.dragTilt) * Math.min(1, dt * 10);
              canvas.style.transform = Math.abs(st.dragTilt) < 0.2 ? '' : 'rotate(' + st.dragTilt.toFixed(1) + 'deg)';
            } else if (Math.abs(st.dragTilt) > 0.1) {
              st.dragTilt *= Math.pow(0.01, dt);
              canvas.style.transform = Math.abs(st.dragTilt) < 0.2 ? '' : 'rotate(' + st.dragTilt.toFixed(1) + 'deg)';
            }

            if (st.flight && !st.dragging) {
              stepFlight(st, dt);
            }

            const pureIdle = !st.dragging && !st.flight && !st.suspendedWork && !st.propBeatTimer
              && !st.compacting && st.runningCount === 0 && !st.pending && !st.failed && !st.completed
              && !st.isSnoozing && st.activeProp === 'none';

            // True AFK stillness clock (clawd-on-desk pattern: ONLY advances while mouse & keyboard are still!)
            if (!st.dragging && !st.flight && !st.suspendedWork && !st.compacting && st.runningCount === 0 && !st.pending && !st.failed && !st.completed && !st.isSnoozing) {
              st.mouseStillSec += dt;
            }
            if (pureIdle && st.animPhase === 'idle' && st.nextBeatSec > 0) {
              st.nextBeatSec -= dt;
            }

            if (pureIdle && (st.animPhase === 'walk_left' || st.animPhase === 'walk_right')) {
              const tm = getTrackMetrics();
              if (tm.visible) {
                const span = Math.max(1, tm.maxX - tm.minX);
                const speed = (st.roamState === 'scoot_left') ? 38 : (st.roamState === 'return_home') ? 24 : 26;
                const cur = tm.minX + span * st.relX;
                const next = clamp(cur + (st.animPhase === 'walk_right' ? speed * dt : -speed * dt), tm.minX, tm.maxX);
                const prevRel = st.relX;
                st.relX = (next - tm.minX) / span;
                const crossedMid = st.midStopRel >= 0 && (
                  (st.animPhase === 'walk_left' && prevRel >= st.midStopRel && st.relX <= st.midStopRel) ||
                  (st.animPhase === 'walk_right' && prevRel <= st.midStopRel && st.relX >= st.midStopRel)
                );
                if (st.roamState === 'scoot_left' && st.relX <= st.strollTargetRel + 0.015) {
                  st.relX = st.strollTargetRel;
                  st.roamState = 'stroll_pause';
                  const pend = st.pendingIdleShow;
                  st.pendingIdleShow = '';
                  st.codingLoops = 0;
                  st.frameIdx = 0;
                  if (pend === 'christmas_gift') {
                    st.animPhase = 'christmas_gift'; st.nextPhase = 'idle';
                  } else if (pend === 'laptop_coding') {
                    st.animPhase = 'enter_laptop_coding'; st.nextPhase = 'idle';
                  } else {
                    st.animPhase = 'idle'; scheduleNextBeat(st, 'pause');
                  }
                } else if (crossedMid) {
                  // Mid-walk stop: either play an in-place idle animation OR pause quietly right on the spot!
                  const mode = st.midStopMode;
                  st.midStopRel = -1;
                  st.midStopMode = '';
                  st.roamState = 'stroll_pause';
                  if (mode === 'show') {
                    st.didStrollShow = true;
                    if (!startIdleShow(st, pickIdleShow(st, true))) {
                      st.animPhase = 'idle'; st.frameIdx = 0; scheduleNextBeat(st, 'pause');
                    }
                  } else {
                    st.animPhase = 'idle'; st.frameIdx = 0; scheduleNextBeat(st, 'pause');
                  }
                } else if (st.roamState === 'stroll_out' && Math.abs(st.relX - st.strollTargetRel) < 0.020) {
                  st.relX = st.strollTargetRel;
                  st.midStopRel = -1;
                  st.midStopMode = '';
                  st.roamState = 'stroll_pause'; st.animPhase = 'idle'; st.frameIdx = 0;
                  scheduleNextBeat(st, 'pause');
                } else if (st.roamState === 'return_home' && st.relX >= st.strollTargetRel - 0.015) {
                  st.midStopRel = -1;
                  st.midStopMode = '';
                  if (st.strollTargetRel >= 0.985 || st.relX >= 0.985) {
                    st.relX = 1.0; st.roamState = 'home'; st.didStrollShow = false; st.animPhase = 'idle'; st.frameIdx = 0;
                    scheduleNextBeat(st, 'steady');
                  } else {
                    // Finished a <= 40% return leg; pause peacefully before continuing home!
                    st.relX = st.strollTargetRel; st.roamState = 'stroll_pause'; st.animPhase = 'idle'; st.frameIdx = 0;
                    scheduleNextBeat(st, 'pause');
                  }
                }
              }
            }
            applyActorPos();

            if (ts - lastSpinTs >= 120) {
              lastSpinTs = ts;
              st.spinIdx++;
              updateChipUi();
            }

            const ap = st.animPhase;
            const stepMs = (ap === 'jump' && st.forcedJumpFrame >= 0) ? 30
              : (ap === 'enter_laptop_coding' || ap === 'exit_laptop_coding') ? 95
              : (ap === 'laptop_coding') ? 105
              : (ap === 'build_snowman' || ap === 'christmas_gift') ? 135
              : (ap.indexOf('enter_') === 0 || ap.indexOf('exit_') === 0) ? 88
              : (ap === 'juggle') ? 76
              : (ap === 'typing' || ap === 'sweep') ? 94
              : (ap === 'jetpack' || ap === 'jetpack_brake' || ap === 'freefall') ? 75
              : (ap === 'wings') ? 88
              : (ap === 'headphones') ? 135
              : (ap === 'parachute' || ap === 'cloud_ride' || ap === 'ta_da' || ap === 'jetpack_land' || ap === 'parachute_land') ? 115
              : (ap === 'rim_duck' || ap === 'weights') ? 140
              : (ap === 'idle') ? 205
              : (ap === 'snooze') ? 230
              : 105;
            if (ts - lastAnimTs < stepMs || !ctx) return;
            lastAnimTs = ts;

            ctx.clearRect(0, 0, canvas.width, canvas.height);

            if (st.dragging) {
              const nm = hasSprite('drag_dangle') ? 'drag_dangle' : 'jump';
              drawSpriteFrame(ctx, frameOf(nm, st.frameIdx), scale, false, nm, st.frameIdx);
              st.frameIdx++;
              return;
            }

            if (pureIdle && st.animPhase === 'idle') {
              // Sleep ONLY after 120s (2 full minutes) of real mouse & keyboard stillness (never while user is active!)
              if (st.mouseStillSec >= 120 && st.roamState === 'home') {
                st.isSnoozing = true; st.animPhase = 'snooze'; st.frameIdx = 0;
              } else if (st.mouseStillSec >= 120 && st.roamState === 'stroll_pause') {
                startShortWalk(st, 1.0, 'return_home', false);
              } else if (st.nextBeatSec <= 0) {
                if (st.roamState === 'home') {
                  // Calm companion beat (every 24-42s): ~65% idle animation, ~35% leisurely 13-40% stroll!
                  st.didFirstBeat = true;
                  if (!roamEnabled || Math.random() < 0.65) {
                    if (!startIdleShow(st, pickIdleShow(st, false))) {
                      scheduleNextBeat(st, 'steady');
                    }
                  } else {
                    st.didStrollShow = false;
                    startShortWalk(st, pickShortStrollTarget(st.relX, true), 'stroll_out', true);
                  }
                } else if (st.roamState === 'stroll_pause') {
                  const r = Math.random();
                  if (!st.didStrollShow && r < 0.42) {
                    st.didStrollShow = true;
                    if (!startIdleShow(st, pickIdleShow(st, false))) {
                      startShortWalk(st, 1.0, 'return_home', false);
                    }
                  } else {
                    startShortWalk(st, 1.0, 'return_home', !st.didStrollShow);
                  }
                }
              }
            } else if (st.wantIdleHeadphones && !st.compacting && st.runningCount === 0 && st.animPhase === 'headphones') {
              st.chillTicks--;
              if (st.chillTicks <= 0) {
                st.wantIdleHeadphones = false;
                scheduleNextBeat(st, st.relX < 0.985 ? 'pause' : 'steady');
                reconcile(st, false);
              }
            }

            let grid = null;
            let activeName = st.animPhase;
            let activeIdx = st.frameIdx;

            if (ap === 'enter_laptop' || ap === 'enter_juggle' || ap === 'enter_sweep' || ap === 'enter_headphones') {
              const n = countOf(ap);
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf(ap, activeIdx);
              st.frameIdx++;
              setChipLift(ap === 'enter_juggle' ? 14 * scale : (ap === 'enter_laptop' && activeIdx === 7) ? 5 * scale : ap === 'enter_headphones' ? 3 * scale : 0);
              if (st.frameIdx >= n) { st.animPhase = propLoopPhase(st.activeProp); st.frameIdx = 0; st.typingCycles = 0; }
            } else if (ap === 'exit_laptop' || ap === 'exit_juggle' || ap === 'exit_sweep' || ap === 'exit_headphones') {
              const n = countOf(ap);
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf(ap, activeIdx);
              st.frameIdx++;
              setChipLift(ap === 'exit_juggle' ? 8 * scale : 0);
              if (st.frameIdx >= n) {
                setActiveProp(st, 'none'); st.animPhase = 'idle'; st.frameIdx = 0; setChipLift(0);
                reconcile(st, false);
              }
            } else if (ap === 'build_snowman' || ap === 'christmas_gift') {
              setChipLift(0);
              const n = countOf(ap);
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf(ap, activeIdx);
              st.frameIdx++;
              if (st.frameIdx >= n) {
                st.animPhase = 'idle'; st.frameIdx = 0;
                scheduleNextBeat(st, st.roamState === 'stroll_pause' ? 'pause' : 'steady');
                if (!st.suspendedWork) reconcile(st, false);
              }
            } else if (ap === 'enter_laptop_coding') {
              setChipLift(0);
              const n = countOf(ap);
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf(ap, activeIdx);
              st.frameIdx++;
              if (st.frameIdx >= n) { st.animPhase = 'laptop_coding'; st.frameIdx = 0; st.codingLoops = 0; }
            } else if (ap === 'laptop_coding') {
              setChipLift(0);
              const n = countOf(ap);
              activeIdx = st.frameIdx % n;
              grid = frameOf(ap, activeIdx);
              st.frameIdx++;
              if (st.frameIdx >= n) {
                st.frameIdx = 0; st.codingLoops++;
                if (st.codingLoops >= 2) { st.animPhase = 'exit_laptop_coding'; st.frameIdx = 0; }
              }
            } else if (ap === 'exit_laptop_coding') {
              setChipLift(0);
              const n = countOf(ap);
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf(ap, activeIdx);
              st.frameIdx++;
              if (st.frameIdx >= n) {
                st.animPhase = 'idle'; st.frameIdx = 0;
                scheduleNextBeat(st, st.roamState === 'stroll_pause' ? 'pause' : 'steady');
                if (!st.suspendedWork) reconcile(st, false);
              }
            } else if (ap === 'jump' && st.forcedJumpFrame >= 0) {
              activeIdx = Math.min(st.forcedJumpFrame, countOf('jump') - 1);
              grid = frameOf('jump', activeIdx);
              setChipLift(0);
            } else if (['stretch', 'wave', 'jump', 'cloud_hop', 'ta_da', 'jetpack_land', 'parachute_land', 'land_dust', 'rim_duck'].indexOf(ap) >= 0) {
              const n = countOf(ap);
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf(ap, activeIdx);
              st.frameIdx++;
              setChipLift(ap === 'jump' ? (JUMP_LIFT[activeIdx] || 0) * scale : 0);
              if (st.frameIdx >= n) {
                st.animPhase = st.nextPhase; st.frameIdx = 0; setChipLift(0);
                if (!st.suspendedWork) reconcile(st, false);
              }
            } else if (ap === 'weights') {
              setChipLift(0);
              const n = countOf('weights');
              grid = frameOf('weights', st.frameIdx); st.frameIdx++;
              if (st.frameIdx >= n * 2) {
                st.animPhase = 'idle'; st.frameIdx = 0;
                scheduleNextBeat(st, st.roamState === 'stroll_pause' ? 'pause' : 'steady');
              }
            } else if (ap === 'typing') {
              setChipLift(0);
              const n = countOf('typing');
              const idx = st.frameIdx % n;
              if (idx === 0 && st.frameIdx > 0) st.typingCycles++;
              if (st.typingCycles > 0 && st.typingCycles % 3 === 0 && idx === 4) {
                activeName = 'typing_blink'; activeIdx = 0;
                grid = frameOf('typing_blink', 0);
              } else {
                activeName = 'typing'; activeIdx = idx;
                grid = frameOf('typing', idx);
              }
              st.frameIdx++;
            } else if (ap === 'juggle') {
              setChipLift(14 * scale);
              grid = frameOf('juggle', st.frameIdx); st.frameIdx++;
            } else if (ap === 'headphones') {
              setChipLift(st.compacting ? 3 * scale : 0);
              grid = frameOf('headphones', st.frameIdx); st.frameIdx++;
            } else if (ap === 'sweep') {
              setChipLift(0);
              grid = frameOf('sweep', st.frameIdx); st.frameIdx++;
            } else if (ap === 'ready') {
              const n = countOf('ready');
              activeIdx = st.frameIdx % n;
              grid = frameOf('ready', activeIdx); st.frameIdx++;
              setChipLift((READY_LIFT[activeIdx] || 0) * scale);
              if (st.frameIdx >= n * 2 && !st.completed) { st.animPhase = 'idle'; st.frameIdx = 0; setChipLift(0); }
            } else if (ap === 'idle') {
              setChipLift(0);
              const li = getGazeIdx(ts);
              if (li >= 0) {
                activeName = 'look16'; activeIdx = li;
                grid = frameOf('look16', li);
              } else {
                activeName = 'idle'; activeIdx = st.frameIdx;
                grid = frameOf('idle', st.frameIdx); st.frameIdx++;
              }
            } else {
              setChipLift(0);
              grid = frameOf(ap, st.frameIdx); st.frameIdx++;
            }

            drawSpriteFrame(ctx, grid, scale, false, activeName, activeIdx);
          }

          applyActorPos();
          rafId = window.requestAnimationFrame(loop);

          return () => {
            window.cancelAnimationFrame(rafId);
            detachDragWinListeners();
            window.removeEventListener('mousemove', onWinMouseMove);
            window.removeEventListener('keydown', onWinKeyDown);
            window.removeEventListener('blur', onWindowBlur);
            hitbox.removeEventListener('pointerdown', onPointerDown);
            hitbox.removeEventListener('lostpointercapture', onPointerCancel);
            hitbox.removeEventListener('mouseenter', onHover);
            hitbox.removeEventListener('click', onClick);
            hitbox.removeEventListener('dblclick', onDoubleClick);
            hitbox.removeEventListener('contextmenu', onContextMenu);
            const st = stRef.current;
            clearPropBeat(st);
            if (st.resumeTimer) clearTimeout(st.resumeTimer);
            if (st.completedTimer) clearTimeout(st.completedTimer);
            if (overlay.parentNode) overlay.parentNode.removeChild(overlay);
          };
        }, []);

        // Render ONLY the 1px invisible anchor marker inside the DSH slot -> zero scroll/reflow impact!
        return h('div', { ref: anchorRef, style: anchorStyle, 'aria-hidden': 'true' });
      };
    }

    return {
      inject: ['slots'],
      apply(ctx, config) {
        const rawPlacement = config && config.placement ? String(config.placement) : 'input-overlay';
        const slotKey = (rawPlacement === 'shell-overlay')
          ? 'shell.overlay'
          : (rawPlacement === 'composer-dock' ? 'conversation.input.dock' : 'conversation.input.overlay');
        const shared = { cloudPlayed: false, activeProp: 'none', relX: 1.0, roamState: 'home', high: 0, low: 0 };
        const Component = createClawdComponent(config || {}, shared);
        ctx.slots.inject(slotKey, () => ctx.slots.register({
          name: slotKey,
          id: 'clawd-pet',
          order: 10,
        }, Component));
      },
    };
  },
});
