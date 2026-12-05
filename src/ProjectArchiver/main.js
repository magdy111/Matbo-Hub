'use strict';
const { app, BrowserWindow, dialog, Menu } = require('electron');
const path = require('path');
const { start } = require('./src/server');
const ar = () => true;
async function pick(kind) {
  const win = BrowserWindow.getAllWindows()[0];
  const T = { project: 'اختيار ملف المشروع', save: 'حفظ الأرشيف', zip: 'اختيار الأرشيف', dir: 'اختيار المجلد' }[kind];
  let r;
  if (kind === 'project') r = await dialog.showOpenDialog(win, { title: T, properties: ['openFile'], filters: [{ name: 'Premiere Pro', extensions: ['prproj'] }] });
  else if (kind === 'zip') r = await dialog.showOpenDialog(win, { title: T, properties: ['openFile'], filters: [{ name: 'Project Archive', extensions: ['zip'] }] });
  else if (kind === 'dir') r = await dialog.showOpenDialog(win, { title: T, properties: ['openDirectory', 'createDirectory'] });
  else { const s = await dialog.showSaveDialog(win, { title: T, defaultPath: 'Project.pa.zip', filters: [{ name: 'Project Archive', extensions: ['zip'] }] }); return s.canceled ? null : s.filePath; }
  return r.canceled ? null : r.filePaths[0];
}
if (!app.requestSingleInstanceLock()) app.quit();
app.whenReady().then(async () => {
  Menu.setApplicationMenu(null);
  const { port } = await start({ pick });
  const win = new BrowserWindow({ width: 1100, height: 760, minWidth: 820, minHeight: 600, backgroundColor: '#202020', title: 'أرشيف المشاريع', icon: path.join(__dirname, 'assets', 'app.png'), autoHideMenuBar: true });
  win.loadURL('http://127.0.0.1:' + port + '/');
});
app.on('window-all-closed', () => app.quit());
