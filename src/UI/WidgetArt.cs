using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VectoNotch
{
    /// <summary>Pictures behind and inside the widgets. All are vectors, drawn once and kept until something changes.</summary>
    internal static class Paint
    {
        public static readonly Brush Ink = Theme.Solid(0xFF1C1F27), InkDim = Theme.Solid(0xFF5A606E);

        public static Brush Fade(double angle, params uint[] colours)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = angle == 90 ? new Point(0, 1) : new Point(0.6, 1) };
            for (int i = 0; i < colours.Length; i++)
            {
                uint c = colours[i];
                g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c), i / (double)Math.Max(1, colours.Length - 1)));
            }
            g.Freeze();
            return g;
        }

        /// <summary>A card with a picture behind its content.</summary>
        public static Grid Backed(FrameworkElement scene, UIElement content, double radius)
        {
            var g = new Grid { Background = Brushes.Transparent };
            scene.IsHitTestVisible = false;
            g.Children.Add(scene);
            g.Children.Add(content);
            g.Children.Add(new RimLayer(radius));
            g.SizeChanged += (o, e) => g.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
            return g;
        }

        /// <summary>A soft spot of light.</summary>
        public static void Glow(DrawingContext dc, double x, double y, double r, Color c, double a)
        {
            var g = new RadialGradientBrush();
            foreach (var s in new[] { 0, 0.25, 0.5, 0.75, 1 }) g.GradientStops.Add(new GradientStop(Theme.Alpha(c, a * (1 - s) * (1 - s)), s));
            g.Freeze();
            dc.DrawEllipse(g, null, new Point(x, y), r, r);
        }

        /// <summary>clear: this much space at the upper left stays dark, for text.</summary>
        public static void Stars(DrawingContext dc, double w, double h, int n, double clear)
        {
            var r = new Random(11);
            for (int i = 0; i < n; i++)
            {
                double x = r.NextDouble() * w, y = Math.Pow(r.NextDouble(), 1.3) * h, s = 0.45 + r.NextDouble() * 0.75;
                var b = Theme.Solid(Color.FromArgb((byte)(70 + r.Next(150)), 255, 255, 255));
                if (x > clear || y < 10) dc.DrawEllipse(b, null, new Point(x, y), s, s);
            }
        }

        /// <summary>Rectangle whose sides bend gently into the corners, like the icons in the dock.</summary>
        public static Geometry Smooth(Rect r, double e)
        {
            var g = new StreamGeometry();
            const int N = 14;
            var p = new List<Point>();
            for (int q = 0; q < 4; q++)
                for (int i = 0; i <= N; i++)
                {
                    double t = i * Math.PI / 2 / N, a = e * (1 - Math.Pow(Math.Cos(t), 0.72)), b = e * (1 - Math.Pow(Math.Sin(t), 0.72));
                    p.Add(q == 0 ? new Point(r.Left + a, r.Top + b) : q == 1 ? new Point(r.Right - b, r.Top + a) : q == 2 ? new Point(r.Right - a, r.Bottom - b) : new Point(r.Left + b, r.Bottom - a));
                }
            // The first corner runs from the left side to the top side, and so on clockwise.
            using (var x = g.Open()) { x.BeginFigure(p[0], true, true); x.PolyLineTo(p.GetRange(1, p.Count - 1), true, true); }
            g.Freeze();
            return g;
        }
    }

    /// <summary>A picture that says when it has to be drawn again, for places that keep a finished copy of it.</summary>
    internal abstract class Scene : FrameworkElement
    {
        public event Action Redraw;
        /// <summary>Set by owners that show a copy, because the scene itself is then not on the screen.</summary>
        public bool Alive;
        protected bool Seen { get { return Alive || IsVisible; } }
        protected void Fresh() { InvalidateVisual(); if (Redraw != null) Redraw(); }
    }

    /// <summary>The sky outside, behind the weather widget.</summary>
    internal sealed class SkyScene : Scene
    {
        int code = 2;
        bool night;
        public void Set(int c, bool n) { if (c == code && n == night) return; code = c; night = n; Fresh(); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            bool wet = code >= 51, storm = code >= 95, snow = code >= 71 && code <= 77 || code == 85 || code == 86, grey = code >= 3;
            uint a, b;
            if (night) { a = storm ? 0xF2141726 : grey ? 0xF21A2340 : 0xF20B1240; b = storm ? 0xEA3A3F58 : grey ? 0xEA46567C : 0xEA3D55A8; }
            else { a = storm ? 0xF2262C40 : snow ? 0xF25B7BA3 : wet ? 0xF22F4A66 : grey ? 0xF23F6288 : 0xF21766D6; b = storm ? 0xEA565D7C : snow ? 0xEA9DB7D3 : wet ? 0xEA5F84A3 : grey ? 0xEA7E9FC0 : 0xEA58B2F8; }
            dc.DrawRectangle(Paint.Fade(90, a, b), null, new Rect(0, 0, w, h));
            // Small cards have text everywhere, so their sky is deeper and calmer.
            bool small = w < 250;
            if (small && !night) dc.DrawRectangle(Paint.Fade(90, 0x18001440, 0x5C001440), null, new Rect(0, 0, w, h));
            double x = w - (small ? 22 : 50), y = small ? 16 : 44;
            if (small) dc.PushOpacity(0.55);
            if (night) { if (!wet) Paint.Stars(dc, w, h * 0.72, grey ? 22 : 74, 176); Paint.Glow(dc, x, y, 130, Theme.Rgb(0xB9C8FF), grey ? 0.16 : 0.34); }
            else if (!wet) { Paint.Glow(dc, x, y, 190, Theme.Rgb(0xFFF8E6), grey ? 0.20 : 0.50); Paint.Glow(dc, x, y, 62, Theme.Rgb(0xFFEFC0), grey ? 0.10 : 0.45); }
            if (code >= 2)
                foreach (var c in new[] { new Rect(w * 0.30, 18, 190, 60), new Rect(w * 0.52, 58, 230, 70), new Rect(-60, 70, 220, 74), new Rect(w * 0.16, 110, 260, 80) })
                {
                    var g = new RadialGradientBrush(Color.FromArgb((byte)(night ? 26 : 52), 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
                    dc.DrawEllipse(g, null, new Point(c.X + c.Width / 2, c.Y + c.Height / 2), c.Width / 2, c.Height / 2);
                }
            if (small) dc.Pop();
            if (!wet) return;
            var r = new Random(5);
            var pen = new Pen(Theme.Solid(0x38FFFFFF), 1.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            for (int i = 0; i < 46; i++)
            {
                double px = r.NextDouble() * (w + 20), py = r.NextDouble() * h, l = 7 + r.NextDouble() * 8;
                if (snow) dc.DrawEllipse(Theme.Solid(0x8CFFFFFF), null, new Point(px, py), 0.8 + r.NextDouble(), 0.8 + r.NextDouble());
                else dc.DrawLine(pen, new Point(px, py), new Point(px - l * 0.28, py + l));
            }
        }
    }

    /// <summary>A mosque against the sky of the next prayer: dawn, noon, afternoon, sunset or night.</summary>
    internal sealed class MosqueScene : Scene
    {
        static readonly uint[][] Skies =
        {
            new uint[] { 0xF5161B48, 0xF05B4A92, 0xF0E08A72 }, new uint[] { 0xF52A5FA8, 0xF07FA3CC, 0xF0F2C38B }, new uint[] { 0xF51460BE, 0xF03F97DD, 0xF08CCBF0 },
            new uint[] { 0xF5265E98, 0xF0A08A7C, 0xF0EDB066 }, new uint[] { 0xF5271F4E, 0xF0A8436B, 0xF0F48F4E }, new uint[] { 0xF5060A24, 0xF0172252, 0xF0394A8C }
        };
        static readonly Geometry Mosque = Build();
        int next = 5;
        public void Set(int i) { if (i == next) return; next = i; Fresh(); }

        static Geometry Build()
        {
            var s = "M0 126 Q90 116 176 120 H352 V168 H0 Z "
                // main hall, dome and side domes
                + "M206 124 V101 H298 V124 Z M219 101 C215 84 232 72 252 60 C272 72 289 84 285 101 Z M200 124 V108 C200 100 206 97 210 94 C214 97 220 100 220 108 V124 Z M284 124 V108 C284 100 290 97 294 94 C298 97 304 100 304 108 V124 Z "
                + "M251.2 62 V49 H252.8 V62 Z "
                // minarets
                + "M184 124 V56 H191 V124 Z M182 74 H193 V77 H182 Z M183.5 56 L187.5 42 L191.5 56 Z M313 124 V56 H320 V124 Z M311 74 H322 V77 H311 Z M312.5 56 L316.5 42 L320.5 56 Z";
            var g = Geometry.Parse("F1 " + s);
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Paint.Fade(90, Skies[next]), null, new Rect(0, 0, w, h));
            bool dark = next == 5 || next == 0;
            if (dark) Paint.Stars(dc, w, 88, next == 5 ? 84 : 46, 112);
            // The sun or the moon stands behind the dome.
            Color c = Theme.Rgb(dark ? 0xC9D4FF : next == 4 ? 0xFFB26B : 0xFFEBB0);
            Paint.Glow(dc, 252, dark ? 60 : 78, 118, c, dark ? 0.36 : 0.75);
            if (dark)
            {
                dc.PushTransform(new MatrixTransform(1.2, 0, 0, 1.2, 304, 15));
                dc.DrawGeometry(Paint.Fade(90, 0xFFFFFFFF, 0xFFD5DDF8), null, Crescent);
                dc.Pop();
            }
            dc.DrawGeometry(Paint.Fade(90, 0xD0111631, 0xF00A0D1F), null, Mosque);
            foreach (var x in new[] { 226, 239, 252, 265, 278 }) dc.DrawRoundedRectangle(Theme.Solid(0xB8FFD68A), null, new Rect(x - 2.2, 107, 4.4, 9), 2.2, 2.2);
        }
        static readonly Geometry Crescent = Geometry.Parse("M14.2 10.6 A6.2 6.2 0 1 1 7.4 3 A5 5 0 0 0 14.2 10.6 Z");
    }

    /// <summary>Album art, blurred until only its colours are left.</summary>
    internal sealed class ArtScene : Scene
    {
        ImageSource art;
        ImageBrush soft;
        public void Set(ImageSource a)
        {
            if (a == art && (a == null) == (soft == null)) return;
            art = a;
            soft = null;
            var b = a as BitmapSource;
            if (b != null)
            {
                const int N = 36;
                var small = AppIcon.Resize(b, N, N);
                var px = new byte[N * N * 4];
                small.CopyPixels(px, N * 4, 0);
                for (int i = 0; i < 3; i++) GlassLayer.Blur(px, N, N);
                soft = new ImageBrush(BitmapSource.Create(N, N, 96, 96, PixelFormats.Bgr32, null, px, N * 4)) { Stretch = Stretch.UniformToFill };
                soft.Freeze();
            }
            Fresh();
        }
        protected override void OnRender(DrawingContext dc)
        {
            var r = new Rect(0, 0, ActualWidth, ActualHeight);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
            if (soft != null) dc.DrawRectangle(soft, null, r);
            else { dc.DrawRectangle(Paint.Fade(0, 0xF05A2A86, 0xF0B23A78), null, r); Paint.Glow(dc, 60, 30, 170, Theme.Rgb(0xFF8AC0), 0.4); }
            dc.DrawRectangle(Paint.Fade(90, 0x50000000, 0x9A000000), null, r);
        }
    }

    /// <summary>Water that rises with every glass. The waves move only while the level changes.</summary>
    internal sealed class WaveScene : Scene
    {
        readonly Spring level = new Spring(0, 1.1, 0.8, 0.002);
        double phase;
        public void Set(double p, bool animate)
        {
            p = Math.Max(0, Math.Min(1, p));
            if (Math.Abs(level.Target - p) < 0.001) return;
            if (!animate || !Seen) { level.Snap(p); Fresh(); return; }
            level.Target = p;
            Ticker.Add(Step);
        }
        bool Step(double dt) { bool m = level.Step(dt); phase += dt * 4; Fresh(); return m && Seen; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Paint.Fade(90, 0xE80E2A5C, 0xE8123C82), null, new Rect(0, 0, w, h));
            double y = h * (0.94 - 0.80 * level.Value);
            dc.DrawGeometry(Paint.Fade(90, 0x8C6FD0FF, 0x8C2C7BE8), null, Wave(w, h, y - 4, 5.5, phase + 2.2));
            dc.DrawGeometry(Paint.Fade(90, 0xF04DBDFF, 0xF01C62DC), null, Wave(w, h, y, 5, phase));
            var r = new Random(3);
            for (int i = 0; i < 9; i++)
            {
                double by = y + 16 + r.NextDouble() * (h - y), s = 1.2 + r.NextDouble() * 2.6;
                if (by < h) dc.DrawEllipse(Theme.Solid(0x30FFFFFF), null, new Point(r.NextDouble() * w, by), s, s);
            }
        }
        static Geometry Wave(double w, double h, double y, double a, double phase)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(0, h), true, true);
                for (double x = 0; x <= w + 3; x += 4) c.LineTo(new Point(x, y + Math.Sin(x / w * Math.PI * 2.2 + phase) * a), false, true);
                c.LineTo(new Point(w, h), false, false);
            }
            g.Freeze();
            return g;
        }
    }

    /// <summary>Yellow pad behind the notes.</summary>
    internal sealed class PadScene : Scene
    {
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Paint.Fade(90, 0xF8FFFEF9, 0xF8FBF4DF), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(Paint.Fade(90, 0xFFFFD75E, 0xFFFBBE2E), null, new Rect(0, 0, w, 36));
            var line = new Pen(Theme.Solid(0x1E8A6A1C), 1);
            for (double y = 65.5; y < h - 8; y += 19) dc.DrawLine(line, new Point(16, y), new Point(w - 16, y));
        }
    }

    /// <summary>A ring in two colours with a soft glow. Several of them fit inside each other.</summary>
    internal sealed class GlowRing : FrameworkElement
    {
        readonly double thick;
        uint from, to;
        double part = -1;
        public GlowRing(double size, double thick, uint from, uint to) { Width = Height = size; this.thick = thick; this.from = from; this.to = to; }

        public void Colours(uint a, uint b) { if (a == from && b == to) return; from = a; to = b; InvalidateVisual(); }
        public void Set(double p) { p = Math.Max(0, Math.Min(1, p)); if (Math.Abs(p - part) < 0.006) return; part = p; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            double r = (Width - thick) / 2, c = Width / 2, p = Math.Min(0.9999, part);
            var dim = Color.FromArgb(46, (byte)(from >> 16), (byte)(from >> 8), (byte)from);
            dc.DrawEllipse(null, new Pen(Theme.Solid(dim), thick), new Point(c, c), r, r);
            if (p < 0.005) return;
            double a = p * 2 * Math.PI;
            var end = new Point(c + r * Math.Sin(a), c - r * Math.Cos(a));
            var g = new StreamGeometry();
            using (var s = g.Open()) { s.BeginFigure(new Point(c, c - r), false, false); s.ArcTo(end, new Size(r, r), 0, p > 0.5, SweepDirection.Clockwise, true, false); }
            g.Freeze();
            var glow = Color.FromArgb(40, (byte)(to >> 16), (byte)(to >> 8), (byte)to);
            dc.DrawGeometry(null, Round(Theme.Solid(glow), thick + 5), g);
            dc.DrawGeometry(null, Round(Paint.Fade(90, from, to), thick), g);
            dc.DrawEllipse(Theme.Solid(0xD0FFFFFF), null, end, thick * 0.2, thick * 0.2);
        }
        static Pen Round(Brush b, double w) { return new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; }
    }
}
