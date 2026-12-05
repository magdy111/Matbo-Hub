/*
 * Video Assets panel for DaVinci Resolve Studio.
 *
 * Resolve launches this folder with its own Electron and hands the plugin a native bridge
 * (WorkflowIntegration.node). Everything that talks to Resolve happens here in the main
 * process; the page only ever sees the small API in preload.js.
 */
const { app, BrowserWindow, ipcMain } = require('electron');
const path = require('path');
const fs = require('fs');

const PLUGIN_ID = 'com.matbo.videoassets';

// Fixed so the Hub knows where to read the panel's outbox from:
// %APPDATA%\MatboVideoAssetsResolve\actions.jsonl
app.setName('MatboVideoAssetsResolve');

let win = null;
let bridge = null;          // the WorkflowIntegration node module
let resolveRoot = null;     // the Resolve scripting root object
let bridgeError = '';

function loadBridge() {
  if (bridge || bridgeError) return;
  try {
    bridge = require('./WorkflowIntegration.node');
    if (typeof bridge.SetAPITimeout === 'function') bridge.SetAPITimeout(10);
  } catch (err) {
    bridgeError = String((err && err.message) || err);
  }
}

async function getResolve() {
  loadBridge();
  if (!bridge) return null;
  if (resolveRoot) return resolveRoot;
  try {
    if (typeof bridge.InitializePromise === 'function') {
      const ok = await bridge.InitializePromise(PLUGIN_ID);
      if (!ok) return null;
      resolveRoot = await bridge.GetResolvePromise();
    } else {
      const ok = bridge.Initialize(PLUGIN_ID);
      if (!ok) return null;
      resolveRoot = bridge.GetResolve();
    }
    return resolveRoot;
  } catch (err) {
    bridgeError = String((err && err.message) || err);
    return null;
  }
}

/* ---------- the library the Hub writes next to the plugin ---------- */

function dataDir() { return path.join(__dirname, 'data'); }

function readLibrary() {
  try {
    const file = path.join(dataDir(), 'library.json');
    const library = JSON.parse(fs.readFileSync(file, 'utf8'));
    const thumbs = {};
    const seen = new Set();
    for (const scene of (library.scenes || [])) {
      for (const image of (scene.images || [])) {
        const rel = image.thumb;
        if (!rel || seen.has(rel)) continue;
        seen.add(rel);
        try {
          const bytes = fs.readFileSync(path.join(dataDir(), rel));
          thumbs[rel] = 'data:image/jpeg;base64,' + bytes.toString('base64');
        } catch (err) { /* a missing thumbnail just shows the placeholder */ }
      }
    }
    return { library: library, thumbs: thumbs };
  } catch (err) {
    return { library: null, thumbs: {}, error: String((err && err.message) || err) };
  }
}

/* ---------- timecode ---------- */

function tcToFrames(tc, fps) {
  const parts = String(tc || '').split(':').map(function (n) { return parseInt(n, 10) || 0; });
  while (parts.length < 4) parts.unshift(0);
  const h = parts[0], m = parts[1], s = parts[2], f = parts[3];
  return Math.round(((h * 3600) + (m * 60) + s) * fps) + f;
}

/* ---------- Resolve calls ---------- */

async function insertAtPlayhead(filePath) {
  const host = await getResolve();
  if (!host) return { ok: false, error: 'bridge' };

  try {
    const manager = host.GetProjectManager();
    const project = await manager.GetCurrentProject();
    if (!project) return { ok: false, error: 'no-project' };

    const timeline = await project.GetCurrentTimeline();
    if (!timeline) return { ok: false, error: 'no-timeline' };

    const pool = await project.GetMediaPool();
    const items = await pool.ImportMedia([filePath]);
    if (!items || !items.length) return { ok: false, error: 'no-item' };

    const fps = parseFloat(await timeline.GetSetting('videoFrameRate')) || 24;
    const startTc = await timeline.GetStartTimecode();
    const playTc = await timeline.GetCurrentTimecode();
    if (!playTc) return { ok: false, error: 'no-playhead' };

    const recordFrame = Math.max(0, tcToFrames(playTc, fps) - tcToFrames(startTc, fps));

    // recordFrame is the documented way to land a clip at a position rather than at the end.
    // It places the clip there; Resolve's scripting API has no ripple insert.
    const placed = await pool.AppendToTimeline([{
      mediaPoolItem: items[0],
      trackIndex: 1,
      recordFrame: recordFrame
    }]);

    if (!placed || !placed.length) return { ok: false, error: 'insert-failed' };
    return { ok: true, recordFrame: recordFrame, timecode: playTc, fps: fps };
  } catch (err) {
    return { ok: false, error: String((err && err.message) || err) };
  }
}

async function importToProject(paths) {
  const host = await getResolve();
  if (!host) return { ok: false, error: 'bridge' };

  try {
    const project = await host.GetProjectManager().GetCurrentProject();
    if (!project) return { ok: false, error: 'no-project' };

    const pool = await project.GetMediaPool();
    const items = await pool.ImportMedia(paths || []);
    if (!items || !items.length) return { ok: false, error: 'no-item' };
    return { ok: true, count: items.length };
  } catch (err) {
    return { ok: false, error: String((err && err.message) || err) };
  }
}

/* ---------- the window ---------- */

function createWindow() {
  win = new BrowserWindow({
    width: 470,
    height: 848,
    minWidth: 380,
    minHeight: 520,
    frame: false,
    backgroundColor: '#1b1a19',
    title: 'Video Assets',
    show: false,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      sandbox: true,
      nodeIntegration: false
    }
  });

  win.loadFile(path.join(__dirname, 'index.html'));
  win.once('ready-to-show', function () { win.show(); });
  win.on('closed', function () { win = null; });
}

app.whenReady().then(function () {
  createWindow();
  getResolve(); // initialize early so the first click is not the one that pays for it
});

app.on('window-all-closed', function () {
  try {
    if (bridge && typeof bridge.CleanUp === 'function') bridge.CleanUp();
  } catch (err) { /* nothing left to clean */ }
  app.quit();
});

ipcMain.handle('matbo:library', function () { return readLibrary(); });
ipcMain.handle('matbo:insert', function (_event, filePath) { return insertAtPlayhead(filePath); });
ipcMain.handle('matbo:import', function (_event, paths) { return importToProject(paths); });

ipcMain.on('matbo:action', function (_event, record) {
  try {
    const line = JSON.stringify(record) + '\n';
    fs.appendFileSync(path.join(app.getPath('userData'), 'actions.jsonl'), line, 'utf8');
  } catch (err) { /* the outbox is best effort */ }
});

ipcMain.on('matbo:window', function (_event, what) {
  if (!win) return;
  if (what === 'minimize') win.minimize();
  else if (what === 'maximize') win.isMaximized() ? win.unmaximize() : win.maximize();
  else if (what === 'close') win.close();
});
