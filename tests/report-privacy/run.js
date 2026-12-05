// Fails if a report can carry a Windows account name, a machine name or an e-mail address.
//   node tests/report-privacy/run.js
// Three checks. None needs Windows or a compiler.
//   1. The Worker's cleaner and body builder, run on logs that contain account names.
//   2. The app's pattern and the Worker's pattern are the same text, so they cannot drift.
//   3. The app source: the sanitiser handles user, machine and domain; everything that is
//      posted or put in a link goes through it; no log or report line prints an account or
//      machine name directly.
const fs = require('fs');
const path = require('path');
const vm = require('vm');

const root = path.resolve(__dirname, '..', '..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
let failed = 0;
const check = (name, ok, detail) => {
  console.log((ok ? 'ok   ' : 'FAIL ') + name + (ok ? '' : '  <- ' + (detail || '')));
  if (!ok) failed++;
};

// ---- 1. the Worker ------------------------------------------------------------------
const workerSrc = read('worker/matbo-hub-logs-worker.js');
const sandbox = { module: { exports: {} }, console };
vm.createContext(sandbox);
vm.runInContext(
  workerSrc.replace('export default', 'const __worker =') + '\nmodule.exports = { clean, buildBody, buildTitle, ACCOUNT_PATTERN };',
  sandbox
);
const { clean, buildBody, buildTitle, ACCOUNT_PATTERN } = sandbox.module.exports;

const MACHINE = 'DESKTOP-AB12CD';
const samples = [
  `Helper: starting as ${MACHINE}\\bob, session 1`,
  'Helper: starting as <pc>\\bob, session 1',
  'Helper task: principal CONTOSO\\alice.smith run=HighestAvailable',
  'Helper task: principal WORKGROUP\\carol$ run=Highest',
  'owner bob@example.com asked',
  'path C:\\Users\\bob\\AppData\\Local\\MatboHub\\log.txt',
];
const banned = [/\bbob\b/i, /\balice/i, /\bcarol/i, /example\.com/i, /<pc>\\[^\s]/, /DESKTOP-AB12CD\\/, /CONTOSO\\/];
const log = samples.join('\n');
const body = buildBody({
  app: 'matbo-hub', appVersion: '0.1.29', hubVersion: '0.1.29', os: 'Windows 11', kind: 'log',
  summary: clean(samples[0], 2000), log: clean(log, 24000),
});
const title = buildTitle({ app: 'matbo-hub', appVersion: '0.1.29', summary: clean(samples[2], 2000) });
for (const re of banned) {
  check('worker body has no ' + re, !re.test(body), (body.match(re) || [])[0]);
  check('worker title has no ' + re, !re.test(title), (title.match(re) || [])[0]);
}
const keep = clean('Startup: HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run and task MatboHub\\Helper', 500);
check('registry hive and task name are left readable', /HKCU\\Software/.test(keep) && /MatboHub\\Helper/.test(keep), keep);
check('footer does not claim more than is done', /removed before it is sent/.test(body) && !/No machine name, no user name/.test(body));

// ---- 2. the two patterns are one pattern -------------------------------------------
const cs = read('src/MatboHub.Windows/Services/LogReport.cs');
const m = cs.match(/AccountPattern = new\(\s*@"((?:[^"]|"")*)"/);
check('the app has an account pattern', !!m);
if (m) {
  const csPattern = m[1].replace(/""/g, '"');
  check('the app pattern and the Worker pattern are identical', csPattern === ACCOUNT_PATTERN.source.replace(/\\\//g, '/'),
    'app: ' + csPattern + '\nworker: ' + ACCOUNT_PATTERN.source);
}

// ---- 3. the app source --------------------------------------------------------------
const san = cs.slice(cs.indexOf('private static string SanitiseText'));
const sanBody = san.slice(0, san.indexOf('private static string Shorten'));
check('the sanitiser removes the Windows user name', /Environment\.UserName/.test(sanBody));
check('the sanitiser removes the machine name', /Environment\.MachineName/.test(sanBody));
check('the sanitiser removes the account domain', /Environment\.UserDomainName/.test(sanBody));
check('the sanitiser applies the account pattern', /AccountPattern\.Replace/.test(sanBody));

const post = cs.slice(cs.indexOf('private static async Task<LogReportAttempt> PostAsync'));
const payload = post.slice(post.indexOf('new Payload'), post.indexOf('using var client'));
for (const f of ['app', 'appVersion', 'hubVersion', 'os', 'kind', 'summary', 'log']) {
  check('posted field "' + f + '" is sanitised', new RegExp(f + ' = Sanitise\\(').test(payload));
}
const fb = cs.slice(cs.indexOf('private static LogReportResult Fallback'));
check('the browser fallback sanitises title, summary and log',
  /title = Sanitise\(title\)/.test(fb.slice(0, 400)) && /summary = Sanitise\(summary\)/.test(fb.slice(0, 400)) && /log = Sanitise\(log\)/.test(fb.slice(0, 400)));

// No line may print an account or machine name unless it is on this short list.
const allowed = new Set([
  'src/MatboHub.Windows/Services/LogReport.cs',      // the sanitiser itself
  'src/MatboHub.Windows/Services/ProblemReport.cs',  // a file made on the machine, never uploaded
  'src/MatboHub.Windows/Services/BuilderGate.cs',    // hashed into a fingerprint, never printed
  'src/MatboHub.Windows/Services/HelperTask.cs',     // compares the account, never prints it
]);
const walk = d => fs.readdirSync(d, { withFileTypes: true }).flatMap(e =>
  e.isDirectory() ? (['obj', 'bin'].includes(e.name) ? [] : walk(path.join(d, e.name))) :
  e.name.endsWith('.cs') ? [path.join(d, e.name)] : []);
for (const f of walk(path.join(root, 'src', 'MatboHub.Windows'))) {
  const rel = path.relative(root, f).split(path.sep).join('/');
  if (allowed.has(rel)) continue;
  fs.readFileSync(f, 'utf8').split('\n').forEach((line, i) => {
    if (/\b(UserName|MachineName|UserDomainName)\b|identity\.Name|WindowsIdentity/.test(line)) {
      check(`${rel}:${i + 1} does not touch an account or machine name`, false, line.trim());
    }
  });
}
const ht = read('src/MatboHub.Windows/Services/HelperTask.cs');
check('HelperTask never logs the account name', !/Log\.\w+\([^)]*(identity\.Name|\{user\})/.test(ht) && !/Principal = \$"\{user\}/.test(ht));
const hs = read('src/MatboHub.Windows/Services/HelperServer.cs');
check('HelperServer does not print the account name', !/WhoAmI|identity\.Name/.test(hs));

console.log(failed ? `\n${failed} check(s) failed` : '\nall checks passed');
process.exit(failed ? 1 : 0);
