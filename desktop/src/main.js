'use strict';

const path = require('path');
const { pathToFileURL } = require('url');
const {
  app, BrowserWindow, Tray, Menu, globalShortcut, ipcMain, screen, session, nativeImage,
} = require('electron');

const config = require('./config');
const { createTracker } = require('./tracker');
const {
  DEFAULT_OFFSET, iconPosition, offsetFromIcon, isValidOffset, popupPosition, matchesTarget, basename,
} = require('./geometry');

const ICON_SIZE = 32;
const POLL_MS = 250;

// part1/ is the unchanged browser extension: next to desktop/ in the repo,
// copied into resources/ when packaged.
const EXT_DIR = app.isPackaged
  ? path.join(process.resourcesPath, 'part1')
  : path.join(__dirname, '..', '..', 'part1');
const ICON_PNG = path.join(EXT_DIR, 'icons', 'aa48.png');
const TRAY_PNG = path.join(EXT_DIR, 'icons', 'aa16.png');

let cfg;
let tracker;
let ext;
let tray;
let iconWin;
let popupWin;
let settingsWin;
let extPageWin;      // GoHelper's own settings page

let lastHwnd = null;      // the corporate window we last saw in front
let lastRect = null;      // its bounds in DIP
let calibrating = false;
let drag = null;          // { sx, sy, bx, by } while the icon is being dragged

// Lets tests (and portable setups) keep settings in a folder of their choice.
if (process.env.GOHELPER_USER_DATA) app.setPath('userData', process.env.GOHELPER_USER_DATA);

if (!app.requestSingleInstanceLock()) {
  app.quit();
} else {
  app.on('second-instance', () => openSettings());
  app.whenReady().then(start);
}

// Keep running in the tray when every window is closed.
app.on('window-all-closed', () => {});
app.on('will-quit', () => globalShortcut.unregisterAll());

async function start() {
  cfg = config.load(app.getPath('userData'));
  tracker = createTracker();

  ext = await session.defaultSession.extensions.loadExtension(EXT_DIR);

  createIconWindow();
  createTray();
  applyShortcut();
  registerIpc();

  if (tracker) setInterval(tick, POLL_MS);
  if (!cfg.match.title && !cfg.match.process) openSettings();
}

// ---------------------------------------------------------------- tracking

function offset() {
  return isValidOffset(cfg.offset) ? cfg.offset : DEFAULT_OFFSET;
}

function toDip(rect) {
  // Win32 reports physical pixels; Electron positions windows in DIP.
  return tracker.physical && process.platform === 'win32'
    ? screen.screenToDipRect(null, rect)
    : rect;
}

function tick() {
  if (drag) return;
  let fg = null;
  try {
    fg = tracker.foreground();
  } catch (err) {
    console.error('foreground() failed:', err);
  }

  let hwnd = null;
  if (fg && fg.pid === process.pid) {
    hwnd = lastHwnd;                  // GoHelper itself is in front: keep the icon
  } else if (fg && (tracker.kind === 'mock' || matchesTarget(fg, cfg.match))) {
    hwnd = fg.hwnd;
  }

  const rect = hwnd && tracker.isUsable(hwnd) ? tracker.bounds(hwnd) : null;
  if (!rect) {
    if (!(fg && fg.pid === process.pid)) lastHwnd = null;
    hideIcon();
    return;
  }

  lastHwnd = hwnd;
  lastRect = toDip(rect);
  placeIcon(iconPosition(lastRect, offset()));
}

function placeIcon(pos) {
  const b = iconWin.getBounds();
  if (b.x !== pos.x || b.y !== pos.y || b.width !== ICON_SIZE || b.height !== ICON_SIZE) {
    iconWin.setBounds({ x: pos.x, y: pos.y, width: ICON_SIZE, height: ICON_SIZE });
  }
  if (!iconWin.isVisible()) {
    iconWin.showInactive();
    iconWin.setAlwaysOnTop(true, 'screen-saver');
  }
}

function hideIcon() {
  if (iconWin.isVisible()) iconWin.hide();
}

// ---------------------------------------------------------------- windows

function createIconWindow() {
  iconWin = new BrowserWindow({
    width: ICON_SIZE,
    height: ICON_SIZE,
    show: false,
    frame: false,
    transparent: true,
    resizable: false,
    minimizable: false,
    maximizable: false,
    fullscreenable: false,
    skipTaskbar: true,
    focusable: false,        // clicking it never takes focus from the corporate app
    alwaysOnTop: true,
    hasShadow: false,
    title: 'GoHelper launcher',
    webPreferences: { preload: path.join(__dirname, 'icon-preload.js') },
  });
  iconWin.setAlwaysOnTop(true, 'screen-saver');
  iconWin.loadFile(path.join(__dirname, 'icon.html'), {
    query: { img: pathToFileURL(ICON_PNG).href },
  });
}

function anchorRect() {
  if (iconWin.isVisible()) return iconWin.getBounds();
  const p = screen.getCursorScreenPoint();
  return { x: p.x, y: p.y, width: 0, height: 0 };
}

function togglePopup() {
  if (popupWin) popupWin.close();
  else openPopup();
}

// The extension's own popup.html, unchanged. Like a browser-extension popup,
// it is created fresh each time and closes when it loses focus.
function openPopup() {
  const anchor = anchorRect();
  popupWin = new BrowserWindow({
    width: 416,
    height: 520,
    show: false,
    frame: false,
    resizable: false,
    minimizable: false,
    maximizable: false,
    fullscreenable: false,
    skipTaskbar: true,
    alwaysOnTop: true,
    title: 'Go Helper',
    webPreferences: { preload: path.join(__dirname, 'ext-preload.js') },
  });
  const win = popupWin;
  const wc = win.webContents;
  const extOrigin = `chrome-extension://${ext.id}/`;

  // The gear button does window.open('popup/settings.html'). Electron closes
  // window.open() children together with their opener, and the popup closes
  // as soon as the settings window takes focus, so open it ourselves as an
  // independent window instead.
  wc.setWindowOpenHandler(({ url }) => {
    if (url.startsWith(extOrigin)) openExtPage(url);
    return { action: 'deny' };
  });
  wc.on('will-navigate', (e, url) => { if (!url.startsWith(extOrigin)) e.preventDefault(); });
  wc.on('before-input-event', (e, input) => {
    if (input.type === 'keyDown' && input.key === 'Escape') win.close();
  });

  // Size the window to the page's content, like a browser-extension popup,
  // and keep re-checking while open: categories add buttons after load.
  const measure = () => wc.executeJavaScript(`(() => {
    const b = document.body, cs = getComputedStyle(b);
    const r = b.getBoundingClientRect();
    return [Math.ceil(r.right + parseFloat(cs.marginRight)),
            Math.ceil(r.bottom + parseFloat(cs.marginBottom))];
  })()`).then(([w, h]) => ({
    width: Math.min(Math.max(w, 300), 900),
    height: Math.min(Math.max(h, 120), 900),
  }));

  let resizeTimer = null;
  wc.once('did-finish-load', async () => {
    if (win.isDestroyed()) return;
    let size = { width: 416, height: 520 };
    try { size = await measure(); } catch { /* keep default size */ }
    if (win.isDestroyed()) return;
    const area = screen.getDisplayMatching(anchor).workArea;
    const pos = popupPosition(anchor, size, area);
    win.setContentSize(size.width, size.height);
    win.setPosition(pos.x, pos.y);
    win.show();
    win.focus();

    resizeTimer = setInterval(async () => {
      if (win.isDestroyed()) return;
      try {
        const next = await measure();
        const [cw, ch] = win.getContentSize();
        if (win.isDestroyed() || (next.width === cw && next.height === ch)) return;
        const p = popupPosition(anchor, next, screen.getDisplayMatching(anchor).workArea);
        win.setContentSize(next.width, next.height);
        win.setPosition(p.x, p.y);
      } catch { /* page navigating or closing */ }
    }, 400);
  });

  // Short delay so the page's own blur handler (copy-on-exit) runs first.
  win.on('blur', () => setTimeout(() => {
    if (!win.isDestroyed() && !win.isFocused() && !wc.isDevToolsOpened()) win.close();
  }, 150));
  win.on('closed', () => {
    clearInterval(resizeTimer);
    if (popupWin === win) popupWin = null;
  });

  win.loadURL(`${extOrigin}popup.html`);
}

function openExtPage(url) {
  if (extPageWin && !extPageWin.isDestroyed()) {
    if (extPageWin.webContents.getURL() !== url) extPageWin.loadURL(url);
    extPageWin.show();
    extPageWin.focus();
    return;
  }
  const origin = `chrome-extension://${ext.id}/`;
  extPageWin = new BrowserWindow({
    width: 960,
    height: 760,
    title: 'Go Helper settings',
    autoHideMenuBar: true,
    icon: ICON_PNG,
    webPreferences: { preload: path.join(__dirname, 'ext-preload.js') },
  });
  const wc = extPageWin.webContents;
  wc.setWindowOpenHandler(({ url: u }) => {
    if (u.startsWith(origin)) openExtPage(u);
    return { action: 'deny' };
  });
  wc.on('will-navigate', (e, u) => { if (!u.startsWith(origin)) e.preventDefault(); });
  extPageWin.on('closed', () => { extPageWin = null; });
  extPageWin.loadURL(url);
}

// A small modal input dialog standing in for window.prompt(). Resolves with
// the text, or null on Cancel/Esc/close, like the browser's prompt().
function showPrompt(parent, message, value) {
  return new Promise((resolve) => {
    const dlg = new BrowserWindow({
      parent: parent || undefined,
      modal: !!parent,
      width: 480,
      height: 180,
      show: false,
      resizable: false,
      minimizable: false,
      maximizable: false,
      fullscreenable: false,
      alwaysOnTop: !parent,
      title: 'Go Helper',
      autoHideMenuBar: true,
      webPreferences: { preload: path.join(__dirname, 'prompt-preload.js') },
    });
    let result = null;
    const onDone = (e, v) => {
      if (e.sender !== dlg.webContents) return;
      result = v;
      dlg.close();
    };
    ipcMain.on('prompt:done', onDone);
    dlg.on('closed', () => {
      ipcMain.removeListener('prompt:done', onDone);
      resolve(result);
    });
    dlg.webContents.once('did-finish-load', async () => {
      try {
        const h = await dlg.webContents.executeJavaScript('document.body.scrollHeight');
        if (!dlg.isDestroyed()) dlg.setContentSize(480, Math.min(Math.max(h, 120), 600));
      } catch { /* keep default size */ }
      if (dlg.isDestroyed()) return;
      if (parent && !parent.isDestroyed()) {
        const pb = parent.getBounds();
        const db = dlg.getBounds();
        dlg.setPosition(Math.round(pb.x + (pb.width - db.width) / 2), Math.round(pb.y + Math.min(120, (pb.height - db.height) / 2)));
      }
      dlg.show();
      dlg.focus();
    });
    dlg.loadFile(path.join(__dirname, 'prompt.html'), { query: { message, value } });
  });
}

function openSettings() {
  if (settingsWin) {
    settingsWin.show();
    settingsWin.focus();
    return;
  }
  settingsWin = new BrowserWindow({
    width: 520,
    height: 760,
    title: 'GoHelper Overlay settings',
    autoHideMenuBar: true,
    icon: ICON_PNG,
    webPreferences: { preload: path.join(__dirname, 'settings-preload.js') },
  });
  settingsWin.loadFile(path.join(__dirname, 'settings.html'));
  settingsWin.on('closed', () => { settingsWin = null; });
}

function createTray() {
  try {
    tray = new Tray(nativeImage.createFromPath(TRAY_PNG));
  } catch (err) {
    console.error('Tray unavailable:', err);
    return;
  }
  tray.setToolTip('GoHelper Overlay');
  tray.on('click', () => togglePopup());
  refreshTrayMenu();
}

function refreshTrayMenu() {
  if (!tray) return;
  tray.setContextMenu(Menu.buildFromTemplate([
    { label: 'Open GoHelper', click: () => openPopup() },
    { label: 'Calibrate icon position', type: 'checkbox', checked: calibrating, click: (i) => setCalibrating(i.checked) },
    { label: 'GoHelper settings (buttons)…', click: () => openExtPage(`chrome-extension://${ext.id}/popup/settings.html`) },
    { label: 'Overlay settings…', click: () => openSettings() },
    { type: 'separator' },
    { label: 'Quit', click: () => app.quit() },
  ]));
}

// ---------------------------------------------------------------- calibration

function setCalibrating(on) {
  calibrating = !!on;
  if (!iconWin.isDestroyed()) iconWin.webContents.send('icon:mode', { calibrating });
  refreshTrayMenu();
  if (settingsWin) settingsWin.webContents.send('settings:state', state());
}

function state() {
  return {
    match: cfg.match,
    shortcut: cfg.shortcut,
    calibrated: isValidOffset(cfg.offset),
    calibrating,
    tracking: tracker ? tracker.kind : 'none',
  };
}

// ---------------------------------------------------------------- shortcut

let registeredShortcut = null;

function applyShortcut() {
  if (registeredShortcut) globalShortcut.unregister(registeredShortcut);
  registeredShortcut = null;
  if (!cfg.shortcut) return true;
  try {
    if (globalShortcut.register(cfg.shortcut, togglePopup)) {
      registeredShortcut = cfg.shortcut;
      return true;
    }
  } catch { /* invalid accelerator */ }
  return false;
}

// ---------------------------------------------------------------- IPC

function registerIpc() {
  const fromIcon = (e) => iconWin && e.sender === iconWin.webContents;
  const fromSettings = (e) => settingsWin && e.sender === settingsWin.webContents;

  ipcMain.on('icon:click', (e) => { if (fromIcon(e) && !calibrating) togglePopup(); });

  ipcMain.on('icon:drag-start', (e, p) => {
    if (!fromIcon(e) || !calibrating) return;
    const b = iconWin.getBounds();
    drag = { sx: p.x, sy: p.y, bx: b.x, by: b.y };
  });
  ipcMain.on('icon:drag-move', (e, p) => {
    if (!fromIcon(e) || !drag) return;
    iconWin.setPosition(Math.round(drag.bx + p.x - drag.sx), Math.round(drag.by + p.y - drag.sy));
  });
  ipcMain.on('icon:drag-end', (e) => {
    if (!fromIcon(e) || !drag) return;
    drag = null;
    if (lastRect) {
      cfg.offset = offsetFromIcon(lastRect, iconWin.getBounds());
      config.save(app.getPath('userData'), cfg);
    }
    setCalibrating(false);
  });

  // window.prompt() from GoHelper's extension pages (see ext-preload.js).
  // sendSync keeps the page waiting until the dialog is answered.
  ipcMain.on('ext:prompt', (e, message, value) => {
    if (!e.sender.getURL().startsWith(`chrome-extension://${ext.id}/`)) {
      e.returnValue = null;
      return;
    }
    const parent = BrowserWindow.fromWebContents(e.sender);
    showPrompt(parent, String(message).slice(0, 2000), String(value).slice(0, 10000))
      .then((v) => { e.returnValue = v; });
  });

  ipcMain.handle('settings:get', (e) => (fromSettings(e) ? state() : null));

  ipcMain.handle('settings:save', (e, data) => {
    if (!fromSettings(e)) return null;
    cfg.match = {
      title: String(data?.match?.title || '').slice(0, 500),
      process: String(data?.match?.process || '').slice(0, 260),
    };
    cfg.shortcut = String(data?.shortcut || '').slice(0, 100);
    config.save(app.getPath('userData'), cfg);
    return { shortcutOk: applyShortcut(), state: state() };
  });

  // Waits a few seconds so you can click the corporate app, then reports
  // which window was in front. Used to fill the match fields.
  ipcMain.handle('settings:detect', async (e) => {
    if (!fromSettings(e) || !tracker) return null;
    await new Promise((r) => setTimeout(r, 3000));
    const fg = tracker.foreground();
    if (!fg || fg.pid === process.pid) return null;
    return { title: fg.title, process: basename(fg.exe) };
  });

  ipcMain.handle('settings:calibrate', (e) => { if (fromSettings(e)) setCalibrating(true); });

  ipcMain.handle('settings:reset-position', (e) => {
    if (!fromSettings(e)) return null;
    cfg.offset = null;
    config.save(app.getPath('userData'), cfg);
    return state();
  });
}
