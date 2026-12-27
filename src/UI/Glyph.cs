using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace VectoNotch
{
    /// <summary>
    /// Vecto's own two-tone icons on a 24 unit grid: rounded strokes over a soft fill.
    /// Drawn as vectors, so they are sharp at every size and need no icon font.
    /// </summary>
    internal sealed class Glyph : FrameworkElement
    {
        sealed class Def { public Geometry Line, Tone, Fill; }

        static readonly Dictionary<string, Def> All = new Dictionary<string, Def>();
        string name;
        Brush brush;

        public Glyph(string name, double size, Brush brush)
        {
            this.name = name;
            this.brush = brush;
            Width = Height = Math.Round(size * 1.22);       // the drawing keeps a margin inside its box
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Center;
        }

        public string Text { get { return name; } set { if (name != value) { name = value; InvalidateVisual(); } } }
        public Brush Foreground { get { return brush; } set { if (brush != value) { brush = value; InvalidateVisual(); } } }
        protected override void OnRender(DrawingContext dc) { Draw(dc, name, new Rect(0, 0, Width, Height), brush); }

        public static void Draw(DrawingContext dc, string name, Rect r, Brush brush)
        {
            Def d;
            if (!All.TryGetValue(name, out d)) return;
            double k = r.Width / 24;
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, r.X, r.Y));
            if (d.Tone != null) { dc.PushOpacity(0.3); dc.DrawGeometry(brush, null, d.Tone); dc.Pop(); }
            if (d.Fill != null) dc.DrawGeometry(brush, null, d.Fill);
            if (d.Line != null)
            {
                double w = r.Width < 15 ? 2.3 : 1.9;        // a little heavier when tiny
                dc.DrawGeometry(null, new Pen(brush, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, d.Line);
            }
            dc.Pop();
        }

        static string O(double x, double y, double r)
        {
            return string.Format(CultureInfo.InvariantCulture, "M{0} {1} A{2} {2} 0 1 0 {3} {1} A{2} {2} 0 1 0 {0} {1} Z ", x - r, y, r, x + r);
        }

        static string R(double x, double y, double w, double h, double r)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "M{0} {1} H{2} A{8} {8} 0 0 1 {3} {4} V{5} A{8} {8} 0 0 1 {2} {6} H{0} A{8} {8} 0 0 1 {7} {5} V{4} A{8} {8} 0 0 1 {0} {1} Z ",
                x + r, y, x + w - r, x + w, y + r, y + h - r, y + h, x, r);
        }

        static string Gear()
        {
            var s = new StringBuilder();
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                foreach (var p in new[] { new[] { -0.27, 6.6 }, new[] { -0.17, 9 }, new[] { 0.17, 9 }, new[] { 0.27, 6.6 } })
                    s.AppendFormat(CultureInfo.InvariantCulture, "{0}{1:0.00} {2:0.00} ", s.Length == 0 ? "M" : "L", 12 + Math.Sin(a + p[0]) * p[1], 12 - Math.Cos(a + p[0]) * p[1]);
            }
            return s + "Z ";
        }

        static void Add(string name, string line, string tone, string fill)
        {
            All[name] = new Def { Line = Parse(line), Tone = Parse(tone), Fill = Parse(fill) };
        }

        static Geometry Parse(string s)
        {
            if (s == null) return null;
            var g = Geometry.Parse(s);
            g.Freeze();
            return g;
        }

        static Glyph()
        {
            const string house = "M5.5 9.5 L12 4 L18.5 9.5 V18 A2.5 2.5 0 0 1 16 20.5 H8 A2.5 2.5 0 0 1 5.5 18 Z";
            const string speaker = "M4 9.8 H6.8 L11 6 V18 L6.8 14.2 H4 Z ";
            const string trayBox = "M4 13.5 L6.2 6.6 A2.5 2.5 0 0 1 8.6 4.8 H15.4 A2.5 2.5 0 0 1 17.8 6.6 L20 13.5 V16.5 A3 3 0 0 1 17 19.5 H7 A3 3 0 0 1 4 16.5 Z";
            const string cup = "M5 9 H16 V14.5 A4.5 4.5 0 0 1 11.5 19 H9.5 A4.5 4.5 0 0 1 5 14.5 Z ";
            const string moon = "M19.5 14.2 A8 8 0 1 1 9.8 4.5 A6.3 6.3 0 0 0 19.5 14.2 Z";
            const string pin = "M9 4 H15 L14.4 10 L17.5 13.5 H6.5 L9.6 10 Z ";
            const string pencil = "M4.5 19.5 L5.4 15.4 L15.6 5.2 A2 2 0 0 1 18.4 5.2 L18.8 5.6 A2 2 0 0 1 18.8 8.4 L8.6 18.6 Z ";
            const string folder = "M3.5 7 A2.5 2.5 0 0 1 6 4.5 H9 L11.5 7.2 H18 A2.5 2.5 0 0 1 20.5 9.7 V16.5 A2.5 2.5 0 0 1 18 19 H6 A2.5 2.5 0 0 1 3.5 16.5 Z";
            const string bin = "M6.5 7 L7.3 18 A2.5 2.5 0 0 0 9.8 20.3 H14.2 A2.5 2.5 0 0 0 16.7 18 L17.5 7";

            Add("home", "M3.5 11 L10.7 4.6 A2 2 0 0 1 13.3 4.6 L20.5 11 M5.5 9.5 V18 A2.5 2.5 0 0 0 8 20.5 H16 A2.5 2.5 0 0 0 18.5 18 V9.5 M10 20.5 V16 A2 2 0 0 1 14 16 V20.5", house, null);
            Add("tasks", "M10.5 6.5 H20 M10.5 12 H20 M10.5 17.5 H20", null, O(5.2, 6.5, 1.7) + O(5.2, 12, 1.7) + O(5.2, 17.5, 1.7));
            Add("chart", R(3.5, 3.5, 17, 17, 5) + "M7 12.8 H9 L10.9 8.5 L13.4 15.6 L15 12.8 H17", R(3.5, 3.5, 17, 17, 5), null);
            Add("control", R(3.5, 4.2, 17, 6.8, 3.4) + R(3.5, 13, 17, 6.8, 3.4), R(3.5, 4.2, 17, 6.8, 3.4), O(16.8, 7.6, 1.6) + O(7.2, 16.4, 1.6));
            Add("calendar", R(4, 5, 16, 15, 3.8) + "M4 10 H20 M8.5 3 V6.5 M15.5 3 V6.5", R(4, 5, 16, 15, 3.8), O(8.6, 14, 1.1) + O(12, 14, 1.1) + O(15.4, 14, 1.1));
            Add("clipboard", R(5, 4.6, 14, 16, 3.5) + "M9 11.5 H15 M9 15.5 H13", R(5, 4.6, 14, 16, 3.5), R(8.5, 2.8, 7, 3.8, 1.6));
            Add("tray", trayBox + " M4 13.5 H8.2 L9.4 15.7 H14.6 L15.8 13.5 H20", "M4 13.5 H8.2 L9.4 15.7 H14.6 L15.8 13.5 H20 V16.5 A3 3 0 0 1 17 19.5 H7 A3 3 0 0 1 4 16.5 Z", null);
            Add("timer", O(12, 13.3, 7.4) + "M12 9.4 V13.3 L14.4 14.9 M9.6 2.8 H14.4", O(12, 13.3, 7.4), null);
            Add("note", pencil + "M13.8 7 L17 10.2", pencil, null);
            Add("gear", Gear() + O(12, 12, 2.7), Gear(), null);
            Add("pin", pin + "M12 13.5 V20.5", pin, null);
            Add("pinned", pin + "M12 13.5 V20.5", null, pin);
            Add("music", "M10 17.3 V6.6 L20 4.6 V15.3", null, O(7, 17.3, 3) + O(17, 15.3, 3));
            Add("vol0", speaker + "M15.5 9.8 L20 14.2 M20 9.8 L15.5 14.2", speaker, null);
            Add("vol1", speaker + "M14.6 9.6 A3.4 3.4 0 0 1 14.6 14.4", speaker, null);
            Add("vol2", speaker + "M14.6 9.6 A3.4 3.4 0 0 1 14.6 14.4", speaker, null);
            Add("vol3", speaker + "M14.6 9.6 A3.4 3.4 0 0 1 14.6 14.4 M17.2 7 A7 7 0 0 1 17.2 17", speaker, null);
            Add("prev", "M5.6 6.2 V17.8", null, "M18.5 6.3 V17.7 A1 1 0 0 1 17 18.5 L8.8 12.8 A1 1 0 0 1 8.8 11.2 L17 5.5 A1 1 0 0 1 18.5 6.3 Z");
            Add("next", "M18.4 6.2 V17.8", null, "M5.5 6.3 V17.7 A1 1 0 0 0 7 18.5 L15.2 12.8 A1 1 0 0 0 15.2 11.2 L7 5.5 A1 1 0 0 0 5.5 6.3 Z");
            Add("play", null, null, "M7 5.2 V18.8 A1.4 1.4 0 0 0 9.1 20 L19.6 13.2 A1.4 1.4 0 0 0 19.6 10.8 L9.1 4 A1.4 1.4 0 0 0 7 5.2 Z");
            Add("pause", null, null, R(5.8, 4.5, 4.4, 15, 1.7) + R(13.8, 4.5, 4.4, 15, 1.7));
            Add("shot", "M4 8.5 V7 A3 3 0 0 1 7 4 H8.5 M15.5 4 H17 A3 3 0 0 1 20 7 V8.5 M20 15.5 V17 A3 3 0 0 1 17 20 H15.5 M8.5 20 H7 A3 3 0 0 1 4 17 V15.5 " + O(12, 12, 3.6), O(12, 12, 3.6), null);
            Add("dropper", "M11.5 7 L17 12.5 M13.2 8.7 L5.6 16.3 A2 2 0 0 0 5 17.7 V19 H6.3 A2 2 0 0 0 7.7 18.4 L15.3 10.8", null, "M14 7.2 L16.3 4.9 A2 2 0 0 1 19.1 7.7 L16.8 10 Z");
            Add("cup", cup + "M16 10.5 H17.3 A2.4 2.4 0 0 1 17.3 15.3 H16 M8.5 3.5 V5.6 M12.5 3.5 V5.6", cup, null);
            Add("mic", R(9, 3, 6, 11, 3) + "M5.5 11.5 A6.5 6.5 0 0 0 18.5 11.5 M12 18 V21", R(9, 3, 6, 11, 3), null);
            Add("moon", moon, moon, null);
            Add("desktop", R(3.5, 4.5, 17, 11.5, 2.6) + "M12 16 V19.5 M8.5 19.5 H15.5", R(3.5, 4.5, 17, 11.5, 2.6), null);
            Add("lock", R(5, 10.5, 14, 9.7, 3) + "M8 10.5 V8 A4 4 0 0 1 16 8 V10.5", R(5, 10.5, 14, 9.7, 3), O(12, 15.3, 1.4));
            Add("search", O(11, 11, 6.3) + "M15.8 15.8 L20 20", null, null);
            Add("x", "M6.5 6.5 L17.5 17.5 M17.5 6.5 L6.5 17.5", null, null);
            Add("trash", "M4.5 7 H19.5 M9.3 7 V5.2 A1.2 1.2 0 0 1 10.5 4 H13.5 A1.2 1.2 0 0 1 14.7 5.2 V7 " + bin, bin + " Z", null);
            Add("link", "M10 14 A4 4 0 0 0 15.7 14 L18.3 11.4 A4 4 0 0 0 12.6 5.7 L11.6 6.7 M14 10 A4 4 0 0 0 8.3 10 L5.7 12.6 A4 4 0 0 0 11.4 18.3 L12.4 17.3", null, null);
            Add("text", "M5.5 7.5 V5 H18.5 V7.5 M12 5 V19 M9.5 19 H14.5", null, null);
            Add("folder", folder, folder, null);
            Add("plus", "M12 5.5 V18.5 M5.5 12 H18.5", null, null);
            Add("minus", "M5.5 12 H18.5", null, null);
            Add("up", "M6 15 L12 9 L18 15", null, null);
            Add("down", "M6 9 L12 15 L18 9", null, null);
            Add("left", "M15 6 L9 12 L15 18", null, null);
            Add("right", "M9 6 L15 12 L9 18", null, null);
            Add("check", "M5.5 12.5 L10 17 L18.5 7.5", null, null);
            Add("wifi", "M3 9.8 A13 13 0 0 1 21 9.8 M6.4 13.4 A8.2 8.2 0 0 1 17.6 13.4", null, O(12, 17.4, 1.9));
            Add("wifi2", "M6.4 13.4 A8.2 8.2 0 0 1 17.6 13.4", "M3 9.8 A13 13 0 0 1 21 9.8 L19.4 11.4 A10.8 10.8 0 0 0 4.6 11.4 Z", O(12, 17.4, 1.9));
            Add("wifi1", null, "M3 9.8 A13 13 0 0 1 21 9.8 L19.4 11.4 A10.8 10.8 0 0 0 4.6 11.4 Z M6.4 13.4 A8.2 8.2 0 0 1 17.6 13.4 L16 15 A5.9 5.9 0 0 0 8 15 Z", O(12, 17.4, 1.9));
            Add("headphones", "M4.5 15 V12.5 A7.5 7.5 0 0 1 19.5 12.5 V15 " + R(3.6, 13.4, 4.2, 6.6, 2) + R(16.2, 13.4, 4.2, 6.6, 2), R(3.6, 13.4, 4.2, 6.6, 2) + R(16.2, 13.4, 4.2, 6.6, 2), null);
            Add("speaker", R(6, 3.5, 12, 17, 3.2) + O(12, 14.4, 3.1), R(6, 3.5, 12, 17, 3.2), O(12, 7.6, 1.2));
            Add("phone", R(7, 3, 10, 18, 2.8) + "M10.8 18 H13.2", R(7, 3, 10, 18, 2.8), null);
            Add("watch", R(6.5, 7, 11, 10, 3) + "M9 7 L9.6 3.5 H14.4 L15 7 M9 17 L9.6 20.5 H14.4 L15 17", R(6.5, 7, 11, 10, 3), null);
            Add("mouse", R(7, 3.5, 10, 17, 5) + "M12 7.4 V10.4", R(7, 3.5, 10, 17, 5), null);
            Add("keyboard", R(3, 6.5, 18, 11, 2.8) + "M8.6 14.2 H15.4", R(3, 6.5, 18, 11, 2.8), O(7, 10.2, 1) + O(10.4, 10.2, 1) + O(13.8, 10.2, 1) + O(17.1, 10.2, 1));
            Add("gamepad", "M8 7.5 H16 A5 5 0 0 1 20.8 11.2 L21.2 15.4 A2.5 2.5 0 0 1 17 17.4 L15 15.5 H9 L7 17.4 A2.5 2.5 0 0 1 2.8 15.4 L3.2 11.2 A5 5 0 0 1 8 7.5 Z M8.2 9.8 V13 M6.6 11.4 H9.8", null, O(15.2, 12.4, 1) + O(17.2, 10.4, 1));
            Add("refresh", "M19.2 9.4 A7.8 7.8 0 1 0 19.8 12.6 M19.8 4.6 V9.6 H14.8", null, null);
            Add("eye", "M3 12 C6 7.4 9 5.8 12 5.8 C15 5.8 18 7.4 21 12 C18 16.6 15 18.2 12 18.2 C9 18.2 6 16.6 3 12 Z " + O(12, 12, 2.8), null, null);
            Add("bluetooth", "M7 7.5 L17 16.5 L12 21 V3 L17 7.5 L7 16.5", null, null);
            Add("sun", O(12, 12, 4) + "M12 3 V4.6 M12 19.4 V21 M3 12 H4.6 M19.4 12 H21 M5.6 5.6 L6.8 6.8 M17.2 17.2 L18.4 18.4 M18.4 5.6 L17.2 6.8 M6.8 17.2 L5.6 18.4", O(12, 12, 4), null);
            Add("power", "M12 3.5 V11.5 M7.2 6.2 A8 8 0 1 0 16.8 6.2", null, null);
            Add("mosque", "M5 20 V13 H19 V20 Z M6.2 13 A5.8 5.8 0 0 1 12 6.4 A5.8 5.8 0 0 1 17.8 13 M12 6.4 V3.4 M10 20 V17.6 A2 2 0 0 1 14 17.6 V20", "M5 20 V13 A7 7 0 0 1 12 6.4 A7 7 0 0 1 19 13 V20 Z", null);
            Add("drop", "M12 3.6 C15.6 8 18 11 18 14.2 A6 6 0 0 1 6 14.2 C6 11 8.4 8 12 3.6 Z", "M12 3.6 C15.6 8 18 11 18 14.2 A6 6 0 0 1 6 14.2 C6 11 8.4 8 12 3.6 Z", null);
            Add("cloud", "M7.2 18.6 A4.2 4.2 0 0 1 6.6 10.3 A5.8 5.8 0 0 1 17.6 9.1 A4.8 4.8 0 0 1 17.4 18.6 Z", "M7.2 18.6 A4.2 4.2 0 0 1 6.6 10.3 A5.8 5.8 0 0 1 17.6 9.1 A4.8 4.8 0 0 1 17.4 18.6 Z", null);
            Add("disc", O(12, 12, 8.4) + O(12, 12, 2.6) + "M6.8 12 A5.2 5.2 0 0 1 12 6.8", O(12, 12, 8.4), null);
            Add("widgets", R(4, 4, 7, 9, 2.4) + R(13.5, 4, 6.5, 5.5, 2.2) + R(13.5, 12.2, 6.5, 7.8, 2.2) + R(4, 15.6, 7, 4.4, 2), R(4, 4, 7, 9, 2.4) + R(13.5, 12.2, 6.5, 7.8, 2.2), null);
            Add("image", R(4, 4.5, 16, 15, 3.5) + "M4.6 16.5 L9 12 L12.6 15.6 L15 13.4 L19.4 17.4", R(4, 4.5, 16, 15, 3.5), O(15, 9, 1.5));
            Add("bolt", null, null, "M13.6 2.8 L5.4 13.2 A0.7 0.7 0 0 0 6 14.3 H10.6 L9.4 20.6 A0.6 0.6 0 0 0 10.5 21.1 L18.6 10.8 A0.7 0.7 0 0 0 18 9.7 H13.6 L14.7 3.4 A0.6 0.6 0 0 0 13.6 2.8 Z");
            Add("plug", "M9 3.6 V8 M15 3.6 V8 M6.5 8 H17.5 V11.5 A5.5 5.5 0 0 1 6.5 11.5 Z M12 17 V20.8", "M6.5 8 H17.5 V11.5 A5.5 5.5 0 0 1 6.5 11.5 Z", null);
            Add("battery", R(3, 7.5, 16, 9.5, 3) + "M21.4 11 V13.5", null, R(5.4, 9.9, 8, 4.7, 1.2));
            Add("download", "M12 4 V14.6 M7.4 10.4 L12 15 L16.6 10.4 M5 19.4 H19", null, null);
            Add("clock", O(12, 12, 8.4) + "M12 7.4 V12 L15 14", O(12, 12, 8.4), null);
            Add("start", null, null, R(4, 4, 7.2, 7.2, 1.8) + R(12.8, 4, 7.2, 7.2, 1.8) + R(4, 12.8, 7.2, 7.2, 1.8) + R(12.8, 12.8, 7.2, 7.2, 1.8));
        }
    }
}
