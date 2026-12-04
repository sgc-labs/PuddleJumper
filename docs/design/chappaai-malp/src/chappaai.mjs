// SPDX-License-Identifier: GPL-3.0-or-later
// Chappa'ai's sheets (#162): options M-A, M-B and M-C, twelve screens each, and the shared sheet (tray, menus, tooltip, hover card, Settings).
// The copy is the brief's (docs/design/chappaai-malp/BRIEF.md), the same words in every option.
import {
  esc, win, scroller, band, bandStrip, hero, heroRow, button, footer, figure, statTile, miniTile, card, graph, samples, meter,
  menu, hoverCard, winTooltip, taskbar, section, sw, numberBox, textBox, dropdown, srow, sfact, scard, quietButtons, disclosure, cell, sheet,
} from './kit.mjs';

const APP = 'chappaai';
const NAME = 'Chappa\'ai';

// ===== sample data: Wednesday 2 Dec 2026, 14:32 =====
const clamp = (a) => a.map((v) => Math.max(0.25, Math.min(3.92, v)));
const IN = clamp(samples(11, 3.2, 0.7, 61, 3.2));
const OUT = clamp(samples(29, 3.1, 0.7, 61, 3.1));
// the relay's graph is mirrored, as MALP's is: In above a labelled zero line, Out below it. One shared scale for both halves is honest
// for a relay, which forwards about what it receives, and the two lines (3.2 and 3.1) then never lie on top of each other
const scaleOf = (st) => (st.graph === 'live' ? 4 : 1);
// a monthly data cap: used is the tile's figure (detail "of 500 GB" under the meter); row is the one-line form of M-A's row and M-C's compact card
const CAP = { used: '41.2 GB', row: '41.2 of 500 GB', fraction: 41.2 / 500, detail: 'of 500 GB' };
const CAP_FULL = { used: '500 GB', row: '500 of 500 GB', fraction: 1, detail: 'of 500 GB' };

/**
 * The states and their copy (the brief's table). maLine: M-A's line; where a fix exists it says where it is (the menu, by right-click).
 * strip: M-A's band word where the headline does not fit the strip at 225% text; maHealth: M-A's Health value where it carries a time
 * (M-A has no detail line, so every state that dates its start gives the time in the value, drawn smaller if too wide, as FigureFit does).
 * health and healthDetail: the Health tile in M-B and M-C (the detail line is kept in every state, so the window keeps its height; it
 * carries the state's one fact: "Running for 6 days", "Since 03:17", "14 people connected").
 * today: the relay's traffic today, in and out together (the hover card gives each), M-C's third tile, so no tile repeats another.
 * graph: 'live', 'flat' (both lines at zero, both seen) or 'note' (first run: the plot says what will show there).
 */
export const STATES = {
  working: {
    caption: 'Working', shape: 'good', headline: 'Relay running', line: '14 people connected', button: { label: 'Pause the relay', kind: 'primary' },
    maLine: '14 people connected', inV: '3.2', outV: '3.1', graph: 'live', top: '4 Mbps',
    health: 'Healthy', healthDetail: 'Running for 6 days', today: '15.7 GB', month: '41.2 GB',
  },
  first: {
    caption: 'First run, empty', shape: 'paused', headline: 'No relay set up yet', line: 'Help people get past internet censorship.',
    button: { label: 'Set up a relay…', kind: 'primary' }, maLine: 'Right-click, then choose Set up a relay.', first: true,
    inV: '0', outV: '0', graph: 'note', top: '1 Mbps', health: 'Not set up', month: '0.0 GB',
  },
  warning: {
    // the relay still serves people while it waits for the update, so the line keeps the count; the button carries the fix
    caption: 'Warning, an update', shape: 'warning', headline: 'Relay needs an update', line: '14 people connected', strip: 'Needs an update',
    button: { label: 'Update the relay…', kind: 'primary', shield: true }, maLine: '14 people connected. Right-click to update.',
    inV: '3.2', outV: '3.1', graph: 'live', top: '4 Mbps', health: 'Needs update', healthDetail: 'Running for 6 days', today: '15.7 GB', month: '41.2 GB',
  },
  // Tor's own self-test could not reach the relay's port from outside (Chappaai.ps1, short text "not reachable"): nobody can use it.
  // The line says what is happening in plain words; the button leads to the fix: Fix the connection… opens the relay check, which names
  // both ports to open (the relay port and the bridge port, TCP 9001 and 43123) with the router steps behind Learn more
  reach: {
    caption: 'Warning, not reachable', shape: 'warning', headline: 'Relay not reachable', line: 'Your router may be blocking people.',
    button: { label: 'Fix the connection…', kind: 'primary' }, maLine: 'Router may block it. Right-click to fix.',
    // dated from the first self-test that failed (11:40, say when the router restarted), as every other trouble state gives its start
    inV: '0', outV: '0', graph: 'flat', top: '1 Mbps', health: 'Not reachable', maHealth: 'Not reachable since 11:40', healthDetail: 'Since 11:40', today: '12.6 GB', month: '41.2 GB',
  },
  error: {
    caption: 'Error', shape: 'problem', headline: 'Relay stopped', line: 'It stopped on its own at 03:17.',
    button: { label: 'Start the relay', kind: 'primary', shield: true }, maLine: 'Right-click, then choose Start the relay.',
    inV: '0', outV: '0', graph: 'flat', top: '1 Mbps', health: 'Stopped', maHealth: 'Stopped at 03:17', healthDetail: 'Since 03:17', today: '3.6 GB', month: '41.2 GB',
  },
  paused: {
    caption: 'Paused, by the person', shape: 'paused', headline: 'Relay paused', line: 'Continue when you are ready.', button: { label: 'Continue the relay', kind: 'primary' },
    maLine: 'Right-click, then choose Continue the relay.', inV: '0', outV: '0', graph: 'flat', top: '1 Mbps',
    health: 'Paused', maHealth: 'Paused since 09:10', healthDetail: 'Since 09:10', today: '10.1 GB', month: '41.2 GB',
  },
  // Settings' Pause on a metered connection did it: nothing to fix, so no button. The line says what happens next (it continues by itself
  // when the PC leaves this network); "metered" is in the hover card and the status line, which say "(metered network)"
  metered: {
    caption: 'Paused, on a metered network', shape: 'paused', headline: 'Relay paused', line: 'Continues by itself on another network.', button: null,
    maLine: 'Continues by itself on another network.', inV: '0', outV: '0', graph: 'flat', top: '1 Mbps',
    health: 'Paused', maHealth: 'Paused since 09:10', healthDetail: 'Since 09:10', today: '10.1 GB', month: '41.2 GB',
  },
};
// the working screen again with a monthly data cap set: "41.2 of 500 GB" with the allowance's thin meter
STATES.capped = { ...STATES.working, caption: 'Working, with a monthly data cap', cap: CAP };
// With a cap set, Tor may wait until a random point in the month before it starts, and stops taking new connections as the cap gets
// close (RelaySettings.CapNoteByMonth); the operator meets both every month, so both are drawn. Nothing to fix in either: no button.
STATES.waiting = {
  caption: 'Monthly data cap, waiting to start', shape: 'paused', headline: 'Relay waiting to start', line: 'Starts by itself this month.', button: null,
  maLine: 'Starts by itself this month.', strip: 'Waiting to start', inV: '0', outV: '0', graph: 'flat', top: '1 Mbps',
  health: 'Waiting', maHealth: 'Waiting since 1 Dec', healthDetail: 'Since 1 Dec', today: '0.0 GB', month: '0.0 GB',
  cap: { used: '0.0 GB', row: '0.0 of 500 GB', fraction: 0, detail: 'of 500 GB' },
};
// The relay still serves the people already connected, so it is the triangle (Warning), as MALP's "Allowance nearly used" is and as the
// meter's Warning colour says: one shape for "nearly at a data limit" in the family, never the paused ring while people are served.
// The people who stay are counted in M-A's line and in Health's detail (M-B and M-C). Drawn late in the month (Sat 26 Dec), so 482 GB is believable
STATES.nearly = {
  caption: 'Monthly data cap nearly reached · Sat 26 Dec, 18:05', shape: 'warning', headline: 'Monthly cap nearly reached', line: 'No new people until 1 Jan.', button: null,
  maLine: '14 connected. No new people until 1 Jan.', strip: 'Cap nearly reached', inV: '3.2', outV: '3.1', graph: 'live', top: '4 Mbps', when: '18:05',
  health: 'Near the cap', healthDetail: '14 people connected', today: '12.4 GB', month: '482 GB',
  cap: { used: '482 GB', row: '482 of 500 GB', fraction: 482 / 500, detail: 'of 500 GB' },
};
// the cap reached: Tor stops relaying until the month starts again (Chappaai.ps1's cap note); the cap is named in every place that names
// this state (Health, the tray's status line, the tooltip, the hover card), so it has one name and says why; nothing to fix, no button.
// One wording for the date wherever it fits: "Relaying again 1 Jan" (window, M-C's tile, status line, tooltip); Health's detail "Until 1 Jan".
// Drawn late in the month (Mon 28 Dec), so 500 GB used and a few idle days are believable
STATES.capFull = {
  caption: 'Monthly data cap reached · Mon 28 Dec, 09:40', shape: 'paused', headline: 'Monthly cap reached', line: 'Relaying again 1 Jan.', button: null,
  maLine: 'Relaying again 1 Jan.', inV: '0', outV: '0', graph: 'flat', top: '1 Mbps', when: '09:40',
  health: 'Cap reached', healthDetail: 'Until 1 Jan', today: '0.0 GB', month: '500 GB', cap: CAP_FULL,
};
const ORDER = [['working'], ['working', 'small'], ['first'], ['warning'], ['reach'], ['error'], ['paused'], ['metered'], ['capped'], ['waiting'], ['nearly'], ['capFull']];
const capOf = (st, small) => (small ? 'Smallest, the graph off' : st.caption);

const CSS = `
/* M-A, desk widget: the same row template as P-A (strip, line, one figures row, the graph full width, a stacked label-over-value row) */
.ma-body { display: flex; flex-direction: column; gap: 6px; padding: 8px 14px 10px 14px; }
.ma-line { font: 400 var(--fs-body)/var(--lh-body) var(--font-text); color: var(--text); }
/* In and Out: a fixed two-column row of stacked figures, so the layout never depends on how wide the digits are */
.ma-figs, .mc-figs { display: grid; grid-template-columns: 1fr 1fr; gap: 0 12px; }
/* the line keeps room for the longest wording at the text size (one line at 100%, two at 225%), so the widget does not change height with the state */
.ma-line { min-height: calc((var(--ts) - 1) / 1.25 * 2 * var(--lh-body)); }
.ma-row { display: grid; grid-template-columns: 1fr 1fr; gap: 4px calc(14px * var(--ts)); border-top: 1px solid var(--border); padding-top: 6px; }
.ma-col { display: flex; flex-direction: column; min-width: 0; }
.ma-col .k { display: flex; align-items: center; gap: calc(6px * var(--ts)); font: 600 var(--fs-cap)/var(--lh-cap) var(--font-text); color: var(--text2); white-space: nowrap; }
.ma-col .k .meter { flex: 1; min-width: calc(22px * var(--ts)); max-width: calc(70px * var(--ts)); }
.ma-col .v { font: 600 var(--fs-body)/var(--lh-body) var(--font-text); color: var(--text); white-space: nowrap; font-variant-numeric: tabular-nums; }
/* M-B, status window; at 225% text its hero lies flat, as P-B's does, so the figures and tiles fit the work area. The window is the
   work area's height in every state (683 x 1032), so it never jumps when a headline wraps; the hero, the card and the tiles are laid
   out from the top and the room to spare falls under the tiles, at the end of the scrolling body, never between the hero and the card */
.mb-flat .t-line { margin-top: 2px; }
.mb-body.mb-large { gap: 14px; padding: 18px 28px 18px; }
/* at 225% the flat hero keeps the 64 px emblem (96), so its words are narrower and "Not reachable" takes two lines over two; the card
   and the tiles are a little tighter there, as P-B's are, so the tiles still show whole in every state */
.mb-large .card { padding: 16px 20px 14px; }
.mb-large .mb-figs { margin-bottom: 8px; }
.mb-large .tile { padding: 10px 14px 12px; }
/* at 100% the centred hero is held to 64 px with less room round it, so every state is at most 720 tall: the 720 px work area of a
   1366 x 768 laptop, where the window is kept on screen all day, shows the tiles rather than the emblem's halo */
.mb-body { display: flex; flex-direction: column; gap: 18px; padding: 20px 28px 20px; }
.mb-body .hero .t-hero { margin-top: 12px; }
.mb-figs { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; margin-bottom: 10px; }
.mb-figs:last-child { margin-bottom: 0; }
.mb-figs .fg .v { font: 600 var(--fs-num)/var(--lh-num) var(--font-display); }
.mb-figs .fg .u { font: 400 var(--fs-sec)/var(--lh-sec) var(--font-text); }
.mb-body .tile .meter { margin-top: 6px; }
.mb-body .tile .meter + .dt { margin-top: 4px; }
/* M-C, wide panel: the right column, with the live graph, takes the larger share of the width, and the graph is as tall as M-B's
   (a 72 px plot at 100%), so the wide layout gives the trend room; at 225% text the hero needs the width, so the columns are even */
.mc-body { display: flex; flex-direction: column; gap: 14px; padding: 16px 20px 18px; }
.mc-top { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.3fr); gap: 16px; align-items: stretch; }
.mc-top.wide-text { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); }
.mc-left { display: flex; flex-direction: column; justify-content: space-between; gap: 12px; align-items: flex-start; }
/* the headline and its line stay together at the top, the emblem centred on them as in P-B's flat hero; the room kept for a
   two-line headline (225%) and a two-line line lies under the line, above the button, so the panel's height holds in every state */
/* the room holds a two-line headline over a two-line line at every text size (the left column is narrower now) */
.mc-hero { min-height: calc(2 * var(--lh-title) + 2 * var(--lh-sec)); }
.mc-nobtn { height: max(36px, calc(var(--lh-body) + 18px)); }
.mc-right { display: flex; flex-direction: column; gap: 4px; min-width: 0; }
.mc-small { display: flex; flex-direction: column; gap: 10px; align-items: flex-start; }
.mc-body:has(> .mc-small) { padding: 14px 20px 16px; }
.mc-small .ma-row, .mc-small .mc-figs { align-self: stretch; }
.mtile .meter { margin-top: 6px; }
.shared { display: flex; gap: 28px; align-items: flex-start; }
.shared .col { display: flex; flex-direction: column; gap: 28px; align-items: flex-start; }
.settings-chappaai { --ctlw: 190px; }
`;

const theGraph = (st, height, min = 52) => graph({
  height, min, mirrored: true, flat: st.graph === 'flat', gutter: 44,
  down: { values: IN, max: scaleOf(st), label: `${scaleOf(st)} in` }, up: { values: OUT, max: scaleOf(st), label: `${scaleOf(st)} out` },
  note: st.graph === 'note' ? 'Traffic shows here once set up.' : '',
});
const inOut = (st, Fig = figure) =>
  `${Fig({ kind: 'in', label: 'In', value: st.inV, unit: 'Mbps' })}${Fig({ kind: 'out', label: 'Out', value: st.outV, unit: 'Mbps' })}`;
/** This month and Health as label over value (M-A's bottom row, and M-C's compact card). */
const monthHealthRow = (st) => {
  const col = (k, v) => `<div class="ma-col"><div class="k">${k}</div><div class="v fit">${esc(v)}</div></div>`;
  return `<div class="ma-row">${col(`<span>This month</span>${st.cap ? meter(st.cap.fraction) : ''}`, st.cap ? st.cap.row : st.month)}${col('<span>Health</span>', st.maHealth || st.health)}</div>`;
};

// ===== M-A, desk widget =====
function screenMA(st, small) {
  const parts = [`<div class="ma-line">${esc(st.maLine)}</div>`, `<div class="ma-figs">${inOut(st, figure)}</div>`];
  if (!small) parts.push(theGraph(st, 56, 52));
  parts.push(monthHealthRow(st));
  const body = `${bandStrip({ app: APP, name: NAME, theme: THEME, state: st.shape, word: st.strip || st.headline })}<div class="ma-body">${parts.join('')}</div>`;
  return win({ kind: 'borderless', width: 320, body });
}

// ===== M-B, status window =====
function screenMB(st, small) {
  const parts = [TS > 1
    // the flat hero keeps M-B's own 64 px emblem (96 at the 1.5 times cap), so the state shape grows with the text (18 px at 100%,
    // 28 at 225%) rather than shrinking to the 40 px emblem's 17 px beside a headline 2.25 times larger
    ? `<div class="mb-flat">${heroRow({ state: st.shape, headline: st.headline, line: st.line, size: 64, headClass: 't-hero', lineClass: 't-line' })}</div>`
    : hero({ state: st.shape, headline: st.headline, line: st.line, size: 64 })];
  if (!st.first) {
    const figs = `<div class="mb-figs">${inOut(st, figure)}</div>`;
    // at 225% the graph is drawn lower (64 rather than 88 before growing), so a two-line headline still leaves the tiles in view
    parts.push(card(small ? figs : `${figs}${theGraph(st, TS > 1 ? 72 : 88)}`, small ? 'padding:16px 20px' : ''));
    const month = st.cap
      ? statTile({ header: 'This month', figure: st.cap.used, size: 't-title', extra: meter(st.cap.fraction), detail: st.cap.detail })
      : statTile({ header: 'This month', figure: st.month, size: 't-title' });
    parts.push(`<div class="grid2">${month}${statTile({ header: 'Health', figure: st.health, size: 't-title', detail: st.healthDetail })}</div>`);
  }
  const body = `${band({ app: APP, name: NAME, theme: THEME, links: ['Settings', 'About'] })}${scroller(`<div class="mb-body${TS > 1 ? ' mb-large' : ''}">${parts.join('')}</div>`)}${
    footer({ when: st.first ? '' : `Updated ${st.when || '14:32'}`, buttons: st.button ? [button(st.button)] : [] })}`;
  // at 225% text one height in every state (the work area's), with the room to spare under the tiles
  return win({ width: 420, body, capped: true, fixed: TS > 1 && !small && !st.first });
}

// ===== M-C, wide panel =====
function screenMC(st, small) {
  const hr = heroRow({ state: st.shape, headline: st.headline, line: st.line, size: 40 });
  let inner;
  if (small || st.first) {
    // the compact card: the right column folds away; In and Out stay, the tiles become one row of label over value
    inner = `<div class="mc-small">${hr}${st.button ? button(st.button) : ''}${st.first ? '' : `<div class="mc-figs">${inOut(st, figure)}</div>${monthHealthRow(st)}`}</div>`;
  } else {
    // a state with no button keeps the button's room, so the panel keeps its height
    const left = `<div class="mc-left"><div class="mc-hero">${hr}</div>${st.button ? button(st.button) : '<div class="mc-nobtn"></div>'}</div>`;
    const right = `<div class="mc-right"><div class="mc-figs">${inOut(st, figure)}</div>${theGraph(st, 88)}</div>`;
    const month = st.cap
      ? miniTile({ header: 'This month', value: st.cap.used, extra: meter(st.cap.fraction), detail: st.cap.detail })
      : miniTile({ header: 'This month', value: st.month });
    // Health keeps its detail line in every state, as M-B's does ("Running for 6 days", "Since 03:17", "14 people connected"), so the
    // state's one fact sits under its word; the third tile is Today (in and out together), a fact no other tile gives, never a repeat
    const tiles = [month, miniTile({ header: 'Health', value: st.health, detail: st.healthDetail }), miniTile({ header: 'Today', value: st.today })];
    inner = `<div class="mc-top${TS > 1 ? ' wide-text' : ''}">${left}${right}</div><div class="grid3">${tiles.join('')}</div>`;
  }
  const body = `${band({ app: APP, name: NAME, theme: THEME, links: ['Settings', 'About'] })}${scroller(`<div class="mc-body">${inner}</div>`)}`;
  // the compact card is 320 wide; at 225% text 80 px more (600), so the band keeps Settings and About on the name's row
  const compact = small || st.first;
  return win({ width: compact ? 320 : 560, widen: compact ? 80 : 0, body, capped: true });
}

let THEME = 'dark';
let TS = 1;
const OPTIONS = {
  MA: {
    title: 'M-A, desk widget', draw: screenMA, cols: 6,
    note: 'M-A has no button: where a fix exists, the line says where it is. Right-clicking the widget opens the same menu as the tray icon. '
      + 'From the keyboard the widget is a tab stop: Shift+F10 or the Menu key opens its menu; the tray icon is reached with Win+B. '
      + 'The cap cells are drawn late in the month (their captions give the day).',
  },
  MB: {
    title: 'M-B, status window', draw: screenMB, cols: 4,
    note: 'At 100% text every state is at most 720 tall, so it fits the 720 px work area of a 1366 × 768 laptop with nothing below the fold. '
      + 'At 225% text the hero lies flat (the emblem beside the headline, as in P-B) and the window is the work area’s height in every state; the room to spare falls under the tiles. '
      + 'The cap cells are drawn late in the month (their captions give the day).',
  },
  MC: { title: 'M-C, wide panel', draw: screenMC, cols: 4, note: 'The cap cells are drawn late in the month (their captions give the day).' },
};
const THEME_NAME = { dark: 'Dark', light: 'Light', hc: 'High contrast (black)' };

/** One option's sheet: its twelve screens. */
export function optionSheet(opt, theme, ts) {
  THEME = theme; TS = ts;
  const o = OPTIONS[opt];
  const cells = ORDER.map(([s, small], i) =>
    cell({ id: `${opt}-${i}`, caption: capOf(STATES[s], small), html: o.draw(STATES[s], small === 'small') }));
  return sheet({ title: `Chappa\'ai ${o.title} · ${THEME_NAME[theme]} · ${ts === 1 ? '100' : '225'}% text`, theme, ts, cols: o.cols, cells, css: CSS, note: o.note || '' });
}

/** One screen of one option (for the pair sheet). */
export function drawScreen(opt, theme, ts, stateKey, small = false) {
  THEME = theme; TS = ts;
  return OPTIONS[opt].draw(STATES[stateKey], small);
}
export { CSS as CHAPPAAI_CSS };

// ===== shared: tray, menus, tooltip, hover card, Settings =====
// The status line says what the tooltip says (no "Bridge": the kind is in the hover card and Settings). Repairs sit at the top while needed.
const TAIL = (shown = true) => ['sep', { label: 'Settings…' }, { label: 'About Chappa\'ai' }, 'sep', { label: shown ? 'Hide the window' : 'Show the window' }, { label: 'Quit Chappa\'ai' }];
function trayMenu(kind) {
  if (kind === 'working') {
    return menu([{ label: 'Relay running, 14 people', status: true, shape: 'good' }, 'sep', { label: 'History…', bold: true }, { label: 'Relay details…' },
      { label: 'Pause the relay' }, { label: 'Restart the relay…' }, ...TAIL()]);
  }
  if (kind === 'first') {
    return menu([{ label: 'No relay set up yet', status: true, shape: 'paused' }, 'sep', { label: 'Set up a relay…' }, ...TAIL()]);
  }
  if (kind === 'warning') {
    return menu([{ label: 'Relay needs an update', status: true, shape: 'warning' }, 'sep', { label: 'Update the relay…', shield: true }, 'sep',
      { label: 'History…', bold: true }, { label: 'Relay details…' }, { label: 'Pause the relay' }, { label: 'Restart the relay…' }, ...TAIL()]);
  }
  if (kind === 'reach') {
    return menu([{ label: 'Relay not reachable since 11:40', status: true, shape: 'warning' }, 'sep', { label: 'Fix the connection…' }, 'sep',
      { label: 'History…', bold: true }, { label: 'Relay details…' }, { label: 'Pause the relay' }, { label: 'Restart the relay…' }, ...TAIL()]);
  }
  if (kind === 'metered') {
    // Continue the relay runs it on this metered network until the PC leaves it; the setting stays on
    return menu([{ label: 'Relay paused (metered network)', status: true, shape: 'paused' }, 'sep', { label: 'History…', bold: true }, { label: 'Relay details…' },
      { label: 'Continue the relay' }, { label: 'Restart the relay…' }, ...TAIL()]);
  }
  // the monthly data cap's three states: the status line names the cap, as the window's headline does
  const CAP_STATUS = { capFull: 'Monthly cap reached, relaying again 1 Jan', waiting: 'Relay waiting (monthly cap)', nearly: 'Monthly cap nearly reached' };
  const CAP_SHAPE = { capFull: 'paused', waiting: 'paused', nearly: 'warning' };
  if (CAP_STATUS[kind]) {
    return menu([{ label: CAP_STATUS[kind], status: true, shape: CAP_SHAPE[kind] }, 'sep', { label: 'History…', bold: true }, { label: 'Relay details…' },
      { label: 'Pause the relay' }, { label: 'Restart the relay…' }, ...TAIL()]);
  }
  if (kind === 'error') {
    return menu([{ label: 'Relay stopped at 03:17', status: true, shape: 'problem' }, 'sep', { label: 'Start the relay', shield: true }, 'sep',
      { label: 'History…', bold: true }, { label: 'Relay details…' }, ...TAIL()]);
  }
  // paused, with the window hidden: a plain Continue the relay where Pause the relay was, and Show the window
  return menu([{ label: 'Relay paused', status: true, shape: 'paused' }, 'sep', { label: 'History…', bold: true }, { label: 'Relay details…' },
    { label: 'Continue the relay' }, { label: 'Restart the relay…' }, ...TAIL(false)]);
}

const trayScene = (over, theme, clock = {}) =>
  `<div class="tray-scene"><div class="measure" style="display:inline-flex">${over}</div>${taskbar({ app: APP, theme, ...clock })}</div>`;

function settingsWindow() {
  const rows = [
    `<div class="t-title">Settings</div>`,
    section('Relay'),
    scard([
      srow({ label: 'Kind of relay', box: dropdown('Bridge', 112), glyph: true }),
      srow({ label: 'Name', box: textBox('QuietHarbour', 196), glyph: true, split: true }),
      sfact('Anyone can see it in public relay lists.'),
      // the box is empty and one line tall at every text size: the hint is a fact on show under it (rule 8), never a placeholder that
      // could be read as a value (in high contrast a placeholder is the same white as a real value) or wrap a one-line box onto two lines
      srow({ label: 'Contact, optional', box: textBox('', 196), glyph: true, split: true }),
      // the consequence on show, without a name a beginner does not know; the info glyph says who: only the Tor Project, which runs the network, sees it
      sfact('An email just for this relay. For a bridge, it is never shown publicly.'),
    ]),
    section('Limits'),
    scard([
      // the switch is named as every window, the tray and the hover card name it ("Monthly cap reached", "Data cap"), so one name joins them
      srow({ left: sw(false, 'Monthly data cap'), box: numberBox('500', { disabled: true }), unit: 'GB', glyph: true }),
      srow({ label: 'Starts on day', indent: true, box: numberBox('1', { disabled: true }), unit: '', sub: true }),
      srow({ left: sw(false, 'Limit speed'), box: numberBox('20', { disabled: true }), unit: 'Mbps', glyph: true, split: true }),
    ]),
    section('Power'),
    scard([
      srow({ left: sw(true, 'Keep this PC awake when plugged in'), glyph: true }),
      srow({ left: sw(true, 'Pause on a metered connection'), glyph: true, split: true }),
    ]),
    section('Window'),
    scard([
      // Theme (#160): Match Windows, Light or Dark; high contrast is followed whatever is chosen
      srow({ label: 'Theme', box: dropdown('Match Windows', 150) }),
      srow({ left: sw(true, 'Show the traffic graph'), split: true }),
      srow({ left: sw(false, 'Keep on top of other windows'), split: true }),
      srow({ left: sw(true, 'Start with Windows'), split: true }),
    ]),
    section('Privacy'),
    scard([srow({ left: sw(true, 'Keep history and logs'), glyph: true }), quietButtons([button('Delete what is kept…', 'quiet')])]),
    section('Relay software'),
    // the info glyph says: Chappa'ai's relay runs Tor, free software from the Tor Project. Updates (#114) live here with the version.
    // More relay tools, closed, holds Update the relay… (shield), Back up the relay's keys… and Check this relay…; while the relay needs an
    // update, the window's button and the tray menu's repair item carry the same command; while it is not reachable they carry Fix the
    // connection…, which opens the same check at its fix (both ports to open, the router steps behind Learn more)
    scard([srow({ label: 'Version', value: '0.4.9.3', glyph: true }),
      srow({ left: sw(true, 'Update the relay by itself'), glyph: true, split: true }),
      disclosure('More relay tools')]),
    section('Remove'),
    `<div>${button('Remove Chappa\'ai…', 'danger')}</div>`,
  ];
  const body = `<div class="page settings-chappaai">${rows.join('')}</div>${footer({ buttons: [button('Cancel', 'secondary'), button('Save', 'primary')] })}`;
  // 560 wide, as MALP's: one control column (190, growing with the text) for both apps, wide enough for a drop-down's longest value
  // on one line while a switch's label ("Monthly data cap") stays one line at 100%
  return win({ title: 'Chappa\'ai settings', showTitle: true, width: 560, body });
}

const STATUS_NOTE = 'Each menu’s first row is its status, a header that cannot be pressed: the state’s shape in front, smaller muted words (GrayText in high contrast) and room under it. It is not in the arrow-key order, and a screen reader reads it as text, not as a menu item.';
export function sharedSheet(theme, ts) {
  THEME = theme;
  const tip = `<div class="tray-scene"><div class="measure" style="display:inline-flex">${winTooltip('Chappa\'ai - Relay running, 14 people')}</div>${taskbar({ app: APP, theme })}</div>`;
  // Reachability names the port it was checked on: Tor's self-test checks only the relay port (the ORPort), while people reach a bridge on
  // its bridge port (obfs4), which cannot be checked from this PC. While the relay is not reachable a row names both ports to open
  // (RelayHealth asks for both to be forwarded); nine rows at most
  const card = (state, headline, reach, today, extra = []) => hoverCard({
    state, headline,
    groups: [
      { title: 'Relay', rows: [['Kind', 'Bridge'], ['Port 9001 reachable', reach], ...extra, ['Running for', '6 days'], ['Version', '0.4.9.3, up to date']] },
      { title: 'Today', rows: today },
      { title: 'This month', rows: [['Data used', '41.2 GB'], ['Data cap', 'None']] },
    ],
    foot: 'More in History and Relay details.',
  });
  const hc = card('good', 'Relay running, 14 people', 'Yes', [['In', '8.0 GB'], ['Out', '7.7 GB']]);
  // not reachable since 11:40: the headline dates it, as the status line does; Today's traffic is what it relayed until then
  const hcReach = card('warning', 'Relay not reachable since 11:40', 'No', [['In', '6.4 GB'], ['Out', '6.2 GB']], [['Ports to open', 'TCP 9001 and 43123']]);
  // the cap's scenes are late in the month, so the taskbar's clock says so
  const CLOCK = { capFull: { time: '09:40', date: '28/12/2026' }, nearly: { time: '18:05', date: '26/12/2026' } };
  const scene = (id, caption, kind) => cell({ id, caption, wrap: false, html: trayScene(trayMenu(kind), theme, CLOCK[kind]) });
  const col1 = [
    cell({ id: 'tip', caption: 'Tray icon and Windows’ tooltip (Windows draws the tooltip)', wrap: false, html: tip }),
    scene('menu-working', 'Tray menu, working', 'working'),
    scene('menu-capfull', 'Tray menu, monthly cap reached (Mon 28 Dec)', 'capFull'),
  ];
  const col2 = [
    scene('menu-first', 'Tray menu, first run (Set up a relay…)', 'first'),
    scene('menu-warning', 'Tray menu, with a repair (the relay needs an update)', 'warning'),
    scene('menu-reach', 'Tray menu, not reachable (Fix the connection…)', 'reach'),
  ];
  const col3 = [
    scene('menu-error', 'Tray menu, stopped (Start the relay)', 'error'),
    scene('menu-paused', 'Tray menu, paused, window hidden', 'paused'),
    scene('menu-metered', 'Tray menu, paused on a metered network', 'metered'),
  ];
  const col3b = [
    scene('menu-waiting', 'Tray menu, monthly cap: waiting to start', 'waiting'),
    scene('menu-nearly', 'Tray menu, monthly cap nearly reached (Sat 26 Dec)', 'nearly'),
  ];
  const col4 = [cell({ id: 'hover', caption: 'Hover card (over the tray icon)', html: hc }),
    cell({ id: 'hover-reach', caption: 'Hover card, not reachable', html: hcReach })];
  const col5 = [cell({ id: 'settings', caption: 'Settings, the whole scrolling page', html: settingsWindow() })];
  const raw = `<div class="shared">${[col1, col2, col3, col3b, col4, col5].map((c) => `<div class="col">${c.join('')}</div>`).join('')}</div>`;
  return sheet({ title: `Chappa\'ai, shared by the options: tray, menus, hover card, Settings · ${THEME_NAME[theme]} · ${ts === 1 ? '100' : '225'}% text`, theme, ts, raw, css: CSS, note: STATUS_NOTE });
}

export const SHEETS = [
  ...['MA', 'MB', 'MC'].map((o) => ({ name: `chappaai-${o}`, make: (t, s) => optionSheet(o, t, s) })),
  { name: 'chappaai-shared', make: sharedSheet },
];
