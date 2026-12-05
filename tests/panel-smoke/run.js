/*
 * Smoke test for the Premiere panel: runs the real Panel folder in Chrome with a fake
 * Premiere (fake-host.js) and checks what the panel actually did.
 *
 *   node tests/panel-smoke/run.js [--shot out.png]
 *
 * Needs puppeteer-core and a Chrome at /usr/bin/google-chrome. Dev only: nothing here
 * ships with the Hub.
 */
const fs = require('fs');
const path = require('path');
const puppeteer = require('puppeteer-core');

const panelDir = path.resolve(__dirname, '../../src/MatboHub.Windows/Panel');
const buildDir = '/tmp/panel-smoke-build';
const shotIndex = process.argv.indexOf('--shot');
const shotPath = shotIndex > 0 ? process.argv[shotIndex + 1] : '';

function build() {
  fs.rmSync(buildDir, { recursive: true, force: true });
  fs.cpSync(panelDir, buildDir, { recursive: true });
  fs.copyFileSync(path.join(__dirname, 'fake-host.js'), path.join(buildDir, 'fake-host.js'));
  const html = fs.readFileSync(path.join(panelDir, 'index.html'), 'utf8');
  const injected = html.replace('<script src="panel.js"></script>',
    '<script src="fake-host.js"></script>\n  <script src="panel.js"></script>');
  if (injected === html) throw new Error('index.html no longer loads panel.js the way this test expects');
  fs.writeFileSync(path.join(buildDir, 'index.html'), injected);
}

const results = [];
function check(name, ok, detail) {
  results.push({ name: name, ok: !!ok, detail: detail });
}

const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  build();
  const browser = await puppeteer.launch({
    executablePath: '/usr/bin/google-chrome',
    headless: 'new',
    args: ['--no-sandbox', '--disable-gpu', '--font-render-hinting=none', '--force-color-profile=srgb']
  });
  const page = await browser.newPage();
  const errors = [];
  page.on('pageerror', e => errors.push(String(e)));
  await page.setViewport({ width: 380, height: 720, deviceScaleFactor: 2 });
  await page.goto('file://' + path.join(buildDir, 'index.html'), { waitUntil: 'networkidle0' });
  await sleep(400);

  check('the panel registers as videoAssets', await page.evaluate(() => (window.__panelSetup || []).join(',')) === 'videoAssets');
  check('both scenes render', await page.$$eval('.card', n => n.length) === 2, await page.$$eval('.card .h', n => n.map(x => x.textContent).join(' | ')));
  check('the count chip matches', await page.$eval('#countAll', n => n.textContent) === '2');
  check('no page errors on load', errors.length === 0, errors.join('; '));

  // insert at the playhead: first scene, primary button
  await page.click('.card .btn.pri');
  await sleep(400);
  let calls = await page.evaluate(() => window.__calls);
  check('insert imports the first image', calls.importFiles.length === 1 && calls.importFiles[0].paths[0] === 'C:\\Media\\a1.jpg', JSON.stringify(calls.importFiles));
  check('insert runs inside one undoable transaction', calls.transactions.length === 1, JSON.stringify(calls.transactions));
  check('insert uses the playhead position', calls.inserts.length === 1 && calls.inserts[0].ticks === 9000, JSON.stringify(calls.inserts));
  check('insert targets video track 0', calls.inserts.length === 1 && calls.inserts[0].video === 0);
  check('insert says it worked', (await page.$eval('#toast', n => n.textContent)).indexOf('تم الإدراج') === 0, await page.$eval('#toast', n => n.textContent));
  check('the outbox records what went in', (calls.written['actions.jsonl'] || '').indexOf('a1.jpg') > 0, calls.written['actions.jsonl']);

  // import without inserting: second scene, ghost button
  await page.evaluate(() => { window.__calls.importFiles = []; });
  const ghosts = await page.$$('.card .btn.gho');
  await ghosts[1].click();
  await sleep(400);
  calls = await page.evaluate(() => window.__calls);
  check('add-to-project imports the scene images', calls.importFiles.length === 1 && calls.importFiles[0].paths[0] === 'C:\\Media\\b1.jpg', JSON.stringify(calls.importFiles));

  // a favourite from the panel is queued for the Hub
  await page.evaluate(() => { window.__calls.written = {}; });
  const stars = await page.$$('.card .star');
  await stars[1].click();
  await sleep(300);
  calls = await page.evaluate(() => window.__calls);
  check('favourite is queued', (calls.written['actions.jsonl'] || '').indexOf('favourite') > 0, calls.written['actions.jsonl']);

  // no sequence open
  await page.evaluate(() => { window.__noSequence = true; });
  await page.click('.card .btn.pri');
  await sleep(400);
  check('no sequence is explained in Arabic', (await page.$eval('#toast', n => n.textContent)).indexOf('افتح تايم لاين') === 0, await page.$eval('#toast', n => n.textContent));

  // no project open
  await page.evaluate(() => { window.__noSequence = false; window.__noProject = true; });
  await page.click('.card .btn.pri');
  await sleep(400);
  check('no project is explained in Arabic', (await page.$eval('#toast', n => n.textContent)).indexOf('افتح مشروعًا') === 0, await page.$eval('#toast', n => n.textContent));

  // the media-path lookup unavailable: the panel still finds the clip by walking the bins
  await page.evaluate(() => {
    window.__noProject = false;
    window.__noMediaPathLookup = true;
    window.__calls.transactions = [];
  });
  await page.click('.card .btn.pri');
  await sleep(500);
  calls = await page.evaluate(() => window.__calls);
  check('insert still works when the path lookup is unavailable', calls.transactions.length === 1, JSON.stringify(calls.transactions));

  if (shotPath) {
    await page.evaluate(() => { window.__noSequence = false; window.__noProject = false; window.__noMediaPathLookup = false; });
    await page.reload({ waitUntil: 'networkidle0' });
    await sleep(500);
    await page.screenshot({ path: shotPath, clip: { x: 0, y: 0, width: 380, height: 720 } });
  }

  await browser.close();

  const failed = results.filter(r => !r.ok);
  console.log(JSON.stringify({ passed: results.length - failed.length, failed: failed.length, results: results }, null, 1));
  process.exit(failed.length === 0 ? 0 : 1);
})();
