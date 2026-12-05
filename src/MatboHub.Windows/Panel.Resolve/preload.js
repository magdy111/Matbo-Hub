/*
 * The only bridge the page gets. Resolve 19.0.2 and newer run plugins sandboxed with context
 * isolation, so the renderer never touches Node or the native module directly.
 */
const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('matbo', {
  getLibrary: () => ipcRenderer.invoke('matbo:library'),
  insertAtPlayhead: (filePath) => ipcRenderer.invoke('matbo:insert', filePath),
  importToProject: (paths) => ipcRenderer.invoke('matbo:import', paths),
  logAction: (record) => { try { ipcRenderer.send('matbo:action', record); } catch (err) { /* best effort */ } },
  windowControl: (what) => ipcRenderer.send('matbo:window', what)
});
