// Update status lines the person reads must come from Localization, not from English literals
// in the code, so they follow the Hub's language.
const fs = require('fs');
const path = require('path');
const dir = path.join(__dirname, '..', '..', 'src', 'MatboHub.Windows', 'Services');
const src = fs.readFileSync(path.join(dir, 'UpdateService.cs'), 'utf8').split('\n');
const loc = fs.readFileSync(path.join(dir, 'Localization.cs'), 'utf8');
const problems = [];

src.forEach((l, i) => {
  if (/^\s*\/\//.test(l)) return;
  if (/SetState\([^,]+,\s*\$?"/.test(l)) problems.push(`UpdateService.cs:${i + 1}: SetState with a literal`);
  if (/\.Status\s*=\s*\$?"/.test(l)) problems.push(`UpdateService.cs:${i + 1}: row status with a literal`);
  if (/\?\s*"[A-Z][a-z]+[^"]*"\s*$|:\s*\$?"[A-Z][a-z]+[^"]*";\s*$/.test(l) && /summary|Offline|Up to date/.test(l)) problems.push(`UpdateService.cs:${i + 1}: summary literal`);
});

for (const m of src.join('\n').matchAll(/Localization\.T\("(update\.[a-z.]+)"\)/g)) {
  const re = new RegExp('\\["' + m[1].replace(/\./g, '\\.') + '"\\]\\s*=\\s*\\("[^"]+",\\s*"[^"]+"\\)');
  if (!re.test(loc)) problems.push('missing English+Arabic pair for ' + m[1]);
}

if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
console.log('ok: update status lines are localized');
