#!/usr/bin/env node
// SPDX-License-Identifier: MIT-0
// Minimal Antigravity hook bridge for Clawd Standalone Pet (localhost:47831).
import http from 'node:http';

const PORT = Number(process.env.CLAWD_PET_PORT || 47831);

function readStdin() {
  return new Promise((resolve) => {
    let data = '';
    process.stdin.setEncoding('utf8');
    process.stdin.on('data', (chunk) => { data += chunk; });
    process.stdin.on('end', () => resolve(data));
    setTimeout(() => resolve(data), 1200);
  });
}

function mapHookToState(payload) {
  const ev = String(payload.hook_event_name || payload.event || '').toLowerCase();
  const tool = String(payload.tool_name || payload.tool || '');
  const err = Boolean(payload.error || payload.is_error || payload.blocked);

  if (ev.includes('sessionstart')) return { state: 'idle', label: '' };
  if (ev.includes('preinvocation')) return { state: 'running', label: 'Clauding…' };
  if (ev.includes('pretooluse')) {
    if (tool.toLowerCase().includes('ask_question')) {
      return { state: 'needs_input', label: 'Waiting for input' };
    }
    return { state: 'running', label: tool ? `${tool}` : 'Tinkering…' };
  }
  if (ev.includes('posttooluse')) {
    if (err) return { state: 'blocked', label: 'Tool error' };
    return { state: 'running', label: 'Percolating…' };
  }
  if (ev.includes('postinvocation')) {
    return err ? { state: 'blocked', label: 'Turn failed' } : { state: 'ready', label: 'Done' };
  }
  if (ev.includes('stop')) return { state: 'idle', label: '' };
  return null;
}

function postState(body) {
  return new Promise((resolve) => {
    const raw = JSON.stringify(body);
    const req = http.request({
      hostname: '127.0.0.1',
      port: PORT,
      path: '/state',
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Content-Length': Buffer.byteLength(raw),
      },
      timeout: 800,
    }, (res) => {
      res.resume();
      res.on('end', resolve);
    });
    req.on('error', resolve);
    req.on('timeout', () => { req.destroy(); resolve(); });
    req.write(raw);
    req.end();
  });
}

async function main() {
  const raw = (await readStdin()).trim();
  let payload = {};
  if (raw) {
    try { payload = JSON.parse(raw); } catch { payload = {}; }
  }
  const mapped = mapHookToState(payload);
  if (mapped) {
    await postState(mapped);
  }
}

main().catch(() => {});
