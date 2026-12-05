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

if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
console.log('ok: setup ends a running Hub before replacing it');
