// Ties it together: tracking -> icon placement, popup, tray, shortcut.

using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GoHelperOverlay
{
    internal sealed class OverlayApp : ApplicationContext
    {
        public Config Config { get; }
        public bool Calibrating { get; private set; }

        readonly Tracker tracker;
        readonly IconWindow icon;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem calibrateItem;
        readonly HotkeyWindow hotkey;
        readonly string runtimeVersion;
        PopupForm popup;
        ExtPageForm extPage;
        SettingsForm settings;

        IntPtr lastTarget = IntPtr.Zero;
        Rect? lastRect;
        double lastScale = 1;

        public OverlayApp()
        {
            Config = Config.Load();
            runtimeVersion = WebHost.RuntimeVersion();

            icon = new IconWindow(LoadImage(Path.Combine(WebHost.ExtDir, "icons", "aa48.png")));
            icon.Clicked += TogglePopup;
            icon.DragEnded += OnDragEnded;

            calibrateItem = new ToolStripMenuItem("Calibrate icon position", null, (s, e) => SetCalibrating(!Calibrating));
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open GoHelper", null, (s, e) => OpenPopup());
            menu.Items.Add("GoHelper settings (buttons)…", null, (s, e) => OpenExtPage(WebHost.Origin + "popup/settings.html"));
            menu.Items.Add(calibrateItem);
            menu.Items.Add("Overlay settings…", null, (s, e) => OpenSettings());
            menu.Items.Add("Open log folder", null, (s, e) => OpenLogFolder());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit", null, (s, e) => Quit());
            tray = new NotifyIcon { Icon = Program.TrayIcon, Text = "GoHelper Overlay", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) TogglePopup(); };

            hotkey = new HotkeyWindow();
            hotkey.Pressed += TogglePopup;
            hotkey.Set(Config.Shortcut);

            tracker = new Tracker();
            tracker.Changed += Recompute;

            if (runtimeVersion == null)
                MessageBox.Show("The Microsoft Edge WebView2 Runtime was not found, so GoHelper's window can't be shown.\n\n" +
                                "It is normally part of Windows 10/11. Ask IT to install \"Microsoft Edge WebView2 Runtime\".",
                                "GoHelper Overlay", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Log.Timing($"started: GoHelper Overlay {typeof(OverlayApp).Assembly.GetName().Version}, WebView2 runtime {runtimeVersion ?? "MISSING"}, keep loaded {(Config.KeepWarm ? "on" : "off")}");
            if (!Config.HasMatch) OpenSettings();
            Recompute();
            if (Config.KeepWarm) Preload();
        }

        static void OpenLogFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Config.Dir);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Config.Dir + "\"");
            }
            catch (Exception e) { Log.Error("log folder", e); }
        }

        public void SetKeepWarm(bool on)
        {
            Config.KeepWarm = on;
            Config.Save();
            Log.Timing("keep loaded " + (on ? "on" : "off"));
            if (on) Preload();
            else if (popup != null && !popup.IsDisposed)
            {
                popup.KeepAlive = false;
                if (!popup.IsOpen) popup.Close();   // unload now unless it's being used
            }
        }

        // Load GoHelper hidden in the background so the first open is instant too.
        async void Preload()
        {
            if (runtimeVersion == null || (popup != null && !popup.IsDisposed)) return;
            var p = NewPopup(new Rect(Cursor.Position.X, Cursor.Position.Y, 0, 0));
            try { await p.StartAsync(show: false); }
            catch (Exception e) { Log.Error("preload", e); if (!p.IsDisposed) { p.KeepAlive = false; p.Close(); } }
        }

        PopupForm NewPopup(Rect anchor)
        {
            var p = new PopupForm(anchor, Config.KeepWarm);
            popup = p;
            p.OpenExtPageRequested += OpenExtPage;
            p.FormClosed += (s, e) => { if (popup == p) popup = null; };
            return p;
        }

        static Image LoadImage(string path)
        {
            try
            {
                // Copy into memory so the file isn't kept locked.
                using (var fs = File.OpenRead(path))
                using (var img = Image.FromStream(fs)) return new Bitmap(img);
            }
            catch (Exception e) { Log.Error("icon image", e); return null; }
        }

        // ------------------------------------------------------------ tracking

        void Recompute()
        {
            try
            {
                if (icon.Dragging) return;
                var fg = tracker.Foreground();
                bool ownInFront = fg != null && fg.Pid == tracker.OwnPid;
                IntPtr target = IntPtr.Zero;
                if (ownInFront) target = lastTarget;   // GoHelper itself is in front: keep the icon
                else if (fg != null && Matcher.Matches(fg.Title, fg.Exe, Config.MatchTitle, Config.MatchProcess)) target = fg.Hwnd;

                Rect? r = target != IntPtr.Zero && Native.IsUsable(target) ? Native.Bounds(target) : null;
                if (r == null)
                {
                    if (!ownInFront) { lastTarget = IntPtr.Zero; tracker.Watch(IntPtr.Zero); }
                    lastRect = null;
                    icon.HideIcon();
                    return;
                }
                lastTarget = target;
                tracker.Watch(target);
                lastRect = r;
                lastScale = Native.ScaleForWindow(target);
                icon.Place(Geometry.IconPosition(r.Value, Config.GetOffset(), lastScale), Geometry.IconSize(lastScale));
            }
            catch (Exception e) { Log.Error("recompute", e); }
        }

        public Tracker.WindowInfo DetectForeground()
        {
            var fg = tracker.Foreground();
            return fg == null || fg.Pid == tracker.OwnPid ? null : fg;
        }

        // ------------------------------------------------------------ calibration

        public void SetCalibrating(bool on)
        {
            Calibrating = on;
            icon.Calibrating = on;
            calibrateItem.Checked = on;
            settings?.RefreshState();
        }

        void OnDragEnded(Rect dropped)
        {
            if (lastRect != null)
            {
                Config.SetOffset(Geometry.OffsetFromIcon(lastRect.Value, dropped, lastScale));
                Config.Save();
            }
            SetCalibrating(false);
            Recompute();
        }

        public void ResetPosition()
        {
            Config.SetOffset(null);
            Config.Save();
            settings?.RefreshState();
            Recompute();
        }

        public bool SaveSettings(string title, string process, string shortcut)
        {
            Config.MatchTitle = title;
            Config.MatchProcess = process;
            Config.Shortcut = shortcut;
            Config.Save();
            Recompute();
            return hotkey.Set(shortcut);
        }

        // ------------------------------------------------------------ windows

        void TogglePopup()
        {
            if (popup != null && popup.IsOpen) { popup.Dismiss(); return; }
            OpenPopup();
        }

        async void OpenPopup()
        {
            if (popup != null && popup.IsOpen) { popup.Activate(); return; }
            if (runtimeVersion == null) { MessageBox.Show("Microsoft Edge WebView2 Runtime is missing.", "GoHelper Overlay"); return; }
            Rect anchor = icon.Visible ? icon.Bounds2 : new Rect(Cursor.Position.X, Cursor.Position.Y, 0, 0);
            if (popup != null && !popup.IsDisposed)
            {
                popup.Reopen(anchor);           // kept loaded: instant
                return;
            }
            var p = NewPopup(anchor);
            try { await p.StartAsync(show: true); }
            catch (Exception e)
            {
                Log.Error("popup", e);
                if (!p.IsDisposed) { p.KeepAlive = false; p.Close(); }
                MessageBox.Show("GoHelper could not be opened:\n\n" + e.Message, "GoHelper Overlay", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        async void OpenExtPage(string url)
        {
            if (runtimeVersion == null) return;
            if (extPage == null || extPage.IsDisposed)
            {
                extPage = new ExtPageForm();
                var created = extPage;
                created.FormClosed += (s, e) => { if (extPage == created) extPage = null; };
            }
            try { await extPage.OpenAsync(url); }
            catch (Exception e)
            {
                Log.Error("settings page", e);
                MessageBox.Show("GoHelper settings could not be opened:\n\n" + e.Message, "GoHelper Overlay", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void OpenSettings()
        {
            if (settings == null || settings.IsDisposed)
            {
                settings = new SettingsForm(this);
                settings.FormClosed += (s, e) => settings = null;
                settings.Show();
            }
            settings.Activate();
        }

        void Quit()
        {
            tray.Visible = false;
            tracker.Dispose();
            hotkey.Dispose();
            if (popup != null && !popup.IsDisposed) { popup.KeepAlive = false; popup.Close(); }
            extPage?.Close();
            settings?.Close();
            icon.Close();
            tray.Dispose();
            ExitThread();
        }
    }
}
