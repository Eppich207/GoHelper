// Event-driven window tracking. Windows tells us when the foreground window
// changes, when a window is minimised/restored, and when the followed window
// moves or is renamed, so nothing runs while nothing happens. A slow safety
// timer (1 s) catches anything the events miss.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;

namespace GoHelperOverlay
{
    internal sealed class Tracker : IDisposable
    {
        public sealed class WindowInfo
        {
            public IntPtr Hwnd;
            public uint Pid;
            public string Title;
            public string Exe;
        }

        // Raised on the UI thread whenever the icon may need to move/show/hide.
        public event Action Changed;

        readonly Native.WinEventProc proc;   // kept alive: the hook holds a pointer to it
        readonly List<IntPtr> globalHooks = new List<IntPtr>();
        IntPtr locationHook = IntPtr.Zero;
        uint locationPid;
        readonly Timer safety;
        readonly Dictionary<uint, string> exeCache = new Dictionary<uint, string>();
        readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;
        IntPtr watched = IntPtr.Zero;

        public Tracker()
        {
            proc = OnEvent;
            globalHooks.Add(Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT));
            globalHooks.Add(Native.SetWinEventHook(Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT));
            safety = new Timer { Interval = 1000 };
            safety.Tick += (s, e) => Changed?.Invoke();
            safety.Start();
        }

        public uint OwnPid => ownPid;

        public WindowInfo Foreground()
        {
            var h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero) return null;
            var pid = Native.ProcessId(h);
            return new WindowInfo { Hwnd = h, Pid = pid, Title = Native.WindowTitle(h), Exe = ExeFor(pid) };
        }

        string ExeFor(uint pid)
        {
            if (exeCache.TryGetValue(pid, out var exe)) return exe;
            if (exeCache.Count > 256) exeCache.Clear();
            return exeCache[pid] = Native.ProcessPath(pid);
        }

        // Follow move/resize/rename events of this window's process only
        // (filtered to the window itself in OnEvent), so the hook stays quiet.
        public void Watch(IntPtr hwnd)
        {
            watched = hwnd;
            uint pid = hwnd == IntPtr.Zero ? 0 : Native.ProcessId(hwnd);
            if (pid == locationPid && (pid == 0) == (locationHook == IntPtr.Zero)) return;
            if (locationHook != IntPtr.Zero) { Native.UnhookWinEvent(locationHook); locationHook = IntPtr.Zero; }
            locationPid = pid;
            if (pid != 0)
                locationHook = Native.SetWinEventHook(Native.EVENT_OBJECT_DESTROY, Native.EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, proc, pid, 0, Native.WINEVENT_OUTOFCONTEXT);
        }

        void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (evt >= Native.EVENT_OBJECT_DESTROY && evt <= Native.EVENT_OBJECT_NAMECHANGE)
            {
                // Only the followed window itself, not its controls or the cursor.
                if (hwnd != watched || idObject != Native.OBJID_WINDOW || idChild != 0) return;
                if (evt != Native.EVENT_OBJECT_LOCATIONCHANGE && evt != Native.EVENT_OBJECT_NAMECHANGE &&
                    evt != Native.EVENT_OBJECT_DESTROY && evt != Native.EVENT_OBJECT_SHOW && evt != Native.EVENT_OBJECT_HIDE) return;
            }
            Changed?.Invoke();
        }

        public void Dispose()
        {
            safety.Stop();
            safety.Dispose();
            foreach (var h in globalHooks) if (h != IntPtr.Zero) Native.UnhookWinEvent(h);
            globalHooks.Clear();
            if (locationHook != IntPtr.Zero) Native.UnhookWinEvent(locationHook);
            locationHook = IntPtr.Zero;
        }
    }
}
