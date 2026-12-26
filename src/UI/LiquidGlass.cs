using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VectoNotch
{
    /// <summary>
    /// Turns any shape into a piece of clear, thick glass lying on a picture: its rounded edge bends the
    /// picture behind it, catches light and throws a soft shadow. Worked out once per change, on any thread.
    /// </summary>
    internal sealed class LiquidGlass
    {
        /// <summary>Width of the rounded edge, how far it bends light, how white the glass is (Veil adds more at the top), and its shadow, all in pixels or 0 to 1.</summary>
        public double Bezel = 16, Bend = 34, White = 0.24, Shadow = 0.34, Veil = 0.10, Rich = 1.35;
        readonly byte[] back;           // the picture behind, softened a little, Bgr32
        readonly int bw, bh;

        public LiquidGlass(BitmapSource picture) : this(picture, true) { }

        /// <summary>soften: false keeps fine details such as stars.</summary>
        public LiquidGlass(BitmapSource picture, bool soften)
        {
            if (picture.Format != PixelFormats.Bgr32) picture = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
            bw = picture.PixelWidth;
            bh = picture.PixelHeight;
            back = new byte[bw * bh * 4];
            picture.CopyPixels(back, bw * 4, 0);
            if (soften) GlassLayer.Blur(back, bw, bh);
        }

        /// <summary>The same picture with another kind of glass on it.</summary>
        public LiquidGlass With(double bezel, double bend, double white)
        {
            var g = (LiquidGlass)MemberwiseClone();
            g.Bezel = bezel; g.Bend = bend; g.White = white;
            return g;
        }

        /// <summary>Coverage of a shape, 0 to 255 per pixel. The shape is given in picture coordinates.</summary>
        public static byte[] Mask(Geometry shape, Pen round, Int32Rect area)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.PushTransform(new TranslateTransform(-area.X, -area.Y));
                dc.DrawGeometry(Brushes.White, round, shape);
            }
            var r = new RenderTargetBitmap(area.Width, area.Height, 96, 96, PixelFormats.Pbgra32);
            r.Render(v);
            var p = new byte[area.Width * area.Height * 4];
            r.CopyPixels(p, area.Width * 4, 0);
            var m = new byte[area.Width * area.Height];
            for (int i = 0; i < m.Length; i++) m[i] = p[i * 4 + 3];
            return m;
        }

        public BitmapSource Make(byte[] mask, Int32Rect area) { float[] edge = null; return Make(mask, area, ref edge); }

        /// <summary>edge: keep it and pass it again for the same mask, which saves most of the work.</summary>
        public BitmapSource Make(byte[] mask, Int32Rect area, ref float[] edge)
        {
            int w = area.Width, h = area.Height;
            var d = edge = edge ?? Edge(mask, w, h, 2, 2);
            var shade = new float[w * h];
            if (Shadow > 0)
            {
                for (int i = 0; i < shade.Length; i++) shade[i] = mask[i] / 255f;
                for (int i = 0; i < 3; i++) Smooth(shade, w, h, 9);
            }
            var o = new byte[w * h * 4];
            double lx = -0.51, ly = -0.86;              // light from the upper left
            System.Threading.Tasks.Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int n = y * w + x, q = n * 4;
                    double cover = mask[n] / 255.0, dark = y >= 9 ? shade[n - 9 * w] * Shadow : 0;
                    if (cover == 0) { o[q + 3] = (byte)(dark * 255); continue; }
                    int at = ((area.Y + y) * bw + area.X + x) * 4;
                    if (cover == 1 && d[n] > Bezel + 1 && area.X + x >= 0 && area.X + x < bw && area.Y + y >= 0 && area.Y + y < bh)
                    {
                        // The flat middle bends nothing.
                        double fb = back[at], fg = back[at + 1], fr = back[at + 2], fl = fr * 0.3 + fg * 0.59 + fb * 0.11, fw = White + Veil * (1 - (double)y / h);
                        fb = fl + (fb - fl) * Rich; fg = fl + (fg - fl) * Rich; fr = fl + (fr - fl) * Rich;
                        o[q] = Byte(fb + (255 - fb) * fw); o[q + 1] = Byte(fg + (255 - fg) * fw); o[q + 2] = Byte(fr + (255 - fr) * fw); o[q + 3] = 255;
                        continue;
                    }
                    double gx = d[y * w + Math.Min(w - 1, x + 1)] - d[y * w + Math.Max(0, x - 1)], gy = d[Math.Min(h - 1, y + 1) * w + x] - d[Math.Max(0, y - 1) * w + x];
                    double len = Math.Sqrt(gx * gx + gy * gy);
                    if (x == 0 || x == w - 1 || y == 0 || y == h - 1) len = Math.Max(len, 1);
                    if (len > 0.001) { gx /= -len; gy /= -len; } else gx = gy = 0;          // points outwards
                    double rise = 1 - Math.Min(1, d[n] / Bezel), curve = rise * rise * Math.Min(1, len), b, g, r, t0, t1;
                    double px = area.X + x, py = area.Y + y, sx = gx * curve * Bend, sy = gy * curve * Bend;
                    Read(px + sx * 0.92, py + sy * 0.92, out b, out g, out r);
                    double red = r;
                    Read(px + sx, py + sy, out b, out g, out r);
                    double green = g;
                    Read(px + sx * 1.08, py + sy * 1.08, out b, out g, out r);
                    double blue = b, grey = red * 0.3 + green * 0.59 + blue * 0.11;
                    // Clear glass makes colours a little richer, then a breath of white keeps the shape readable.
                    red = grey + (red - grey) * Rich; green = grey + (green - grey) * Rich; blue = grey + (blue - grey) * Rich;
                    double white = White + Veil * (1 - (double)y / h);
                    red += (255 - red) * white; green += (255 - green) * white; blue += (255 - blue) * white;
                    double face = gx * lx + gy * ly;
                    t0 = curve * rise * (0.20 + 0.80 * face * face) * 0.62;                                     // broad shine on the bevel
                    t1 = Math.Max(0, 1 - Math.Abs(d[n] - 1.3) / 1.5) * (0.22 + 0.78 * Math.Abs(face)) * 0.80;   // fine bright rim
                    double low = rise * Math.Max(0, -face) * 0.20, shine = Math.Min(1, t0 + t1);
                    red *= 1 - low; green *= 1 - low; blue *= 1 - low;
                    red += (255 - red) * shine; green += (255 - green) * shine; blue += (255 - blue) * shine;
                    o[q] = Byte(blue * cover); o[q + 1] = Byte(green * cover); o[q + 2] = Byte(red * cover);
                    o[q + 3] = Byte(255 * (cover + dark * (1 - cover)));
                }
            });
            var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, o, w * 4);
            s.Freeze();
            return s;
        }

        static readonly System.Collections.Generic.Dictionary<string, BitmapSource> rims = new System.Collections.Generic.Dictionary<string, BitmapSource>();

        /// <summary>Only the light on the edge of a rounded card, for cards that lie on the live glass of the notch and the dock. UI thread.</summary>
        public static BitmapSource Rim(int w, int h, double radius, double k)
        {
            var key = w + "x" + h + "r" + (int)(radius * 10) + "k" + (int)(k * 100);
            BitmapSource done;
            if (rims.TryGetValue(key, out done)) return done;
            if (rims.Count > 80) rims.Clear();
            var area = new Int32Rect(0, 0, w, h);
            var mask = Mask(new RectangleGeometry(new Rect(0, 0, w, h), radius, radius), null, area);
            // One empty pixel around the shape, so that its outer edge is found on all sides.
            int pw = w + 2, ph = h + 2;
            var wide = new byte[pw * ph];
            for (int y = 0; y < h; y++) Array.Copy(mask, y * w, wide, (y + 1) * pw + 1, w);
            var d = Depth(wide, pw, ph);
            Smooth(d, pw, ph, 1);
            double bezel = 9 * k;
            var o = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int n = (y + 1) * pw + x + 1, q = (y * w + x) * 4;
                    double cover = mask[y * w + x] / 255.0;
                    if (cover == 0 || d[n] > bezel) continue;
                    double gx = d[n - 1] - d[n + 1], gy = d[n - pw] - d[n + pw], len = Math.Sqrt(gx * gx + gy * gy);
                    if (len > 0.001) { gx /= len; gy /= len; }
                    double edge = 1 - Math.Min(1, d[n] / bezel), face = gx * -0.51 + gy * -0.86;
                    double shine = edge * edge * edge * (0.16 + 0.84 * face * face) * 0.30 + Math.Max(0, 1 - Math.Abs(d[n] - 0.9 * k) / (1.05 * k)) * (0.16 + 0.84 * Math.Abs(face)) * 0.46;
                    double low = edge * edge * Math.Max(0, -face) * 0.16 * (1 - shine);
                    byte v = Byte(255 * shine * cover);
                    o[q] = o[q + 1] = o[q + 2] = v;
                    o[q + 3] = Byte(255 * Math.Min(1, shine + low) * cover);
                }
            done = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, o, w * 4);
            done.Freeze();
            return rims[key] = done;
        }

        static byte Byte(double v) { return (byte)Math.Max(0, Math.Min(255, v + 0.5)); }

        void Read(double x, double y, out double b, out double g, out double r)
        {
            x = Math.Max(0, Math.Min(bw - 1.001, x));
            y = Math.Max(0, Math.Min(bh - 1.001, y));
            int ix = (int)x, iy = (int)y, i = (iy * bw + ix) * 4, j = i + (iy < bh - 1 ? bw * 4 : 0), e = ix < bw - 1 ? 4 : 0;
            double fx = x - ix, fy = y - iy, a0 = (1 - fx) * (1 - fy), a1 = fx * (1 - fy), a2 = (1 - fx) * fy, a3 = fx * fy;
            b = back[i] * a0 + back[i + e] * a1 + back[j] * a2 + back[j + e] * a3;
            g = back[i + 1] * a0 + back[i + e + 1] * a1 + back[j + 1] * a2 + back[j + e + 1] * a3;
            r = back[i + 2] * a0 + back[i + e + 2] * a1 + back[j + 2] * a2 + back[j + e + 2] * a3;
        }

        /// <summary>Distance to the edge, a little rounded. Works for shapes that fill their picture completely, too.</summary>
        static float[] Edge(byte[] mask, int w, int h, int radius, int times)
        {
            const int P = 6;
            int pw = w + 2 * P, ph = h + 2 * P;
            var wide = new byte[pw * ph];
            for (int y = 0; y < h; y++) Array.Copy(mask, y * w, wide, (y + P) * pw + P, w);
            var d = Depth(wide, pw, ph);
            for (int i = 0; i < times; i++) Smooth(d, pw, ph, radius);
            var r = new float[w * h];
            for (int y = 0; y < h; y++) Array.Copy(d, (y + P) * pw + P, r, y * w, w);
            return r;
        }

        /// <summary>Exact distance from every covered pixel to the edge of the shape (Felzenszwalb and Huttenlocher).</summary>
        static float[] Depth(byte[] mask, int w, int h)
        {
            var f = new float[w * h];
            for (int i = 0; i < f.Length; i++) f[i] = mask[i] > 127 ? 1e9f : 0;
            System.Threading.Tasks.Parallel.For(0, w, x => Line(f, x, w, h));
            System.Threading.Tasks.Parallel.For(0, h, y => Line(f, y * w, 1, w));
            for (int i = 0; i < f.Length; i++) f[i] = f[i] > 0 ? (float)Math.Sqrt(Math.Min(f[i], 1e8f)) - 1 + mask[i] / 255f : 0;
            return f;
        }

        static void Line(float[] f, int start, int step, int n)
        {
            var g = new float[n];
            var v = new int[n];
            var z = new float[n + 1];
            for (int i = 0; i < n; i++) g[i] = f[start + i * step];
            int k = 0;
            z[0] = float.NegativeInfinity;
            z[1] = float.PositiveInfinity;
            for (int q = 1; q < n; q++)
            {
                float s;
                do { int p = v[k]; s = ((g[q] + (float)q * q) - (g[p] + (float)p * p)) / (2f * q - 2f * p); } while (s <= z[k] && --k >= 0);
                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = float.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < n; q++) { while (z[k + 1] < q) k++; f[start + q * step] = Math.Min(1e9f, (float)(q - v[k]) * (q - v[k]) + g[v[k]]); }
        }

        static void Smooth(float[] a, int w, int h, int r)
        {
            var t = new float[a.Length];
            System.Threading.Tasks.Parallel.For(0, h, y => Slide(a, t, y * w, 1, w, r));
            System.Threading.Tasks.Parallel.For(0, w, x => Slide(t, a, x, w, h, r));
        }

        static void Slide(float[] s, float[] d, int start, int step, int n, int r)
        {
            float sum = 0;
            for (int i = -r; i <= r; i++) sum += s[start + Math.Max(0, Math.Min(n - 1, i)) * step];
            for (int i = 0; i < n; i++)
            {
                d[start + i * step] = sum / (2 * r + 1);
                sum += s[start + Math.Min(n - 1, i + r + 1) * step] - s[start + Math.Max(0, i - r) * step];
            }
        }
    }

    /// <summary>A card with the edge of liquid glass. Public because Theme.xaml uses it.</summary>
    public sealed class GlassCard : System.Windows.Controls.Border
    {
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            Draw(dc, this, CornerRadius.TopLeft);
        }

        internal static void Draw(DrawingContext dc, FrameworkElement e, double radius)
        {
            double k = VisualTreeHelper.GetDpi(e).PixelsPerDip;
            int w = (int)Math.Round(e.ActualWidth * k), h = (int)Math.Round(e.ActualHeight * k);
            if (w < 12 || h < 12 || w > 2400) return;
            dc.DrawImage(LiquidGlass.Rim(w, h, Math.Min(radius * k, Math.Min(w, h) / 2.0), k), new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        }
    }

    /// <summary>The same edge, laid over a picture.</summary>
    internal sealed class RimLayer : FrameworkElement
    {
        readonly double radius;
        public RimLayer(double radius) { this.radius = radius; IsHitTestVisible = false; }
        protected override void OnRender(DrawingContext dc) { GlassCard.Draw(dc, this, radius); }
    }
}
