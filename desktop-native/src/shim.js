// Runs before GoHelper's own scripts on every page shown in WebView2.
// Provides the small part of the extension API that GoHelper uses:
//   chrome.storage.sync / .local: get, set, remove, clear (+ onChanged stub)
//   chrome.runtime: getManifest, getURL, id, lastError
// Storage is one JSON file managed by the native host
// (%APPDATA%\GoHelper Overlay Native\storage.json). WebView2 already provides
// alert(), confirm() and prompt().
(function () {
  'use strict';
  var MANIFEST = __MANIFEST__;      // filled in by the host
  var ORIGIN = __ORIGIN__;          // e.g. "https://gohelper.example/"

  var hostObjects = window.chrome && window.chrome.webview && window.chrome.webview.hostObjects;
  var host = hostObjects ? hostObjects.sync.gohelper : null;   // synchronous calls
  var hostAsync = hostObjects ? hostObjects.gohelper : null;   // fire-and-forget calls

  function clone(v) { return v === undefined ? undefined : JSON.parse(JSON.stringify(v)); }

  function loadAll() {
    try {
      var all = JSON.parse((host && host.Load()) || '{}');
      return (all && typeof all === 'object') ? all : {};
    } catch (e) { return {}; }
  }
  function saveAll(all) { if (host) host.Save(JSON.stringify(all)); }

  var listeners = [];
  function notify(changes, areaName) {
    if (!Object.keys(changes).length) return;
    listeners.slice().forEach(function (fn) { try { fn(changes, areaName); } catch (e) { console.error(e); } });
  }

  // Callback style (async, like Chrome) or a Promise when no callback is given.
  function finish(result, cb) {
    if (typeof cb === 'function') { setTimeout(function () { cb(result); }, 0); return undefined; }
    return Promise.resolve(result);
  }

  function makeArea(name) {
    function areaData(all) {
      if (!all[name] || typeof all[name] !== 'object') all[name] = {};
      return all[name];
    }
    return {
      get: function (keys, cb) {
        if (typeof keys === 'function') { cb = keys; keys = null; }
        var data = areaData(loadAll()), out = {};
        if (keys === null || keys === undefined) {
          out = clone(data);
        } else if (typeof keys === 'string') {
          if (Object.prototype.hasOwnProperty.call(data, keys)) out[keys] = clone(data[keys]);
        } else if (Array.isArray(keys)) {
          keys.forEach(function (k) { if (Object.prototype.hasOwnProperty.call(data, k)) out[k] = clone(data[k]); });
        } else if (typeof keys === 'object') {
          Object.keys(keys).forEach(function (k) {
            out[k] = Object.prototype.hasOwnProperty.call(data, k) ? clone(data[k]) : clone(keys[k]);
          });
        }
        return finish(out, cb);
      },
      set: function (items, cb) {
        var all = loadAll(), data = areaData(all), changes = {};
        Object.keys(items || {}).forEach(function (k) {
          var nv = clone(items[k]);
          changes[k] = { oldValue: clone(data[k]), newValue: nv };
          data[k] = nv;
        });
        saveAll(all);
        notify(changes, name);
        return finish(undefined, cb);
      },
      remove: function (keys, cb) {
        var all = loadAll(), data = areaData(all), changes = {};
        (Array.isArray(keys) ? keys : [keys]).forEach(function (k) {
          if (Object.prototype.hasOwnProperty.call(data, k)) { changes[k] = { oldValue: data[k] }; delete data[k]; }
        });
        saveAll(all);
        notify(changes, name);
        return finish(undefined, cb);
      },
      clear: function (cb) {
        var all = loadAll(), data = areaData(all), changes = {};
        Object.keys(data).forEach(function (k) { changes[k] = { oldValue: data[k] }; });
        all[name] = {};
        saveAll(all);
        notify(changes, name);
        return finish(undefined, cb);
      },
      getBytesInUse: function (keys, cb) {
        if (typeof keys === 'function') { cb = keys; keys = null; }
        return finish(JSON.stringify(areaData(loadAll())).length, cb);
      },
    };
  }

  var chromeObj = window.chrome || (window.chrome = {});
  chromeObj.storage = {
    sync: makeArea('sync'),
    local: makeArea('local'),
    onChanged: {
      addListener: function (fn) { if (typeof fn === 'function') listeners.push(fn); },
      removeListener: function (fn) { listeners = listeners.filter(function (f) { return f !== fn; }); },
      hasListener: function (fn) { return listeners.indexOf(fn) >= 0; },
    },
  };
  chromeObj.runtime = {
    id: 'gohelper',
    lastError: undefined,
    getManifest: function () { return clone(MANIFEST); },
    getURL: function (path) { return ORIGIN + String(path || '').replace(/^\//, ''); },
  };

  // The popup: report its content size so the host can fit the window to it
  // (like a browser-extension popup), and close on Esc.
  if (location.pathname === '/popup.html' && hostAsync) {
    var last = '';
    var report = function () {
      var b = document.body;
      if (!b) return;
      var cs = getComputedStyle(b), r = b.getBoundingClientRect();
      var w = Math.ceil(r.right + parseFloat(cs.marginRight || 0));
      var h = Math.ceil(r.bottom + parseFloat(cs.marginBottom || 0));
      var key = w + 'x' + h;
      if (key === last) return;
      last = key;
      hostAsync.ContentSize(w, h);
    };
    document.addEventListener('DOMContentLoaded', function () {
      report();
      if (window.ResizeObserver) new ResizeObserver(report).observe(document.body);
      window.addEventListener('load', report);
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') hostAsync.Close();
    });
  }
})();
