'use strict';

// Pure geometry and matching helpers. No Electron or native imports, so they
// can be unit-tested anywhere. All rects are { x, y, width, height } in DIP.

const CORNERS = ['tl', 'tr', 'bl', 'br'];

function cornerPoint(rect, corner) {
  return {
    x: corner === 'tr' || corner === 'br' ? rect.x + rect.width : rect.x,
    y: corner === 'bl' || corner === 'br' ? rect.y + rect.height : rect.y,
  };
}

function center(rect) {
  return { x: rect.x + rect.width / 2, y: rect.y + rect.height / 2 };
}

// The corner of `target` closest to the centre of `icon`. Anchoring to the
// nearest corner keeps the icon in the same white space when the window is
// resized (e.g. a toolbar on the right stays on the right).
function nearestCorner(target, icon) {
  const c = center(icon);
  let best = 'tl';
  let bestDist = Infinity;
  for (const corner of CORNERS) {
    const p = cornerPoint(target, corner);
    const d = (p.x - c.x) ** 2 + (p.y - c.y) ** 2;
    if (d < bestDist) {
      bestDist = d;
      best = corner;
    }
  }
  return best;
}

// Turn an icon position (dropped during calibration) into a stored offset.
function offsetFromIcon(target, icon) {
  const corner = nearestCorner(target, icon);
  const p = cornerPoint(target, corner);
  return { corner, dx: Math.round(icon.x - p.x), dy: Math.round(icon.y - p.y) };
}

// Where the icon's top-left goes for a stored offset.
function iconPosition(target, offset) {
  const p = cornerPoint(target, offset.corner);
  return { x: Math.round(p.x + offset.dx), y: Math.round(p.y + offset.dy) };
}

// Default before calibration: inside the top-right corner, clear of the
// standard minimise/maximise/close buttons.
const DEFAULT_OFFSET = Object.freeze({ corner: 'tr', dx: -190, dy: 6 });

function isValidOffset(o) {
  return !!o && CORNERS.includes(o.corner) &&
    Number.isFinite(o.dx) && Number.isFinite(o.dy);
}

function clamp(v, min, max) {
  return Math.max(min, Math.min(v, max));
}

// Place the popup next to the icon: below it if there's room, otherwise
// above; aligned to the icon's left edge, flipped to its right edge if it
// would run off-screen. Finally clamped to the work area.
function popupPosition(icon, size, workArea) {
  const gap = 4;
  let y = icon.y + icon.height + gap;
  if (y + size.height > workArea.y + workArea.height) {
    y = icon.y - size.height - gap;
  }
  let x = icon.x;
  if (x + size.width > workArea.x + workArea.width) {
    x = icon.x + icon.width - size.width;
  }
  return {
    x: Math.round(clamp(x, workArea.x, workArea.x + workArea.width - size.width)),
    y: Math.round(clamp(y, workArea.y, workArea.y + workArea.height - size.height)),
  };
}

function basename(p) {
  return String(p || '').split(/[\\/]/).pop();
}

// Does a window ({ title, exe }) match the user's settings? Every filled-in
// field must match; with nothing filled in, nothing matches.
function matchesTarget(win, match) {
  if (!win || !match) return false;
  const title = String(match.title || '').trim().toLowerCase();
  const proc = basename(String(match.process || '').trim()).toLowerCase();
  if (!title && !proc) return false;
  if (title && !String(win.title || '').toLowerCase().includes(title)) return false;
  if (proc && basename(win.exe).toLowerCase() !== proc) return false;
  return true;
}

module.exports = {
  CORNERS,
  DEFAULT_OFFSET,
  cornerPoint,
  nearestCorner,
  offsetFromIcon,
  iconPosition,
  isValidOffset,
  popupPosition,
  matchesTarget,
  basename,
};
