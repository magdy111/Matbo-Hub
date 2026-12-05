// Static checks on the Setup script, since Inno Setup cannot run on the build machines here.
const fs = require('fs');
const path = require('path');
const iss = fs.readFileSync(path.join(__dirname, '..', '..', 'installer', 'matbo-hub.iss'), 'utf8');
const problems = [];

const prep = iss.slice(iss.indexOf('function PrepareToInstall'));
const body = prep.slice(0, prep.indexOf('\nend;') + 5);

// An open Hub must be ended before the files are replaced, or the Start button at the end opens
// a second copy that quits at the single-instance check and leaves the old version running.
if (!/taskkill[^\n]*\/IM MatboHub\.exe/.test(body)) problems.push('PrepareToInstall does not end a running MatboHub.exe');
if (!/taskkill[^\n]*\/IM AppsHub\.exe/.test(body)) problems.push('PrepareToInstall no longer ends the old AppsHub.exe');

// An uninstall must never take the Builder's two marker files with the data folder.
if (/\[UninstallDelete\][^\[]*localappdata[^\n]*(MatboHub|AppsHub)/.test(iss)) problems.push('UninstallDelete removes the data folder whole, which would delete builder.unlock');
const emptier = iss.slice(iss.indexOf('procedure EmptyDataFolder'));
if (!/builder\.unlock/.test(emptier) || !/builder\.grant/.test(emptier) || !/usPostUninstall/.test(emptier)) problems.push('the uninstall step no longer keeps builder.unlock and builder.grant');
if (!/EmptyDataFolder\(ExpandConstant\('\{localappdata\}\\MatboHub'\)\)/.test(iss)) problems.push('the uninstall no longer empties the MatboHub data folder');

if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
console.log('ok: setup ends a running Hub before replacing it');
console.log('ok: uninstall keeps builder.unlock and builder.grant');
