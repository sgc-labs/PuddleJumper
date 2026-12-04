// SPDX-License-Identifier: GPL-3.0-or-later
// The pair sheet (#162): each Chappa'ai option beside its MALP counterpart, snapped at the top and the side edge, each window at its own
// height (nothing is stretched into empty space). The desk widgets share one row template, so they match in every state: the pair is
// drawn working, at the smallest size, in the first run, in warning and stopped. The status windows and panels are drawn working.
import { cell, sheet } from './kit.mjs';
import { drawScreen as chappaaiScreen, CHAPPAAI_CSS } from './chappaai.mjs';
import { drawScreen as malpScreen, MALP_CSS } from './malp.mjs';

const THEME_NAME = { dark: 'Dark', light: 'Light', hc: 'High contrast (black)' };

const PAIR_CSS = `
.pairs { display: flex; flex-direction: column; gap: 32px; align-items: flex-start; }
.prow { display: flex; gap: 40px; align-items: flex-start; flex-wrap: wrap; }
.pair { display: flex; align-items: flex-start; gap: 0; }
.nat { font: 400 12px/16px var(--font-text); color: var(--caption); }
`;

/** After the fonts are in, each window's own size is said in the caption, and whether the two are the same height. */
const NATURAL = `<script>
document.fonts.ready.then(function () {
  document.querySelectorAll('.pair').forEach(function (p) {
    var s = Array.prototype.map.call(p.children, function (c) { var r = c.getBoundingClientRect(); return [Math.round(r.width), Math.round(r.height)]; });
    var n = p.closest('.cell').querySelector('.nat');
    n.textContent = 'Chappa\'ai ' + s[0][0] + ' \\u00d7 ' + s[0][1] + ', MALP ' + s[1][0] + ' \\u00d7 ' + s[1][1]
      + (s[0][1] === s[1][1] ? '. The same height.' : '. Snapped at the top; each keeps its own height.');
  });
});
</script>`;

export function pairSheet(theme, ts) {
  const pc = (m, p, state, small, caption) => {
    const html = `<div class="pair">${chappaaiScreen(m, theme, ts, state, small)}${malpScreen(p, theme, ts, state, small)}</div>`;
    return cell({ id: `${m}-${p}-${state}${small ? '-small' : ''}`, caption, html, noDim: true, noWords: true })
      .replace('</div><div class="measure"', '</div><div class="nat"></div><div class="measure"');
  };
  const rows = [
    [pc('MA', 'PA', 'working', false, 'M-A beside P-A, working'), pc('MA', 'PA', 'working', true, 'M-A beside P-A, smallest (the graph off)'),
      pc('MA', 'PA', 'first', false, 'M-A beside P-A, first run'), pc('MA', 'PA', 'error', false, 'M-A beside P-A, stopped and no internet'),
      pc('MA', 'PA', 'warning', false, 'M-A beside P-A, warning (an update; Wi-Fi is unreliable)')],
    [pc('MB', 'PB', 'working', false, 'M-B status window beside P-B status window, working'), pc('MC', 'PC', 'working', false, 'M-C wide panel beside P-C quality first, working')],
  ];
  const raw = `<div class="pairs">${rows.map((r) => `<div class="prow">${r.join('')}</div>`).join('')}</div>${NATURAL}`;
  return sheet({
    title: `Chappa\'ai (left) and MALP (right) snapped side by side · ${THEME_NAME[theme]} · ${ts === 1 ? '100' : '225'}% text`,
    note: 'Snapping lines up the tops and the shared side edge; neither window is stretched to the other’s height.',
    theme, ts, raw, css: `${CHAPPAAI_CSS}\n${MALP_CSS}\n${PAIR_CSS}`,
  });
}

export const SHEETS = [{ name: 'pair', make: pairSheet }];
