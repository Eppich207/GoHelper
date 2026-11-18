using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace GoHelperOverlay
{
    // Overlay settings. Lives only on this PC:
    // %APPDATA%\GoHelper Overlay Native\config.json
    [DataContract]
    public sealed class Config
    {
        [DataMember(Name = "matchTitle")] public string MatchTitle = "";
        [DataMember(Name = "matchProcess")] public string MatchProcess = "";
        [DataMember(Name = "shortcut")] public string Shortcut = "Control+Alt+G";
        // Where the button bar sits, relative to a corner of the followed window.
        // (A different key than the old launcher icon used, so that old
        // position is simply ignored.)
        [DataMember(Name = "barOffset", EmitDefaultValue = false)] public OffsetData Offset;
        // Which GoHelper category to show on the bar ("" = all), and its direction.
        [DataMember(Name = "barCategory")] public string BarCategory = "";
        [DataMember(Name = "barVertical")] public bool BarVertical;
        // Keep GoHelper's WebView2 loaded between opens: instant opening, ~100 MB more memory.
        [DataMember(Name = "keepWarm")] public bool KeepWarm;

        [DataContract]
        public sealed class OffsetData
        {
            [DataMember(Name = "corner")] public string Corner;
            [DataMember(Name = "dx")] public double Dx;
            [DataMember(Name = "dy")] public double Dy;
        }

        public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GoHelper Overlay Native");
        static string FilePath => Path.Combine(Dir, "config.json");

        public bool HasMatch => !string.IsNullOrWhiteSpace(MatchTitle) || !string.IsNullOrWhiteSpace(MatchProcess);

        public Offset GetOffset()
        {
            var o = Offset == null ? null : new Offset(Offset.Corner, Offset.Dx, Offset.Dy);
            return Geometry.IsValid(o) ? o : Geometry.DefaultOffset();
        }

        public bool IsCalibrated => Offset != null && Geometry.IsValid(new Offset(Offset.Corner, Offset.Dx, Offset.Dy));

        public void SetOffset(Offset o) =>
            Offset = o == null ? null : new OffsetData { Corner = o.Corner, Dx = o.Dx, Dy = o.Dy };

        public static Config Load()
        {
            try
            {
                using (var fs = File.OpenRead(FilePath))
                {
                    var c = (Config)new DataContractJsonSerializer(typeof(Config)).ReadObject(fs);
                    c.MatchTitle = c.MatchTitle ?? "";
                    c.MatchProcess = c.MatchProcess ?? "";
                    c.Shortcut = c.Shortcut ?? "";
                    c.BarCategory = c.BarCategory ?? "";
                    return c;
                }
            }
            catch { return new Config(); }
        }

        public void Save()
        {
            using (var ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(Config)).WriteObject(ms, this);
                Files.WriteAtomic(FilePath, Encoding.UTF8.GetString(ms.ToArray()));
            }
        }
    }
}
