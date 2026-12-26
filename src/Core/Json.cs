using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace VectoNotch
{
    /// <summary>A very small JSON reader. Objects become Json nodes, so a missing value is just empty instead of an exception.</summary>
    internal sealed class Json
    {
        readonly object v;
        Json(object v) { this.v = v; }

        public Json this[string key] { get { var d = v as Dictionary<string, Json>; Json j; return d != null && d.TryGetValue(key, out j) ? j : new Json(null); } }
        public Json this[int i] { get { var l = v as List<Json>; return l != null && i >= 0 && i < l.Count ? l[i] : new Json(null); } }
        public int Count { get { var l = v as List<Json>; return l == null ? 0 : l.Count; } }
        public string Text { get { return v as string ?? ""; } }
        public double Number { get { return v is double ? (double)v : 0; } }
        public bool Known { get { return v != null; } }

        public static Json Parse(string s) { int i = 0; return Read(s, ref i, 0); }

        static void Gap(string s, ref int i) { while (i < s.Length && s[i] <= ' ') i++; }

        static Json Read(string s, ref int i, int depth)
        {
            if (depth > 40) throw new FormatException("JSON is nested too deeply");
            Gap(s, ref i);
            char c = s[i];
            if (c == '"') return new Json(Str(s, ref i));
            if (c == '{')
            {
                var d = new Dictionary<string, Json>();
                i++;
                while (true)
                {
                    Gap(s, ref i);
                    if (s[i] == '}') { i++; return new Json(d); }
                    if (s[i] == ',') { i++; continue; }
                    var k = Str(s, ref i);
                    Gap(s, ref i);
                    i++;                                    // the colon
                    d[k] = Read(s, ref i, depth + 1);
                }
            }
            if (c == '[')
            {
                var l = new List<Json>();
                i++;
                while (true)
                {
                    Gap(s, ref i);
                    if (s[i] == ']') { i++; return new Json(l); }
                    if (s[i] == ',') { i++; continue; }
                    l.Add(Read(s, ref i, depth + 1));
                }
            }
            int from = i;
            while (i < s.Length && ",]} \r\n\t".IndexOf(s[i]) < 0) i++;
            if (i == from) throw new FormatException("Unexpected character in JSON");
            var w = s.Substring(from, i - from);
            if (w == "null") return new Json(null);
            if (w == "true" || w == "false") return new Json(w == "true" ? 1.0 : 0.0);
            return new Json(double.Parse(w, NumberStyles.Float, CultureInfo.InvariantCulture));
        }

        static string Str(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("Expected a string in JSON");
            var b = new StringBuilder();
            for (i++; s[i] != '"'; i++)
            {
                if (s[i] != '\\') { b.Append(s[i]); continue; }
                switch (s[++i])
                {
                    case 'n': b.Append('\n'); break;
                    case 't': b.Append('\t'); break;
                    case 'r': b.Append('\r'); break;
                    case 'b': case 'f': break;
                    case 'u': b.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber)); i += 4; break;
                    default: b.Append(s[i]); break;
                }
            }
            i++;
            return b.ToString();
        }
    }

    /// <summary>Plain HTTPS downloads. Used only for the forecast, city search and lyrics, and only after the user turns those on.</summary>
    internal static class Net
    {
        /// <summary>Null when offline or not found.</summary>
        public static Task<Json> Get(string url)
        {
            return Task.Run(delegate
            {
                try
                {
                    var r = (HttpWebRequest)WebRequest.Create(url);
                    r.UserAgent = "VectoNotch/" + Program.Version;
                    r.Timeout = r.ReadWriteTimeout = 12000;
                    r.AutomaticDecompression = DecompressionMethods.GZip;       // .NET cannot read the "deflate" that open-meteo sends
                    using (var a = r.GetResponse())
                    using (var t = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return Json.Parse(t.ReadToEnd());
                }
                catch (WebException) { return null; }
                catch (Exception ex) { Log.Write(ex); return null; }
            });
        }
    }
}
