// SPDX-License-Identifier: GPL-3.0-or-later
// The mock-up kit (#162): the family's components as HTML strings, drawn with kit.css. Each returns markup; nothing here knows an app's copy.
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const here = path.dirname(fileURLToPath(import.meta.url));
export const repo = path.resolve(here, '../../../..');

export const esc = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');

let uid = 0;
const next = () => `k${++uid}`;

/** An SVG from the repository, inline, with its ids made unique so a page can hold many. */
export function svgFile(rel, cls = '') {
  let s = readFileSync(path.join(repo, rel), 'utf8');
  s = s.replace(/<\?xml[^>]*>/g, '').replace(/<!--[\s\S]*?-->/g, '').replace(/<title>[\s\S]*?<\/title>/g, '');
  const ids = [...s.matchAll(/\sid="([^"]+)"/g)].map((m) => m[1]);
  for (const id of ids) {
    const n = `${id}-${next()}`;
    s = s.replaceAll(`id="${id}"`, `id="${n}"`).replaceAll(`url(#${id})`, `url(#${n})`);
  }
  s = s.replace(/<svg([^>]*?)\swidth="[^"]*"/, '<svg$1').replace(/<svg([^>]*?)\sheight="[^"]*"/, '<svg$1');
  return s.replace('<svg', `<svg aria-hidden="true"${cls ? ` class="${cls}"` : ''}`).trim();
}

/** The app's mark: the coloured mark, or in high contrast the one-colour mark drawn in WindowText. */
export const mark = (app, theme) => svgFile(`assets/logo-${app}/${theme === 'hc' ? 'mark-mono' : 'mark'}.svg`);
/** The 20 px tray mark for the taskbar's colour. */
export const trayMark = (app, theme) =>
  svgFile(`assets/logo-${app}/${theme === 'hc' ? 'mark-mono-20' : theme === 'light' ? 'mark-20-light' : 'mark-20'}.svg`);

// ===== state shapes =====
export const SHAPES = ['good', 'paused', 'warning', 'problem'];
/** A small state shape (circle, ring, triangle, diamond) in the state's colour; size in px at 100%, grows with the text. */
export function shape(kind, size = 12) {
  const inner = {
    good: '<circle cx="15" cy="15" r="13" fill="currentColor"/>',
    paused: '<circle cx="15" cy="15" r="11.5" fill="none" stroke="currentColor" stroke-width="5"/>',
    warning: '<polygon points="15,3 28,26 2,26" fill="currentColor" stroke="currentColor" stroke-width="3" stroke-linejoin="round"/>',
    problem: '<polygon points="15,1.5 28.5,15 15,28.5 1.5,15" fill="currentColor" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/>',
  }[kind];
  return `<svg class="shape s-${kind}" viewBox="0 0 30 30" style="width:calc(${size}px * var(--ts));height:calc(${size}px * var(--ts))" aria-hidden="true">${inner}</svg>`;
}

/** The emblem (StatusHero's AEmblem): halo, disc, the blue-to-orange gate when good, and the shape. size is px at 100%; it grows with the text up to 1.5 times. */
export function emblem(kind, size = 104) {
  const id = next();
  const tint = `var(--${kind}-tint)`;
  const shapes = {
    good: '<circle cx="52" cy="52" r="15" fill="var(--good)"/>',
    paused: '<circle cx="52" cy="52" r="13" fill="none" stroke="var(--paused)" stroke-width="4"/>',
    warning: '<polygon transform="translate(37 37)" points="15,2 28,26 2,26" fill="var(--warning)" stroke="var(--warning)" stroke-width="3" stroke-linejoin="round"/>',
    problem: '<polygon transform="translate(37 37)" points="15,1 29,15 15,29 1,15" fill="var(--problem)" stroke="var(--problem)" stroke-width="3" stroke-linejoin="round"/>',
  }[kind];
  return `<div class="emblem" style="width:calc(${size}px * var(--zl));height:calc(${size}px * var(--zl))"><svg viewBox="0 0 104 104" aria-hidden="true">
<defs><radialGradient id="h${id}"><stop offset="0" style="stop-color:${tint}"/><stop offset=".62" style="stop-color:${tint}"/><stop offset="1" style="stop-color:transparent"/></radialGradient>
<linearGradient id="g${id}" x1="14" y1="0" x2="90" y2="0" gradientUnits="userSpaceOnUse"><stop offset="0" style="stop-color:var(--gate-a)"/><stop offset="1" style="stop-color:var(--gate-b)"/></linearGradient></defs>
<circle cx="52" cy="52" r="52" fill="url(#h${id})"/>
<circle cx="52" cy="52" r="37.5" style="fill:var(--card);stroke:var(--border)" stroke-width="1"/>
${kind === 'good' ? `<circle cx="52" cy="52" r="36.5" fill="none" stroke="url(#g${id})" stroke-width="3" class="gate"/>` : ''}
${shapes}</svg></div>`;
}

// ===== windows =====
const CAPTION_BUTTONS = '<div class="cbtn nocount">&#xE921;</div><div class="cbtn nocount">&#xE922;</div><div class="cbtn nocount">&#xE8BB;</div>';
/** A window with Windows 11's frame. kind 'normal' has a title bar with the caption buttons (its title hidden when the band says the name); 'borderless' has none. width is px at 100% and grows with the text (TextScale.Grows). */
export function win({ kind = 'normal', title = '', showTitle = false, width, body, minHeight, capped = false, fixed = false, widen = 0 }) {
  // widen: px more at 225% text (in step with the text size) where the window's widest row needs more than its width times --grow
  // fixed: the window is the work area's height in every state (with capped); its body is laid out from the top and any room to spare
  // falls at the end of the scrolling body, under the last tile, never between the hero and the figures
  const style = [widen ? `width:calc(${width}px * var(--grow) + (var(--ts) - 1) / 1.25 * ${widen}px)` : `width:calc(${width}px * var(--grow))`];
  if (minHeight) style.push(`min-height:calc(${minHeight}px * var(--grow))`);
  const bar = kind === 'normal'
    ? `<div class="titlebar"><div class="ttl${showTitle ? '' : ' nocount'}">${showTitle ? esc(title) : ''}</div>${CAPTION_BUTTONS}</div>`
    : '';
  return `<div class="win ${kind === 'borderless' ? 'borderless' : ''}${capped ? ' capped' : ''}${fixed ? ' fixed' : ''}" style="${style.join(';')}">${bar}${body}</div>`;
}

/**
 * A status window's body between the band and the footer. With the window capped at the work area (1032 px on a 1920 x 1080 screen
 * at 100% display scale, less the taskbar), the body scrolls while the band and the footer stay in view; the page script shows the
 * scroll bar and says so in the caption when it does.
 */
export const scroller = (inner, { whole = false } = {}) => `<div class="scroller${whole ? ' whole' : ''}">${inner}<div class="sbar nocount"></div></div>`;
// whole: the visible body ends on a whole card. A card that would cross the fold starts below it instead (reached by scrolling), so
// the fold never runs through a line of text; the room it leaves stays empty above the footer, with the scroll bar saying there is more

/** The full band: mark, name, the app's links at the end, and the hairline. */
export function band({ app, name, theme, links = [] }) {
  return `<div class="band"><div class="band-row"><div class="band-id"><span class="band-mark">${mark(app, theme)}</span><span class="band-name">${esc(name)}</span></div>${
    links.length ? `<div class="band-links">${links.map((l) => button(l, 'header')).join('')}</div>` : ''
  }</div></div><div class="hairline"></div>`;
}

/** The desk widget's band strip: 36 px, mark, name, and the state's shape and word at the end; then the hairline. */
export function bandStrip({ app, name, theme, state, word }) {
  return `<div class="band strip"><div class="strip-row"><div class="strip-id"><span class="strip-mark">${mark(app, theme)}</span><span class="strip-name">${esc(name)}</span></div><div class="strip-state">${shape(state, 11)}<span>${esc(word)}</span></div></div></div><div class="hairline"></div>`;
}

/** The status hero, centred: emblem, headline (Hero 28/34), one line (15/22). */
export function hero({ state, headline, line, size = 104 }) {
  return `<div class="hero">${emblem(state, size)}<div class="t-hero">${esc(headline)}</div>${line ? `<div class="t-line">${esc(line)}</div>` : ''}</div>`;
}

/** The hero laid flat: a small emblem left of the headline and line. headClass picks the headline's style. */
export function heroRow({ state, headline, line, size = 40, headClass = 't-title', lineClass = 't-sec' }) {
  return `<div class="hero-row">${emblem(state, size)}<div class="words"><div class="${headClass}">${esc(headline)}</div>${line ? `<div class="${lineClass}">${esc(line)}</div>` : ''}</div></div>`;
}

// ===== buttons =====
/** The shield that says Windows asks for permission: a plain shield in the label's colour. */
export const shield = () =>
  '<svg class="gl-shield" viewBox="0 0 16 16" aria-hidden="true"><path d="M8 .9 14.2 3.2V7.6C14.2 11.2 11.6 14 8 15.2 4.4 14 1.8 11.2 1.8 7.6V3.2Z" fill="currentColor"/><path d="M8 2.6V13.5C10.6 12.4 12.5 10.3 12.5 7.6V4.3Z" fill="currentColor" opacity=".45" style="mix-blend-mode:normal"/></svg>';
/** A button: primary, secondary, quiet, danger (quiet danger), header (a link on the band), disabled. Pass {label, shield} or a string. */
export function button(b, kind) {
  const o = typeof b === 'string' ? { label: b } : b;
  const k = kind || o.kind || 'primary';
  return `<span class="btn btn-${k}">${o.shield ? shield() : ''}<span>${esc(o.label)}</span></span>`;
}

/** The footer bar: the time on the left, the buttons on the right. */
export function footer({ when, buttons = [] }) {
  return `<div class="footer">${when ? `<div class="when">${esc(when)}</div>` : '<div></div>'}<div class="btns">${buttons.join('')}</div></div>`;
}

// ===== figures, tiles, cards =====
/** The key bar: a short stroke in the line's colour and dash, so the figure names its line. */
export function keyBar(kind) {
  return `<span class="keybar"><svg width="16" height="4" style="width:calc(16px * var(--ts));height:4px" viewBox="0 0 16 4" preserveAspectRatio="none"><line x1="1" y1="2" x2="15" y2="2" class="ln ln-${kind}" style="stroke-width:3"/></svg></span>`;
}
/** A figure stacked: key bar and label over the value and unit. */
export const figure = ({ kind, label, value, unit }) =>
  `<div class="fg"><div class="lab">${kind ? keyBar(kind) : ''}<span>${esc(label)}</span></div><div class="v">${esc(value)}<span class="u">${esc(unit)}</span></div></div>`;
/** A figure on one line: key bar, label, value, unit. */
export const figureInline = ({ kind, label, value, unit }) =>
  `<div class="fi"><span class="lab">${kind ? keyBar(kind) : ''}<span>${esc(label)}</span></span><span class="v">${esc(value)}</span><span class="u">${esc(unit)}</span></div>`;

/** A stat tile: label, the figure (drawn smaller when too wide, as FigureFit does), one small detail. */
export const statTile = ({ header, figure: f, detail, size = 't-num', extra = '' }) =>
  `<div class="tile"><div class="hd">${esc(header)}</div><div class="fig ${size} fit">${esc(f)}</div>${extra}${detail ? `<div class="dt">${esc(detail)}</div>` : ''}</div>`;
/** A small tile: label over a 16 px value. */
export const miniTile = ({ header, value, extra = '', detail = '' }) =>
  `<div class="mtile"><div class="hd">${esc(header)}</div><div class="val fit">${esc(value)}</div>${extra}${detail ? `<div class="dt">${esc(detail)}</div>` : ''}</div>`;
export const card = (inner, style = '') => `<div class="card" style="${style}">${inner}</div>`;

// ===== graph =====
/** Fixed sample points, so every picture shows the same minute: a seeded walk around a level. */
export function samples(seed, level, swing, n = 61, last) {
  let t = seed >>> 0;
  const rnd = () => { t += 0x6D2B79F5; let r = Math.imul(t ^ (t >>> 15), 1 | t); r ^= r + Math.imul(r ^ (r >>> 7), 61 | r); return ((r ^ (r >>> 14)) >>> 0) / 4294967296; };
  const out = [];
  for (let i = 0; i < n; i++) out.push(level + swing * (0.55 * Math.sin(i / 6.5 + seed) + 0.3 * Math.sin(i / 2.3 + seed * 2)) + swing * 0.5 * (rnd() - 0.5));
  if (last !== undefined) out[n - 1] = last;
  return out;
}
const pts = (vals, y) => vals.map((v, i) => `${((i / (vals.length - 1)) * 600).toFixed(1)},${y(v).toFixed(2)}`).join(' ');

/**
 * The traffic graph. One scale, unmirrored: series [{kind:'in'|'out', values}], max, labels top and bottom in the right gutter (no app uses it now).
 * Mirrored (Chappa\'ai and MALP): {mirrored:true, down:{values,max,label}, up:{values,max,label}}: In or Down above a labelled zero line, Out or Up
 * below; Chappa\'ai gives both halves one max (a relay forwards about what it receives), MALP each its own. With flat, both lines lie along the zero line.
 * flat: both lines at zero (stopped, paused): In drawn just above the zero line and Out just below, so both are seen (as MALP's flat graph).
 * note: words in the plot instead of lines (Chappa\'ai's first run), never a bare box; no scale and no grid, so the words have the full width.
 * Under the plot a caption says the time the graph covers (time; false for none).
 * height is px at 100% and grows with the window, never below min px at 100% times the text scale (so it matches MALP's three-label graph); gutter is px at 100% and grows with the text.
 */
export function graph({ height = 80, series = [], max = 4, top = '', bottom = '0', mid = '', flat = false, note = '', mirrored = false, down, up, gutter = 44, time = 'Last minute', min = 0 }) {
  const inset = 'calc(8px * var(--ts))';
  const h = min ? `max(calc(${height}px * var(--grow)), calc(${min}px * var(--ts)))` : `calc(${height}px * var(--grow))`;

  if (note) {
    // the first run: no traffic yet, so no scale and no grid; the words take the plot's full width (gutter included) and stay on one line.
    // No "Last minute" under the words (no minute has been measured), but its room is kept, so the rows stay level with the partner's
    return timeWrap(`<div class="graph" style="height:${h}"><div class="plot"><div class="gnote"><span>${esc(note)}</span></div></div></div>`, time, true);
  }
  if (flat && mirrored) {
    // stopped or paused, mirrored: both lines along the zero line, In (down) just above it and Out (up) just below, so both are seen
    const grid = '<line x1="0" y1="0" x2="600" y2="0" class="gl"/><line x1="0" y1="100" x2="600" y2="100" class="gl"/><line x1="0" y1="50" x2="600" y2="50" class="zl"/>';
    const fl = (kind, topCss) => `<svg class="flat" viewBox="0 0 600 2" preserveAspectRatio="none" style="top:${topCss}" aria-hidden="true"><line x1="0" y1="1" x2="600" y2="1" class="ln ln-${kind}"/></svg>`;
    const flatLines = `${fl('in', 'calc(50% - 4px)')}${fl('out', 'calc(50% + 2px)')}`;
    const labels = `<span style="top:0">${esc(down.label)}</span><span style="top:50%;transform:translateY(-50%)">0</span><span style="bottom:0">${esc(up.label)}</span>`;
    return timeWrap(`<div class="graph" style="height:${h};--gw:${gutter}px"><div class="plot"><svg viewBox="0 0 600 100" preserveAspectRatio="none" style="top:${inset};height:calc(100% - 2 * ${inset})" aria-hidden="true">${grid}</svg><div class="flatbox" style="top:${inset};bottom:${inset}">${flatLines}</div></div><div class="gut">${labels}</div></div>`, time);
  }
  if (flat) {
    const grid = '<line x1="0" y1="0" x2="600" y2="0" class="gl"/><line x1="0" y1="100" x2="600" y2="100" class="gl"/>';
    const fl = (kind, bottomCss) => `<svg class="flat" viewBox="0 0 600 2" preserveAspectRatio="none" style="bottom:${bottomCss}" aria-hidden="true"><line x1="0" y1="1" x2="600" y2="1" class="ln ln-${kind}"/></svg>`;
    const flatLines = flat ? `${fl('in', `calc(${inset} + 1px)`)}${fl('out', `calc(${inset} - 3px)`)}` : '';
    const words = note ? `<div class="gnote"><span>${esc(note)}</span></div>` : '';
    const labels = `<span style="top:0">${esc(top)}</span><span style="bottom:0">${esc(bottom)}</span>`;
    return timeWrap(`<div class="graph" style="height:${h};--gw:${gutter}px"><div class="plot"><svg viewBox="0 0 600 100" preserveAspectRatio="none" style="top:${inset};height:calc(100% - 2 * ${inset})" aria-hidden="true">${grid}</svg>${flatLines}${words}</div><div class="gut">${labels}</div></div>`, time);
  }
  let lines = '';
  let grid = '';
  let labels = '';
  if (mirrored) {
    grid = '<line x1="0" y1="0" x2="600" y2="0" class="gl"/><line x1="0" y1="100" x2="600" y2="100" class="gl"/><line x1="0" y1="50" x2="600" y2="50" class="zl"/>';
    {
      lines += `<polyline class="ln ln-in" points="${pts(down.values, (v) => 50 - (Math.min(v, down.max) / down.max) * 50)}"/>`;
      lines += `<polyline class="ln ln-out" points="${pts(up.values, (v) => 50 + (Math.min(v, up.max) / up.max) * 50)}"/>`;
      labels = `<span style="top:0">${esc(down.label)}</span><span style="top:50%;transform:translateY(-50%)">0</span><span style="bottom:0">${esc(up.label)}</span>`;
    }
  } else {
    grid = `<line x1="0" y1="0" x2="600" y2="0" class="gl"/>${mid !== '' ? '<line x1="0" y1="50" x2="600" y2="50" class="gl"/>' : ''}<line x1="0" y1="100" x2="600" y2="100" class="gl"/>`;
    {
      for (const s of series) lines += `<polyline class="ln ln-${s.kind}" points="${pts(s.values, (v) => 100 - (Math.min(v, max) / max) * 100)}"/>`;
      labels = `<span style="top:0">${esc(top)}</span>${mid !== '' ? `<span style="top:50%;transform:translateY(-50%)">${esc(mid)}</span>` : ''}<span style="bottom:0">${esc(bottom)}</span>`;
    }
  }
  return timeWrap(`<div class="graph" style="height:${h};--gw:${gutter}px"><div class="plot"><svg viewBox="0 0 600 100" preserveAspectRatio="none" style="top:${inset};height:calc(100% - 2 * ${inset})" aria-hidden="true">${grid}${lines}</svg></div><div class="gut">${labels}</div></div>`, time);
}

/** A graph with the caption under its plot saying the time it covers ("Last minute"), so a dip can be placed in time. */
// roomOnly: the caption's room is kept but nothing is drawn or read in it (the first run, before any minute was measured)
export const timeWrap = (g, time = 'Last minute', roomOnly = false) => (time
  ? `<div class="gwrap">${g}${roomOnly ? '<div class="gtime room nocount" aria-hidden="true">&nbsp;</div>' : `<div class="gtime">${esc(time)}</div>`}</div>`
  : g);

// ===== MALP pieces =====
/** The three quality segments, one per verdict the app gives (Quality.Summary: Poor 1, Fair 2, Good 3), filled in the state's colour, and the word. */
export const QSTEPS = 3;
export const qualitySegments = ({ n, state = 'good', word = '', w = 14, h = 6 }) =>
  `<div class="qseg" style="--qw:${w}px;--qh:${h}px;--qc:var(--${state})">${Array.from({ length: QSTEPS }, (_, i) => `<i class="${i < n ? 'on' : ''}"></i>`).join('')}${word ? `<span class="t-cap c-text" style="margin-left:calc(6px * var(--ts))">${esc(word)}</span>` : ''}</div>`;
/** The allowance (or data cap) meter: a thin bar filled with Accent, one colour with no traffic meaning; Warning at 80% or more. */
export const meter = (fraction) => `<div class="meter${fraction >= 0.8 ? ' warn' : ''}"><b style="width:${(fraction * 100).toFixed(1)}%"></b></div>`;

// ===== menu, hover card, Windows' own =====
/**
 * The context menu. items: {label, bold, check, shield, status, shape, hi} or 'sep'. The first column is the icon column: a tick, the
 * shield (Windows asks for permission) or the status row's shape, so every item's words start at the same x.
 * The status row ({status:true, shape}) is a header, not a command: the state's shape stands in the tick column (as the hover card's
 * headline has it), the words are smaller and muted (GrayText in high contrast, as Windows draws a row that cannot be pressed), and
 * it has more room under it. In the app it is not in the arrow-key order and a screen reader reads it as text, not as a menu item.
 */
export function menu(items) {
  return `<div class="menu" role="menu">${items
    .map((it) => {
      if (it === 'sep') return '<div class="msep" role="separator"></div>';
      if (it.status) {
        return `<div class="mi status" role="presentation" aria-disabled="true"><span class="tick">${it.shape ? shape(it.shape, 11) : ''}</span><span class="lbl"><span>${esc(it.label)}</span></span><span></span></div>`;
      }
      const cls = ['mi', it.bold ? 'bold' : '', it.hi ? 'hi' : ''].join(' ');
      // the shield stands in the icon column (the tick column), as the status row's shape does, so every item's words start at one x
      return `<div class="${cls}" role="menuitem"><span class="tick${it.shield ? '' : ' nocount'}">${it.shield ? shield() : it.check ? '&#xE73E;' : ''}</span><span class="lbl"><span>${esc(it.label)}</span></span><span></span></div>`;
    })
    .join('')}</div>`;
}

/** The hover card: a headline with the state shape, headed groups of rows, a last muted line. Nothing in it looks clickable. */
export function hoverCard({ state, headline, groups, foot, width = 280 }) {
  return `<div class="hcard" style="width:calc(${width}px * var(--grow))"><div class="head">${shape(state, 12)}<span>${esc(headline)}</span></div>${groups
    .map((g) => `<div class="grp"><div class="t-sect">${esc(g.title)}</div>${g.rows.map(([k, v]) => `<div class="kv"><span class="k">${esc(k)}</span><span class="vv">${esc(v)}</span></div>`).join('')}</div>`)
    .join('')}${foot ? `<div class="foot">${esc(foot)}</div>` : ''}</div>`;
}

/** Windows' tooltip (Windows draws it; only the words are the app's). */
export const winTooltip = (text) => `<div class="wtip">${esc(text)}</div>`;

/** The right end of a Windows 11 taskbar: the overflow chevron, the app's tray icon (selected), network, sound, battery and the clock. */
export function taskbar({ app, theme, time = '14:32', date = '2/12/2026', width = 300 }) {
  return `<div class="taskbar nocount" style="width:${width}px"><div class="ti">&#xE70E;</div><div class="ti sel">${trayMark(app, theme)}</div><div class="ti">&#xE701;</div><div class="ti">&#xE767;</div><div class="clock">${time}<br>${date}</div></div>`;
}

// ===== settings =====
export const section = (t) => `<div class="sect t-sect">${esc(t)}</div>`;
export const info = (open = false) => `<span class="info nocount">${open ? '&#xE711;' : '&#xE946;'}</span>`;
export const sw = (on, label, { disabled = false } = {}) =>
  `<div class="sw ${on ? 'on' : ''}"><span class="track"><span class="knob"></span></span><span class="lab${disabled ? ' dis' : ''}">${esc(label)}</span></div>`;
export const numberBox = (v, { disabled = false } = {}) => `<span class="nbox${disabled ? ' dis' : ''}">${esc(v)}</span>`;
/** A text box; an empty one may show a placeholder in the secondary colour. */
export const textBox = (v, w = 170, placeholder = '') => `<span class="nbox tbox" style="width:calc(${w}px * var(--ts))">${v ? esc(v) : placeholder ? `<span class="ph">${esc(placeholder)}</span>` : '​'}</span>`;
export const dropdown = (v, w = 120) => `<span class="nbox dd" style="width:calc(${w}px * var(--ts))"><span>${esc(v)}</span><span class="chev nocount">&#xE70D;</span></span>`;
/**
 * A settings row. left: a switch (sw()) or a plain label {text}; box: a number/text box or a drop-down; unit: text; value: a read-only
 * value; glyph: true for an info glyph. split: a divider above it. sub: a row that belongs to the one above, its label indented by the
 * switch's width. Every control (box, drop-down, value) sits in one control column of fixed width at the end of the row, before the
 * info glyph's column (--ctlw, which grows with the text), so every box and drop-down on the page starts at the same x, whether its
 * label is a switch or plain words; a number box is followed by its unit (a fixed width), a text box or drop-down fills the column.
 */
export function srow({ left, label, labelDis = false, box = '', unit, unitDis = false, glyph = false, split = false, sub = false, indent = false, value }) {
  const l = left || `${indent ? '<span class="indent"></span>' : ''}<span class="lab${labelDis ? ' dis' : ''}">${esc(label)}</span>`;
  const ctl = box || value !== undefined || unit !== undefined
    ? `<span class="ctl">${value !== undefined ? `<span class="val">${esc(value)}</span>` : ''}${box}${unit !== undefined ? `<span class="unit${unitDis ? ' dis' : ''}">${esc(unit)}</span>` : ''}</span>`
    : '';
  return `<div class="srow${split ? ' split' : ''}${sub ? ' sub' : ''}">${l}${ctl}<span class="glyph-slot">${glyph ? info() : ''}</span></div>`;
}
/** A fact on show under a row while it applies (rule 8), its words starting where the row's label starts. */
export const sfact = (t) => `<div class="sfact">${esc(t)}</div>`;
export const scard = (rows) => `<div class="scard">${rows.join('')}</div>`;
/** A closed disclosure (Brand.Style.Disclosure): a quiet header with the chevron; what it holds is not on show and not counted. */
export const disclosure = (label) => `<div class="disc"><span class="btn btn-quiet"><span>${esc(label)}</span><span class="chev nocount">&#xE70D;</span></span></div>`;
export const quietButtons = (btns, indent = false) => `<div class="qbtns${indent ? ' ind' : ''}">${btns.join('')}</div>`;

// ===== the sheet =====
const PAGE_SCRIPT = `
<script>
function fitFigures(){document.querySelectorAll('.fit').forEach(function(el){el.style.fontSize='';var cs=getComputedStyle(el);var fs=parseFloat(cs.fontSize);
 if(el.scrollWidth>el.clientWidth+0.5){var s=Math.max(0.5,el.clientWidth/el.scrollWidth);el.style.fontSize=(fs*s)+'px';}});}
function countWords(el){var w=document.createTreeWalker(el,NodeFilter.SHOW_TEXT);var parts=[];var n;
 while((n=w.nextNode())){if(n.parentElement.closest('.nocount,svg'))continue;parts.push(n.nodeValue);}
 return parts.join(' ').split(/\\s+/).filter(function(x){return /[\\p{L}\\p{N}]/u.test(x);}).length;}
function wholeCards(){document.querySelectorAll('.scroller.whole').forEach(function(sc){var fold=sc.getBoundingClientRect().bottom;var body=sc.firstElementChild;
 Array.prototype.some.call(body.children,function(c){var r=c.getBoundingClientRect();if(r.bottom>fold+0.5&&r.top<fold){c.style.marginTop=(parseFloat(getComputedStyle(c).marginTop)+fold-r.top+1)+'px';return true;}return r.top>=fold;});});}
function scrollers(){wholeCards();document.querySelectorAll('.scroller').forEach(function(sc){var b=sc.querySelector('.sbar');var over=sc.scrollHeight>sc.clientHeight+1;
 if(b){b.style.display=over?'block':'none';if(over){b.style.height=Math.max(24,(sc.clientHeight-8)*sc.clientHeight/sc.scrollHeight)+'px';}}
 var c=sc.closest('[data-screen]');if(c&&over)c.setAttribute('data-scrolls','');});}
function foldCuts(cell){var cuts=[];cell.querySelectorAll('.scroller').forEach(function(sc){var b=sc.getBoundingClientRect().bottom;
 var w=document.createTreeWalker(sc,NodeFilter.SHOW_TEXT);var n;while((n=w.nextNode())){if(!/\\S/.test(n.nodeValue))continue;if(n.parentElement.closest('.nocount'))continue;
  var r=document.createRange();r.selectNodeContents(n);Array.prototype.forEach.call(r.getClientRects(),function(q){if(q.height>0&&q.top<b-0.5&&q.bottom>b+0.5)cuts.push(n.nodeValue.trim());});}});
 return cuts;}
window.__layout=function(base){fitFigures();scrollers();var out=[];document.querySelectorAll('[data-screen]').forEach(function(cell){
 var m=cell.querySelector('.measure');var r=m.getBoundingClientRect();var W=Math.round(r.width),H=Math.round(r.height);var id=cell.getAttribute('data-screen');
 var d=cell.querySelector('.dim');var s=W+' \\u00d7 '+H;if(base&&base[id]){s=base[id]+' at 100%, '+W+' \\u00d7 '+H+' at 225% text';}
 if(cell.getAttribute('data-scrolls')!==null)s+=', capped at the screen: the body scrolls, the band and footer stay';
 if(d&&cell.getAttribute('data-nodim')===null)d.textContent=s;
 var wc=m.getAttribute('data-nowords')===null?countWords(m):null;out.push({id:id,size:W+' \\u00d7 '+H,words:wc,ok:wc,cut:foldCuts(cell),over:(function(sc){return sc?Math.round(sc.scrollHeight-sc.clientHeight):0;})(cell.querySelector(".scroller"))});});
 var sh=document.querySelector('.sheet').getBoundingClientRect();return {w:Math.ceil(sh.width),h:Math.ceil(sh.height),screens:out};};
</script>`;

/** A cell of a sheet: the caption (what it shows, its size) and the screen. */
export const cell = ({ id, caption, html, noDim = false, wrap = true, noWords = false }) =>
  `<div class="cell" data-screen="${esc(id)}"${noDim ? ' data-nodim' : ''}><div class="cap"><b>${esc(caption)}</b>${noDim ? '' : ' · <span class="dim"></span>'}</div>${
    wrap ? `<div class="measure" style="display:inline-flex"${noWords ? ' data-nowords' : ''}>${html}</div>` : html
  }</div>`;

/** A whole sheet: a neutral backdrop, a title, an optional note under it, the cells in a grid. */
export function sheet({ title, theme, ts, cols = 3, cells, raw, css = '', note = '' }) {
  return `<!DOCTYPE html><html lang="en-AU"><head><meta charset="utf-8"><title>${esc(title)}</title><link rel="stylesheet" href="../kit.css">${css ? `<style>${css}</style>` : ''}</head>
<body><div class="sheet theme-${theme}" style="--ts:${ts}"><div class="sheet-title">${esc(title)}</div>${note ? `<div class="sheet-note">${esc(note)}</div>` : ''}${
    raw || `<div class="sheet-grid" style="grid-template-columns:repeat(${cols}, auto)">${cells.join('')}</div>`
  }</div>${PAGE_SCRIPT}</body></html>`;
}
