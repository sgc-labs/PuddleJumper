// SPDX-License-Identifier: GPL-3.0-or-later
// MALP's sheets (#162): options P-A, P-B and P-C, ten screens each, and the shared sheet (tray, menu, tooltip, hover card, Settings).
// The copy is the brief's (docs/design/chappaai-malp/BRIEF.md), the same words in every option.
import {
  esc, win, scroller, timeWrap, band, bandStrip, heroRow, button, footer, figure, card, shape,
  menu, hoverCard, winTooltip, taskbar, section, sw, numberBox, dropdown, srow, scard, quietButtons, cell, sheet, samples, qualitySegments, meter, QSTEPS,
} from './kit.mjs';

const APP = 'malp';
const NAME = 'MALP';

// ===== sample data: Wednesday 2 Dec 2026, 14:32 =====
const clamp = (a, lo, hi) => a.map((v) => Math.max(lo, Math.min(hi, v)));
const DOWN = clamp(samples(7, 40, 20, 61, 48.2), 5, 58.5);
const UP = clamp(samples(19, 7.4, 4.2, 61, 9.6), 0.8, 11.7);
// each half has its own scale, so each scale label names its half: "60 down" above the zero line, "12 up" below (never read as a reading)
const ALLOW = { used: '162 GB', row: '162 of 500 GB', fraction: 0.324, detail: 'of 500 GB' };
const LIVE = { down: { values: DOWN, max: 60, label: '60 down' }, up: { values: UP, max: 12, label: '12 up' } };

/**
 * The states and their copy (the brief's table). paLine: P-A's line (no button on the widget): where a fix exists it says where it is,
 * as M-A's does. strip: P-A's band word where it differs from the headline.
 * q: the verdict the app gives (Quality.Summary: good, fair, poor, or none), lit as 3, 2 or 1 of three segments; the sample line
 * (18 ms, 2 ms, no loss) is Good, the top step.
 * legs: P-C's two legs, named by the part they test, each [shape, word]: This PC to router, and Router to internet. The second is worked out
 * as the difference between the internet leg (timed through the router) and the router leg, so a reply lost on the Wi-Fi is not
 * counted against the provider, and Good there is true when only the Wi-Fi is bad. A leg's word cannot be read as a direction:
 * Good, Unreliable (replies get lost), Slow (replies come late), Not answering.
 * allow: the allowance as drawn: used (the tile's figure), row (P-A's one-line value), fraction (the meter), detail (the tile's line).
 */
export const STATES = {
  working: {
    caption: 'Working', shape: 'good', headline: 'Online', line: 'Connection good', paLine: 'Connection good', button: { label: 'Check connection…' },
    down: '48.2', up: '9.6', graph: 'live', today: '3.4 GB', q: { n: 3, word: 'Good', state: 'good' },
    legs: [['good', 'Good'], ['good', 'Good']], allowance: true, allow: ALLOW,
    // P-C's hero is the connection's verdict, in words (the times are in the hover card, written in full)
    pcHeadline: 'Connection good', pcLine: 'Your internet provider answers quickly.',
  },
  first: {
    caption: 'First run, empty', shape: 'paused', headline: 'Starting to measure', line: 'The graph fills in over a minute.',
    paLine: 'The graph fills in over a minute.', button: null,
    down: '48.2', up: '9.6', graph: 'filling', today: '0.0 GB', q: { n: 0, word: 'Measuring…', state: 'paused' },
    legs: [['paused', 'Measuring…'], ['paused', 'Measuring…']], allowance: false,
  },
  // Wi-Fi with a weak signal (Link.WeakSignalHint gives the move-closer advice only then): the PC-to-router leg loses replies. P-A keeps
  // the advice and shortens the route to the menu, naming what the right-click is for (Check connection…), as M-A's update line does
  warning: {
    caption: 'Warning, Wi-Fi', shape: 'warning', headline: 'Wi-Fi is unreliable', line: 'Try moving closer to your router.',
    paLine: 'Move nearer the router, or right-click to check.', button: { label: 'Check connection…' },
    down: '48.2', up: '9.6', graph: 'live', today: '3.4 GB', q: { n: 1, word: 'Poor', state: 'warning' },
    // the router leg names what is wrong (replies get lost), not "Slow": the speeds are fine; the second leg is Good, as the difference shows
    legs: [['warning', 'Unreliable'], ['good', 'Good']], allowance: true, allow: ALLOW,
  },
  // the same fault on a cable (Windows names the connection Ethernet): nothing to move closer to
  cable: {
    caption: 'Warning, Ethernet', shape: 'warning', headline: 'Ethernet is unreliable', line: 'Check the cable to your router.',
    paLine: 'Look at the cable, or right-click to check.', button: { label: 'Check connection…' },
    down: '48.2', up: '9.6', graph: 'live', today: '3.4 GB', q: { n: 1, word: 'Poor', state: 'warning' },
    legs: [['warning', 'Unreliable'], ['good', 'Good']], allowance: true, allow: ALLOW,
  },
  // the commonest real fault: the router is fine and the provider drops replies (congestion or a fault there); nothing the person can
  // fix, so P-A's line is the window's line. The same leg word as the Wi-Fi and Ethernet warnings (Unreliable: replies get lost) gives
  // the same verdict, Poor, so the provider's fault never reads as the milder one
  inet: {
    caption: 'Warning, the provider', shape: 'warning', headline: 'Internet is unreliable', line: 'Your provider may be having trouble.',
    paLine: 'Your provider may be having trouble.', button: { label: 'Check connection…' },
    down: '48.2', up: '9.6', graph: 'live', today: '3.4 GB', q: { n: 1, word: 'Poor', state: 'warning' },
    legs: [['good', 'Good'], ['warning', 'Unreliable']], allowance: true, allow: ALLOW,
  },
  error: {
    caption: 'Error', shape: 'problem', headline: 'No internet', line: 'Since 14:02. MALP keeps checking.',
    // P-A's line names the fix, so the outage's start goes in the band word (the tray says the same)
    strip: 'No internet since 14:02', paLine: 'Right-click, then choose Check connection.', button: { label: 'Check connection…' },
    down: '0', up: '0', graph: 'flat', today: '3.4 GB', q: { n: 0, word: 'No internet', state: 'problem' },
    // "Not answering", never "Down": Down is the download speed's label on the same screen
    legs: [['good', 'Good'], ['problem', 'Not answering']], allowance: true, allow: ALLOW,
  },
  paused: {
    caption: 'Paused (quality checks off)', shape: 'paused', headline: 'Quality checks off', line: 'Speeds are still counted.',
    paLine: 'Right-click, then choose Turn checks on.', button: { label: 'Turn checks on' },
    down: '48.2', up: '9.6', graph: 'live', today: '3.4 GB', q: { n: 0, word: 'Off', state: 'paused' },
    legs: [['paused', 'Off'], ['paused', 'Off']], allowance: true, allow: ALLOW,
  },
  // the allowance at 80% or more (the notice of docs/plan-malp-exe.md piece 7 says the same): 452 of 500 GB, 48 GB for the 12 days to 14 Dec
  near: {
    caption: 'Allowance nearly used (80% or more)', shape: 'warning', headline: 'Allowance nearly used', line: 'About 4 GB a day left.',
    paLine: 'About 4 GB a day left.', button: { label: 'History…' },
    down: '48.2', up: '9.6', graph: 'live', today: '3.4 GB', q: { n: 3, word: 'Good', state: 'good' },
    legs: [['good', 'Good'], ['good', 'Good']], allowance: true, allow: { used: '452 GB', row: '452 of 500 GB', fraction: 452 / 500, detail: 'of 500 GB' },
  },
  // over it: 512 of 500 GB, the meter full, the tile's line says by how much; the window's line says what happens next (the allowance
  // starts again on 14 Dec, as the hover card says), not the amount again. The button stays History…: History shows the use by day (the
  // 30-day bars), not by app (per-app counts, #41, come after v1.0), so a name like "See what used it…" would promise what it cannot show
  over: {
    caption: 'Over the allowance', shape: 'warning', headline: 'Over your allowance', line: 'Starts again on 14 Dec.',
    paLine: 'Starts again on 14 Dec.', button: { label: 'History…' },
    down: '48.2', up: '9.6', graph: 'live', today: '3.4 GB', q: { n: 3, word: 'Good', state: 'good' },
    legs: [['good', 'Good'], ['good', 'Good']], allowance: true, allow: { used: '512 GB', row: '512 of 500 GB', fraction: 1, detail: 'over by 12 GB' },
  },
};
const ORDER = [['working'], ['working', 'small'], ['first'], ['warning'], ['cable'], ['inet'], ['error'], ['paused'], ['near'], ['over']];
const capOf = (st, small, opt) => (small ? (opt === 'PC' ? 'Smallest: the graph and the quality card off (the hero is the verdict)' : 'Smallest, the graph off') : st.caption);

let THEME = 'dark';
let TS = 1;
const GROW = () => 1 + (TS - 1) / 2;

/**
 * The mirrored graph: down above a zero line, up below, each with its own scale in the right gutter.
 * 'live' draws the minute; 'filling' only the last few seconds at the right (the graph fills in from the right over a minute);
 * 'flat' draws both lines along the zero line, the down line just above it and the up line just below, so both are seen.
 */
function mirrored({ height, mode, gutter = 50 }) {
  const inset = 'calc(8px * var(--ts))';
  const plotPx = Math.max(height * GROW(), 52 * TS) - 16 * TS; // the svg's height in px (the graph is never shorter than its three scale labels)
  const unit = 100 / plotPx; // viewBox units in one px
  const xy = (vals, from, y) => vals.map((v, i) => [i, v]).filter(([i]) => i >= from)
    .map(([i, v]) => `${((i / 60) * 600).toFixed(1)},${y(v).toFixed(2)}`).join(' ');
  const yd = (v) => 50 - (Math.min(v, LIVE.down.max) / LIVE.down.max) * 50;
  const yu = (v) => 50 + (Math.min(v, LIVE.up.max) / LIVE.up.max) * 50;
  const grid = '<line x1="0" y1="0" x2="600" y2="0" class="gl"/><line x1="0" y1="100" x2="600" y2="100" class="gl"/><line x1="0" y1="50" x2="600" y2="50" class="zl"/>';
  let lines;
  if (mode === 'flat') {
    // as Chappa'ai's flat graph: the down line 3 px above the zero line and the up line 3 px below, so the zero line shows between them
    // and the two 2 px strokes never touch (1.2 px each side ran them together into one striped line)
    const off = 3 * unit;
    lines = `<line x1="0" y1="${(50 - off).toFixed(2)}" x2="600" y2="${(50 - off).toFixed(2)}" class="ln ln-in"/><line x1="0" y1="${(50 + off).toFixed(2)}" x2="600" y2="${(50 + off).toFixed(2)}" class="ln ln-out"/>`;
  } else {
    const from = mode === 'filling' ? 52 : 0;
    lines = `<polyline class="ln ln-in" points="${xy(LIVE.down.values, from, yd)}"/><polyline class="ln ln-out" points="${xy(LIVE.up.values, from, yu)}"/>`;
  }
  const labels = `<span style="top:0">${esc(LIVE.down.label)}</span><span style="top:50%;transform:translateY(-50%)">0</span><span style="bottom:0">${esc(LIVE.up.label)}</span>`;
  return timeWrap(`<div class="graph" style="height:max(calc(${height}px * var(--grow)), calc(52px * var(--ts)));--gw:${gutter}px"><div class="plot"><svg viewBox="0 0 600 100" preserveAspectRatio="none" style="top:${inset};height:calc(100% - 2 * ${inset})" aria-hidden="true">${grid}${lines}</svg></div><div class="gut">${labels}</div></div>`);
}

const CSS = `
/* P-A, desk widget: the same row template as M-A (strip, line, one figures row, the graph full width, a stacked label-over-value row) */
.pa-body { display: flex; flex-direction: column; gap: 6px; padding: 8px 14px 10px 14px; }
.pa-line { font: 400 var(--fs-body)/var(--lh-body) var(--font-text); color: var(--text); }
.pa-figs, .pc-figs { display: grid; grid-template-columns: 1fr 1fr; gap: 0 12px; }
.pa-line { min-height: calc((var(--ts) - 1) / 1.25 * 2 * var(--lh-body)); }
.pa-row { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 4px calc(14px * var(--ts)); border-top: 1px solid var(--border); padding-top: 6px; }
.pa-col { display: flex; flex-direction: column; min-width: 0; }
.pa-col .k { display: flex; align-items: center; gap: calc(6px * var(--ts)); font: 600 var(--fs-cap)/var(--lh-cap) var(--font-text); color: var(--text2); white-space: nowrap; }
.pa-col .k .meter { flex: 1; min-width: calc(22px * var(--ts)); }
.pa-col .v { display: flex; align-items: center; gap: calc(6px * var(--ts)); font: 600 var(--fs-body)/var(--lh-body) var(--font-text); color: var(--text); white-space: nowrap; font-variant-numeric: tabular-nums; }
.qseg i { border-radius: 2px; }
.pa-col.grow { flex: 1 1 auto; max-width: calc(120px * var(--ts)); }
/* P-B, status window */
.pb-body { display: flex; flex-direction: column; gap: 20px; padding: 24px 28px 24px; }
.pb-hero .t-line { margin-top: 2px; }
/* at 225% text P-B (as M-B) is the work area's height in every state; the hero, the card and the tiles are laid out from the top and
   the room to spare falls under the tiles, never between the hero and the card */
.pb-large { gap: 12px; padding: 18px 28px 18px; } /* a little tighter than before, now Down and Up are Numeric 32 */
.pb-large .tile.t3 { padding: 10px 14px 12px; }
.pb-large .tile .meter, .pb-large .tile .meter-room { margin-top: 6px; }
.pb-large .tile .meter + .dt, .pb-large .tile .meter-room + .dt { margin-top: 2px; }
.pb-figs { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
/* Down and Up at Numeric 32, as M-B's In and Out: the largest figures on the window, so the live speed is read first, by one rule in both status windows */
.pb-figs .fg .v { font: 600 var(--fs-num)/var(--lh-num) var(--font-display); }
.pb-figs .fg .u { font: 400 var(--fs-sec)/var(--lh-sec) var(--font-text); }
.pb-figs + .graph { margin-top: 12px; }
.grid3t { display: grid; grid-template-columns: 1fr 1fr 1fr; gap: 10px; }
.tile.t3 { padding: 12px 14px 14px; display: flex; flex-direction: column; }
.tile.t3 .fig, .grid2 .tile .fig { overflow: visible; text-overflow: clip; }
.tile.t3 .fig { font: 600 var(--fs-title)/var(--lh-title) var(--font-display); color: var(--text); margin-top: 4px; font-variant-numeric: tabular-nums; }
.tile .dt.row { display: flex; align-items: center; gap: 6px; margin-top: 6px; }
.tile .meter { margin-top: 8px; }
.tile .meter + .dt, .tile .meter-room + .dt { margin-top: 4px; }
/* the meter's row kept empty before an allowance is set: the meter's height (6 px, its edge included) and margin, nothing drawn */
.tile .meter-room { height: 6px; margin-top: 8px; }
/* P-C, quality first */
.pc-body { display: flex; flex-direction: column; gap: 16px; padding: 20px 28px 22px; }
.pc-body .grid2 .tile .fig { font: 600 var(--fs-title)/var(--lh-title) var(--font-display); color: var(--text); margin-top: 4px; font-variant-numeric: tabular-nums; }
.pc-body .grid2 .tile .meter { margin-top: 8px; }
.qcard .qhead { display: flex; justify-content: space-between; align-items: baseline; gap: 4px 12px; flex-wrap: wrap; }
.qcard .qhead .w { font: 600 var(--fs-sub)/var(--lh-sub) var(--font-text); color: var(--text); white-space: nowrap; }
.qbar { display: grid; grid-template-columns: repeat(3, 1fr); gap: 4px; margin-top: 10px; }
.qbar i { display: block; height: 12px; border-radius: 4px; background: var(--well); border: 1px solid var(--border-ctl); }
.qbar i.on { background: var(--qc); border-color: var(--qc); }
.legs { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; margin-top: 14px; }
.leg { display: flex; flex-direction: column; }
.leg + .leg { border-left: 1px solid var(--border); padding-left: 14px; }
.leg .k { font: 600 var(--fs-cap)/var(--lh-cap) var(--font-text); color: var(--text2); }
.leg .v { display: flex; align-items: center; gap: calc(8px * var(--ts)); font: 600 var(--fs-body)/var(--lh-body) var(--font-text); color: var(--text); margin-top: 2px; }
.pc-speed { padding: 14px 16px 12px 20px; }
.pc-graph { padding: 12px 16px 10px 20px; }
.pc-body.pc-large { gap: 12px; padding: 16px 28px 16px; }
.qhead.one { flex-wrap: nowrap; align-items: center; }
.qhead.one .qbar { flex: 1; margin-top: 0; min-width: calc(60px * var(--ts)); }
.qcard .qhead.one + .legs { margin-top: 10px; }
.ncard .hd { font: 600 var(--fs-cap)/var(--lh-cap) var(--font-text); color: var(--text2); }
.ncard .fig { font: 600 var(--fs-title)/var(--lh-title) var(--font-display); color: var(--text); margin-top: 2px; font-variant-numeric: tabular-nums; overflow: visible; text-overflow: clip; }
.ncard .meter { margin-top: 6px; }
.ncard .meter + .dt, .ncard .meter-room + .dt { margin-top: 2px; }
.ncard .meter-room { height: 6px; margin-top: 6px; }
.ncard .dt { font: 400 var(--fs-cap)/var(--lh-cap) var(--font-text); color: var(--text2); }
.ncard .nsep { height: 1px; background: var(--border); margin: 10px 0; }
.pc-figs + .graph { margin-top: 4px; }
.shared { display: flex; gap: 28px; align-items: flex-start; }
.shared .col { display: flex; flex-direction: column; gap: 28px; align-items: flex-start; }
.settings-malp { --ctlw: 190px; }
`;

const figs = (st, Fig = figure) =>
  `${Fig({ kind: 'in', label: 'Down', value: st.down, unit: 'Mbps' })}${Fig({ kind: 'out', label: 'Up', value: st.up, unit: 'Mbps' })}`;
const qSegs = (st, w = 12, h = 6) => qualitySegments({ n: st.q.n, state: st.q.state, w, h });
const allowanceLabel = (st) => (st.allowance ? 'Allowance' : 'This month');
const allowanceValue = (st) => (st.allowance ? st.allow.row : '0.0 GB');

// ===== P-A, desk widget =====
function screenPA(st, small) {
  const parts = [`<div class="pa-line">${esc(st.paLine)}</div>`, `<div class="pa-figs">${figs(st, figure)}</div>`];
  if (!small) parts.push(mirrored({ height: 56, mode: st.graph, gutter: 48 }));
  const col = (k, v, extra = '') => `<div class="pa-col${extra}"><div class="k">${k}</div><div class="v">${v}</div></div>`;
  parts.push(`<div class="pa-row">${col('Today', esc(st.today))}${col(`<span>Quality</span>${qSegs(st, 15, 6)}`, esc(st.q.word))}${
    col(`<span>${allowanceLabel(st)}</span>${st.allowance ? meter(st.allow.fraction) : ''}`, esc(allowanceValue(st)), ' grow')}</div>`);
  const body = `${bandStrip({ app: APP, name: NAME, theme: THEME, state: st.shape, word: st.strip || st.headline })}<div class="pa-body">${parts.join('')}</div>`;
  return win({ kind: 'borderless', width: 320, body });
}

/** Before an allowance is set, the tile keeps the meter's row (empty) and a detail line, so the first run has the working height. */
// "No limit set", not "No allowance", which a beginner can read as "not allowed" or "no data left"; Settings' info glyph for Allowance
// each month uses the same words ("No limit is set until you turn this on.")
const NO_ALLOWANCE = '<div class="meter-room"></div><div class="dt">No limit set</div>';
/** The three items as stat tiles (P-B): Today, Quality, Allowance. */
function tiles3(st) {
  const t = (hd, fig, extra = '') => `<div class="tile t3"><div class="hd">${esc(hd)}</div><div class="fig fit">${esc(fig)}</div>${extra}</div>`;
  const qFig = st.q.word;
  const qDetail = `<div class="dt row">${qSegs(st, 20)}</div>`;
  return `<div class="grid3t">${t('Today', st.today)}${t('Quality', qFig, qDetail)}${
    st.allowance ? t('Allowance', st.allow.used, `${meter(st.allow.fraction)}<div class="dt">${esc(st.allow.detail)}</div>`) : t('This month', '0.0 GB', NO_ALLOWANCE)}</div>`;
}

// ===== P-B, status window =====
function screenPB(st, small) {
  const parts = [`<div class="pb-hero">${heroRow({ state: st.shape, headline: st.headline, line: st.line, size: 40, headClass: 't-hero', lineClass: 't-line' })}</div>`];
  const f = `<div class="pb-figs">${figs(st, figure)}</div>`;
  // at 225% text the graph is drawn lower (72 before growing, its three scale labels' height), as M-B's is, so the tiles fit above the fold
  parts.push(card(small ? f : `${f}${mirrored({ height: TS > 1 ? 72 : 96, mode: st.graph })}`, TS > 1 ? 'padding:14px 20px 12px' : 'padding:18px 20px 16px'));
  parts.push(tiles3(st));
  const body = `${band({ app: APP, name: NAME, theme: THEME, links: ['Settings', 'About'] })}${scroller(`<div class="pb-body${TS > 1 ? ' pb-large' : ''}">${parts.join('')}</div>`)}${
    footer({ when: 'Updated 14:32', buttons: st.button ? [button(st.button)] : [] })}`;
  return win({ width: 420, body, capped: true, fixed: TS > 1 && !small });
}

// ===== P-C, quality first =====
function qualityCard(st) {
  const right = st.q.word;
  const legs = st.legs;
  const leg = (name, [s, w]) => `<div class="leg"><div class="k">${esc(name)}</div><div class="v">${shape(s, 11)}<span>${esc(w)}</span></div></div>`;
  const bar = `<div class="qbar" style="--qc:var(--${st.q.state})">${Array.from({ length: QSTEPS }, (_, i) => `<i class="${i < st.q.n ? 'on' : ''}"></i>`).join('')}</div>`;
  // at 225% text the bar stands on the heading's row, between "Quality" and the verdict's word, so the card is a line shorter
  const head = TS > 1
    ? `<div class="qhead one"><span class="t-sect">Quality</span>${bar}<span class="w">${esc(right)}</span></div>`
    : `<div class="qhead"><span class="t-sect">Quality</span><span class="w">${esc(right)}</span></div>${bar}`;
  return card(`<div class="qcard">${head}
<div class="legs">${leg('This PC to router', legs[0])}${leg('Router to internet', legs[1])}</div></div>`, TS > 1 ? 'padding:14px 20px 14px' : 'padding:16px 20px 16px');
}
/**
 * At 225% text: the four figures in one card, Today and Allowance over Down and Up, so every figure is above the fold in every state
 * and only the graph (in its own card after it) can go below it.
 */
function numbersCard(st) {
  const fig = (hd, f, extra = '') => `<div class="nfig"><div class="hd">${esc(hd)}</div><div class="fig fit">${esc(f)}</div>${extra}</div>`;
  const allowance = st.allowance
    ? fig('Allowance', st.allow.used, `${meter(st.allow.fraction)}<div class="dt">${esc(st.allow.detail)}</div>`)
    : fig('This month', '0.0 GB', NO_ALLOWANCE);
  return card(`<div class="ncard"><div class="grid2">${fig('Today', st.today)}${allowance}</div><div class="nsep"></div><div class="pc-figs">${figs(st, figure)}</div></div>`, 'padding:14px 20px 14px');
}
function tiles2(st) {
  const t = (hd, fig, extra = '') => `<div class="tile"><div class="hd">${esc(hd)}</div><div class="fig fit">${esc(fig)}</div>${extra}</div>`;
  return `<div class="grid2">${t('Today', st.today)}${
    st.allowance ? t('Allowance', st.allow.used, `${meter(st.allow.fraction)}<div class="dt">${esc(st.allow.detail)}</div>`) : t('This month', '0.0 GB', NO_ALLOWANCE)}</div>`;
}
function screenPC(st, small) {
  const parts = [`<div class="pb-hero">${heroRow({ state: st.shape, headline: st.pcHeadline || st.headline, line: st.pcLine || st.line, size: 40, headClass: 't-hero', lineClass: 't-line' })}</div>`];
  if (!small) parts.push(qualityCard(st));
  const f = `<div class="pc-figs">${figs(st, figure)}</div>`;
  const speed = card(small ? f : `${f}${mirrored({ height: 66, mode: st.graph })}`, '').replace('class="card"', 'class="card pc-speed"');
  // at 225% text every figure (Today, Allowance, Down, Up) is in one card under the quality card, and the graph has its own card after
  // it, so when the body scrolls only the graph goes below the fold, never a figure
  if (TS > 1 && !small) parts.push(numbersCard(st), card(mirrored({ height: 66, mode: st.graph }), '').replace('class="card"', 'class="card pc-graph"'));
  else parts.push(speed, tiles2(st));
  const body = `${band({ app: APP, name: NAME, theme: THEME, links: ['Settings', 'About'] })}${scroller(`<div class="pc-body${TS > 1 && !small ? ' pc-large' : ''}">${parts.join('')}</div>`, { whole: TS > 1 })}${
    footer({ when: 'Updated 14:32', buttons: st.button ? [button(st.button)] : [] })}`;
  return win({ width: 420, body, capped: true, fixed: TS > 1 && !small });
}

export const OPTIONS = {
  PA: {
    title: 'P-A, desk widget', draw: screenPA, cols: 5,
    note: 'P-A has no button: where a fix exists, the line says where it is, as in M-A. Right-clicking the widget opens the same menu as the tray icon. '
      + 'From the keyboard the widget is a tab stop: Shift+F10 or the Menu key opens its menu; the tray icon is reached with Win+B.',
  },
  PB: { title: 'P-B, status window', draw: screenPB, cols: 5 },
  PC: {
    title: 'P-C, quality first', draw: screenPC, cols: 5,
    note: 'At 225% text the four figures (Today, Allowance, Down, Up) share one card under the quality card and the graph has its own card after it, so when the body scrolls only the graph goes below the fold.',
  },
};
const THEME_NAME = { dark: 'Dark', light: 'Light', hc: 'High contrast (black)' };
export { CSS as MALP_CSS };

/** One screen of one option, for the pair sheet. */
export function drawScreen(opt, theme, ts, stateKey, small = false) {
  THEME = theme; TS = ts;
  return OPTIONS[opt].draw(STATES[stateKey], small);
}

/** One option's sheet: its ten screens. */
export function optionSheet(opt, theme, ts) {
  THEME = theme; TS = ts;
  const o = OPTIONS[opt];
  const cells = ORDER.map(([s, small], i) =>
    cell({ id: `${opt}-${i}`, caption: capOf(STATES[s], small, opt), html: o.draw(STATES[s], small === 'small') }));
  return sheet({ title: `MALP ${o.title} · ${THEME_NAME[theme]} · ${ts === 1 ? '100' : '225'}% text`, theme, ts, cols: o.cols, cells, css: CSS, note: o.note || '' });
}

// ===== shared: tray, menu, tooltip, hover card, Settings =====
function trayMenu(kind) {
  if (kind === 'working') {
    return menu([{ label: 'Online, connection good', status: true, shape: 'good' }, 'sep', { label: 'History…', bold: true }, { label: 'Check connection…' }, 'sep',
      { label: 'Settings…' }, { label: 'About MALP' }, 'sep', { label: 'Hide the window' }, { label: 'Quit MALP' }]);
  }
  const WARN = { slow: 'Wi-Fi is unreliable', cable: 'Ethernet is unreliable', inet: 'Internet is unreliable' };
  if (WARN[kind]) {
    return menu([{ label: WARN[kind], status: true, shape: 'warning' }, 'sep', { label: 'History…', bold: true }, { label: 'Check connection…' }, 'sep',
      { label: 'Settings…' }, { label: 'About MALP' }, 'sep', { label: 'Hide the window' }, { label: 'Quit MALP' }]);
  }
  if (kind === 'over') {
    return menu([{ label: 'Over your allowance', status: true, shape: 'warning' }, 'sep', { label: 'History…', bold: true }, { label: 'Check connection…' }, 'sep',
      { label: 'Settings…' }, { label: 'About MALP' }, 'sep', { label: 'Hide the window' }, { label: 'Quit MALP' }]);
  }
  if (kind === 'off') {
    return menu([{ label: 'Quality checks off', status: true, shape: 'paused' }, 'sep', { label: 'Turn checks on' }, 'sep', { label: 'History…', bold: true }, { label: 'Check connection…' }, 'sep',
      { label: 'Settings…' }, { label: 'About MALP' }, 'sep', { label: 'Hide the window' }, { label: 'Quit MALP' }]);
  }
  // no internet, with the window hidden: Show the window
  return menu([{ label: 'No internet since 14:02', status: true, shape: 'problem' }, 'sep', { label: 'History…', bold: true }, { label: 'Check connection…' }, 'sep',
    { label: 'Settings…' }, { label: 'About MALP' }, 'sep', { label: 'Show the window' }, { label: 'Quit MALP' }]);
}

const trayScene = (over, theme) =>
  `<div class="tray-scene"><div class="measure" style="display:inline-flex">${over}</div>${taskbar({ app: APP, theme })}</div>`;

function settingsWindow() {
  const rows = [
    `<div class="t-title">Settings</div>`,
    section('Allowance'),
    // the info glyph for Allowance each month says "No limit is set until you turn this on.", the words of the first run's tile
    scard([
      srow({ left: sw(true, 'Allowance each month'), box: numberBox('500'), unit: 'GB', glyph: true }),
      srow({ label: 'Starts on day', indent: true, box: numberBox('14'), unit: '', sub: true }),
      srow({ label: 'Applies to', box: dropdown('All networks', 150), glyph: true, split: true }),
      // the label names the effect; the info glyph holds only the reason (providers round and count differently)
      srow({ left: sw(false, 'Count data as my provider does'), glyph: true, split: true }),
    ]),
    section('Connection quality'),
    scard([
      srow({ left: sw(true, 'Measure connection quality'), glyph: true }),
      // never "down": Down is the download speed's label on the windows; the words match the "No internet" headline
      srow({ left: sw(true, 'Tell me when there is no internet'), split: true }),
    ]),
    section('Measuring'),
    scard([
      // the choices: the busiest (the default), then each connection by Windows' own name, such as Wi-Fi and Ethernet
      srow({ label: 'Connection to measure', box: dropdown('Busiest, chosen for you', 190), glyph: true }),
      srow({ label: 'Show speeds in', box: dropdown('Mbps', 110), split: true }),
    ]),
    section('Window'),
    scard([
      // Theme (#160): Match Windows, Light or Dark; high contrast is followed whatever is chosen
      srow({ label: 'Theme', box: dropdown('Match Windows', 150) }),
      srow({ left: sw(true, 'Show the speed graph'), split: true }),
      srow({ left: sw(false, 'Keep on top of other windows'), split: true }),
      srow({ left: sw(true, 'Start with Windows'), split: true }),
    ]),
    section('Privacy'),
    scard([srow({ left: sw(true, 'Keep history'), glyph: true }), quietButtons([button('Delete history…', 'quiet')])]),
    section('Remove'),
    `<div>${button('Remove MALP…', 'danger')}</div>`,
  ];
  const body = `<div class="page settings-malp">${rows.join('')}</div>${footer({ buttons: [button('Cancel', 'secondary'), button('Save', 'primary')] })}`;
  // 560 wide, as Chappa'ai's: the control column (190) holds "Busiest, chosen for you" on one line and leaves a switch's label one line at 100%
  return win({ title: 'MALP settings', showTitle: true, width: 560, body });
}

const STATUS_NOTE = 'Each menu’s first row is its status, a header that cannot be pressed: the state’s shape in front, smaller muted words (GrayText in high contrast) and room under it. It is not in the arrow-key order, and a screen reader reads it as text, not as a menu item.';
export function sharedSheet(theme, ts) {
  THEME = theme; TS = ts;
  const tip = `<div class="tray-scene"><div class="measure" style="display:inline-flex">${winTooltip('MALP - Online, connection good')}</div>${taskbar({ app: APP, theme })}</div>`;
  const hc = hoverCard({
    state: 'good', headline: 'Online, connection good',
    groups: [
      // the rows are P-C's two legs, by the same names and the same numbers: Router to internet is the difference (18 ms through the
      // router less the router's 2 ms), so one number has one name on every screen
      { title: 'Connection', rows: [['This PC to router', '2 milliseconds'], ['Router to internet', '16 milliseconds'], ['Last outage', '27 Nov, 4 minutes']] },
      { title: 'Today', rows: [['Down', '3.1 GB'], ['Up', '0.3 GB']] },
      { title: 'Allowance', rows: [['Used', '162 of 500 GB'], ['Starts again', '14 Dec']] },
    ],
    foot: 'More in History.',
  });
  const col1 = [
    cell({ id: 'tip', caption: 'Tray icon and Windows’ tooltip (Windows draws the tooltip)', wrap: false, html: tip }),
    cell({ id: 'menu-working', caption: 'Tray menu, working', wrap: false, html: trayScene(trayMenu('working'), theme) }),
  ];
  const col2 = [
    cell({ id: 'menu-slow', caption: 'Tray menu, Wi-Fi is unreliable', wrap: false, html: trayScene(trayMenu('slow'), theme) }),
    cell({ id: 'menu-down', caption: 'Tray menu, no internet, window hidden', wrap: false, html: trayScene(trayMenu('down'), theme) }),
  ];
  const col2c = [
    cell({ id: 'menu-cable', caption: 'Tray menu, Ethernet is unreliable', wrap: false, html: trayScene(trayMenu('cable'), theme) }),
    cell({ id: 'menu-inet', caption: 'Tray menu, internet is unreliable', wrap: false, html: trayScene(trayMenu('inet'), theme) }),
  ];
  const col2b = [cell({ id: 'menu-off', caption: 'Tray menu, quality checks off (Turn checks on)', wrap: false, html: trayScene(trayMenu('off'), theme) }),
    cell({ id: 'menu-over', caption: 'Tray menu, over the allowance', wrap: false, html: trayScene(trayMenu('over'), theme) })];
  const col3 = [cell({ id: 'hover', caption: 'Hover card (over the tray icon)', html: hc })];
  const col4 = [cell({ id: 'settings', caption: 'Settings, the whole scrolling page', html: settingsWindow() })];
  const raw = `<div class="shared">${[col1, col2, col2c, col2b, col3, col4].map((c) => `<div class="col">${c.join('')}</div>`).join('')}</div>`;
  return sheet({ title: `MALP, shared by the options: tray, menu, hover card, Settings · ${THEME_NAME[theme]} · ${ts === 1 ? '100' : '225'}% text`, theme, ts, raw, css: CSS, note: STATUS_NOTE });
}

export const SHEETS = [
  ...['PA', 'PB', 'PC'].map((o) => ({ name: `malp-${o}`, make: (t, s) => optionSheet(o, t, s) })),
  { name: 'malp-shared', make: sharedSheet },
];
