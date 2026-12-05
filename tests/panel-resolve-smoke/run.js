/*
 * Smoke test for the Resolve panel: loads the real plugin page in Chrome with a stub
 * window.matbo bridge, and checks what the page asked the main process to do.
 *
 *   node tests/panel-resolve-smoke/run.js [--shot out.png]
 *
 * Dev only. It proves the page and the bridge contract, not Resolve itself.
 */
const fs = require('fs');
const path = require('path');
const puppeteer = require('puppeteer-core');

const pluginDir = path.resolve(__dirname, '../../src/MatboHub.Windows/Panel.Resolve');
const shotIndex = process.argv.indexOf('--shot');
const shotPath = shotIndex > 0 ? process.argv[shotIndex + 1] : '';
const thumbB64 = fs.readFileSync('/tmp/resolve-mock/thumbs/f1.jpg').toString('base64');
const thumbUrl = 'data:image/jpeg;base64,' + thumbB64;

const LIBRARY = {
  schema: 1, updatedAt: '2026-12-05T13:20:00+02:00',
  project: { id: 'p-demo', name: 'رحلة الصحراء' },
  scenes: [
    { key: 'sc01', number: 1, heading: 'افتتاحية الصحراء', script: 'رمال وقت الفجر.', note: '',
      favourite: true, used: true,
      images: [
        { name: 'a1.jpg', path: 'C:\\Media\\a1.jpg', thumb: 'thumbs/a.jpg', video: false, used: true },
        { name: 'a2.jpg', path: 'C:\\Media\\a2.jpg', thumb: 'thumbs/a.jpg', video: false, used: false }
      ] },
    { key: 'sc02', number: 2, heading: 'المدينة القديمة', script: 'سوق واسع.', note: '',
      favourite: false, used: false,
      images: [ { name: 'b1.jpg', path: 'C:\\Media\\b1.jpg', thumb: 'thumbs/a.jpg', video: false, used: false } ] }
  ]
};

const results = [];
const check = (name, ok, detail) => results.push({ name, ok: !!ok, detail });
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  const browser = await puppeteer.launch({
    executablePath: '/usr/bin/google-chrome', headless: 'new',
    args: ['--no-sandbox', '--disable-gpu', '--allow-file-access-from-files',
           '--font-render-hinting=none', '--force-color-profile=srgb']
  });
  const page = await browser.newPage();
  const errors = [];
  page.on('pageerror', e => errors.push(String(e)));

  await page.evaluateOnNewDocument((lib, thumb) => {
    window.__calls = { insert: [], import: [], actions: [], window: [] };
    window.matbo = {
      getLibrary: () => Promise.resolve({ library: lib, thumbs: { 'thumbs/a.jpg': thumb } }),
      insertAtPlayhead: (p) => { window.__calls.insert.push(p); return Promise.resolve(window.__insertResult || { ok: true, recordFrame: 220, timecode: '00:00:09:04' }); },
      importToProject: (paths) => { window.__calls.import.push(paths); return Promise.resolve({ ok: true, count: paths.length }); },
      logAction: (r) => { window.__calls.actions.push(r); },
      windowControl: (w) => { window.__calls.window.push(w); }
    };
  }, LIBRARY, thumbUrl);

  await page.setViewport({ width: 470, height: 848, deviceScaleFactor: 2 });
  await page.goto('file://' + path.join(pluginDir, 'index.html'), { waitUntil: 'networkidle0' });
  await sleep(500);

  check('the window bar is there', await page.$('.winbar') !== null);
  check('two scenes render', await page.$$eval('.card', n => n.length) === 2);
  check('the thumbnails are the ones the bridge sent', await page.$$eval('.th img', n => n.length) === 3);
  check('no page errors on load', errors.length === 0, errors.join('; '));

  await page.click('.card .btn.pri');
  await sleep(350);
  let calls = await page.evaluate(() => window.__calls);
  check('insert asks the main process for the first image', calls.insert.length === 1 && calls.insert[0] === 'C:\\Media\\a1.jpg', JSON.stringify(calls.insert));
  check('insert reports success in Arabic', (await page.$eval('#toast', n => n.textContent)).indexOf('تم الإدراج') === 0, await page.$eval('#toast', n => n.textContent));
  check('the outbox records the file', calls.actions.some(a => a.type === 'used' && (a.images || []).indexOf('a1.jpg') >= 0), JSON.stringify(calls.actions));

  const ghosts = await page.$$('.card .btn.gho');
  await ghosts[1].click();
  await sleep(350);
  calls = await page.evaluate(() => window.__calls);
  check('add-to-project sends every image path', calls.import.length === 1 && calls.import[0][0] === 'C:\\Media\\b1.jpg', JSON.stringify(calls.import));

  // the bridge says there is no timeline open
  await page.evaluate(() => { window.__insertResult = { ok: false, error: 'no-timeline' }; });
  await page.click('.card .btn.pri');
  await sleep(350);
  check('a missing timeline is explained in Arabic', (await page.$eval('#toast', n => n.textContent)).indexOf('افتح تايم لاين') === 0, await page.$eval('#toast', n => n.textContent));

  // the bridge could not reach Resolve at all
  await page.evaluate(() => { window.__insertResult = { ok: false, error: 'bridge' }; });
  await page.click('.card .btn.pri');
  await sleep(350);
  check('a dead bridge is explained in Arabic', (await page.$eval('#toast', n => n.textContent)).indexOf('مش متصل') > 0, await page.$eval('#toast', n => n.textContent));

  const stars = await page.$$('.card .star');
  await stars[1].click();
  await sleep(250);
  calls = await page.evaluate(() => window.__calls);
  check('favourite is sent to the main process', calls.actions.some(a => a.type === 'favourite'), JSON.stringify(calls.actions.slice(-2)));

  await page.click('.winbar button[data-win="minimize"]');
  await sleep(150);
  calls = await page.evaluate(() => window.__calls);
  check('the window buttons reach the main process', calls.window.indexOf('minimize') >= 0, JSON.stringify(calls.window));

  if (shotPath) {
    await page.evaluate(() => { window.__insertResult = null; });
    await page.reload({ waitUntil: 'networkidle0' });
    await sleep(600);
    await page.screenshot({ path: shotPath, clip: { x: 0, y: 0, width: 470, height: 848 } });
  }

  await browser.close();
  const failed = results.filter(r => !r.ok);
  console.log(JSON.stringify({ passed: results.length - failed.length, failed: failed.length, results }, null, 1));
  process.exit(failed.length === 0 ? 0 : 1);
})();
