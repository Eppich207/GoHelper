'use strict';

const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('launcher', {
  click: () => ipcRenderer.send('icon:click'),
  dragStart: (x, y) => ipcRenderer.send('icon:drag-start', { x, y }),
  dragMove: (x, y) => ipcRenderer.send('icon:drag-move', { x, y }),
  dragEnd: () => ipcRenderer.send('icon:drag-end'),
  onMode: (fn) => ipcRenderer.on('icon:mode', (_e, mode) => fn(mode)),
});
