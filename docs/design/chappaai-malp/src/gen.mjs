// SPDX-License-Identifier: GPL-3.0-or-later
// Writes one static HTML file per sheet into html/: every app module's sheets (and the pair sheet), in dark, light and high contrast, at 100% and 225% text.
// Usage: node gen.mjs [name-filter]
import os from 'node:os';
import { mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

try { os.setPriority(process.pid, os.constants.priority.PRIORITY_BELOW_NORMAL); } catch { /* not allowed: carry on */ }

const here = path.dirname(fileURLToPath(import.meta.url));
const out = path.join(here, 'html');
mkdirSync(out, { recursive: true });

const modules = ['./chappaai.mjs', './malp.mjs', './pair.mjs'];
const filter = process.argv[2] || '';
const THEMES = ['dark', 'light', 'hc'];
const SCALES = [[1, '100'], [2.25, '225']];

let n = 0;
for (const m of modules) {
  const { SHEETS } = await import(m);
  for (const s of SHEETS) {
    for (const theme of THEMES) {
      for (const [ts, label] of SCALES) {
        if (s.scales && !s.scales.includes(label)) continue; // the pair sheet is drawn at 100% only
        const name = `${s.name}-${theme}-${label}`;
        if (filter && !name.includes(filter)) continue;
        writeFileSync(path.join(out, `${name}.html`), s.make(theme, ts), 'utf8');
        n++;
      }
    }
  }
}
console.log(`wrote ${n} sheet(s) to html/`);
