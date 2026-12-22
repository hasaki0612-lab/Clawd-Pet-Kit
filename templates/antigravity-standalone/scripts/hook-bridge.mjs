#!/usr/bin/env node
// SPDX-License-Identifier: MIT-0
// Official-contract Antigravity hook bridge for Clawd Standalone Pet v2.1.0 (localhost:47831).
// Reads Antigravity camelCase protojson payloads (hookEventName, conversationId, toolCall.name,
// terminationReason, lastUserInput) with snake_case fallback, and always emits valid protojson
// on stdout so Antigravity never logs hook deserialization warnings.
import http from 'node:http';

const PORT = Number(process.env.CLAWD_PET_PORT || 47831);

function readStdin() {
  return new Promise((resolve) => {
    if (process.stdin.readableEnded) {
      resolve('');
      return;
    }
    let data = '';
    let settled = false;
    const onData = (chunk) => { data += chunk; };
    const finish = () => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      process.stdin.off('data', onData);
      process.stdin.off('end', finish);
      process.stdin.off('error', finish);
      try { process.stdin.pause(); } catch {}
      try { if (typeof process.stdin.unref === 'function') process.stdin.unref(); } catch {}
      resolve(data);
    };
    const timer = setTimeout(finish, 1000);
    process.stdin.setEncoding('utf8');
    process.stdin.on('data', onData);
    process.stdin.once('end', finish);
    process.stdin.once('error', finish);
  });
}

function getEventName(payload) {
  return String(
    payload.hookEventName || payload.hook_event_name || payload.event || ''
  ).trim();
}

function mapHookToState(payload) {
  const ev = getEventName(payload).toLowerCase();
  const tool = String(
    (payload.toolCall && payload.toolCall.name)
    || payload.tool_name
    || payload.tool
    || ''
  );
  const toolLower = tool.toLowerCase();
  const userInput = String(payload.lastUserInput || '').trim().toLowerCase();
  const err = Boolean(payload.error || payload.is_error || payload.blocked);
  const termReason = String(payload.terminationReason || '').toUpperCase();
  const sessionId = String(
    payload.conversationId || payload.session_id || payload.conversation_id || payload.sessionId || 'default'
  ).slice(0, 64);

  if (ev === 'sessionstart') {
    return { state: 'idle', label: '', session_id: sessionId };
  }
  if (ev === 'preinvocation') {
    if (userInput.startsWith('/compact') && Number(payload.invocationNum || 0) === 0) {
      return { state: 'compacting', label: 'Compacting…', session_id: sessionId };
    }
    return { state: 'running', label: '', session_id: sessionId };
  }
  if (ev === 'pretooluse') {
    if (toolLower.includes('ask_question')) {
      return { state: 'needs_input', label: 'Waiting', session_id: sessionId };
    }
    if (toolLower.includes('compact')) {
      return { state: 'compacting', label: 'Compacting…', session_id: sessionId };
    }
    return { state: 'running', label: '', session_id: sessionId };
  }
  if (ev === 'posttooluse') {
    if (err) return { state: 'blocked', label: 'Error', session_id: sessionId };
    return { state: 'running', label: '', session_id: sessionId };
  }
  if (ev === 'postinvocation') {
    // PostInvocation fires after each model/tool step mid-turn; keep laptop out unless errored.
    if (err) return { state: 'blocked', label: 'Error', session_id: sessionId };
    return { state: 'running', label: '', session_id: sessionId };
  }
  if (ev === 'stop') {
    if (err || termReason === 'ERROR') {
      return { state: 'blocked', label: 'Error', session_id: sessionId };
    }
    if (termReason === 'USER_CANCELED') {
      return { state: 'idle', label: '', session_id: sessionId };
    }
    return { state: 'ready', label: 'Done', session_id: sessionId };
  }
  if (ev.includes('compact')) {
    return { state: 'compacting', label: 'Compacting…', session_id: sessionId };
  }
  return null;
}

function stdoutResponseFor(payload) {
  const ev = getEventName(payload).toLowerCase();
  if (ev === 'pretooluse') return '{"decision":"allow"}\n';
  if (ev === 'stop') return '{"decision":"allow"}\n';
  return '{}\n';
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
      timeout: 700,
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
  process.stdout.write(stdoutResponseFor(payload));
}

main().catch(() => {
  try { process.stdout.write('{}\n'); } catch {}
});
