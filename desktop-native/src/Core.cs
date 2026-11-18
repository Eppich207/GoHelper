// Pure logic: geometry, window matching, hotkey parsing.
// No Windows or WinForms dependencies, so it is unit-tested on any OS
// (see tests/). All rects are in physical pixels; stored offsets are in
// DIP (96-dpi units) so they survive moving between scaled monitors.

using System;
using System.Collections.Generic;
using System.IO;

namespace GoHelperOverlay
{
    public struct Rect
    {
        public int X, Y, Width, Height;
        public Rect(int x, int y, int w, int h) { X = x; Y = y; Width = w; Height = h; }
        public int Right => X + Width;
        public int Bottom => Y + Height;
        public override string ToString() => $"{X},{Y} {Width}x{Height}";
    }

    public struct Point2 { public int X, Y; public Point2(int x, int y) { X = x; Y = y; } }

    public sealed class Offset
    {
        public string Corner = "tr";   // tl, tr, bl, br
        public double Dx, Dy;          // DIP from that corner to the icon's top-left
        public Offset() { }
        public Offset(string corner, double dx, double dy) { Corner = corner; Dx = dx; Dy = dy; }
    }

    public static class Geometry
    {
        public static readonly string[] Corners = { "tl", "tr", "bl", "br" };
        // Before calibration: the bar's top-right corner sits just inside the
        // window's top-right corner, left of the minimise/maximise/close buttons.
        public static Offset DefaultOffset() => new Offset("tr", -150, 6);

        public static bool IsValid(Offset o) =>
            o != null && Array.IndexOf(Corners, o.Corner) >= 0 &&
            !double.IsNaN(o.Dx) && !double.IsNaN(o.Dy) &&
            !double.IsInfinity(o.Dx) && !double.IsInfinity(o.Dy);

        public static Point2 CornerPoint(Rect r, string corner) => new Point2(
            corner == "tr" || corner == "br" ? r.Right : r.X,
            corner == "bl" || corner == "br" ? r.Bottom : r.Y);

        public static string NearestCorner(Rect target, Rect box)
        {
            double cx = box.X + box.Width / 2.0, cy = box.Y + box.Height / 2.0;
            string best = "tl"; double bestD = double.MaxValue;
            foreach (var c in Corners)
            {
                var p = CornerPoint(target, c);
                double d = (p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy);
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        // The bar is anchored by its own corner to the same corner of the
        // window (the one nearest to where it was dropped), so it grows away
        // from that corner when buttons are added. Offsets are stored in DIP.
        public static Offset OffsetFromBar(Rect target, Rect bar, double scale)
        {
            if (scale <= 0) scale = 1;
            var corner = NearestCorner(target, bar);
            var t = CornerPoint(target, corner);
            var b = CornerPoint(bar, corner);
            return new Offset(corner, Math.Round((b.X - t.X) / scale, 2), Math.Round((b.Y - t.Y) / scale, 2));
        }

        // Top-left of a w x h bar (physical px) for a stored offset.
        public static Point2 BarPosition(Rect target, Offset o, double scale, int w, int h)
        {
            if (scale <= 0) scale = 1;
            var t = CornerPoint(target, o.Corner);
            int ax = (int)Math.Round(t.X + o.Dx * scale), ay = (int)Math.Round(t.Y + o.Dy * scale);
            bool right = o.Corner == "tr" || o.Corner == "br", bottom = o.Corner == "bl" || o.Corner == "br";
            return new Point2(right ? ax - w : ax, bottom ? ay - h : ay);
        }

        static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(v, max));

        // Popup below the icon if it fits, else above; left-aligned, flipped
        // to right-aligned near the right edge; clamped to the work area.
        public static Point2 PopupPosition(Rect icon, int w, int h, Rect area)
        {
            const int gap = 4;
            int y = icon.Bottom + gap;
            if (y + h > area.Bottom) y = icon.Y - h - gap;
            int x = icon.X;
            if (x + w > area.Right) x = icon.Right - w;
            return new Point2(Clamp(x, area.X, area.Right - w), Clamp(y, area.Y, area.Bottom - h));
        }
    }

    public static class Matcher
    {
        public static string FileName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            int i = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
            return i >= 0 ? path.Substring(i + 1) : path;
        }

        // Every filled-in field must match; with nothing filled in, nothing matches.
        public static bool Matches(string title, string exePath, string wantTitle, string wantProcess)
        {
            var t = (wantTitle ?? "").Trim();
            var p = FileName((wantProcess ?? "").Trim());
            if (t.Length == 0 && p.Length == 0) return false;
            if (t.Length > 0 && (title ?? "").IndexOf(t, StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (p.Length > 0 && !string.Equals(FileName(exePath), p, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }

    public static class Hotkey
    {
        public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

        static readonly Dictionary<string, uint> Named = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
            ["Space"] = 0x20, ["Enter"] = 0x0D, ["Return"] = 0x0D, ["Tab"] = 0x09, ["Esc"] = 0x1B, ["Escape"] = 0x1B,
            ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["Home"] = 0x24, ["End"] = 0x23, ["PageUp"] = 0x21, ["PageDown"] = 0x22,
            ["Up"] = 0x26, ["Down"] = 0x28, ["Left"] = 0x25, ["Right"] = 0x27,
            ["Backspace"] = 0x08, ["Pause"] = 0x13,
            ["`"] = 0xC0, ["-"] = 0xBD, ["="] = 0xBB, ["["] = 0xDB, ["]"] = 0xDD, [";"] = 0xBA,
            ["'"] = 0xDE, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF, ["\\"] = 0xDC,
        };

        // "Control+Alt+G" -> (modifiers, virtual-key). Same format the Electron
        // version used. Requires at least one modifier and exactly one key.
        public static bool TryParse(string text, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            foreach (var raw in text.Split('+'))
            {
                var part = raw.Trim();
                if (part.Length == 0) return false;
                switch (part.ToLowerInvariant())
                {
                    case "control": case "ctrl": case "commandorcontrol": case "cmdorctrl": mods |= MOD_CONTROL; continue;
                    case "alt": mods |= MOD_ALT; continue;
                    case "shift": mods |= MOD_SHIFT; continue;
                    case "win": case "super": case "meta": mods |= MOD_WIN; continue;
                }
                if (vk != 0) return false;
                if (part.Length == 1 && char.IsLetterOrDigit(part[0]) && part[0] < 128) vk = char.ToUpperInvariant(part[0]);
                else if ((part[0] == 'F' || part[0] == 'f') && int.TryParse(part.Substring(1), out var n) && n >= 1 && n <= 24) vk = (uint)(0x70 + n - 1);
                else if (Named.TryGetValue(part, out var v)) vk = v;
                else return false;
            }
            return vk != 0 && mods != 0;
        }
    }

    public static class Files
    {
        // Write via a temp file so a crash never leaves half a file behind.
        public static void WriteAtomic(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new System.Text.UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
