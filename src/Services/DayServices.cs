using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace VectoNotch
{
    internal sealed class Place
    {
        public string Name, Region, Country;
        public double Lat, Lon;
    }

    internal struct Forecast { public DateTime Time; public double High, Low; public int Code; public bool Night; }

    /// <summary>Forecast for one city from open-meteo.com, which needs no key or account. Does nothing until a city is chosen.</summary>
    internal static class Weather
    {
        static readonly DispatcherTimer again = new DispatcherTimer(DispatcherPriority.Background);
        static int id, failed;

        public static bool Known;
        public static double Temp, Feels, Wind, Humidity;
        public static int Code;
        public static bool Night;
        public static readonly List<Forecast> Hours = new List<Forecast>(), Days = new List<Forecast>();
        public static event Action Changed;

        static Weather() { again.Tick += delegate { Refresh(); }; }

        public static string Degrees(double c) { return Math.Round(Settings.Fahrenheit ? c * 9 / 5 + 32 : c).ToString("0") + "\u00B0"; }

        public static async void Refresh()
        {
            again.Stop();
            if (Settings.City.Length == 0) { Known = false; Raise(); return; }
            int mine = ++id;
            var j = await Net.Get(string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:0.00}&longitude={1:0.00}&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day" +
                "&hourly=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min,weather_code&timezone=auto&forecast_days=6", Settings.Lat, Settings.Lon));
            if (mine != id) return;
            // Right after sign-in the network may need a moment, so the first tries follow each other quickly.
            failed = j == null ? failed + 1 : 0;
            again.Interval = j != null ? TimeSpan.FromMinutes(20) : failed <= 8 ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(3);
            again.Start();
            if (j == null) return;                  // offline: keep showing the last forecast
            try { Read(j); }
            catch (Exception ex) { Log.Write(ex); return; }
            Raise();
        }

        static DateTime When(string s) { return DateTime.Parse(s, CultureInfo.InvariantCulture); }

        internal static void Read(Json j)
        {
            var c = j["current"];
            Temp = c["temperature_2m"].Number; Feels = c["apparent_temperature"].Number;
            Wind = c["wind_speed_10m"].Number; Humidity = c["relative_humidity_2m"].Number;
            Code = (int)c["weather_code"].Number; Night = c["is_day"].Number == 0;
            var now = When(c["time"].Text);
            Hours.Clear();
            Days.Clear();
            var h = j["hourly"];
            for (int i = 0; i < h["time"].Count && Hours.Count < 24; i++)
            {
                var t = When(h["time"][i].Text);
                if (t > now) Hours.Add(new Forecast { Time = t, High = h["temperature_2m"][i].Number, Code = (int)h["weather_code"][i].Number, Night = h["is_day"][i].Number == 0 });
            }
            var d = j["daily"];
            for (int i = 0; i < d["time"].Count; i++)
                Days.Add(new Forecast { Time = When(d["time"][i].Text), High = d["temperature_2m_max"][i].Number, Low = d["temperature_2m_min"][i].Number, Code = (int)d["weather_code"][i].Number });
            Known = true;
        }

        internal static void Raise() { if (Changed != null) Changed(); }

        public static string Describe(int code)
        {
            if (code == 0) return "Clear";
            if (code == 1) return "Mostly clear";
            if (code == 2) return "Partly cloudy";
            if (code == 3) return "Cloudy";
            if (code <= 48) return "Fog";
            if (code <= 57) return "Drizzle";
            if (code <= 67) return "Rain";
            if (code <= 77) return "Snow";
            if (code <= 82) return "Showers";
            if (code <= 86) return "Snow showers";
            return "Thunderstorm";
        }

        public static async Task<List<Place>> Search(string name)
        {
            var list = new List<Place>();
            var j = await Net.Get("https://geocoding-api.open-meteo.com/v1/search?count=4&name=" + Uri.EscapeDataString(name));
            if (j == null) return null;
            for (int i = 0; i < j["results"].Count; i++)
            {
                var r = j["results"][i];
                list.Add(new Place { Name = r["name"].Text, Region = r["admin1"].Text, Country = r["country_code"].Text, Lat = r["latitude"].Number, Lon = r["longitude"].Number });
            }
            return list;
        }

        public static void Use(Place p)
        {
            Settings.City = p.Name; Settings.Country = p.Country; Settings.Lat = p.Lat; Settings.Lon = p.Lon;
            Known = false;
            Settings.Save();
            Prayer.Plan();
            Refresh();
        }
    }

    /// <summary>Prayer times worked out on this PC from the position of the sun. Nothing is downloaded.</summary>
    internal static class Prayer
    {
        public static readonly string[] Names = { "Fajr", "Sunrise", "Dhuhr", "Asr", "Maghrib", "Isha" };
        static readonly DispatcherTimer next = new DispatcherTimer();
        static DateTime due;
        /// <summary>Only set by tools: hours from UTC. The app uses the clock of the PC.</summary>
        internal static double? Zone;
        static string dueName;

        static Prayer() { next.Tick += delegate { Due(); }; }

        public static bool Ready { get { return Settings.City.Length > 0; } }

        /// <summary>Six local times for one day, in the order of Names.</summary>
        public static DateTime[] Of(DateTime day)
        {
            double fajr = 18, isha = 17, minutes = 0;           // Muslim World League
            switch (Settings.Country)
            {
                case "PK": case "IN": case "BD": case "AF": isha = 18; break;                       // Karachi
                case "US": case "CA": fajr = isha = 15; break;                                      // ISNA
                case "EG": case "SY": case "IQ": case "LB": case "SD": fajr = 19.5; isha = 17.5; break;     // Egypt
                case "ID": case "MY": case "SG": case "BN": fajr = 20; isha = 18; break;            // South-east Asia
                case "SA": case "AE": case "QA": case "KW": case "BH": case "OM": case "YE":        // Umm al-Qura
                    fajr = 18.5;
                    minutes = new UmAlQuraCalendar().GetMonth(day) == 9 ? 120 : 90;
                    break;
            }
            double zone = Zone ?? TimeZoneInfo.Local.GetUtcOffset(day.AddHours(12)).TotalHours;
            var h = Hours(day, Settings.Lat, Settings.Lon, zone, fajr, isha, minutes, Settings.HanafiAsr);
            var t = new DateTime[6];
            for (int i = 0; i < 6; i++) t[i] = day.AddMinutes(Math.Round(h[i] * 60));
            return t;
        }

        static double Rad(double d) { return d * Math.PI / 180; }
        static double Deg(double r) { return r * 180 / Math.PI; }
        static double Wrap(double x, double n) { x %= n; return x < 0 ? x + n : x; }

        internal static double[] Hours(DateTime day, double lat, double lon, double zone, double fajr, double isha, double minutes, bool hanafi)
        {
            double jd = day.ToOADate() + 2415018.5 - lon / 360;
            // Every time is refined once with the sun's position at that hour.
            double[] guess = { 5, 6, 12, 13, 18, 18 }, t = new double[6];
            for (int pass = 0; pass < 2; pass++)
            {
                t[0] = Sun(jd, guess[0], lat, fajr, -1);
                t[1] = Sun(jd, guess[1], lat, 0.833, -1);
                double dec, eq;
                Position(jd + guess[2] / 24, out dec, out eq);
                t[2] = Wrap(12 - eq, 24);
                Position(jd + guess[3] / 24, out dec, out eq);
                double shade = -Deg(Math.Atan(1 / ((hanafi ? 2 : 1) + Math.Tan(Rad(Math.Abs(lat - dec))))));
                t[3] = Sun(jd, guess[3], lat, shade, 1);
                t[4] = Sun(jd, guess[4], lat, 0.833, 1);
                t[5] = minutes > 0 ? t[4] + minutes / 60 : Sun(jd, guess[5], lat, isha, 1);
                if (pass == 0) for (int i = 0; i < 6; i++) if (!double.IsNaN(t[i])) guess[i] = t[i];
            }
            // Far north and south the sky never gets dark enough in summer, so a share of the night is used.
            if (double.IsNaN(t[1])) t[1] = t[2] - 6;
            if (double.IsNaN(t[4])) t[4] = t[2] + 6;
            double night = 24 - (t[4] - t[1]);
            if (double.IsNaN(t[0]) || t[1] - t[0] > fajr / 60 * night) t[0] = t[1] - fajr / 60 * night;
            if (minutes == 0 && (double.IsNaN(t[5]) || t[5] - t[4] > isha / 60 * night)) t[5] = t[4] + isha / 60 * night;
            for (int i = 0; i < 6; i++) t[i] += zone - lon / 15;
            t[2] += 1 / 60.0;                    // a minute past noon, once the sun has clearly turned
            return t;
        }

        static void Position(double jd, out double dec, out double eq)
        {
            double d = jd - 2451545, g = Wrap(357.529 + 0.98560028 * d, 360), q = Wrap(280.459 + 0.98564736 * d, 360);
            double l = Rad(Wrap(q + 1.915 * Math.Sin(Rad(g)) + 0.020 * Math.Sin(Rad(2 * g)), 360)), e = Rad(23.439 - 0.00000036 * d);
            eq = q / 15 - Wrap(Deg(Math.Atan2(Math.Cos(e) * Math.Sin(l), Math.Cos(l))) / 15, 24);
            dec = Deg(Math.Asin(Math.Sin(e) * Math.Sin(l)));
        }

        /// <summary>When the sun is this many degrees below the horizon, before (-1) or after (1) noon.</summary>
        static double Sun(double jd, double at, double lat, double angle, int side)
        {
            double dec, eq;
            Position(jd + at / 24, out dec, out eq);
            double c = (-Math.Sin(Rad(angle)) - Math.Sin(Rad(dec)) * Math.Sin(Rad(lat))) / (Math.Cos(Rad(dec)) * Math.Cos(Rad(lat)));
            return Wrap(12 - eq, 24) + side * Deg(Math.Acos(c)) / 15;
        }

        /// <summary>The coming prayer. Sunrise is shown in lists but is not a prayer.</summary>
        public static void Next(out string name, out DateTime time, out int index)
        {
            var now = DateTime.Now;
            for (int d = 0; d < 2; d++)
            {
                var t = Of(now.Date.AddDays(d));
                for (index = 0; index < 6; index++)
                    if (index != 1 && t[index] > now) { name = Names[index]; time = t[index]; return; }
            }
            name = Names[0]; time = now; index = 0;
        }

        public static string Left(DateTime t)
        {
            var s = t - DateTime.Now;
            int m = Math.Max(0, (int)Math.Ceiling(s.TotalMinutes));
            return m >= 60 ? m / 60 + " h " + m % 60 + " min" : m + " min";
        }

        /// <summary>Sets the reminder for the next prayer. Looks again at least every half hour, in case the PC slept or the clock changed.</summary>
        public static void Plan()
        {
            next.Stop();
            if (!Ready || !Settings.PrayerAlert) return;
            int i;
            Next(out dueName, out due, out i);
            next.Interval = TimeSpan.FromSeconds(Math.Max(0.5, Math.Min(1800, (due - DateTime.Now).TotalSeconds)));
            next.Start();
        }

        static void Due()
        {
            var late = DateTime.Now - due;
            if (late >= TimeSpan.Zero && late < TimeSpan.FromMinutes(5)) App.Window.Say("Time for " + dueName, 9);
            Plan();
        }
    }

    /// <summary>Water drunk today. Starts from zero every day.</summary>
    internal static class Water
    {
        static readonly string FilePath = Path.Combine(Settings.Folder, "water.txt");
        static DateTime day;
        static int total;
        public static event Action Changed;

        static Water()
        {
            try
            {
                var p = File.Exists(FilePath) ? File.ReadAllText(FilePath).Split(' ') : new string[0];
                if (p.Length == 2) { DateTime.TryParseExact(p[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day); int.TryParse(p[1], out total); }
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        public static int Today { get { if (day != DateTime.Today) { day = DateTime.Today; total = 0; } return total; } }
        public static double Part { get { return Math.Min(1, Today / (double)Settings.WaterGoal); } }
        public static string Litres(int ml) { return (ml / 1000.0).ToString(ml % 1000 == 0 ? "0" : ml % 100 == 0 ? "0.0" : "0.00") + " L"; }

        public static void Add(int ml)
        {
            bool before = Today >= Settings.WaterGoal;
            total = Math.Max(0, Math.Min(20000, Today + ml));
            try { Directory.CreateDirectory(Settings.Folder); File.WriteAllText(FilePath, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " " + total); }
            catch (Exception ex) { Log.Write(ex); }
            if (Changed != null) Changed();
            if (!before && total >= Settings.WaterGoal) App.Window.Say("Water goal reached", 3);
        }
    }

    internal sealed class Todo { public string Text; public bool Done; }

    /// <summary>The to-do list, saved as plain text beside the settings.</summary>
    internal static class Todos
    {
        static readonly string FilePath = Path.Combine(Settings.Folder, "todo.txt");
        public static readonly List<Todo> Items = new List<Todo>();
        public static event Action Changed;

        static Todos()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var l in File.ReadAllLines(FilePath))
                    if (l.Length > 4) Items.Add(new Todo { Done = l.StartsWith("[x]"), Text = l.Substring(4) });
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        public static int Open { get { int n = 0; foreach (var t in Items) if (!t.Done) n++; return n; } }
        /// <summary>Open tasks first.</summary>
        public static List<Todo> Sorted() { var l = Items.FindAll(t => !t.Done); l.AddRange(Items.FindAll(t => t.Done)); return l; }

        public static void Add(string text) { Items.Insert(0, new Todo { Text = text }); Save(); }
        public static void Toggle(Todo t) { t.Done = !t.Done; Save(); }
        public static void Remove(Todo t) { Items.Remove(t); Save(); }

        static void Save()
        {
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                File.WriteAllLines(FilePath, Items.ConvertAll(t => (t.Done ? "[x] " : "[ ] ") + t.Text));
            }
            catch (Exception ex) { Log.Write(ex); }
            if (Changed != null) Changed();
        }
    }

    /// <summary>
    /// Time-stamped lyrics from lrclib.net. Off until the user turns them on, because the title and
    /// artist of the song have to be sent there to find them.
    /// </summary>
    internal static class Lyrics
    {
        public sealed class Line { public double At; public string Text; }
        public static readonly List<Line> Lines = new List<Line>();
        public static bool Loading;
        public static event Action Changed;
        static string song = "";
        static int id;

        public static async void Follow()
        {
            var m = App.Media;
            var key = Settings.Lyrics && m.Active ? m.Title + "\n" + m.Artist : "";
            if (key == song) return;
            song = key;
            int mine = ++id;
            Lines.Clear();
            Loading = key.Length > 0;
            Raise();
            if (key.Length == 0) return;
            // Browsers put extra words in titles, such as "(Official Video)".
            string title = Regex.Replace(m.Title, @"\s*[\(\[][^\)\]]*(official|video|audio|lyric|visuali|remaster|hd|4k)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase).Trim();
            string artist = Regex.Replace(m.Artist, @"\s*(- Topic|VEVO)$", "", RegexOptions.IgnoreCase).Trim();
            int dash = title.IndexOf(" - ");
            if (dash > 0 && artist.Length > 0 && title.StartsWith(artist, StringComparison.OrdinalIgnoreCase)) title = title.Substring(dash + 3);
            double length = m.Duration.TotalSeconds;
            var j = await Net.Get("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(title) + "&artist_name=" + Uri.EscapeDataString(artist));
            if (mine != id) return;
            Loading = false;
            string best = null;
            double off = 8;                 // a different length means a different recording, so its times would be wrong
            for (int i = 0; j != null && i < j.Count; i++)
            {
                double d = length > 0 ? Math.Abs(j[i]["duration"].Number - length) : 0;
                if (j[i]["syncedLyrics"].Text.Length > 0 && d < off) { off = d; best = j[i]["syncedLyrics"].Text; }
            }
            if (best != null) Read(best);
            Raise();
        }

        internal static void Read(string lrc)
        {
            Lines.Clear();
            foreach (var l in lrc.Split('\n'))
            {
                var m = Regex.Match(l, @"^\[(\d+):(\d+(?:\.\d+)?)\]\s*(.*)$");
                if (m.Success) Lines.Add(new Line { At = int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), Text = m.Groups[3].Value.Trim() });
            }
        }

        /// <summary>Line being sung, or -1 before the first one.</summary>
        public static int Now()
        {
            double t = App.Media.Position.TotalSeconds + 0.15;
            int n = -1;
            while (n + 1 < Lines.Count && Lines[n + 1].At <= t) n++;
            return n;
        }

        static void Raise() { if (Changed != null) Changed(); }
    }
}
