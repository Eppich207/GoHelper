'use strict';

// Preload for GoHelper's own extension pages (popup and settings).
// Electron has no window.prompt(), and GoHelper uses it to ask for your name
// and for new buttons' name, colour and text. This gives the page a working,
// synchronous prompt() that shows a small dialog from the main process.

const { contextBridge, ipcRenderer } = require('electron');

if (location.protocol === 'chrome-extension:') {
  contextBridge.exposeInMainWorld('__goHelperPrompt', (message, defaultValue) =>
    ipcRenderer.sendSync('ext:prompt',
      message == null ? '' : String(message),
      defaultValue == null ? '' : String(defaultValue)));

  contextBridge.executeInMainWorld({
    func: () => {
      window.prompt = (message, defaultValue) => window.__goHelperPrompt(message, defaultValue);
    },
  });
}
