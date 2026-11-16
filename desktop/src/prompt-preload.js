'use strict';

const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('promptDialog', {
  done: (value) => ipcRenderer.send('prompt:done', value === null ? null : String(value)),
});
