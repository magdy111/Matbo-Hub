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

// The runtime check must not go back to the name that never matched the real 2.x package, and
// a machine that has the runtime healthy must not be sent to download it again.
if (/Microsoft\.WindowsAppRuntime\.2\.7\*/.test(iss.replace(/\/\/[^\n]*/g, ''))) problems.push('the runtime check matches the package name Microsoft.WindowsAppRuntime.2.7*, which is not the name of the real package');
if (!/Check: RuntimeBroken/.test(iss) || !/--quiet --force/.test(iss)) problems.push('a broken runtime is no longer repaired with --force');
if (!/function NeedRuntime\(\): Boolean;\s*begin\s*Result := RuntimeState\(\) <> 0;/.test(iss)) problems.push('NeedRuntime is not "anything but healthy"');

// The setup report: never on cancel, never able to fail the install, off for the build machine.
const wf = fs.readFileSync(path.join(__dirname, '..', '..', '.github', 'workflows', 'release-matbo-hub.yml'), 'utf8');
const rep = iss.slice(iss.indexOf('procedure SendSetupReport'));
const repBody = rep.slice(0, rep.indexOf('\nend;\n') + 6);
if (!/CancelButtonClick[\s\S]*ExitSetupMsgBox\(\)/.test(iss)) problems.push('a cancelled setup is not detected after the person confirms it');
if (!/if SetupCancelled then[\s\S]*Exit;/.test(repBody)) problems.push('the setup report does not stop when the person cancelled');
if (!/try[\s\S]*except[\s\S]*end;/.test(repBody)) problems.push('the setup report is not wrapped so that it cannot fail the install');
if (!/MATBOHUB_NO_SETUP_REPORT/.test(repBody)) problems.push('the setup report cannot be turned off for the build machine');
if (!/DeinitializeSetup\(\);\s*begin\s*SendSetupReport\(\);/.test(iss)) problems.push('the setup report is not sent when setup ends');
if (!/-Outcome/.test(repBody) || !/GetWindowsVersionString/.test(repBody) || !/\{log\}/.test(repBody)) problems.push('the setup report no longer carries the log, the outcome and the Windows version');
if (!/MATBOHUB_REPORT_KEY=\$key/.test(wf) || !/MATBOHUB_REPORT_ENDPOINT=\$endpoint/.test(wf) || !/LogReport\.cs/.test(wf)) problems.push('the workflow does not export the report key and endpoint from LogReport.cs');
if (!/MATBOHUB_NO_SETUP_REPORT: "1"/.test(wf)) problems.push('the upgrade check does not turn the setup report off');

if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
console.log('ok: setup ends a running Hub before replacing it');
console.log('ok: runtime check matches the real package and repairs with --force');
console.log('ok: setup report is silent on cancel, never fails the install, off for the upgrade check');
