using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace VectoNotch
{
    /// <summary>Plain key=value settings in %APPDATA%\VectoNotch. No registry except the optional startup entry.</summary>
    internal static class Settings
    {
#if PREVIEW
        public static readonly string Folder = Path.Combine(Path.GetTempPath(), "VectoNotchPreview");      // never the real notes and to-dos
#else
        public static readonly string Folder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VectoNotch");
#endif

        static readonly string FilePath = Path.Combine(Folder, "settings.ini");
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "VectoNotch";

        public static bool OpenOnHover = true;
        public static bool HideInFullscreen = true;
        public static bool ShowVolumeHud = true;
        public static bool ScrollVolume = true;
        public static bool ClipboardHistory = true;
        public static bool Visualizer = true;
        public static bool Clock24 = false;
        /// <summary>Liquid glass panels. Off = solid black, which uses a little less CPU while open.</summary>
        public static bool Glass = true;
        /// <summary>Shrink to a sliver at the screen edge while a window is underneath.</summary>
        public static bool Tuck = true;
        public static bool Dock = false;
        public static bool DockMagnify = true;
        public static bool HideTaskbar = true;        // only while the dock is on
        public static bool MacIcons = true;
        public static string LightIcons = "";         // programs whose black icon should be on white
        public static bool LockLook = true;            // the glass clock before Windows locks
        public static int LockAfter = 0;               // minutes, 0 is never
        public static bool LockArt = false;            // changes the lock screen picture, so only on request
        public static string LockOriginal = "";
        /// <summary>Pinned dock entries: file paths or shell:AppsFolder ids. Null until the first import.</summary>
        public static string[] Pins;
        /// <summary>0 = clock and CPU, 1 = clock only, 2 = plain notch.</summary>
        public static int IdleContent = 0;
        public static int Accent = 0;
        public static int Monitor = 0;
        public static bool FirstRun = true;
        /// <summary>City for the forecast and prayer times. Empty until the user picks one.</summary>
        public static string City = "", Country = "";
        public static double Lat, Lon;
        public static bool Fahrenheit, HanafiAsr;
        public static bool PrayerAlert = true;
        public static int WaterGoal = 2000;
        /// <summary>Off by default: finding lyrics sends the song title to lrclib.net.</summary>
        public static bool Lyrics;
        /// <summary>Eyes that look out of the closed notch while nobody touches the PC.</summary>
        public static bool Eyes = true;
        /// <summary>Desktop widgets as "name@x,y;name@x,y" in screen pixels.</summary>
        public static string Widgets = "";
        public static string PhotoFolder = "";
        /// <summary>Second row of the dock.</summary>
        public static bool DockShelf = true;
        public static string DockModules = "clock,music,system,battery,weather";
        public static bool DockPreviews = true;

        public static event Action Changed;

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) map[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
                OpenOnHover = Bool(map, "OpenOnHover", OpenOnHover);
                HideInFullscreen = Bool(map, "HideInFullscreen", HideInFullscreen);
                ShowVolumeHud = Bool(map, "ShowVolumeHud", ShowVolumeHud);
                ScrollVolume = Bool(map, "ScrollVolume", ScrollVolume);
                ClipboardHistory = Bool(map, "ClipboardHistory", ClipboardHistory);
                Visualizer = Bool(map, "Visualizer", Visualizer);
                Clock24 = Bool(map, "Clock24", Clock24);
                Glass = Bool(map, "Glass", Glass);
                Tuck = Bool(map, "Tuck", Tuck);
                Dock = Bool(map, "Dock", Dock);
                DockMagnify = Bool(map, "DockMagnify", DockMagnify);
                HideTaskbar = Bool(map, "HideTaskbar", HideTaskbar);
                MacIcons = Bool(map, "MacIcons", MacIcons);
                LightIcons = Str(map, "LightIcons", LightIcons);
                LockArt = Bool(map, "LockArt", LockArt);
                LockLook = Bool(map, "LockLook", LockLook);
                LockAfter = Int(map, "LockAfter", LockAfter, 0, 60);
                LockOriginal = Str(map, "LockOriginal", LockOriginal);
                string pins;
                if (map.TryGetValue("Pins", out pins)) Pins = pins.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                IdleContent = Int(map, "IdleContent", IdleContent, 0, 2);
                Accent = Int(map, "Accent", Accent, 0, Theme.Accents.Length - 1);
                Monitor = Int(map, "Monitor", Monitor, 0, 15);
                Fahrenheit = Bool(map, "Fahrenheit", Fahrenheit);
                HanafiAsr = Bool(map, "HanafiAsr", HanafiAsr);
                PrayerAlert = Bool(map, "PrayerAlert", PrayerAlert);
                Lyrics = Bool(map, "Lyrics", Lyrics);
                Eyes = Bool(map, "Eyes", Eyes);
                DockShelf = Bool(map, "DockShelf", DockShelf);
                DockPreviews = Bool(map, "DockPreviews", DockPreviews);
                WaterGoal = Int(map, "WaterGoal", WaterGoal, 500, 6000);
                Widgets = Str(map, "Widgets", Widgets);
                PhotoFolder = Str(map, "PhotoFolder", PhotoFolder);
                DockModules = Str(map, "DockModules", DockModules);
                Country = Str(map, "Country", Country);
                if (double.TryParse(Str(map, "Lat", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out Lat)
                    && double.TryParse(Str(map, "Lon", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out Lon)) City = Str(map, "City", City);
                FirstRun = false;
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var lines = new List<string>
                {
                    "Glass=" + Glass, "Tuck=" + Tuck, "Dock=" + Dock, "DockMagnify=" + DockMagnify, "HideTaskbar=" + HideTaskbar, "MacIcons=" + MacIcons, "LightIcons=" + LightIcons, "LockArt=" + LockArt, "LockLook=" + LockLook, "LockAfter=" + LockAfter, "LockOriginal=" + LockOriginal,
                    "OpenOnHover=" + OpenOnHover, "HideInFullscreen=" + HideInFullscreen, "ShowVolumeHud=" + ShowVolumeHud,
                    "ScrollVolume=" + ScrollVolume, "ClipboardHistory=" + ClipboardHistory, "Visualizer=" + Visualizer,
                    "Clock24=" + Clock24, "IdleContent=" + IdleContent, "Accent=" + Accent, "Monitor=" + Monitor,
                    "Fahrenheit=" + Fahrenheit, "HanafiAsr=" + HanafiAsr, "PrayerAlert=" + PrayerAlert, "Lyrics=" + Lyrics, "Eyes=" + Eyes,
                    "DockShelf=" + DockShelf, "DockPreviews=" + DockPreviews, "WaterGoal=" + WaterGoal, "Widgets=" + Widgets,
                    "PhotoFolder=" + PhotoFolder, "DockModules=" + DockModules, "City=" + City, "Country=" + Country,
                    "Lat=" + Lat.ToString("0.0000", CultureInfo.InvariantCulture), "Lon=" + Lon.ToString("0.0000", CultureInfo.InvariantCulture)
                };
                if (Pins != null) lines.Add("Pins=" + string.Join("|", Pins));
                File.WriteAllLines(FilePath, lines);
            }
            catch (Exception ex) { Log.Write(ex); }
            if (Changed != null) Changed();
        }

        /// <summary>True only when the startup entry points at this copy of the app.</summary>
        public static bool RunAtStartup
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        var v = k == null ? null : k.GetValue(RunName) as string;
                        return v != null && v.IndexOf(Program.ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue(RunName, "\"" + Program.ExePath + "\"");
                        else k.DeleteValue(RunName, false);
                    }
                }
                catch (Exception ex) { Log.Write(ex); }
            }
        }

        static string Str(Dictionary<string, string> m, string k, string d) { string s; return m.TryGetValue(k, out s) ? s : d; }

        static bool Bool(Dictionary<string, string> m, string k, bool d)
        {
            string s; bool b;
            return m.TryGetValue(k, out s) && bool.TryParse(s, out b) ? b : d;
        }

        static int Int(Dictionary<string, string> m, string k, int d, int min, int max)
        {
            string s; int v;
            if (!m.TryGetValue(k, out s) || !int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return d;
            return v < min || v > max ? d : v;
        }
    }

    internal static class Log
    {
        public static void Write(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                var f = Path.Combine(Settings.Folder, "error.log");
                if (File.Exists(f) && new FileInfo(f).Length > 256 * 1024) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }
    }
}
