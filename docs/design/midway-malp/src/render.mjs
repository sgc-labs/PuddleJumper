// SPDX-License-Identifier: GPL-3.0-or-later
// Renders every sheet in html/ to ../png/ with headless Edge over the DevTools protocol (Node's own WebSocket; no packages).
// Edge runs below normal priority, headless, on loopback only, with a throwaway profile under .edge-profile that is deleted afterwards.
// The 100% sheets are drawn first, so each 225% caption can say the screen's size at 100% as well.
// Usage: node render.mjs [name-filter]
import os from 'node:os';
import { spawn } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync, statSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const BELOW = os.constants.priority.PRIORITY_BELOW_NORMAL;
try { os.setPriority(process.pid, BELOW); } catch { /* carry on */ }

const here = path.dirname(fileURLToPath(import.meta.url));
const htmlDir = path.join(here, 'html');
const pngDir = path.resolve(here, '..', 'png');
mkdirSync(pngDir, { recursive: true });
const EDGE = 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
const filter = process.argv[2] || '';

const files = readdirSync(htmlDir).filter((f) => f.endsWith('.html') && f.includes(filter))
  .sort((a, b) => (a.endsWith('-100.html') === b.endsWith('-100.html') ? a.localeCompare(b) : a.endsWith('-100.html') ? -1 : 1));
if (!files.length) { console.log('nothing to render'); process.exit(0); }

const profile = path.join(here, '.edge-profile', `p${process.pid}`);
mkdirSync(profile, { recursive: true });
const edge = spawn(EDGE, ['--headless=new', '--remote-debugging-port=0', '--remote-debugging-address=127.0.0.1', `--user-data-dir=${profile}`,
  '--hide-scrollbars', '--no-first-run', '--no-default-browser-check', '--disable-extensions', '--disable-sync', '--disable-background-networking',
  '--disable-component-update', '--force-color-profile=srgb', '--font-render-hinting=none', 'about:blank'], { stdio: 'ignore' });
try { os.setPriority(edge.pid, BELOW); } catch { /* carry on */ }

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
async function cleanup() {
  try { edge.kill(); } catch { /* gone */ }
  for (let i = 0; i < 20; i++) {
    try { rmSync(path.join(here, '.edge-profile'), { recursive: true, force: true }); return; } catch { await sleep(250); }
  }
}

let ws;
try {
  const portFile = path.join(profile, 'DevToolsActivePort');
  for (let i = 0; i < 200 && !existsSync(portFile); i++) await sleep(100);
  const [port, wsPath] = readFileSync(portFile, 'utf8').trim().split(/\r?\n/);
  ws = new WebSocket(`ws://127.0.0.1:${port}${wsPath}`);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });

  let id = 0;
  const pending = new Map();
  const waiters = [];
  ws.onmessage = (ev) => {
    const m = JSON.parse(ev.data);
    if (m.id && pending.has(m.id)) { const p = pending.get(m.id); pending.delete(m.id); m.error ? p.rej(new Error(JSON.stringify(m.error))) : p.res(m.result); }
    else if (m.method) for (const w of [...waiters]) if (w.method === m.method && w.sid === m.sessionId) { waiters.splice(waiters.indexOf(w), 1); w.res(m.params); }
  };
  const send = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pending.set(i, { res, rej }); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });
  const once = (method, sid) => new Promise((res) => waiters.push({ method, sid, res }));

  const { targetId } = await send('Target.createTarget', { url: 'about:blank' });
  const { sessionId: sid } = await send('Target.attachToTarget', { targetId, flatten: true });
  await send('Page.enable', {}, sid);
  await send('Runtime.enable', {}, sid);
  await send('Emulation.setDeviceMetricsOverride', { width: 3200, height: 1200, deviceScaleFactor: 1, mobile: false }, sid);

  const base = {}; // sheet stem -> { screen id -> "W × H" at 100%}
  const report = [];
  for (const f of files) {
    const loaded = once('Page.loadEventFired', sid);
    await send('Page.navigate', { url: pathToFileURL(path.join(htmlDir, f)).href }, sid);
    await loaded;
    const stem = f.replace(/-(100|225)\.html$/, '');
    const is225 = f.endsWith('-225.html');
    const expr = `document.fonts.ready.then(() => { const r = window.__layout(${is225 ? JSON.stringify(base[stem] || {}) : 'null'});
      r.fonts = ['Segoe UI Variable Text', 'Segoe UI Variable Display', 'Segoe Fluent Icons'].map(f => f + ':' + document.fonts.check('12px "' + f + '"'));
      return r; })`;
    const { result } = await send('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true }, sid);
    const r = result.value;
    if (!is225) base[stem] = Object.fromEntries(r.screens.map((s) => [s.id, s.size]));
    // measure again after the captions took their words, and draw exactly the sheet
    const { result: again } = await send('Runtime.evaluate', { expression: 'JSON.stringify((r => ({w: Math.ceil(r.width), h: Math.ceil(r.height)}))(document.querySelector(".sheet").getBoundingClientRect()))', returnByValue: true }, sid);
    const size = JSON.parse(again.value);
    const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true, clip: { x: 0, y: 0, width: size.w, height: size.h, scale: 1 } }, sid);
    const out = path.join(pngDir, f.replace(/\.html$/, '.png'));
    writeFileSync(out, Buffer.from(shot.data, 'base64'));
    const kb = Math.round(statSync(out).size / 1024);
    report.push({ file: path.basename(out), w: size.w, h: size.h, kb, screens: r.screens.map((s) => `${s.id} ${s.size}${s.words !== null ? ` ${s.words}w` : ''}${s.cut && s.cut.length ? ` CUT: ${s.cut.join(" | ")}` : ''}`) });
    console.log(`${path.basename(out)}  ${size.w} x ${size.h}  ${kb} KB${kb > 600 ? '  (over 600 KB)' : ''}`);
    console.log(`   ${r.screens.map((s) => `${s.id}: ${s.size}${s.words !== null ? `, ${s.words} words` : ''}`).join(' | ')}`);
    if (r.fonts.some((x) => x.endsWith('false'))) console.log(`   fonts: ${r.fonts.join(', ')}`);
    // a line of text the fold (the bottom of a scrolling body) runs through: never wanted, so it is printed loudly
    for (const s of r.screens) if (s.over > 0) console.log(`   ${s.id} scrolls: ${s.over} px below the fold`);
    for (const s of r.screens) if (s.cut && s.cut.length) console.log(`   CUT BY THE FOLD in ${s.id}: ${s.cut.map((t) => JSON.stringify(t)).join(', ')}`);
  }
  writeFileSync(path.join(here, 'html', 'render-report.json'), JSON.stringify(report, null, 1));
  await send('Browser.close').catch(() => {});
} catch (e) {
  console.error(e);
  process.exitCode = 1;
} finally {
  try { ws?.close(); } catch { /* closed */ }
  await sleep(500);
  await cleanup();
}
