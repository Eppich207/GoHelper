// The overlay bar: GoHelper's buttons in one row or column, always on top,
// drawn natively (no browser engine). Clicking a button copies its text to
// the clipboard without taking focus away from the app you're working in.
// In calibration mode the whole bar gets a red dashed border and can be
// dragged into place.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace GoHelperOverlay
{
    internal sealed class BarWindow : Form
    {
        public event Action<ButtonInfo> ButtonClicked;
        public event Action<Rect> DragEnded;   // final bounds, physical px

        // Sizes in DIP (scaled per monitor).
        const float BtnHeight = 26, PadX = 10, Gap = 4, MinW = 36, MaxW = 180, Radius = 3, FontPx = 12.5f, EdgeMargin = 3;

        List<ButtonInfo> buttons = new List<ButtonInfo>();
        readonly List<Rectangle> rects = new List<Rectangle>();
        bool vertical;
        double scale = 1, layoutScale = -1;
        int barW = 1, barH = 1;

        Point2 pos;
        bool placed, calibrating, dragging, moved;
        int hover = -1, flash = -1;
        string flashText;
        Point dragStartCursor;
        Point2 dragStartPos;
        readonly Timer flashTimer = new Timer { Interval = 900 };
        readonly ToolTip tip = new ToolTip { ShowAlways = true, UseAnimation = false, UseFading = false };

        public BarWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "GoHelper buttons";
            flashTimer.Tick += (s, e) => { flashTimer.Stop(); flash = -1; Render(); };
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            // We size the bar ourselves per monitor; don't let WinForms rescale it.
            if (m.Msg == Native.WM_DPICHANGED) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }

        public bool Dragging => dragging;
        public Rect Bounds2 => new Rect(pos.X, pos.Y, barW, barH);

        public bool Calibrating
        {
            get => calibrating;
            set { calibrating = value; Render(); }
        }

        public void SetButtons(List<ButtonInfo> list, bool vertical)
        {
            buttons = list ?? new List<ButtonInfo>();
            this.vertical = vertical;
            hover = flash = -1;
            layoutScale = -1;          // force re-layout
            LayoutButtons(scale);
            Render();
        }

        // Size of the bar at this scale (physical px), laying it out if needed.
        public Size SizeFor(double s)
        {
            LayoutButtons(s);
            return new Size(barW, barH);
        }

        static Font MakeFont(double s) => new Font("Segoe UI", (float)(FontPx * s), FontStyle.Bold, GraphicsUnit.Pixel);

        void LayoutButtons(double s)
        {
            if (s <= 0) s = 1;
            if (Math.Abs(s - layoutScale) < 0.001) return;
            scale = layoutScale = s;
            rects.Clear();
            int h = Px(BtnHeight), gap = Px(Gap), pad = Px(PadX), margin = Px(EdgeMargin);
            using (var font = MakeFont(s))
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                var widths = new List<int>();
                foreach (var b in buttons)
                {
                    var tw = g.MeasureString(b.Name, font, PointF.Empty, StringFormat.GenericTypographic).Width;
                    widths.Add(Math.Max(Px(MinW), Math.Min(Px(MaxW), (int)Math.Ceiling(tw) + 2 * pad)));
                }
                // A column uses one width for all buttons, so it reads as a list.
                int colW = widths.Count > 0 ? Max(widths) : Px(MinW);
                int x = margin, y = margin;
                for (int i = 0; i < buttons.Count; i++)
                {
                    int w = vertical ? colW : widths[i];
                    rects.Add(new Rectangle(x, y, w, h));
                    if (vertical) y += h + gap; else x += w + gap;
                }
                if (vertical) { barW = colW + 2 * margin; barH = Math.Max(y - gap, margin) + margin; }
                else { barW = Math.Max(x - gap, margin) + margin; barH = h + 2 * margin; }
                if (buttons.Count == 0) { barW = barH = 2 * margin + 1; }
            }
        }

        static int Max(List<int> v) { int m = 0; foreach (var x in v) m = Math.Max(m, x); return m; }
        int Px(float dip) => (int)Math.Round(dip * scale);

        public void Place(Point2 p, double s)
        {
            LayoutButtons(s);
            if (placed && p.X == pos.X && p.Y == pos.Y && Visible && Bounds.Width == barW && Bounds.Height == barH) return;
            pos = p; placed = true;
            Bounds = new Rectangle(pos.X, pos.Y, barW, barH);   // keep WinForms' idea of the bounds in sync
            Render();
            if (!Visible) Show();      // ShowWithoutActivation: doesn't steal focus
            Render();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        public void HideBar()
        {
            if (Visible && !dragging) { tip.Hide(this); Hide(); }
        }

        public void Flash(ButtonInfo b, string text)
        {
            flash = buttons.IndexOf(b);
            flashText = text;
            flashTimer.Stop();
            flashTimer.Start();
            Render();
        }

        // ------------------------------------------------------------ drawing

        static Color ParseColor(string css, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(css)) return fallback;
            try
            {
                var t = css.Trim();
                if (t.StartsWith("#")) return ColorTranslator.FromHtml(t);
                var c = Color.FromName(t.Replace(" ", ""));
                return c.IsKnownColor ? Color.FromArgb(255, c) : fallback;
            }
            catch { return fallback; }
        }

        static Color Lighten(Color c, double f) => Color.FromArgb(c.A,
            (int)(c.R + (255 - c.R) * f), (int)(c.G + (255 - c.G) * f), (int)(c.B + (255 - c.B) * f));

        static bool IsLight(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255 > 0.62;

        void Render()
        {
            if (!IsHandleCreated || !placed) return;
            using (var bmp = new Bitmap(Math.Max(1, barW), Math.Max(1, barH), PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var font = MakeFont(scale))
                using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    var whole = new RectangleF(0.5f, 0.5f, barW - 1f, barH - 1f);
                    if (calibrating)
                    {
                        using (var path = Rounded(whole, Px(5)))
                        using (var b = new SolidBrush(Color.FromArgb(50, 229, 72, 77)))
                        using (var pen = new Pen(Color.FromArgb(255, 229, 72, 77), Math.Max(2f, (float)(2 * scale))) { DashStyle = DashStyle.Dash })
                        {
                            g.FillPath(b, path);   // also makes the gaps grabbable while dragging
                            g.DrawPath(pen, path);
                        }
                    }

                    var normal = Color.MediumBlue;   // GoHelper's default button colour
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        var btn = buttons[i];
                        var r = rects[i];
                        var fill = btn.IsHint ? Color.FromArgb(255, 105, 105, 105) : ParseColor(btn.Color, normal);
                        if (i == flash) fill = Color.FromArgb(255, 21, 128, 61);
                        else if (i == hover && !calibrating) fill = Lighten(fill, 0.18);
                        using (var path = Rounded(new RectangleF(r.X, r.Y, r.Width, r.Height), Px(Radius)))
                        using (var b = new SolidBrush(fill))
                            g.FillPath(b, path);
                        var textColor = IsLight(fill) ? Color.Black : Color.FromArgb(249, 249, 249);
                        var label = i == flash ? flashText : btn.Name;
                        using (var tb = new SolidBrush(textColor))
                            g.DrawString(label, font, tb, new RectangleF(r.X + Px(4), r.Y, r.Width - Px(8), r.Height), fmt);
                    }
                }
                Apply(bmp);
            }
        }

        static GraphicsPath Rounded(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Max(1f, rad * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void Apply(Bitmap bmp)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(memDc, hBmp);
            try
            {
                var dst = new Native.POINT(pos.X, pos.Y);
                var sz = new Native.SIZE(bmp.Width, bmp.Height);
                var src = new Native.POINT(0, 0);
                var blend = new Native.BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = Native.AC_SRC_ALPHA };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref sz, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.SelectObject(memDc, old);
                Native.DeleteObject(hBmp);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // ------------------------------------------------------------ mouse

        int HitTest(Point p)
        {
            for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(p)) return i;
            return -1;
        }

        static string Preview(string text)
        {
            var t = (text ?? "").Trim();
            return t.Length > 300 ? t.Substring(0, 300) + "…" : t;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
            {
                var c = Cursor.Position;   // absolute screen px: no feedback while the window moves
                int dx = c.X - dragStartCursor.X, dy = c.Y - dragStartCursor.Y;
                if (dx != 0 || dy != 0) moved = true;
                pos = new Point2(dragStartPos.X + dx, dragStartPos.Y + dy);
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, pos.X, pos.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                return;
            }
            int h = calibrating ? -1 : HitTest(e.Location);
            if (h == hover) return;
            hover = h;
            Render();
            if (h >= 0 && !buttons[h].IsHint && buttons[h].Text.Length > 0)
                tip.Show(Preview(buttons[h].Text), this, rects[h].X, rects[h].Bottom + Px(4), 6000);
            else tip.Hide(this);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Render(); }
            tip.Hide(this);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !calibrating) return;
            dragging = true;
            moved = false;
            dragStartCursor = Cursor.Position;
            dragStartPos = pos;
            Capture = true;
            tip.Hide(this);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (dragging)
            {
                dragging = false;
                Capture = false;
                if (moved) DragEnded?.Invoke(Bounds2);
                return;
            }
            if (calibrating) return;
            int i = HitTest(e.Location);
            if (i >= 0) ButtonClicked?.Invoke(buttons[i]);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { flashTimer.Dispose(); tip.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
