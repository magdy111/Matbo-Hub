// The release ships one bilingual instructions document, inside the zip next to the
// exe and on the release page. This fails if it disappears, loses a language, or
// stops covering the steps a first-time user has to get through.
const fs = require('fs'), path = require('path');
const file = path.join(__dirname, '..', 'docs', 'instructions-AR-EN.txt');
if (!fs.existsSync(file)) { console.log('DOCS FAIL instructions-AR-EN.txt is missing'); process.exit(1); }
const t = fs.readFileSync(file, 'utf8');
const ar = (t.match(/[\u0600-\u06FF]/g) || []).length;
const need = ['More info', 'Run anyway', '.prproj', '.aep', '.drp', 'Media-map.txt', 'Original', '%LOCALAPPDATA%', 'Media'];
const missing = need.filter(s => !t.includes(s));
const arHead = '\u0642\u0628\u0644 \u0627\u0644\u0628\u062f\u0621';
const arabicFirst = t.includes(arHead) && t.indexOf(arHead) < t.indexOf('Before you start');
const bad = [];
if (ar < 500) bad.push('the Arabic half is missing or too thin');
if (!t.includes('Before you start')) bad.push('the English half is missing');
if (!arabicFirst) bad.push('Arabic must come first');
if (missing.length) bad.push('not covered: ' + missing.join(', '));
if (bad.length) { console.log('DOCS FAIL ' + bad.join('; ')); process.exit(1); }
console.log('DOCS PASS (bilingual instructions, ' + t.split('\n').length + ' lines, Arabic first)');
