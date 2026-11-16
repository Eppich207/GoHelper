'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const g = require('../src/geometry');

const win = { x: 100, y: 50, width: 1200, height: 800 };   // right=1300, bottom=850
const icon = (x, y) => ({ x, y, width: 32, height: 32 });

test('offset round-trips for every corner', () => {
  for (const [x, y, corner] of [[120, 60, 'tl'], [1200, 60, 'tr'], [120, 800, 'bl'], [1250, 810, 'br']]) {
    const off = g.offsetFromIcon(win, icon(x, y));
    assert.equal(off.corner, corner);
    assert.deepEqual(g.iconPosition(win, off), { x, y });
  }
});

test('icon follows its corner when the window moves and resizes', () => {
  const off = g.offsetFromIcon(win, icon(1200, 60));          // near top-right
  const moved = { x: 400, y: 300, width: 900, height: 600 };  // right=1300
  assert.deepEqual(g.iconPosition(moved, off), { x: 1200, y: 310 });
});

test('negative coordinates (monitor left of primary) work', () => {
  const left = { x: -1920, y: 0, width: 1920, height: 1040 };
  const off = g.offsetFromIcon(left, icon(-1900, 10));
  assert.deepEqual(off, { corner: 'tl', dx: 20, dy: 10 });
  assert.deepEqual(g.iconPosition(left, off), { x: -1900, y: 10 });
});

test('isValidOffset', () => {
  assert.ok(g.isValidOffset(g.DEFAULT_OFFSET));
  assert.ok(!g.isValidOffset(null));
  assert.ok(!g.isValidOffset({ corner: 'xx', dx: 0, dy: 0 }));
  assert.ok(!g.isValidOffset({ corner: 'tl', dx: NaN, dy: 0 }));
});

test('popup goes below the icon, flips above and left near screen edges', () => {
  const area = { x: 0, y: 0, width: 1920, height: 1040 };
  const size = { width: 416, height: 500 };
  assert.deepEqual(g.popupPosition(icon(100, 100), size, area), { x: 100, y: 136 });
  assert.deepEqual(g.popupPosition(icon(100, 900), size, area), { x: 100, y: 396 });
  assert.deepEqual(g.popupPosition(icon(1900, 100), size, area), { x: 1504, y: 136 });
});

test('popup is clamped inside the work area', () => {
  const area = { x: 0, y: 0, width: 800, height: 600 };
  const p = g.popupPosition(icon(10, 300), { width: 416, height: 580 }, area);
  assert.ok(p.y >= 0 && p.y + 580 <= 600);
});

test('matchesTarget', () => {
  const w = { title: 'Customer File - Corp Suite', exe: 'C:\\Program Files\\Corp\\CorpSuite.exe' };
  assert.ok(g.matchesTarget(w, { title: 'corp suite', process: '' }));
  assert.ok(g.matchesTarget(w, { title: '', process: 'corpsuite.exe' }));
  assert.ok(g.matchesTarget(w, { title: 'Corp', process: 'C:\\x\\CorpSuite.exe' }));
  assert.ok(!g.matchesTarget(w, { title: 'Corp', process: 'other.exe' }));
  assert.ok(!g.matchesTarget(w, { title: '', process: '' }));
  assert.ok(!g.matchesTarget(w, { title: '  ', process: ' ' }));
  assert.ok(!g.matchesTarget(null, { title: 'x' }));
});
