'use strict';

// Read-only Win32 calls through koffi (prebuilt, no compiler needed).
// Nothing here writes to, injects into or changes another process: it only
// asks Windows which window is in front, what it is called, which .exe owns
// it, and where it is.

const koffi = require('koffi');

const user32 = koffi.load('user32.dll');
const kernel32 = koffi.load('kernel32.dll');
const dwmapi = koffi.load('dwmapi.dll');

const DWORD = koffi.alias('DWORD', 'uint32_t');
const HANDLE = koffi.pointer('HANDLE', koffi.opaque());
koffi.alias('HWND', HANDLE);
const RECT = koffi.struct('RECT', { left: 'long', top: 'long', right: 'long', bottom: 'long' });

const GetForegroundWindow = user32.func('HWND __stdcall GetForegroundWindow()');
const GetWindowTextW = user32.func('int __stdcall GetWindowTextW(HWND hWnd, _Out_ char16_t *lpString, int nMaxCount)');
const GetWindowThreadProcessId = user32.func('DWORD __stdcall GetWindowThreadProcessId(HWND hWnd, _Out_ DWORD *lpdwProcessId)');
const GetWindowRect = user32.func('bool __stdcall GetWindowRect(HWND hWnd, _Out_ RECT *lpRect)');
const IsWindow = user32.func('bool __stdcall IsWindow(HWND hWnd)');
const IsIconic = user32.func('bool __stdcall IsIconic(HWND hWnd)');
const IsWindowVisible = user32.func('bool __stdcall IsWindowVisible(HWND hWnd)');

const OpenProcess = kernel32.func('HANDLE __stdcall OpenProcess(DWORD dwDesiredAccess, bool bInheritHandle, DWORD dwProcessId)');
const QueryFullProcessImageNameW = kernel32.func('bool __stdcall QueryFullProcessImageNameW(HANDLE hProcess, DWORD dwFlags, _Out_ char16_t *lpExeName, _Inout_ DWORD *lpdwSize)');
const CloseHandle = kernel32.func('bool __stdcall CloseHandle(HANDLE hObject)');

const DwmGetWindowAttribute = dwmapi.func('long __stdcall DwmGetWindowAttribute(HWND hwnd, DWORD dwAttribute, _Out_ RECT *pvAttribute, DWORD cbAttribute)');

const PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
const DWMWA_EXTENDED_FRAME_BOUNDS = 9;

// Process names change rarely; cache per pid to keep the 4x/second poll cheap.
const exeCache = new Map();

function windowTitle(hwnd) {
  const buf = Buffer.alloc(1024);
  const len = GetWindowTextW(hwnd, buf, 512);
  return len > 0 ? koffi.decode(buf, 'char16_t', len) : '';
}

function processId(hwnd) {
  const out = [0];
  return GetWindowThreadProcessId(hwnd, out) ? out[0] : 0;
}

function processExe(pid) {
  if (!pid) return '';
  if (exeCache.has(pid)) return exeCache.get(pid);
  let exe = '';
  const h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
  if (h) {
    try {
      const buf = Buffer.alloc(2048);
      const size = [1024];
      if (QueryFullProcessImageNameW(h, 0, buf, size)) {
        exe = koffi.decode(buf, 'char16_t', size[0]);
      }
    } finally {
      CloseHandle(h);
    }
  }
  if (exeCache.size > 256) exeCache.clear();
  exeCache.set(pid, exe);
  return exe;
}

// The front window, or null. hwnd is a BigInt (koffi 3 pointer).
function foreground() {
  const hwnd = GetForegroundWindow();
  if (!hwnd) return null;
  const pid = processId(hwnd);
  return { hwnd, pid, title: windowTitle(hwnd), exe: processExe(pid) };
}

function isUsable(hwnd) {
  return !!hwnd && IsWindow(hwnd) && IsWindowVisible(hwnd) && !IsIconic(hwnd);
}

// Window bounds in physical screen pixels. The DWM "extended frame bounds"
// are the visible edges, without the invisible resize border/shadow that
// GetWindowRect includes on Windows 10/11, so offsets line up exactly.
function bounds(hwnd) {
  const r = {};
  let ok = DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, r, koffi.sizeof(RECT)) === 0;
  if (!ok) ok = GetWindowRect(hwnd, r);
  if (!ok) return null;
  return { x: r.left, y: r.top, width: r.right - r.left, height: r.bottom - r.top };
}

module.exports = { foreground, isUsable, bounds, physical: true };
