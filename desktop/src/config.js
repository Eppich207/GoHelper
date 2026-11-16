'use strict';

const fs = require('fs');
const path = require('path');

// Settings live only on this PC, in Electron's userData folder
// (%APPDATA%\GoHelper Overlay\config.json on Windows).

const DEFAULTS = {
  match: { title: '', process: '' },
  offset: null,
  shortcut: 'Control+Alt+G',
};

function load(dir) {
  try {
    const raw = JSON.parse(fs.readFileSync(path.join(dir, 'config.json'), 'utf8'));
    return {
      ...DEFAULTS,
      ...raw,
      match: { ...DEFAULTS.match, ...(raw.match || {}) },
    };
  } catch {
    return structuredClone(DEFAULTS);
  }
}

function save(dir, cfg) {
  fs.mkdirSync(dir, { recursive: true });
  const file = path.join(dir, 'config.json');
  fs.writeFileSync(file + '.tmp', JSON.stringify(cfg, null, 2));
  fs.renameSync(file + '.tmp', file);
}

module.exports = { load, save, DEFAULTS };
