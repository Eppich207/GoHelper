// Reads GoHelper's buttons from storage.json (written by the full GoHelper
// window via shim.js) and picks the ones shown on the overlay bar.
// Pure code with no Windows dependencies, so it's unit-tested on any OS.
//
// storage.json looks like:
//   { "sync": { "Greeting": { "Name": "Greeting", "Text": "Hello…", "customTag": "Custom buttons", "customColor": "teal" },
//               "Maarten":  { "Name": "Maarten", "FirstName": "FirstName" },      <- your name, not a button
//               "copyOnExit": true, ... } }

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GoHelperOverlay
{
    public sealed class ButtonInfo
    {
        public string Name = "", Text = "", Color = "", Category = "";
        public bool IsHint;   // the "No buttons yet" placeholder
    }

    public static class ButtonSource
    {
        public const int Max = 10;

        // GoHelper puts buttons you create yourself in this category, so the bar
        // shows it unless you pick another one in Overlay settings.
        public const string DefaultCategory = "Custom buttons";
        public const string AllCategories = "*";   // stored value for "(all categories)"

        // The stored setting -> the category to show (nothing stored yet = default).
        public static string Resolve(string stored) =>
            string.IsNullOrEmpty(stored) ? DefaultCategory : stored;

        static bool InCategory(ButtonInfo b, string category) =>
            string.IsNullOrEmpty(category) || category == AllCategories || b.Category == category;

        // Dropdown order: the default first, then the other categories as they
        // appear in GoHelper, then the current choice if it has no buttons right now.
        public static List<string> MenuCategories(IEnumerable<ButtonInfo> all, string current)
        {
            var list = new List<string> { DefaultCategory };
            foreach (var c in Categories(all)) if (!list.Contains(c)) list.Add(c);
            if (!string.IsNullOrEmpty(current) && current != AllCategories && !list.Contains(current)) list.Add(current);
            return list;
        }

        // Every button in storage order (the order they were created/imported).
        public static List<ButtonInfo> All(string json)
        {
            var result = new List<ButtonInfo>();
            if (string.IsNullOrWhiteSpace(json)) return result;
            object root;
            try { root = MiniJson.Parse(json); } catch (FormatException) { return result; }
            var area = MiniJson.Get(root, "sync") as List<KeyValuePair<string, object>>;
            if (area == null) return result;
            foreach (var kv in area)
            {
                if (!(kv.Value is List<KeyValuePair<string, object>> item)) continue;
                var text = MiniJson.Get(item, "Text") as string;
                var tag = MiniJson.Get(item, "customTag") as string;
                if (text == null || tag == null) continue;   // not a button (e.g. your name)
                var name = MiniJson.Get(item, "Name") as string;
                result.Add(new ButtonInfo
                {
                    Name = string.IsNullOrWhiteSpace(name) ? kv.Key : name,
                    Text = text,
                    Category = tag,
                    Color = MiniJson.Get(item, "customColor") as string ?? "",
                });
            }
            return result;
        }

        public static List<string> Categories(IEnumerable<ButtonInfo> all) =>
            all.Select(b => b.Category).Where(c => c.Length > 0).Distinct().ToList();

        // The buttons for the bar: one category (or all for "*"/""), at most Max.
        public static List<ButtonInfo> Select(IEnumerable<ButtonInfo> all, string category) =>
            all.Where(b => InCategory(b, category)).Take(Max).ToList();

        public static int Count(IEnumerable<ButtonInfo> all, string category) =>
            all.Count(b => InCategory(b, category));

        // What goes on the clipboard: Windows line endings, like copying from
        // the browser does.
        public static string ClipboardText(string text) =>
            (text ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
    }

    // Minimal JSON reader. Objects become ordered key/value lists (so button
    // order is kept), arrays List<object>, numbers double, plus string/bool/null.
    public static class MiniJson
    {
        public static object Parse(string s)
        {
            int i = 0;
            var v = Value(s, ref i);
            Ws(s, ref i);
            if (i != s.Length) throw new FormatException("Trailing characters at " + i);
            return v;
        }

        public static object Get(object obj, string key)
        {
            if (obj is List<KeyValuePair<string, object>> o)
                for (int k = o.Count - 1; k >= 0; k--)   // last one wins, like JSON.parse
                    if (o[k].Key == key) return o[k].Value;
            return null;
        }

        static void Ws(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        static FormatException Bad(int i) => new FormatException("Invalid JSON at " + i);

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw Bad(i);
            char c = s[i];
            if (c == '{') return Obj(s, ref i);
            if (c == '[') return Arr(s, ref i);
            if (c == '"') return Str(s, ref i);
            if (Lit(s, ref i, "true")) return true;
            if (Lit(s, ref i, "false")) return false;
            if (Lit(s, ref i, "null")) return null;
            return Num(s, ref i);
        }

        static bool Lit(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
            i += word.Length;
            return true;
        }

        static List<KeyValuePair<string, object>> Obj(string s, ref int i)
        {
            var o = new List<KeyValuePair<string, object>>();
            i++;
            Ws(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return o; }
            while (true)
            {
                Ws(s, ref i);
                if (i >= s.Length || s[i] != '"') throw Bad(i);
                var key = Str(s, ref i);
                Ws(s, ref i);
                if (i >= s.Length || s[i] != ':') throw Bad(i);
                i++;
                o.Add(new KeyValuePair<string, object>(key, Value(s, ref i)));
                Ws(s, ref i);
                if (i >= s.Length) throw Bad(i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return o; }
                throw Bad(i);
            }
        }

        static List<object> Arr(string s, ref int i)
        {
            var a = new List<object>();
            i++;
            Ws(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return a; }
            while (true)
            {
                a.Add(Value(s, ref i));
                Ws(s, ref i);
                if (i >= s.Length) throw Bad(i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return a; }
                throw Bad(i);
            }
        }

        static string Str(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;   // opening quote
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw Bad(i);
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw Bad(i);
                }
            }
            throw Bad(i);
        }

        static double Num(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start || !double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                throw Bad(start);
            return d;
        }
    }
}
