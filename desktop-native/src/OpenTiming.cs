using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace GoHelperOverlay
{
    // Records how long each step of opening GoHelper takes and writes one line
    // per open to timing.log, e.g.
    //   open (cold: start WebView2): engine 1830ms, view 2410ms, setup 2450ms,
    //   nav-start 2460ms, dom-ready 2900ms, size-report 2910ms, shown 2930ms | shown via size report
    // Times are milliseconds since the click/shortcut.
    internal sealed class OpenTiming
    {
        readonly Stopwatch sw = new Stopwatch();
        readonly List<string> marks = new List<string>();
        readonly HashSet<string> seen = new HashSet<string>();
        string kind;
        bool active;

        public void Begin(string what)
        {
            kind = what;
            marks.Clear();
            seen.Clear();
            active = true;
            sw.Restart();
        }

        public void Mark(string step)
        {
            if (!active || !seen.Add(step)) return;   // first occurrence of each step only
            marks.Add($"{step} {sw.ElapsedMilliseconds}ms");
        }

        public void End(string outcome)
        {
            if (!active) return;
            active = false;
            Log.Timing($"{kind}: {string.Join(", ", marks)} | {outcome}");
        }
    }
}
