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

// Journey checks (third pass): words the person reads in Arabic, and reading direction.
const root = path.join(__dirname, '..', '..', 'src', 'MatboHub.Windows');
const rd = f => fs.readFileSync(path.join(root, f), 'utf8');
const ad = rd('Pages/AppDetailPage.xaml.cs');
if (/"no Windows build in this release"/.test(ad)) problems.push('AppDetailPage shows an English literal for a missing build');
if (/\?\? "unknown"/.test(rd('Pages/SettingsPage.xaml.cs'))) problems.push('SettingsPage shows an English literal for an unknown version');
for (const f of ['Pages/AppDetailPage.xaml.cs', 'Pages/BuilderPage.xaml.cs']) {
  const t = rd(f);
  const dialogs = (t.match(/new ContentDialog/g) || []).length;
  const flows = (t.match(/new ContentDialog\s*\{\s*FlowDirection = Localization\.Direction/g) || []).length;
  if (dialogs !== flows) problems.push(f + ': a ContentDialog does not set its reading direction (' + flows + ' of ' + dialogs + ')');
}
for (const f of ['App.xaml.cs', 'Services/UpdateLauncher.cs']) {
  rd(f).split('\n').forEach((l, i) => {
    if (/NativeMessageBox\.(ShowError|ShowInfo|Confirm)\(\s*\$?"/.test(l)) problems.push(f + ':' + (i + 1) + ': a native box with an English literal');
  });
}
if (!/MB_RTLREADING/.test(rd('Services/NativeMessageBox.cs'))) problems.push('native boxes do not read right to left in Arabic');
if (!/PendingMarker\.Clear\(id\)/.test(rd('Services/UninstallService.cs'))) problems.push('uninstall leaves the pending-update marker');
for (const m of (ad + rd('App.xaml.cs') + rd('Services/UpdateLauncher.cs') + rd('Pages/SettingsPage.xaml.cs')).matchAll(/Localization\.T\("((?:native|detail\.nobuild|settings\.version)[a-z.]*)"\)/g)) {
  const re = new RegExp('\\["' + m[1].replace(/\./g, '\\.') + '"\\]\\s*=\\s*\\(".+",\\s*".+"\\)');
  if (!re.test(loc)) problems.push('missing English+Arabic pair for ' + m[1]);
}

if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
console.log('ok: update status lines are localized');
