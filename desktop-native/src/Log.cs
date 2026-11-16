using System;
using System.IO;

namespace GoHelperOverlay
{
    // Errors go to %APPDATA%\GoHelper Overlay Native\error.log, which helps
    // when testing on a PC I can't see. Capped so it never grows large.
    internal static class Log
    {
        static string FilePath => Path.Combine(Config.Dir, "error.log");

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
