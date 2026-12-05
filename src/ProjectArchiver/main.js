'use strict';
const { app, BrowserWindow, dialog, Menu } = require('electron');
const path = require('path');
const os = require('os');
const { start } = require('./src/server');

// Everything this app writes on a machine lives in one folder: the Chromium profile,
// settings.json, the log and the auto-report queue. Nothing goes to Program Files,
// the registry, a service or a scheduled task.
const dataRoot = process.env.LOCALAPPDATA || path.join(os.homedir(), '.local', 'share');
app.setPath('userData', path.join(dataRoot, 'ProjectArchiver'));

// No background networking and no spellcheck: the only request this app makes on its
// own is the log report in src/applog.js, to the Worker named there.
app.commandLine.appendSwitch('disable-background-networking');
app.commandLine.appendSwitch('disable-component-update');
const ar = () => true;
async function pick(kind) {
  const win = BrowserWindow.getAllWindows()[0];
  const T = { project: 'اختيار ملف المشروع', save: 'حفظ الأرشيف', zip: 'اختيار الأرشيف', dir: 'اختيار المجلد' }[kind];
  let r;
  if (kind === 'project') r = await dialog.showOpenDialog(win, { title: T, properties: ['openFile'], filters: [{ name: 'Premiere Pro, After Effects, DaVinci Resolve', extensions: ['prproj', 'aep', 'aepx', 'drp'] }] });
  else if (kind === 'zip') r = await dialog.showOpenDialog(win, { title: T, properties: ['openFile'], filters: [{ name: 'Project Archive', extensions: ['zip'] }] });
  else if (kind === 'dir') r = await dialog.showOpenDialog(win, { title: T, properties: ['openDirectory', 'createDirectory'] });
  else { const s = await dialog.showSaveDialog(win, { title: T, defaultPath: 'Project.pa.zip', filters: [{ name: 'Project Archive', extensions: ['zip'] }] }); return s.canceled ? null : s.filePath; }
  return r.canceled ? null : r.filePaths[0];
}
const Log = require('./src/applog');
process.on('uncaughtException', e => { Log.error('uncaught: ' + (e && e.stack || e)); });
process.on('unhandledRejection', e => { Log.error('unhandled: ' + (e && e.stack || e)); });
if (!app.requestSingleInstanceLock()) app.quit();
app.whenReady().then(async () => {
  Menu.setApplicationMenu(null);
  const { port } = await start({ pick });
  const win = new BrowserWindow({ width: 1100, height: 760, minWidth: 820, minHeight: 600, backgroundColor: '#202020', title: 'أرشيف المشاريع', icon: path.join(__dirname, 'assets', 'app.png'), autoHideMenuBar: true, webPreferences: { preload: path.join(__dirname, 'preload.js'), spellcheck: false } });
  win.loadURL('http://127.0.0.1:' + port + '/');
});
app.on('window-all-closed', () => app.quit());
