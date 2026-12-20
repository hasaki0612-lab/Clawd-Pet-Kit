// SPDX-License-Identifier: MIT-0
// Official DeepSeek Harness Client Plugin (@local/clawd-pet).
// Registers into `conversation.input.dock` (default: compact pet along top edge of Composer)
// or `shell.overlay` (via Config.placement = 'shell-overlay').
// Driven strictly by public `useSessionStatus` hook; zero DOM injection, zero log scraping.
window.__ModuleLoader__.load({
  id: '@local/clawd-pet',
  factory(require) {
    const React = require('react');
    const h = React.createElement;

    // Replaced by private bundle builder with clean 36x32 pixel frames, OR by pack.py with a user's 8x11 atlas PNG data URL.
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
    };

    const SPINNER = ['\u00B7', '\u2722', '\u2733', '\u2736', '\u273B', '\u273D', '\u273D', '\u273B', '\u2736', '\u2733', '\u2722', '\u00B7'];
    const VERBS = ['Clauding\u2026', 'Tinkering\u2026', 'Percolating\u2026', 'Cogitating\u2026', 'Brewing\u2026', 'Simmering\u2026'];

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
        if (drawAtlasFrame(ctx, animName || 'idle', idx || 0, Math.round(36 * scale), Math.round(32 * scale), flipX)) {
          return;
        }
      }
      if (!grid) {
        // Minimal MIT-0 placeholder dot when built without user artwork
        ctx.fillStyle = '#D87656';
        ctx.fillRect(10 * scale, 16 * scale, 16 * scale, 12 * scale);
        ctx.fillStyle = '#000000';
        ctx.fillRect(13 * scale, 19 * scale, 2 * scale, 2 * scale);
        ctx.fillRect(21 * scale, 19 * scale, 2 * scale, 2 * scale);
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

    function readDerivedStatus(snapshot, sessionId) {
      const out = { running: false, pending: false, failed: false, completed: false };
      if (!snapshot) return out;

      function absorb(rec) {
        if (!rec || typeof rec !== 'object') return;
        if (rec.running) out.running = true;
        if (rec.pendingInteraction) out.pending = true;
        if (rec.completionFailed) out.failed = true;
        if (rec.completionUnread && !rec.completionFailed) out.completed = true;
      }

      if (sessionId) {
        if (typeof snapshot.get === 'function') {
          absorb(snapshot.get(sessionId));
          return out;
        }
        if (Object.prototype.hasOwnProperty.call(snapshot, sessionId)) {
          absorb(snapshot[sessionId]);
          return out;
        }
      }

      if (typeof snapshot.values === 'function') {
        for (const rec of snapshot.values()) absorb(rec);
      } else if (typeof snapshot === 'object') {
        for (const key of Object.keys(snapshot)) absorb(snapshot[key]);
      }
      return out;
    }

    function createClawdComponent(pluginConfig) {
      const placement = (pluginConfig && pluginConfig.placement === 'shell-overlay') ? 'shell-overlay' : 'input-dock';
      const roamEnabled = pluginConfig && typeof pluginConfig.roam === 'boolean' ? pluginConfig.roam : true;
      const showChip = pluginConfig && typeof pluginConfig.showStatusChip === 'boolean' ? pluginConfig.showStatusChip : true;
      const scale = Math.max(1.5, Math.min(3, Number(pluginConfig && pluginConfig.scale) || 2));

      const spriteW = Math.round(36 * scale);
      const spriteH = Math.round(32 * scale);

      return function ClawdPetView(props) {
        const sessionId = props && props.sessionId ? props.sessionId : undefined;
        const useSessionStatus = props && typeof props.useSessionStatus === 'function' ? props.useSessionStatus : null;
        const statusSnapshot = useSessionStatus ? useSessionStatus((s) => s) : null;
        const derived = readDerivedStatus(statusSnapshot, sessionId);

        const trackRef = React.useRef(null);
        const actorRef = React.useRef(null);
        const canvasRef = React.useRef(null);
        const chipRef = React.useRef(null);

        const stRef = React.useRef({
          running: false,
          pending: false,
          failed: false,
          completed: false,
          animPhase: 'idle',
          nextPhase: 'idle',
          frameIdx: 0,
          typingCycles: 0,
          hasLaptopOut: false,
          isSnoozing: false,
          dockEdge: null,
          petX: 48,
          initializedX: false,
          patrolDir: 0,
          patrolTicks: 24,
          idleTicks: 0,
          dragging: false,
          mouseX: -9999,
          mouseY: -9999,
          lastLookIdx: -1,
          lastLookTs: 0,
          spinIdx: 0,
          verbIdx: 0,
        });

        // Synchronize live session status transitions (edge-triggered one-shot pull-out & stow!)
        React.useEffect(() => {
          const st = stRef.current;
          const prevRunning = st.running;
          st.running = derived.running;
          st.pending = derived.pending;
          st.failed = derived.failed;
          st.completed = derived.completed;

          if (derived.running && !prevRunning) {
            st.idleTicks = 0;
            st.patrolDir = 0;
            st.dockEdge = null;
            st.verbIdx = (st.verbIdx + 1) % VERBS.length;
            if (st.isSnoozing) {
              st.isSnoozing = false;
              st.animPhase = 'stretch';
              st.nextPhase = 'enter_laptop';
              st.frameIdx = 0;
            } else if (!st.hasLaptopOut) {
              st.animPhase = 'enter_laptop';
              st.frameIdx = 0;
              st.hasLaptopOut = true;
            } else {
              st.animPhase = 'typing';
            }
          } else if (!derived.running && (prevRunning || st.hasLaptopOut)) {
            st.patrolDir = 0;
            st.isSnoozing = false;
            const target = derived.pending ? 'waiting'
              : derived.failed ? 'blocked'
              : derived.completed ? 'ready'
              : 'idle';
            st.animPhase = 'exit_laptop';
            st.nextPhase = target;
            st.frameIdx = 0;
            st.hasLaptopOut = false;
          } else if (!derived.running) {
            if (derived.pending && st.animPhase !== 'waiting') {
              st.patrolDir = 0; st.isSnoozing = false; st.animPhase = 'waiting'; st.frameIdx = 0;
            } else if (derived.failed && st.animPhase !== 'blocked') {
              st.patrolDir = 0; st.isSnoozing = false; st.animPhase = 'blocked'; st.frameIdx = 0;
            } else if (derived.completed && st.animPhase !== 'ready') {
              st.patrolDir = 0; st.isSnoozing = false; st.animPhase = 'ready'; st.frameIdx = 0;
            } else if (!derived.pending && !derived.failed && !derived.completed
              && (st.animPhase === 'waiting' || st.animPhase === 'blocked')) {
              st.animPhase = 'idle'; st.frameIdx = 0;
            }
          }
        }, [derived.running, derived.pending, derived.failed, derived.completed]);

        React.useEffect(() => {
          let rafId = 0;
          let lastMoveTs = performance.now();
          let lastAnimTs = 0;
          let lastSpinTs = 0;

          function onWinMouseMove(e) {
            stRef.current.mouseX = e.clientX;
            stRef.current.mouseY = e.clientY;
          }
          window.addEventListener('mousemove', onWinMouseMove, { passive: true });

          function getBounds() {
            const tr = trackRef.current;
            const width = tr ? tr.clientWidth : window.innerWidth;
            return { minX: 6, maxX: Math.max(6, width - spriteW - 6) };
          }

          function syncPosition() {
            const actor = actorRef.current;
            if (!actor) return;
            const b = getBounds();
            const st = stRef.current;
            if (!st.initializedX && b.maxX > 20) {
              st.petX = Math.max(b.minX, b.maxX - 36);
              st.initializedX = true;
            }
            if (st.dockEdge === 'left') {
              actor.style.left = '0px';
            } else if (st.dockEdge === 'right') {
              actor.style.left = Math.round(b.maxX + 6) + 'px';
            } else {
              st.petX = Math.max(b.minX, Math.min(b.maxX, st.petX));
              actor.style.left = Math.round(st.petX) + 'px';
            }
          }

          function updateChipUi() {
            const el = chipRef.current;
            if (!el) return;
            const st = stRef.current;
            if (!showChip) {
              el.style.opacity = '0';
              return;
            }
            if (st.running) {
              el.textContent = SPINNER[st.spinIdx % SPINNER.length] + ' ' + VERBS[st.verbIdx % VERBS.length];
              el.style.color = '#D87656';
              el.style.borderColor = 'rgba(216,118,86,0.42)';
              el.style.opacity = '1';
            } else if (st.pending) {
              el.textContent = '? Waiting';
              el.style.color = '#D48A17';
              el.style.borderColor = 'rgba(212,138,23,0.45)';
              el.style.opacity = '1';
            } else if (st.failed) {
              el.textContent = '\u23FA Error';
              el.style.color = '#C93B4E';
              el.style.borderColor = 'rgba(201,59,78,0.45)';
              el.style.opacity = '1';
            } else if (st.completed) {
              el.textContent = '\u2713 Done';
              el.style.color = '#26935E';
              el.style.borderColor = 'rgba(38,147,94,0.45)';
              el.style.opacity = '1';
            } else {
              el.style.opacity = '0';
            }
          }

          function getGazeIdx(now) {
            const canvas = canvasRef.current;
            if (!canvas) return -1;
            const st = stRef.current;
            const r = canvas.getBoundingClientRect();
            const cx = r.left + r.width * 0.5;
            const cy = r.top + r.height * 0.58;
            const dx = st.mouseX - cx;
            const dy = st.mouseY - cy;
            const dist = Math.hypot(dx, dy);
            if (dist < 22 || dist > 380) {
              st.lastLookIdx = -1;
              return -1;
            }
            let deg = Math.atan2(dy, dx) * 180 / Math.PI;
            if (deg < 0) deg += 360;
            const cand = Math.round(deg / 22.5) % 16;
            if (st.lastLookIdx >= 0 && cand !== st.lastLookIdx) {
              const prevCenter = st.lastLookIdx * 22.5;
              let diff = Math.abs(deg - prevCenter);
              if (diff > 180) diff = 360 - diff;
              if (diff < 16.25 || (now - st.lastLookTs) < 60) {
                return st.lastLookIdx;
              }
            }
            if (cand !== st.lastLookIdx) {
              st.lastLookIdx = cand;
              st.lastLookTs = now;
            }
            return st.lastLookIdx;
          }

          function frameOf(name, idx) {
            if (!SPRITE_DATA || !SPRITE_DATA.anims) return null;
            const arr = SPRITE_DATA.anims[name] || SPRITE_DATA.anims.idle;
            if (!arr || !arr.length) return null;
            return arr[idx % arr.length];
          }

          function countOf(name) {
            if (SPRITE_DATA && SPRITE_DATA.anims && SPRITE_DATA.anims[name]) {
              return SPRITE_DATA.anims[name].length;
            }
            if (ATLAS_DATA_URL && ATLAS_ROW_MAP[name]) {
              return ATLAS_ROW_MAP[name][1];
            }
            return 1;
          }

          function loop(ts) {
            rafId = window.requestAnimationFrame(loop);
            const st = stRef.current;
            const dt = Math.min(0.05, Math.max(0, (ts - lastMoveTs) / 1000));
            lastMoveTs = ts;

            const freeIdle = !st.running && !st.pending && !st.failed && !st.completed && !st.isSnoozing && !st.dockEdge;
            if (!st.dragging && roamEnabled && freeIdle && (st.animPhase === 'walk_right' || st.animPhase === 'walk_left')) {
              const b = getBounds();
              const speed = 34; // calm px/sec along composer top edge
              st.petX += (st.animPhase === 'walk_right' ? speed * dt : -speed * dt);
              if (st.petX <= b.minX) { st.petX = b.minX; st.animPhase = 'walk_right'; st.patrolDir = 1; }
              if (st.petX >= b.maxX) { st.petX = b.maxX; st.animPhase = 'walk_left'; st.patrolDir = -1; }
            }
            syncPosition();

            if (ts - lastSpinTs >= 120) {
              lastSpinTs = ts;
              st.spinIdx++;
              updateChipUi();
            }

            const stepMs = (st.animPhase === 'enter_laptop' || st.animPhase === 'exit_laptop') ? 92
              : (st.animPhase === 'typing') ? 95
              : (st.animPhase === 'idle') ? 220
              : (st.animPhase === 'snooze' || st.animPhase === 'lurk') ? 230
              : 110;
            if (ts - lastAnimTs < stepMs) return;
            lastAnimTs = ts;

            const canvas = canvasRef.current;
            if (!canvas) return;
            const ctx = canvas.getContext('2d');
            if (!ctx) return;
            ctx.clearRect(0, 0, canvas.width, canvas.height);

            if (st.dragging) {
              drawSpriteFrame(ctx, frameOf('jump', 1 + (st.frameIdx % 2)), scale, false, 'jump', 1 + (st.frameIdx % 2));
              st.frameIdx++;
              return;
            }

            if (freeIdle && (st.animPhase === 'idle' || st.animPhase === 'walk_left' || st.animPhase === 'walk_right')) {
              st.idleTicks++;
              if (roamEnabled) {
                st.patrolTicks--;
                if (st.patrolTicks <= 0) {
                  if (st.patrolDir === 0) {
                    st.patrolDir = Math.random() < 0.5 ? -1 : 1;
                    st.animPhase = st.patrolDir > 0 ? 'walk_right' : 'walk_left';
                    st.patrolTicks = 16 + Math.floor(Math.random() * 22);
                  } else {
                    st.patrolDir = 0;
                    st.animPhase = 'idle';
                    st.patrolTicks = 18 + Math.floor(Math.random() * 20);
                  }
                }
              }
              if (st.idleTicks > 340 && st.patrolDir === 0) {
                st.isSnoozing = true;
                st.animPhase = 'snooze';
                st.frameIdx = 0;
              }
            }

            let grid = null;
            let activeName = st.animPhase;
            let activeIdx = st.frameIdx;
            const flipX = (st.dockEdge === 'right' && st.animPhase === 'lurk');

            if (st.animPhase === 'enter_laptop') {
              const n = countOf('enter_laptop');
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf('enter_laptop', activeIdx);
              st.frameIdx++;
              if (st.frameIdx >= n) { st.animPhase = 'typing'; st.frameIdx = 0; st.typingCycles = 0; }
            } else if (st.animPhase === 'exit_laptop') {
              const n = countOf('exit_laptop');
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf('exit_laptop', activeIdx);
              st.frameIdx++;
              if (st.frameIdx >= n) { st.animPhase = st.nextPhase; st.frameIdx = 0; }
            } else if (st.animPhase === 'stretch' || st.animPhase === 'wave' || st.animPhase === 'jump') {
              const n = countOf(st.animPhase);
              activeIdx = Math.min(st.frameIdx, n - 1);
              grid = frameOf(st.animPhase, activeIdx);
              st.frameIdx++;
              if (st.frameIdx >= n) {
                st.animPhase = st.nextPhase;
                if (st.animPhase === 'enter_laptop') st.hasLaptopOut = true;
                st.frameIdx = 0;
              }
            } else if (st.animPhase === 'typing') {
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
            } else if (st.animPhase === 'ready') {
              const n = countOf('ready');
              activeIdx = st.frameIdx % n;
              grid = frameOf('ready', activeIdx);
              st.frameIdx++;
              if (st.frameIdx >= n * 2 && !st.completed) { st.animPhase = 'idle'; st.frameIdx = 0; }
            } else if (st.animPhase === 'idle') {
              const li = getGazeIdx(ts);
              if (li >= 0) {
                activeName = 'look16'; activeIdx = li;
                grid = frameOf('look16', li);
              } else {
                activeName = 'idle'; activeIdx = st.frameIdx;
                grid = frameOf('idle', st.frameIdx);
                st.frameIdx++;
              }
            } else {
              grid = frameOf(st.animPhase, st.frameIdx);
              st.frameIdx++;
            }

            drawSpriteFrame(ctx, grid, scale, flipX, activeName, activeIdx);
          }

          syncPosition();
          rafId = window.requestAnimationFrame(loop);

          return () => {
            window.cancelAnimationFrame(rafId);
            window.removeEventListener('mousemove', onWinMouseMove);
          };
        }, []);

        function onHover() {
          const st = stRef.current;
          if (st.dragging) return;
          st.idleTicks = 0;
          if (st.isSnoozing) {
            st.isSnoozing = false; st.animPhase = 'stretch'; st.nextPhase = 'idle'; st.frameIdx = 0;
          } else if (!st.running && !st.pending && !st.failed
            && (st.animPhase === 'idle' || st.animPhase === 'walk_left' || st.animPhase === 'walk_right')) {
            st.patrolDir = 0; st.animPhase = 'wave'; st.nextPhase = 'idle'; st.frameIdx = 0;
          }
        }

        function onClick() {
          const st = stRef.current;
          if (st.dragging) return;
          st.idleTicks = 0;
          if (st.isSnoozing) {
            st.isSnoozing = false; st.animPhase = 'stretch'; st.nextPhase = 'idle'; st.frameIdx = 0;
            return;
          }
          if (!st.running && !st.pending) {
            st.dockEdge = null; st.patrolDir = 0;
            st.animPhase = 'jump'; st.nextPhase = 'idle'; st.frameIdx = 0;
          }
        }

        function onDoubleClick() {
          const st = stRef.current;
          st.idleTicks = 0;
          if (!st.running) {
            st.dockEdge = null; st.patrolDir = 0;
            st.animPhase = 'ready'; st.nextPhase = 'idle'; st.frameIdx = 0;
          }
        }

        function onMouseDown(e) {
          if (e.button !== 0) return;
          const st = stRef.current;
          const startX = e.clientX;
          const origPetX = st.petX;
          let moved = false;

          function onMove(ev) {
            const dx = ev.clientX - startX;
            if (!moved && Math.abs(dx) > 5) {
              moved = true; st.dragging = true; st.dockEdge = null; st.patrolDir = 0;
            }
            if (moved) {
              st.petX = origPetX + dx;
            }
          }
          function onUp() {
            window.removeEventListener('mousemove', onMove);
            window.removeEventListener('mouseup', onUp);
            if (st.dragging) {
              setTimeout(() => { st.dragging = false; }, 40);
              const tr = trackRef.current;
              const maxX = tr ? Math.max(6, tr.clientWidth - spriteW - 6) : 300;
              if (st.petX <= 10) { st.dockEdge = 'left'; st.animPhase = 'lurk'; st.frameIdx = 0; }
              else if (st.petX >= maxX - 10) { st.dockEdge = 'right'; st.animPhase = 'lurk'; st.frameIdx = 0; }
            }
          }
          window.addEventListener('mousemove', onMove);
          window.addEventListener('mouseup', onUp);
        }

        // Track style:
        // - input-dock: sits directly on top edge of Composer card, zero vertical clipping, feet touch rim!
        // - shell-overlay: anchored strictly by CSS `bottom: 8px` (NEVER off-screen!)
        const trackStyle = placement === 'shell-overlay'
          ? {
              position: 'fixed',
              left: 0,
              right: 0,
              bottom: '8px',
              height: spriteH + 'px',
              pointerEvents: 'none',
              overflow: 'visible',
              zIndex: 40,
            }
          : {
              position: 'relative',
              width: '100%',
              height: Math.round(spriteH - 4 * scale) + 'px', // feet rest cleanly on Composer top border!
              marginBottom: '-2px',
              pointerEvents: 'none',
              overflow: 'visible',
              userSelect: 'none',
            };

        const actorStyle = {
          position: 'absolute',
          bottom: '0px',
          left: '48px',
          width: spriteW + 'px',
          height: spriteH + 'px',
          pointerEvents: 'auto',
          cursor: 'grab',
          userSelect: 'none',
        };

        // Detached absolute chip: NEVER pushes canvas horizontally or vertically!
        const chipStyle = {
          position: 'absolute',
          bottom: (spriteH + 3) + 'px',
          left: '50%',
          transform: 'translateX(-50%)',
          padding: '2px 8px',
          borderRadius: '999px',
          background: 'rgba(24, 26, 32, 0.90)',
          border: '1px solid rgba(216,118,86,0.40)',
          fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Consolas, monospace',
          fontSize: '11px',
          lineHeight: '16px',
          whiteSpace: 'nowrap',
          pointerEvents: 'none',
          opacity: 0,
          transition: 'opacity 140ms ease',
        };

        return h(
          'div',
          { ref: trackRef, style: trackStyle, 'aria-hidden': 'true' },
          h(
            'div',
            {
              ref: actorRef,
              style: actorStyle,
              onMouseEnter: onHover,
              onClick: onClick,
              onDoubleClick: onDoubleClick,
              onMouseDown: onMouseDown,
            },
            h('div', { ref: chipRef, style: chipStyle }),
            h('canvas', {
              ref: canvasRef,
              width: spriteW,
              height: spriteH,
              style: { display: 'block', imageRendering: 'pixelated', width: spriteW + 'px', height: spriteH + 'px' },
            })
          )
        );
      };
    }

    return {
      inject: ['slots', 'uiSession.sessionStatus'],
      apply(ctx, config) {
        const slotKey = (config && config.placement === 'shell-overlay')
          ? 'shell.overlay'
          : 'conversation.input.dock';
        const Component = createClawdComponent(config || {});
        ctx.slots.inject(slotKey, () => ctx.slots.register({
          name: slotKey,
          id: 'clawd-pet',
          order: 10,
        }, Component));
      },
    };
  },
});
