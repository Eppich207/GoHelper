// Shows GoHelper's unchanged extension pages (part1/) in WebView2, the Edge
// engine built into Windows. A WebView2 only exists while its window is
// open; closing the popup releases the browser engine again.

using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace GoHelperOverlay
{
    internal interface IHostCallbacks
    {
        void OnContentSize(double cssWidth, double cssHeight);
        void OnCloseRequested();
    }

    // Exposed to page scripts as chrome.webview.hostObjects.gohelper (see shim.js).
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public class HostBridge
    {
        readonly IHostCallbacks owner;
        readonly Control ui;
        internal HostBridge(IHostCallbacks owner, Control ui) { this.owner = owner; this.ui = ui; }

        public string Load()
        {
            try { return File.Exists(WebHost.StoragePath) ? File.ReadAllText(WebHost.StoragePath) : "{}"; }
            catch (Exception e) { Log.Error("storage load", e); return "{}"; }
        }

        public void Save(string json)
        {
            try { Files.WriteAtomic(WebHost.StoragePath, json ?? "{}"); }
            catch (Exception e) { Log.Error("storage save", e); }
        }

        public void ContentSize(double w, double h) => Post(() => owner?.OnContentSize(w, h));
        public void Close() => Post(() => owner?.OnCloseRequested());

        void Post(Action a)
        {
            if (ui != null && ui.IsHandleCreated && !ui.IsDisposed) ui.BeginInvoke(a);
        }
    }

    internal static class WebHost
    {
        public const string HostName = "gohelper.example";   // local-only name, never looked up on the network
        public static readonly string Origin = "https://" + HostName + "/";
        public static string AppDir => AppDomain.CurrentDomain.BaseDirectory;
        public static string ExtDir => Path.Combine(AppDir, "part1");
        public static string StoragePath => Path.Combine(Config.Dir, "storage.json");
        static string UserDataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoHelper Overlay Native", "WebView2");

        static string shim;

        public static string RuntimeVersion()
        {
            try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch (Exception) { return null; }
        }

        static string Shim()
        {
            if (shim != null) return shim;
            string src;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("GoHelperOverlay.shim.js"))
            using (var r = new StreamReader(s)) src = r.ReadToEnd();
            string manifest = "{}";
            try { manifest = File.ReadAllText(Path.Combine(ExtDir, "manifest.json")); } catch (Exception e) { Log.Error("manifest", e); }
            return shim = src.Replace("__MANIFEST__", manifest).Replace("__ORIGIN__", "\"" + Origin + "\"");
        }

        public static async Task InitAsync(WebView2 view, Control ui, IHostCallbacks owner, Action<string> openExtPage, Action<string> mark = null)
        {
            var env = await CoreWebView2Environment.CreateAsync(null, UserDataDir);
            mark?.Invoke("engine");        // WebView2 environment / browser process
            await view.EnsureCoreWebView2Async(env);
            mark?.Invoke("view");          // this window's WebView2 ready
            var core = view.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.SetVirtualHostNameToFolderMapping(HostName, ExtDir, CoreWebView2HostResourceAccessKind.Deny);
            core.AddHostObjectToScript("gohelper", new HostBridge(owner, ui));
            await core.AddScriptToExecuteOnDocumentCreatedAsync(Shim());
            mark?.Invoke("setup");

            // window.open('popup/settings.html') from the gear button.
            core.NewWindowRequested += (s, e) =>
            {
                e.Handled = true;
                var uri = e.Uri;
                // Don't create another WebView2 from inside this one's event handler.
                if (uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase) && openExtPage != null && ui.IsHandleCreated)
                    ui.BeginInvoke(new Action(() => openExtPage(uri)));
            };
            // Stay on GoHelper's own pages.
            core.NavigationStarting += (s, e) =>
            {
                if (!e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
            };
            core.PermissionRequested += (s, e) =>
            {
                if (e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead) e.State = CoreWebView2PermissionState.Allow;
            };
        }
    }

    // GoHelper's popup.html, sized to its content, next to the icon. Like a
    // browser-extension popup it reloads fresh each time and closes when it
    // loses focus or on Esc. With KeepAlive the window and its WebView2 stay
    // loaded (hidden) between opens for instant opening; otherwise everything
    // is released on close to save memory.
    internal sealed class PopupForm : Form, IHostCallbacks
    {
        public event Action<string> OpenExtPageRequested;
        public bool KeepAlive;
        public bool IsOpen => shown && Visible && !IsDisposed;

        readonly WebView2 view;
        Rect anchor;
        double scale;
        bool shown, wantShow, started;
        readonly Timer fallback = new Timer { Interval = 2000 };
        readonly Timer blurClose = new Timer { Interval = 150 };
        readonly OpenTiming timing = new OpenTiming();

        public PopupForm(Rect anchor, bool keepAlive)
        {
            KeepAlive = keepAlive;
            SetAnchor(anchor);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = "Go Helper";
            BackColor = Color.White;
            Bounds = new Rectangle(-32000, -32000, (int)(416 * scale), (int)(520 * scale));
            view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.White };
            Controls.Add(view);
            fallback.Tick += (s, e) =>
            {
                fallback.Stop();
                if (wantShow && !shown) { timing.Mark("fallback-timer"); ShowNow(416, 520, "fallback timer (no size report)"); }
            };
            blurClose.Tick += (s, e) =>
            {
                blurClose.Stop();
                if (!IsDisposed && !ContainsFocus && ActiveForm != this) Dismiss();
            };
        }

        void SetAnchor(Rect a)
        {
            anchor = a;
            scale = Native.ScaleForPoint(a.X, a.Y);
        }

        // show=false preloads in the background (KeepAlive at startup).
        public async Task StartAsync(bool show)
        {
            wantShow = show;
            timing.Begin(show ? "open (cold: start WebView2)" : "preload");
            var _ = Handle;          // create the window (still hidden) so WebView2 can attach
            var __ = view.Handle;
            await WebHost.InitAsync(view, this, this, url => OpenExtPageRequested?.Invoke(url), timing.Mark);
            if (IsDisposed) return;
            var core = view.CoreWebView2;
            core.NavigationStarting += (s, e) => timing.Mark("nav-start");
            core.DOMContentLoaded += (s, e) => timing.Mark("dom-ready");
            core.NavigationCompleted += (s, e) => { timing.Mark("loaded"); if (!wantShow) timing.End("preloaded"); };
            started = true;
            Navigate();
        }

        // Re-open a kept-alive popup: fresh page, like an extension popup.
        public void Reopen(Rect a)
        {
            SetAnchor(a);
            wantShow = true;
            shown = false;
            timing.Begin("open (warm: WebView2 already loaded)");
            if (started) Navigate();
        }

        void Navigate()
        {
            view.CoreWebView2.Navigate(WebHost.Origin + "popup.html");
            if (wantShow) fallback.Start();
        }

        public void OnContentSize(double cssW, double cssH)
        {
            if (IsDisposed) return;
            timing.Mark("size-report");
            int w = (int)Math.Ceiling(Math.Min(Math.Max(cssW, 300), 900) * scale);
            int h = (int)Math.Ceiling(Math.Min(Math.Max(cssH, 120), 900) * scale);
            if (!wantShow) return;
            if (!shown) ShowNow(w, h, "size report", true);
            else Place(w, h);
        }

        void Place(int w, int h)
        {
            var area = Native.WorkAreaForPoint(anchor.X, anchor.Y);
            var p = Geometry.PopupPosition(anchor, w, h, area);
            Bounds = new Rectangle(p.X, p.Y, w, h);
        }

        void ShowNow(double w, double h, string via, bool physical = false)
        {
            if (!physical) { w = Math.Ceiling(w * scale); h = Math.Ceiling(h * scale); }
            shown = true;
            fallback.Stop();
            Place((int)w, (int)h);
            Show();
            Activate();
            view.Focus();
            timing.Mark("shown");
            timing.End("shown via " + via);
        }

        // Close, or just hide when kept alive.
        public void Dismiss()
        {
            if (IsDisposed) return;
            blurClose.Stop();
            fallback.Stop();
            if (KeepAlive) { wantShow = false; shown = false; Hide(); }
            else Close();
        }

        public void OnCloseRequested() => Dismiss();

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // Short delay so GoHelper's own blur handler (copy-on-exit) runs first.
            if (shown) blurClose.Start();
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); blurClose.Stop(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (KeepAlive && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Dismiss(); return; }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            fallback.Dispose();
            blurClose.Dispose();
            view.Dispose();          // releases the WebView2 browser processes
            base.OnFormClosed(e);
        }
    }

    // GoHelper's own settings page (buttons, categories, import/export).
    internal sealed class ExtPageForm : Form, IHostCallbacks
    {
        readonly WebView2 view;
        string pending;
        bool ready;
        Task init;

        public ExtPageForm()
        {
            double scale = Native.ScaleForPoint(Cursor.Position.X, Cursor.Position.Y);
            Text = "Go Helper settings";
            StartPosition = FormStartPosition.Manual;
            var area = Native.WorkAreaForPoint(Cursor.Position.X, Cursor.Position.Y);
            int w = Math.Min((int)(980 * scale), area.Width), h = Math.Min((int)(780 * scale), area.Height);
            Bounds = new Rectangle(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
            Icon = Program.AppIcon;
            view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.White };
            Controls.Add(view);
        }

        public async Task OpenAsync(string url)
        {
            pending = url;
            if (!Visible) Show();
            Activate();
            if (init == null) init = WebHost.InitAsync(view, this, this, u => Navigate(u));
            await init;            // set up once, even if opened twice quickly
            ready = true;
            if (!IsDisposed) view.CoreWebView2.Navigate(pending);
        }

        void Navigate(string url)
        {
            pending = url;
            if (ready && !IsDisposed) view.CoreWebView2.Navigate(url);
        }

        public void OnContentSize(double w, double h) { }
        public void OnCloseRequested() { }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            view.Dispose();
            base.OnFormClosed(e);
        }
    }
}
