// The launcher icon: a tiny per-pixel-alpha (layered) window that is always
// on top and never takes focus, so clicking it doesn't pull focus away from
// the program it sits on. In calibration mode it gets a red dashed border
// and can be dragged.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace GoHelperOverlay
{
    internal sealed class IconWindow : Form
    {
        public event Action Clicked;
        public event Action<Rect> DragEnded;   // final bounds, physical px

        readonly Image image;
        int size = Geometry.IconDip;
        Point2 pos;
        bool hover, calibrating, dragging, moved, placed;
        Point dragStartCursor;
        Point2 dragStartPos;

        public IconWindow(Image image)
        {
            this.image = image;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "GoHelper launcher";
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
            // Moving to a monitor with other scaling: we size the icon ourselves,
            // so don't let WinForms resize it.
            if (m.Msg == Native.WM_DPICHANGED) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }

        public bool Dragging => dragging;
        public Rect Bounds2 => new Rect(pos.X, pos.Y, size, size);

        public bool Calibrating
        {
            get => calibrating;
            set { calibrating = value; Render(); }
        }

        public void Place(Point2 p, int sizePx)
        {
            if (placed && p.X == pos.X && p.Y == pos.Y && sizePx == size && Visible &&
                Bounds.Width == size && Bounds.Height == size) return;
            pos = p; size = Math.Max(16, sizePx); placed = true;
            Bounds = new Rectangle(pos.X, pos.Y, size, size);   // keep WinForms' idea of the bounds in sync
            Render();
            if (!Visible) Show();   // ShowWithoutActivation: doesn't steal focus
            Render();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        public void HideIcon()
        {
            if (Visible && !dragging) Hide();
        }

        void Render()
        {
            if (!IsHandleCreated || !placed) return;
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    float r = size * 0.2f;
                    var box = new RectangleF(0.5f, 0.5f, size - 1f, size - 1f);
                    using (var path = Rounded(box, r))
                    {
                        // Alpha 1 everywhere so the whole square is clickable
                        // (fully transparent pixels let clicks through).
                        var fill = calibrating ? Color.FromArgb(40, 229, 72, 77)
                                 : hover ? Color.FromArgb(46, 127, 127, 127)
                                 : Color.FromArgb(1, 0, 0, 0);
                        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                        if (calibrating)
                            using (var pen = new Pen(Color.FromArgb(255, 229, 72, 77), Math.Max(2f, size / 16f)) { DashStyle = DashStyle.Dash })
                                g.DrawPath(pen, path);
                    }
                    int pad = (int)Math.Round(size * 0.1);
                    if (image != null) g.DrawImage(image, new Rectangle(pad, pad, size - 2 * pad, size - 2 * pad));
                }
                Apply(bmp);
            }
        }

        static GraphicsPath Rounded(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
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
                var sz = new Native.SIZE(size, size);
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

        protected override void OnMouseEnter(EventArgs e) { hover = true; Render(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Render(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            dragging = calibrating;
            moved = false;
            dragStartCursor = Cursor.Position;   // absolute screen px: no feedback while the window moves
            dragStartPos = pos;
            if (dragging) Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            var c = Cursor.Position;
            int dx = c.X - dragStartCursor.X, dy = c.Y - dragStartCursor.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 0) moved = true;
            pos = new Point2(dragStartPos.X + dx, dragStartPos.Y + dy);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, pos.X, pos.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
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
            if (!calibrating && ClientRectangle.Contains(e.Location)) Clicked?.Invoke();
        }
    }
}
