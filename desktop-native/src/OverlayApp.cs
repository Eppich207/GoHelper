// Ties it together: tracking -> button bar placement, copying, the full
// GoHelper window (tray/shortcut), settings.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GoHelperOverlay
{
    internal sealed class OverlayApp : ApplicationContext
    {
        public Config Config { get; }
        public bool Calibrating { get; private set; }

        readonly Tracker tracker;
        readonly BarWindow bar;
        readonly FileSystemWatcher storageWatcher;
        readonly Timer reloadDebounce = new Timer { Interval = 250 };
        List<ButtonInfo> allButtons = new List<ButtonInfo>();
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

            bar = new BarWindow();
            bar.ButtonClicked += OnButtonClicked;
            bar.DragEnded += OnDragEnded;
            var _ = bar.Handle;   // create it (hidden): the file watcher delivers events through it
            ReloadButtons();

            // Buttons added/edited in GoHelper's settings land in storage.json:
            // refresh the bar when it changes.
            Directory.CreateDirectory(Config.Dir);
            reloadDebounce.Tick += (s, e) => { reloadDebounce.Stop(); ReloadButtons(); };
            storageWatcher = new FileSystemWatcher(Config.Dir, "storage.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                SynchronizingObject = bar,
                EnableRaisingEvents = true,
            };
            FileSystemEventHandler changed = (s, e) => { reloadDebounce.Stop(); reloadDebounce.Start(); };
            storageWatcher.Changed += changed;
            storageWatcher.Created += changed;
            storageWatcher.Deleted += changed;
            storageWatcher.Renamed += (s, e) => changed(s, e);

            calibrateItem = new ToolStripMenuItem("Calibrate button bar position", null, (s, e) => SetCalibrating(!Calibrating));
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

        // ------------------------------------------------------------ tracking

        void Recompute()
        {
            try
            {
                if (bar.Dragging) return;
                var fg = tracker.Foreground();
                bool ownInFront = fg != null && fg.Pid == tracker.OwnPid;
                IntPtr target = IntPtr.Zero;
                if (ownInFront) target = lastTarget;   // GoHelper itself is in front: keep the bar
                else if (fg != null && Matcher.Matches(fg.Title, fg.Exe, Config.MatchTitle, Config.MatchProcess)) target = fg.Hwnd;

                Rect? r = target != IntPtr.Zero && Native.IsUsable(target) ? Native.Bounds(target) : null;
                if (r == null)
                {
                    if (!ownInFront) { lastTarget = IntPtr.Zero; tracker.Watch(IntPtr.Zero); }
                    lastRect = null;
                    bar.HideBar();
                    return;
                }
                lastTarget = target;
                tracker.Watch(target);
                lastRect = r;
                lastScale = Native.ScaleForWindow(target);
                var size = bar.SizeFor(lastScale);
                bar.Place(Geometry.BarPosition(r.Value, Config.GetOffset(), lastScale, size.Width, size.Height), lastScale);
            }
            catch (Exception e) { Log.Error("recompute", e); }
        }

        // ------------------------------------------------------------ buttons

        void ReloadButtons()
        {
            string json = "";
            try { if (File.Exists(WebHost.StoragePath)) json = File.ReadAllText(WebHost.StoragePath); }
            catch (IOException) { reloadDebounce.Start(); return; }   // being written right now: try again shortly
            catch (Exception e) { Log.Error("read buttons", e); }
            allButtons = ButtonSource.All(json);
            var shown = ButtonSource.Select(allButtons, Config.BarCategory);
            if (shown.Count == 0)
                shown.Add(new ButtonInfo { Name = allButtons.Count == 0 ? "No buttons yet" : "No buttons in this category", IsHint = true });
            bar.SetButtons(shown, Config.BarVertical);
            settings?.RefreshButtons();
            if (tracker != null) Recompute();
        }

        public List<string> MenuCategories => ButtonSource.MenuCategories(allButtons, Config.BarCategory);
        public int ButtonCount(string category) => ButtonSource.Count(allButtons, category);

        public void SetBarOptions(string category, bool vertical)
        {
            Config.BarCategory = string.IsNullOrEmpty(category) ? ButtonSource.DefaultCategory : category;
            Config.BarVertical = vertical;
            Config.Save();
            ReloadButtons();
        }

        void OnButtonClicked(ButtonInfo b)
        {
            if (b.IsHint) { OpenExtPage(WebHost.Origin + "popup/settings.html"); return; }
            try
            {
                // Retries a few times if another program has the clipboard open.
                Clipboard.SetDataObject(ButtonSource.ClipboardText(b.Text), true, 10, 50);
                bar.Flash(b, "Copied ✓");
            }
            catch (ExternalException e)
            {
                Log.Error("clipboard", e);
                bar.Flash(b, "Copy failed");
            }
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
            bar.Calibrating = on;
            calibrateItem.Checked = on;
            settings?.RefreshState();
        }

        void OnDragEnded(Rect dropped)
        {
            if (lastRect != null)
            {
                Config.SetOffset(Geometry.OffsetFromBar(lastRect.Value, dropped, lastScale));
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
            var anchor = new Rect(Cursor.Position.X, Cursor.Position.Y, 0, 0);   // next to the tray/mouse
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
            storageWatcher.Dispose();
            reloadDebounce.Dispose();
            bar.Close();
            tray.Dispose();
            ExitThread();
        }
    }
}
