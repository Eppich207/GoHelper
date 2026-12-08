// Overlay settings: which window to follow, the shortcut, the button bar (category, direction, position).

using System;
using System.Drawing;
using System.Windows.Forms;

namespace GoHelperOverlay
{
    internal sealed class SettingsForm : Form
    {
        readonly OverlayApp app;
        readonly TextBox title = new TextBox(), process = new TextBox(), shortcut = new TextBox();
        readonly Button detect = new Button(), save = new Button(), calibrate = new Button(), reset = new Button();
        readonly Label posState = new Label(), status = new Label();
        readonly ComboBox category = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        readonly ComboBox direction = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        readonly Label buttonInfo = new Label { AutoSize = true, MaximumSize = new Size(440, 0) };
        bool loadingButtons;
        readonly CheckBox keepWarm = new CheckBox { AutoSize = true, Text = "Keep GoHelper loaded for instant opening" };
        readonly Timer detectTimer = new Timer { Interval = 3000 };

        public SettingsForm(OverlayApp app)
        {
            this.app = app;
            Text = "GoHelper Overlay settings";
            Icon = Program.AppIcon;
            AutoScaleDimensions = new SizeF(96F, 96F);   // laid out at 100%; scaled on 125%/150% displays
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);

            var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
            Control Heading(string s) => new Label { Text = s, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 14, 0, 4) };
            Control Hint(string s) => new Label { Text = s, AutoSize = true, MaximumSize = new Size(440, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(0, 2, 0, 6) };
            Control Field(string s) => new Label { Text = s, AutoSize = true, Margin = new Padding(0, 6, 0, 2) };
            FlowLayoutPanel Row(params Control[] cs)
            {
                var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
                f.Controls.AddRange(cs);
                return f;
            }
            foreach (var tb in new[] { title, process, shortcut }) tb.Width = 440;
            detect.Text = "Detect…"; save.Text = "Save"; calibrate.Text = "Calibrate…"; reset.Text = "Reset to default";
            foreach (var b in new[] { detect, save, calibrate, reset }) b.AutoSize = true;
            status.AutoSize = true; status.MaximumSize = new Size(440, 0); status.Margin = new Padding(0, 12, 0, 0);
            posState.AutoSize = true;

            t.Controls.Add(Heading("1. Which window to follow"));
            t.Controls.Add(Hint("Fill in one or both. Every field you fill in must match. These stay on this PC only."));
            t.Controls.Add(Field("Window title contains"));
            t.Controls.Add(title);
            t.Controls.Add(Field("Program (.exe name)"));
            t.Controls.Add(process);
            t.Controls.Add(Row(detect));
            t.Controls.Add(Hint("Detect: click it, then click the app you want to follow within 3 seconds. Keep only the part of the title that never changes."));
            t.Controls.Add(Heading("2. Shortcut"));
            t.Controls.Add(Field("Open GoHelper with"));
            t.Controls.Add(shortcut);
            t.Controls.Add(Hint("For example Control+Alt+G or Control+Shift+Space. Leave empty for none."));
            t.Controls.Add(Row(save));
            t.Controls.Add(Heading("3. Buttons on the bar"));
            t.Controls.Add(Hint("The bar shows your GoHelper buttons in one row or column, at most " + ButtonSource.Max + ". Click a button to copy its text. Add and edit buttons in GoHelper's settings (tray menu); the bar updates by itself."));
            t.Controls.Add(Field("Category shown on the bar"));
            t.Controls.Add(category);
            t.Controls.Add(Field("Direction"));
            t.Controls.Add(direction);
            t.Controls.Add(buttonInfo);
            t.Controls.Add(Heading("Speed (full GoHelper window)"));
            t.Controls.Add(keepWarm);
            t.Controls.Add(Hint("Opens instantly, but keeps the Edge engine running in the background (about 100 MB more memory). Off: nothing runs between opens, but each open starts the engine again."));
            t.Controls.Add(Heading("4. Bar position"));
            t.Controls.Add(posState);
            t.Controls.Add(Row(calibrate, reset));
            t.Controls.Add(Hint("Calibrate: click it, then click the app. The bar gets a red dashed border. Drag it into place and let go. It stays anchored to the nearest window corner and grows away from it."));
            t.Controls.Add(status);
            Controls.Add(t);
            AcceptButton = save;

            var c = app.Config;
            title.Text = c.MatchTitle; process.Text = c.MatchProcess; shortcut.Text = c.Shortcut;
            keepWarm.Checked = c.KeepWarm;
            direction.Items.AddRange(new object[] { "Horizontal", "Vertical" });
            RefreshButtons();
            category.SelectedIndexChanged += (s, e) => SaveBarOptions();
            direction.SelectedIndexChanged += (s, e) => SaveBarOptions();
            keepWarm.CheckedChanged += (s, e) =>
            {
                app.SetKeepWarm(keepWarm.Checked);
                Status(keepWarm.Checked ? "GoHelper will stay loaded." : "GoHelper will be unloaded after each use.", true);
            };
            RefreshState();

            save.Click += (s, e) =>
            {
                bool ok = app.SaveSettings(title.Text.Trim(), process.Text.Trim(), shortcut.Text.Trim());
                Status(ok ? "Saved." : "Saved, but that shortcut could not be registered (invalid, or already used by another program).", ok);
            };
            detect.Click += (s, e) =>
            {
                detect.Enabled = false;
                Status("Click the app you want to follow now…", true);
                detectTimer.Start();
            };
            detectTimer.Tick += (s, e) =>
            {
                detectTimer.Stop();
                detect.Enabled = true;
                var w = app.DetectForeground();
                if (w == null) { Status("Nothing detected. Try again and click the other app within 3 seconds.", false); return; }
                title.Text = w.Title;
                process.Text = Matcher.FileName(w.Exe);
                Status("Detected. Trim the title to the part that never changes, then Save.", true);
            };
            calibrate.Click += (s, e) => { app.SetCalibrating(true); Status("Now click the app and drag the bar into place.", true); };
            reset.Click += (s, e) => { app.ResetPosition(); Status("Position reset.", true); };
        }

        const string AllLabel = "(all categories)";

        // Fill the category list from GoHelper's buttons (also called when they change).
        public void RefreshButtons()
        {
            if (IsDisposed) return;
            loadingButtons = true;
            var want = app.Config.BarCategory;
            category.Items.Clear();
            foreach (var c in app.MenuCategories)
                category.Items.Add(c == ButtonSource.DefaultCategory ? c + " (default)" : c);
            category.Items.Add(AllLabel);
            category.SelectedItem = want == ButtonSource.AllCategories ? AllLabel
                : want == ButtonSource.DefaultCategory ? want + " (default)" : want;
            direction.SelectedIndex = app.Config.BarVertical ? 1 : 0;
            loadingButtons = false;
            int n = app.ButtonCount(want);
            buttonInfo.Text = n == 0
                ? (app.ButtonCount(ButtonSource.AllCategories) == 0
                    ? "No buttons found yet. Create some in GoHelper's settings (tray menu → GoHelper settings), or import your export from Edge."
                    : "No buttons in this category. Pick another category above.")
                : n > ButtonSource.Max ? $"{n} buttons match; the bar shows the first {ButtonSource.Max}. Pick a category to choose which ones."
                : $"{n} button{(n == 1 ? "" : "s")} on the bar.";
        }

        void SaveBarOptions()
        {
            if (loadingButtons) return;
            var sel = category.SelectedItem as string ?? "";
            if (sel == AllLabel) sel = ButtonSource.AllCategories;
            else if (sel.EndsWith(" (default)")) sel = sel.Substring(0, sel.Length - " (default)".Length);
            app.SetBarOptions(sel, direction.SelectedIndex == 1);
        }

        public void RefreshState()
        {
            if (IsDisposed) return;
            posState.Text = app.Calibrating ? "Calibrating: click the app, then drag the bar."
                : app.Config.IsCalibrated ? "Calibrated." : "Not calibrated yet (the bar sits near the top-right of the window).";
            calibrate.Enabled = !app.Calibrating;
        }

        void Status(string text, bool ok)
        {
            status.Text = text;
            status.ForeColor = ok ? Color.FromArgb(21, 128, 61) : Color.FromArgb(185, 28, 28);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            detectTimer.Dispose();
            base.OnFormClosed(e);
        }
    }
}
