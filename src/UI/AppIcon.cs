using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VectoNotch
{
    /// <summary>
    /// One program icon in the style of macOS: the 256 pixel original on a rounded plate with a soft shadow.
    /// It is drawn beforehand at every size the dock needs, so the screen never shows a stretched picture.
    /// </summary>
    internal sealed class AppIcon
    {
        const int Side = 256;
        readonly BitmapSource[] steps;      // small to large
        AppIcon(BitmapSource[] s) { steps = s; }
        /// <summary>True for a colourful symbol on black, which looks good on a black and on a white plate.</summary>
        public bool TwoLooks;

        /// <summary>The smallest prepared picture that is at least this many pixels wide.</summary>
        public BitmapSource For(double pixels)
        {
            foreach (var s in steps) if (s.PixelWidth >= pixels - 0.75) return s;
            return steps[steps.Length - 1];
        }

        /// <summary>Null when the program has no icon. Runs on any STA thread.</summary>
        public static AppIcon Load(string id, bool plate, bool light, params int[] sizes)
        {
            var src = ShellItems.Icon(id, Side) as BitmapSource;
            if (src == null) return null;
            var art = Study(src);
            if (art == null) return null;
            bool two = plate && art.Lifted != null;
            if (two && light) { art = art.Lifted; art.Plate = Sky.Down(0xFFFFFF, 0xE4E8EF); }
            return new AppIcon(Array.ConvertAll(sizes, n => Paint(art, plate, n))) { TwoLooks = two };
        }

        /// <summary>One of the dock's own buttons: a white symbol on a coloured plate.</summary>
        public static AppIcon Button(string glyph, Brush plate, params int[] sizes)
        {
            return new AppIcon(Array.ConvertAll(sizes, n => Paint(new Art { Glyph = glyph, Plate = plate }, true, n)));
        }

        sealed class Art { public BitmapSource Image; public string Glyph; public bool Tile, Dark; public double Zoom = 1, Fill, Part = 0.78; public Brush Plate; public Art Lifted; }

        /// <summary>Cuts away the empty border and finds out whether the picture is already a full tile.</summary>
        static Art Study(BitmapSource src)
        {
            int w = src.PixelWidth, h = src.PixelHeight, l = w, t = h, r = -1, b = -1;
            var p = new byte[w * h * 4];
            src.CopyPixels(p, w * 4, 0);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (p[(y * w + x) * 4 + 3] > 24) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); }
            if (r < l) return null;
            int cw = r - l + 1, ch = b - t + 1;
            double solid = 0, light = 0, eb = 0, eg = 0, er = 0, en = 0, rim = Math.Max(1, cw * 0.05);
            for (int y = t; y <= b; y++)
                for (int x = l; x <= r; x++)
                {
                    int i = (y * w + x) * 4;
                    double a = p[i + 3] / 255.0;
                    solid += a;
                    light += (p[i] * 0.11 + p[i + 1] * 0.59 + p[i + 2] * 0.30) / 255;       // the colours are already multiplied by alpha
                    if (a > 0.98 && (x - l < rim || r - x < rim || y - t < rim || b - y < rim)) { eb += p[i]; eg += p[i + 1]; er += p[i + 2]; en++; }
                }
            double fill = solid / (cw * (double)ch), shape = cw / (double)ch;
            var cut = new CroppedBitmap(src, new Int32Rect(l, t, cw, ch));
            cut.Freeze();
            var a1 = new Art { Image = cut, Fill = fill, Tile = fill > 0.90 && shape > 0.93 && shape < 1.07 && en > 0 };
            if (a1.Tile)
            {
                eb /= en; eg /= en; er /= en;
                a1.Dark = Math.Max(eb, Math.Max(eg, er)) < 48;
                var free = a1.Dark ? Lift(p, w, h) : null;
                if (free != null) { var again = Study(free); if (again != null && !again.Tile) a1.Lifted = again; }
                a1.Plate = Theme.Solid(Color.FromRgb((byte)er, (byte)eg, (byte)eb));
                // Store apps put a tiny symbol on a large plain square. Enlarge it to the size other icons have.
                double cx = (l + r) / 2.0, cy = (t + b) / 2.0, far = 0;
                for (int y = t; y <= b; y++)
                    for (int x = l; x <= r; x++)
                    {
                        int i = (y * w + x) * 4;
                        if (p[i + 3] > 250 && Math.Abs(p[i] - eb) + Math.Abs(p[i + 1] - eg) + Math.Abs(p[i + 2] - er) > 40) far = Math.Max(far, Math.Max(Math.Abs(x - cx) / cw, Math.Abs(y - cy) / ch));
                    }
                if (far > 0.05) a1.Zoom = Math.Max(1, Math.Min(2.2, 0.29 / far));
            }
            else a1.Plate = light / solid > 0.86 ? Sky.Down(0x4A5162, 0x23272F) : Sky.Down(0xFFFFFF, 0xE4E8EF);
            return a1;
        }

        /// <summary>Takes a colourful symbol off its black background. Null when it is mostly grey or white.</summary>
        static BitmapSource Lift(byte[] p, int w, int h)
        {
            const int R = 3;
            const double Back = 44;         // anything darker belongs to the background, faint patterns included
            var o = new byte[p.Length];
            var bright = new byte[w * h];
            for (int i = 0; i < bright.Length; i++) bright[i] = Math.Max(p[i * 4], Math.Max(p[i * 4 + 1], p[i * 4 + 2]));
            double colour = 0, all = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int n = y * w + x, i = n * 4;
                    double max = bright[n], top = max, low = max;
                    if (max <= Back) continue;
                    // The brightest neighbour shows how much of an edge pixel is symbol and how much is black.
                    for (int v = Math.Max(0, y - R); v <= Math.Min(h - 1, y + R); v++)
                        for (int u = Math.Max(0, x - R); u <= Math.Min(w - 1, x + R); u++) { top = Math.Max(top, bright[v * w + u]); low = Math.Min(low, bright[v * w + u]); }
                    if (low > Back) top = max;          // inside the symbol: leave it as it is
                    double a = top < 80 ? 0 : Math.Min(1, (max - Back) / (top * 0.94 - Back)) * p[i + 3] / 255, full = Math.Min(3, top / max);
                    if (a <= 0) continue;
                    colour += a * (max - Math.Min(p[i], Math.Min(p[i + 1], p[i + 2]))) / max;
                    all += a;
                    for (int c = 0; c < 3; c++) o[i + c] = (byte)(Math.Min(255, p[i + c] * (a < 1 ? full : 1)) * a);
                    o[i + 3] = (byte)(255 * a);
                }
            if (all < w * h * 0.03 || colour / all < 0.4) return null;
            var r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, o, w * 4);
            r.Freeze();
            return r;
        }

        static readonly Brush Black = Sky.Down(0x2A2D35, 0x050608);
        static readonly Pen Edge = MakeEdge();
        static Pen MakeEdge()
        {
            var p = new Pen(new LinearGradientBrush(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(30, 0, 0, 0), 90), 1);
            p.Freeze();
            return p;
        }

        /// <summary>
        /// Changes the size of a picture with a cubic filter that takes every original pixel into account.
        /// WPF's own scaling skips pixels when it shrinks this much, which turns round shapes into steps.
        /// </summary>
        public static BitmapSource Resize(BitmapSource src, int w, int h)
        {
            if (src.Format != PixelFormats.Pbgra32) src = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
            int sw = src.PixelWidth, sh = src.PixelHeight;
            var p = new byte[sw * sh * 4];
            src.CopyPixels(p, sw * 4, 0);
            var a = new float[p.Length];
            for (int i = 0; i < p.Length; i++) a[i] = p[i];
            a = Shrink(Shrink(a, sw, sh, w), sh, w, h);       // each pass also turns the picture on its side
            var o = new byte[w * h * 4];
            for (int i = 0; i < o.Length; i += 4)
            {
                float alpha = Math.Max(0, Math.Min(255, a[i + 3]));
                o[i + 3] = (byte)(alpha + 0.5f);
                for (int c = 0; c < 3; c++) o[i + c] = (byte)(Math.Max(0, Math.Min(alpha, a[i + c])) + 0.5f);
            }
            var r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, o, w * 4);
            r.Freeze();
            return r;
        }

        static unsafe float[] Shrink(float[] s, int w, int h, int nw)
        {
            var d = new float[nw * h * 4];
            double step = w / (double)nw, wide = Math.Max(1, step), reach = 2 * wide;
            var k = new float[(int)(reach * 2) + 3];
            fixed (float* src = s) fixed (float* dst = d) fixed (float* f = k)
                for (int x = 0; x < nw; x++)
                {
                    double mid = (x + 0.5) * step - 0.5, sum = 0;
                    int from = (int)Math.Ceiling(mid - reach), to = (int)Math.Floor(mid + reach);
                    for (int i = from; i <= to; i++) sum += Cubic(Math.Abs(i - mid) / wide);
                    int a = Math.Max(0, from), b = Math.Min(w - 1, to);             // outside is transparent
                    for (int i = a; i <= b; i++) f[i - a] = (float)(Cubic(Math.Abs(i - mid) / wide) / sum);
                    float* o = dst + x * h * 4;
                    for (int y = 0; y < h; y++, o += 4)
                    {
                        float c0 = 0, c1 = 0, c2 = 0, c3 = 0;
                        float* q = src + (y * w + a) * 4, m = f;
                        for (int i = a; i <= b; i++, q += 4, m++) { float v = *m; c0 += q[0] * v; c1 += q[1] * v; c2 += q[2] * v; c3 += q[3] * v; }
                        o[0] = c0; o[1] = c1; o[2] = c2; o[3] = c3;
                    }
                }
            return d;
        }

        /// <summary>Catmull-Rom: smooth like a blur, but keeps edges crisp.</summary>
        static double Cubic(double x)
        {
            return x < 1 ? (1.5 * x - 2.5) * x * x + 1 : x < 2 ? ((-0.5 * x + 2.5) * x - 4) * x + 2 : 0;
        }

        /// <summary>Draws the picture in the middle, pixel for pixel, so nothing is resampled a second time.</summary>
        static void Centre(DrawingContext dc, BitmapSource img, double k, int n)
        {
            int w = Math.Max(1, (int)Math.Round(img.PixelWidth * k)), h = Math.Max(1, (int)Math.Round(img.PixelHeight * k));
            w += (n - w) & 1;
            h += (n - h) & 1;
            dc.DrawImage(Resize(img, w, h), new Rect((n - w) / 2, (n - h) / 2, w, h));
        }

        static BitmapSource Paint(Art a, bool plate, int n)
        {
            // Black looks smaller than white beside it, and melts into the dark dock. So this tile and its symbol are a
            // little larger. Symbols that fill their corners need more room, or they would touch the round edge.
            bool black = plate && a.Dark && a.Lifted != null;
            if (black) a = new Art { Image = a.Lifted.Image, Plate = Black, Dark = true, Part = a.Lifted.Fill < 0.8 ? 0.89 : 0.78 };
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (var dc = v.RenderOpen())
            {
                double iw = a.Image == null ? 1 : a.Image.PixelWidth, ih = a.Image == null ? 1 : a.Image.PixelHeight;
                if (!plate)
                {
                    double k0 = Math.Min(n * 0.94 / iw, n * 0.94 / ih);
                    Centre(dc, a.Image, k0, n);
                }
                else
                {
                    double m = Math.Round(n * (black ? Margin / 2 : Margin));
                    var box = new Rect(m, m, n - 2 * m, n - 2 * m);
                    for (int i = 3; i > 0; i--)
                        dc.DrawGeometry(Theme.Solid(Color.FromArgb(22, 0, 0, 0)), null, Squircle(Rect.Offset(Rect.Inflate(box, i * n * 0.006, i * n * 0.006), 0, n * 0.016)));
                    var g = Squircle(box);
                    dc.DrawGeometry(a.Plate, null, g);
                    double part = a.Tile ? a.Zoom : a.Part, k = Math.Min(box.Width * part / iw, box.Height * part / ih);
                    dc.PushClip(g);
                    if (a.Glyph != null) Glyph.Draw(dc, a.Glyph, Rect.Inflate(box, -box.Width * 0.19, -box.Height * 0.19), Brushes.White);
                    else Centre(dc, a.Image, k, n);
                    dc.Pop();
                    if (a.Dark)
                    {
                        // A black tile would melt into the dark dock, so its edge is brighter.
                        double e = Math.Max(1, n * (black ? 0.014 : 0.018));
                        dc.DrawGeometry(null, new Pen(black ? VectoNotch.Paint.Fade(90, 0x70FFFFFF, 0x3CFFFFFF) : VectoNotch.Paint.Fade(90, 0xB4FFFFFF, 0x70FFFFFF), e), Squircle(Rect.Inflate(box, -e / 2, -e / 2)));
                    }
                    else dc.DrawGeometry(null, Edge, Squircle(Rect.Inflate(box, -0.5, -0.5)));
                }
            }
            var o = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32);
            o.Render(v);
            o.Freeze();
            return o;
        }

        /// <summary>Empty space around a plate, as part of the icon size.</summary>
        public const double Margin = 0.05;

        /// <summary>The macOS icon outline: a superellipse, whose sides bend into the corners without a visible joint.</summary>
        public static Geometry Squircle(Rect r)
        {
            const int N = 96;
            var g = new StreamGeometry();
            var pts = new List<Point>(N);
            for (int i = 0; i < N; i++)
            {
                double t = 2 * Math.PI * i / N, c = Math.Cos(t), s = Math.Sin(t);
                pts.Add(new Point(r.X + r.Width / 2 * (1 + Math.Sign(c) * Math.Pow(Math.Abs(c), 0.4)), r.Y + r.Height / 2 * (1 + Math.Sign(s) * Math.Pow(Math.Abs(s), 0.4))));
            }
            using (var x = g.Open()) { x.BeginFigure(pts[0], true, true); x.PolyLineTo(pts.GetRange(1, N - 1), true, true); }
            g.Freeze();
            return g;
        }
    }
}
