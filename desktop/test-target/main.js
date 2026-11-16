'use strict';

// A stand-in for the real program GoHelper Overlay follows: one ordinary
// window with a toolbar and a text box to paste into.

const path = require('path');
const { app, BrowserWindow } = require('electron');

app.whenReady().then(() => {
  const win = new BrowserWindow({
    width: 1000,
    height: 700,
    title: 'GoHelper Test Target',
    autoHideMenuBar: true,
  });
  win.loadFile(path.join(__dirname, 'index.html'));
  // Keep our fixed title so "Window title contains" matching is predictable.
  win.on('page-title-updated', (e) => e.preventDefault());
});

app.on('window-all-closed', () => app.quit());
