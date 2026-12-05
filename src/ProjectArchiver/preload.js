const { contextBridge, webUtils } = require('electron');
contextBridge.exposeInMainWorld('pa', { pathOf: f => webUtils.getPathForFile(f) });
