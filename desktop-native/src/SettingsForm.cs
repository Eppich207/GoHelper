// Overlay settings: which window to follow, the shortcut, the icon position.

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
            t.Controls.Add(Heading("Speed"));
            t.Controls.Add(keepWarm);
            t.Controls.Add(Hint("Opens instantly, but keeps the Edge engine running in the background (about 100 MB more memory). Off: nothing runs between opens, but each open starts the engine again."));
            t.Controls.Add(Heading("3. Icon position"));
            t.Controls.Add(posState);
            t.Controls.Add(Row(calibrate, reset));
            t.Controls.Add(Hint("Calibrate: click it, then click the app. The icon gets a red dashed border. Drag it into place and let go."));
            t.Controls.Add(status);
            Controls.Add(t);
            AcceptButton = save;

            var c = app.Config;
            title.Text = c.MatchTitle; process.Text = c.MatchProcess; shortcut.Text = c.Shortcut;
            keepWarm.Checked = c.KeepWarm;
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
            calibrate.Click += (s, e) => { app.SetCalibrating(true); Status("Now click the app and drag the icon into place.", true); };
            reset.Click += (s, e) => { app.ResetPosition(); Status("Position reset.", true); };
        }

        public void RefreshState()
        {
            if (IsDisposed) return;
            posState.Text = app.Calibrating ? "Calibrating: click the app, then drag the icon."
                : app.Config.IsCalibrated ? "Calibrated." : "Not calibrated yet (using the default spot near the top-right).";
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
