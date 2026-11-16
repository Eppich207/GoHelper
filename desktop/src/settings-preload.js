'use strict';

const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('overlay', {
  get: () => ipcRenderer.invoke('settings:get'),
  save: (data) => ipcRenderer.invoke('settings:save', data),
  detect: () => ipcRenderer.invoke('settings:detect'),
  calibrate: () => ipcRenderer.invoke('settings:calibrate'),
  resetPosition: () => ipcRenderer.invoke('settings:reset-position'),
  onState: (fn) => ipcRenderer.on('settings:state', (_e, s) => fn(s)),
});
