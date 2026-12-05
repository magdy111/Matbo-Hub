// Guards the design tokens: the app must take every size, weight, colour and gap
// from ui/tokens.css, never from a literal in ui/index.html.
const fs = require('fs');
const path = require('path');
const root = path.join(__dirname, '..');
const css = fs.readFileSync(path.join(root, 'ui/tokens.css'), 'utf8');
const html = fs.readFileSync(path.join(root, 'ui/index.html'), 'utf8');

const need = [
  '--type-display-size', '--type-display-line', '--type-display-weight',
  '--type-title-size', '--type-title-line', '--type-title-weight',
  '--type-body-size', '--type-body-line', '--type-body-weight',
  '--type-caption-size', '--type-caption-line', '--type-caption-weight',
  '--weight-regular', '--weight-medium', '--weight-bold',
  '--space-1', '--space-2', '--space-3', '--space-4', '--space-5', '--space-6', '--gutter',
  '--bg', '--bg-card', '--border', '--accent', '--on-accent', '--text', '--text-2', '--text-3',
  '--ok', '--err', '--warn',
  '--radius-card', '--radius-control', '--card-pad-y', '--card-pad-x',
  '--btn-h', '--btn-pad-x', '--rail-w'
];
const missing = need.filter(t => !css.includes(t + ':'));
if (missing.length) { console.log('TOKENS FAIL missing ' + missing.join(', ')); process.exit(1); }

const expect = {
  '--type-display-size': '40px', '--type-display-line': '44px', '--type-display-weight': '700',
  '--type-title-size': '15px', '--type-title-line': '20px', '--type-title-weight': '600',
  '--type-body-size': '13px', '--type-body-line': '18px', '--type-body-weight': '400',
  '--type-caption-size': '11px', '--type-caption-line': '16px', '--type-caption-weight': '400',
  '--space-1': '4px', '--space-2': '8px', '--space-3': '12px', '--space-4': '16px', '--space-5': '20px', '--space-6': '24px',
  '--gutter': '24px'
};
const wrong = Object.entries(expect).filter(([k, v]) => {
  const m = css.match(new RegExp(k.replace(/-/g, '\\-') + '\\s*:\\s*([^;]+);'));
  return !m || m[1].trim() !== v;
}).map(([k, v]) => k + ' should be ' + v);
if (wrong.length) { console.log('TOKENS FAIL ' + wrong.join('; ')); process.exit(1); }

const style = html.slice(html.indexOf('<style>'), html.indexOf('</style>'));
const bad = [];
const patterns = [
  [/font-size\s*:\s*\d/g, 'font-size with a literal'],
  [/font-weight\s*:\s*\d/g, 'font-weight with a literal'],
  [/(padding|margin|gap)\s*:\s*[^;}]*\d+px/g, 'spacing with a literal px'],
  [/border-radius\s*:\s*\d+px/g, 'radius with a literal px']
];
for (const [re, label] of patterns) {
  const m = style.match(re);
  if (m) bad.push(label + ' (' + m[0] + ')');
}
if (!/rel="stylesheet" href="tokens.css"/.test(html)) bad.push('tokens.css is not linked');
if (/ar-EG/.test(html)) bad.push('a locale that renders Arabic-Indic digits (ar-EG)');
if (/[\u0660-\u0669]/.test(html)) bad.push('Arabic-Indic digit literals');
if (!/new Intl\.NumberFormat\('en-US'\)/.test(html)) bad.push('numbers are not formatted with Latin digits');
for (const role of ['t-display', 't-title', 't-body', 't-caption']) {
  if (!style.includes('.' + role + '{')) bad.push('missing role class .' + role);
}
if (bad.length) { console.log('TOKENS FAIL ' + bad.join('; ')); process.exit(1); }
console.log('TOKENS PASS (' + need.length + ' tokens, 4 roles, no literal sizes in index.html)');
