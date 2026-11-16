using System;
using GoHelperOverlay;

int pass = 0, fail = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name} {detail}");
    if (ok) pass++; else fail++;
}

var win = new Rect(100, 50, 1200, 800);   // right=1300, bottom=850
Rect Icon(int x, int y, int s = 32) => new Rect(x, y, s, s);

// Offsets round-trip at every corner, at 100% and 150%.
foreach (var scale in new[] { 1.0, 1.5 })
    foreach (var (x, y, corner) in new[] { (120, 60, "tl"), (1200, 60, "tr"), (120, 800, "bl"), (1250, 810, "br") })
    {
        var off = Geometry.OffsetFromIcon(win, Icon(x, y), scale);
        var p = Geometry.IconPosition(win, off, scale);
        Check($"round-trip {corner} @{scale * 100}%", off.Corner == corner && p.X == x && p.Y == y, $"{off.Corner} {off.Dx},{off.Dy} -> {p.X},{p.Y}");
    }

// Icon follows its corner when the window moves/resizes.
var o = Geometry.OffsetFromIcon(win, Icon(1200, 60), 1.0);
var moved = Geometry.IconPosition(new Rect(400, 300, 900, 600), o, 1.0);
Check("follows top-right corner", moved.X == 1200 && moved.Y == 310, $"{moved.X},{moved.Y}");

// Offsets are stored in DIP: calibrated at 100%, shown on a 150% monitor.
var o100 = Geometry.OffsetFromIcon(win, Icon(1200, 60), 1.0);          // dx -100, dy 10
var at150 = Geometry.IconPosition(new Rect(0, 0, 1800, 1200), o100, 1.5);
Check("DIP offset scales to 150%", at150.X == 1800 - 150 && at150.Y == 15, $"{at150.X},{at150.Y}");
Check("icon size scales", Geometry.IconSize(1.0) == 32 && Geometry.IconSize(1.5) == 48 && Geometry.IconSize(1.25) == 40);

// Negative coordinates (monitor left of the primary one).
var left = new Rect(-1920, 0, 1920, 1040);
var ol = Geometry.OffsetFromIcon(left, Icon(-1900, 10), 1.0);
Check("negative coords", ol.Corner == "tl" && ol.Dx == 20 && ol.Dy == 10);

Check("default offset valid", Geometry.IsValid(Geometry.DefaultOffset()));
Check("invalid offsets rejected", !Geometry.IsValid(null) && !Geometry.IsValid(new Offset("xx", 0, 0)) && !Geometry.IsValid(new Offset("tl", double.NaN, 0)));

// Popup placement.
var area = new Rect(0, 0, 1920, 1040);
var pp = Geometry.PopupPosition(Icon(100, 100), 416, 500, area);
Check("popup below icon", pp.X == 100 && pp.Y == 136, $"{pp.X},{pp.Y}");
pp = Geometry.PopupPosition(Icon(100, 900), 416, 500, area);
Check("popup flips above near bottom", pp.Y == 900 - 500 - 4, $"{pp.X},{pp.Y}");
pp = Geometry.PopupPosition(Icon(1800, 100), 416, 500, area);
Check("popup flips left near right edge", pp.X == 1800 + 32 - 416, $"{pp.X},{pp.Y}");
pp = Geometry.PopupPosition(Icon(1900, 100), 416, 500, area);   // icon itself half off-screen
Check("popup clamped at right edge", pp.X == 1920 - 416, $"{pp.X},{pp.Y}");
pp = Geometry.PopupPosition(Icon(10, 300), 416, 580, new Rect(0, 0, 800, 600));
Check("popup clamped to work area", pp.Y >= 0 && pp.Y + 580 <= 600, $"{pp.X},{pp.Y}");

// Matching.
const string title = "Customer File - Corp Suite", exe = @"C:\Program Files\Corp\CorpSuite.exe";
Check("match title (case-insensitive)", Matcher.Matches(title, exe, "corp suite", ""));
Check("match exe name", Matcher.Matches(title, exe, "", "corpsuite.exe"));
Check("match exe given as full path", Matcher.Matches(title, exe, "Corp", @"D:\x\CorpSuite.exe"));
Check("both must match", !Matcher.Matches(title, exe, "Corp", "other.exe"));
Check("empty settings match nothing", !Matcher.Matches(title, exe, "", "") && !Matcher.Matches(title, exe, "  ", " "));

// Hotkeys.
bool Hk(string s, uint mods, uint vk) => Hotkey.TryParse(s, out var m, out var v) && m == mods && v == vk;
Check("Control+Alt+G", Hk("Control+Alt+G", Hotkey.MOD_CONTROL | Hotkey.MOD_ALT, 'G'));
Check("ctrl+shift+space", Hk("ctrl+shift+space", Hotkey.MOD_CONTROL | Hotkey.MOD_SHIFT, 0x20));
Check("Alt+F12", Hk("Alt+F12", Hotkey.MOD_ALT, 0x7B));
Check("Win+1", Hk("Win+1", Hotkey.MOD_WIN, '1'));
Check("rejects no modifier", !Hotkey.TryParse("G", out _, out _));
Check("rejects two keys", !Hotkey.TryParse("Control+G+H", out _, out _));
Check("rejects unknown key", !Hotkey.TryParse("Control+Banana", out _, out _));
Check("rejects empty part", !Hotkey.TryParse("Control++G", out _, out _));

Console.WriteLine($"\n{pass}/{pass + fail} passed");
return fail == 0 ? 0 : 1;
