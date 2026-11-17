using System;
using System.IO;

namespace GoHelperOverlay
{
    // Errors go to %APPDATA%\GoHelper Overlay Native\error.log, which helps
    // when testing on a PC I can't see. Capped so it never grows large.
    internal static class Log
    {
        static string FilePath => Path.Combine(Config.Dir, "error.log");
        static string TimingPath => Path.Combine(Config.Dir, "timing.log");

        // One line per GoHelper open; see OpenTiming.
        public static void Timing(string line)
        {
            try
            {
                Directory.CreateDirectory(Config.Dir);
                var fi = new FileInfo(TimingPath);
                if (fi.Exists && fi.Length > 256 * 1024) fi.Delete();
                File.AppendAllText(TimingPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\r\n");
            }
            catch { }
        }

        public static void Error(string where, Exception e)
        {
            try
            {
                Directory.CreateDirectory(Config.Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 256 * 1024) fi.Delete();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{where}] {e}\r\n\r\n");
            }
            catch { /* logging must never crash the app */ }
        }
    }
}
