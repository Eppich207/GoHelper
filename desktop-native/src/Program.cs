using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace GoHelperOverlay
{
    internal static class Program
    {
        static Icon appIcon, trayIcon;
        public static Icon AppIcon => appIcon ?? (appIcon = LoadIcon(SystemInformation.IconSize));
        public static Icon TrayIcon => trayIcon ?? (trayIcon = LoadIcon(SystemInformation.SmallIconSize));

        // The embedded multi-size app.ico, at the size Windows wants (16 px for
        // the tray, sharper than shrinking the 32 px one).
        static Icon LoadIcon(Size size)
        {
            try
            {
                using (var s = typeof(Program).Assembly.GetManifestResourceStream("GoHelperOverlay.app.ico"))
                    return new Icon(s, size);
            }
            catch { return SystemIcons.Application; }
        }

        [STAThread]
        static void Main()
        {
            Native.EnablePerMonitorDpi();
            using (var mutex = new Mutex(true, @"Local\GoHelperOverlayNative", out bool first))
            {
                if (!first)
                {
                    MessageBox.Show("GoHelper Overlay is already running. Look for its icon in the system tray.",
                                    "GoHelper Overlay", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Log.Error("ui thread", e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("unhandled", e.ExceptionObject as Exception);
                Application.Run(new OverlayApp());
            }
        }
    }
}
