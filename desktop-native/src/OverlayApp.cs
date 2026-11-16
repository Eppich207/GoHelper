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
            if (!Config.HasMatch) OpenSettings();
            Recompute();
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
            if (popup != null && !popup.IsDisposed) { popup.Close(); return; }
            OpenPopup();
        }

        async void OpenPopup()
        {
            if (popup != null && !popup.IsDisposed) { popup.Activate(); return; }
            if (runtimeVersion == null) { MessageBox.Show("Microsoft Edge WebView2 Runtime is missing.", "GoHelper Overlay"); return; }
            Rect anchor = icon.Visible ? icon.Bounds2 : new Rect(Cursor.Position.X, Cursor.Position.Y, 0, 0);
            var p = new PopupForm(anchor);
            popup = p;
            p.OpenExtPageRequested += OpenExtPage;
            p.FormClosed += (s, e) => { if (popup == p) popup = null; };
            try { await p.StartAsync(); }
            catch (Exception e)
            {
                Log.Error("popup", e);
                if (!p.IsDisposed) p.Close();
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
            popup?.Close();
            extPage?.Close();
            settings?.Close();
            icon.Close();
            tray.Dispose();
            ExitThread();
        }
    }
}
