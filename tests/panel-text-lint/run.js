// The words the Hub shows for finding the panels must match where the hosts really put them.
// Premiere lists UXP plugins under Window > UXP Plugins (Adobe's install guide). Resolve loads
// Workflow Integration panels only in the Studio version.
const fs = require('fs');
const path = require('path');
const text = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'MatboHub.Windows', 'Services', 'Localization.cs'), 'utf8');
const problems = [];
const line = key => {
  const i = text.indexOf('["' + key + '"]');
  if (i < 0) return '';
  const j = text.indexOf('\n        ["', i + 1);
  return text.slice(i, j < 0 ? i + 600 : j);
};

const pr = line('panel.nextsteps.premiere');
if (!pr) problems.push('panel.nextsteps.premiere not found');
if (/Extensions/.test(pr)) problems.push('Premiere text still points at Window > Extensions');
if (!/UXP Plugins/.test(pr)) problems.push('Premiere text does not name Window > UXP Plugins');

const rs = line('panel.nextsteps.resolve');
if (!rs) problems.push('panel.nextsteps.resolve not found');
if (!/Studio/.test(rs)) problems.push('Resolve text does not say that only Studio loads the panel');

if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
console.log('ok: panel location text matches the hosts');
