using System;
using System.Collections.Generic;
using System.Linq;
using GoHelperOverlay;

// Optional: dotnet run -- <storage.json> prints the buttons the bar would show.
if (args.Length > 0)
{
    foreach (var b in ButtonSource.All(System.IO.File.ReadAllText(args[0])))
        Console.WriteLine($"button: [{b.Category}] {b.Name} ({(b.Color == "" ? "default colour" : b.Color)}) -> {System.Text.Json.JsonSerializer.Serialize(b.Text)}");
    return 0;
}

int pass = 0, fail = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name} {detail}");
    if (ok) pass++; else fail++;
}

var win = new Rect(100, 50, 1200, 800);   // right=1300, bottom=850
Rect Icon(int x, int y, int s = 32) => new Rect(x, y, s, s);

// Bar anchoring: the bar's corner nearest the window corner is kept, at 100% and 150%.
foreach (var scale in new[] { 1.0, 1.5 })
    foreach (var (x, y, w, h, corner) in new[] { (120, 60, 300, 30, "tl"), (950, 60, 300, 30, "tr"), (120, 780, 300, 30, "bl"), (1150, 700, 100, 120, "br") })
    {
        var bar = new Rect(x, y, w, h);
        var off = Geometry.OffsetFromBar(win, bar, scale);
        var p = Geometry.BarPosition(win, off, scale, w, h);
        Check($"bar round-trip {corner} @{scale * 100}%", off.Corner == corner && p.X == x && p.Y == y, $"{off.Corner} {off.Dx},{off.Dy} -> {p.X},{p.Y}");
    }

// Anchored top-right: adding buttons grows the bar to the left, its right edge stays put.
var offTr = Geometry.OffsetFromBar(win, new Rect(950, 60, 300, 30), 1.0);    // right edge 1250
var wider = Geometry.BarPosition(win, offTr, 1.0, 500, 30);
Check("top-right bar grows leftwards", wider.X + 500 == 1250 && wider.Y == 60, $"{wider.X},{wider.Y}");
// Anchored bottom-left vertical bar grows upwards.
var offBl = Geometry.OffsetFromBar(win, new Rect(120, 700, 120, 100), 1.0);  // bottom edge 800
var taller = Geometry.BarPosition(win, offBl, 1.0, 120, 300);
Check("bottom-left bar grows upwards", taller.X == 120 && taller.Y + 300 == 800, $"{taller.X},{taller.Y}");
// Follows the window when it moves/resizes.
var movedBar = Geometry.BarPosition(new Rect(400, 300, 900, 600), offTr, 1.0, 300, 30);
Check("bar follows window corner", movedBar.X + 300 == 1250 && movedBar.Y == 310, $"{movedBar.X},{movedBar.Y}");
// DIP: calibrated at 100%, shown at 150%.
var at150 = Geometry.BarPosition(new Rect(0, 0, 1800, 1200), offTr, 1.5, 450, 45);   // dx -50, dy 10 DIP
Check("DIP offset scales to 150%", at150.X == 1800 - 75 - 450 && at150.Y == 15, $"{at150.X},{at150.Y}");
var def = Geometry.BarPosition(win, Geometry.DefaultOffset(), 1.0, 200, 26);
Check("default: top-right, left of caption buttons", def.X + 200 == 1300 - 150 && def.Y == 56, $"{def.X},{def.Y}");

// Negative coordinates (monitor left of the primary one).
var left = new Rect(-1920, 0, 1920, 1040);
var ol = Geometry.OffsetFromBar(left, new Rect(-1900, 10, 200, 26), 1.0);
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

// Buttons from storage.json.
const string store = @"{
  ""sync"": {
    ""Maarten"": { ""Name"": ""Maarten"", ""FirstName"": ""FirstName"" },
    ""copyOnExit"": true,
    ""selectedLanguage"": ""nl"",
    ""Greeting"": { ""Name"": ""Greeting"", ""Text"": ""Hello,\nhow can I help?"", ""customTag"": ""Custom buttons"", ""customColor"": ""teal"" },
    ""Bye"": { ""Name"": ""Bye"", ""Text"": ""Goodbye \u00e9\u20ac \""quoted\"""", ""customTag"": ""Custom buttons"" },
    ""imp1"": { ""Name"": ""imp1"", ""Text"": ""a"", ""customTag"": ""importedTag"" },
    ""noname"": { ""Text"": ""x"", ""customTag"": ""importedTag"", ""customColor"": """" },
    ""n"": 12.5e1, ""arr"": [1, ""two"", { ""x"": null }, []], ""empty"": {}
  },
  ""local"": {}
}";
var all = ButtonSource.All(store);
Check("reads only buttons, in storage order", string.Join(",", all.Select(b => b.Name)) == "Greeting,Bye,imp1,noname", string.Join(",", all.Select(b => b.Name)));
Check("text, colour, category", all[0].Text == "Hello,\nhow can I help?" && all[0].Color == "teal" && all[0].Category == "Custom buttons");
Check("escapes decoded", all[1].Text == "Goodbye \u00e9\u20ac \"quoted\"", all[1].Text);
Check("missing Name falls back to key", all[3].Name == "noname");
Check("categories in order", string.Join("|", ButtonSource.Categories(all)) == "Custom buttons|importedTag");
Check("select one category", ButtonSource.Select(all, "importedTag").Count == 2);
Check("select all categories", ButtonSource.Select(all, "").Count == 4);
var many = Enumerable.Range(1, 14).Select(n => new ButtonInfo { Name = "b" + n, Text = "t", Category = "c" }).ToList();
Check("at most 10 buttons", ButtonSource.Select(many, "").Count == 10 && ButtonSource.Select(many, "")[9].Name == "b10");
Check("count reports all matches", ButtonSource.Count(many, "c") == 14);
Check("empty/garbage storage gives no buttons", ButtonSource.All("").Count == 0 && ButtonSource.All("{not json").Count == 0 && ButtonSource.All("{}").Count == 0 && ButtonSource.All("[1,2]").Count == 0);
Check("clipboard uses CRLF", ButtonSource.ClipboardText("a\nb\r\nc\rd") == "a\r\nb\r\nc\r\nd");
Check("json numbers/arrays/null parse", MiniJson.Get(MiniJson.Get(MiniJson.Parse(store), "sync"), "n") is double d && d == 125);
bool Throws(string j) { try { MiniJson.Parse(j); return false; } catch (FormatException) { return true; } }
Check("invalid json rejected", Throws("{\"a\":}") && Throws("[1,]") && Throws("\"open") && Throws("{} x") && Throws("tru"));

// Which category the bar shows.
var mixed = ButtonSource.All(@"{""sync"":{
  ""i1"":{""Name"":""i1"",""Text"":""a"",""customTag"":""importedTag""},
  ""c1"":{""Name"":""c1"",""Text"":""b"",""customTag"":""Custom buttons""},
  ""o1"":{""Name"":""o1"",""Text"":""c"",""customTag"":""Other""},
  ""c2"":{""Name"":""c2"",""Text"":""d"",""customTag"":""Custom buttons""}}}");
Check("default category is Custom buttons", ButtonSource.Resolve(null) == "Custom buttons" && ButtonSource.Resolve("") == "Custom buttons");
Check("default shows only Custom buttons", string.Join(",", ButtonSource.Select(mixed, ButtonSource.Resolve(null)).Select(b => b.Name)) == "c1,c2");
Check("* shows all categories", ButtonSource.Select(mixed, ButtonSource.AllCategories).Count == 4 && ButtonSource.Count(mixed, "*") == 4);
Check("another category", string.Join(",", ButtonSource.Select(mixed, "importedTag").Select(b => b.Name)) == "i1");
Check("dropdown: default first, then GoHelper order", string.Join("|", ButtonSource.MenuCategories(mixed, "Custom buttons")) == "Custom buttons|importedTag|Other");
Check("dropdown: default listed even with no such buttons", ButtonSource.MenuCategories(new List<ButtonInfo>(), "Custom buttons").SequenceEqual(new[] { "Custom buttons" }));
Check("dropdown: keeps a chosen category that has no buttons now", ButtonSource.MenuCategories(mixed, "Gone").Last() == "Gone");
Check("dropdown: * is not a category", !ButtonSource.MenuCategories(mixed, "*").Contains("*"));

// Settings file: new installs and 0.3.0 configs get the default; choices persist.
Check("fresh config -> Custom buttons", new Config().BarCategory == "Custom buttons");
Check("0.3.0 config (barCategory \"\") -> Custom buttons", Config.Parse(@"{""barCategory"":"""",""barVertical"":true}").BarCategory == "Custom buttons");
var cfg = new Config { BarCategory = "importedTag" };
Check("chosen category survives save/load", Config.Parse(cfg.ToJson()).BarCategory == "importedTag", cfg.ToJson());
cfg.BarCategory = ButtonSource.AllCategories;
Check("all categories survives save/load", Config.Parse(cfg.ToJson()).BarCategory == "*");
Check("default isn't written to the file", !new Config().ToJson().Contains("barShow"), new Config().ToJson());

Console.WriteLine($"\n{pass}/{pass + fail} passed");
return fail == 0 ? 0 : 1;
