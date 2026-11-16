'use strict';

// Picks the window-tracking backend.
// - Windows: real Win32 tracking (win32.js).
// - Anywhere, for development and tests: GOHELPER_MOCK_TARGET="x,y,w,h"
//   pretends a matching window sits at that rect and is always in front.
// - Otherwise: no tracking; GoHelper still opens from the tray/shortcut.

function mockTracker(spec) {
  const [x, y, width, height] = spec.split(',').map(Number);
  const hwnd = 1n;
  return {
    kind: 'mock',
    physical: false,
    foreground: () => ({ hwnd, pid: -1, title: 'Mock target', exe: 'mock.exe' }),
    isUsable: (h) => h === hwnd,
    bounds: () => ({ x, y, width, height }),
  };
}

function createTracker() {
  if (process.env.GOHELPER_MOCK_TARGET) {
    return mockTracker(process.env.GOHELPER_MOCK_TARGET);
  }
  if (process.platform === 'win32') {
    try {
      return { kind: 'win32', ...require('./win32') };
    } catch (err) {
      console.error('Window tracking unavailable:', err);
    }
  }
  return null;
}

module.exports = { createTracker };
