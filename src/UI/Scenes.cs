using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>Weather pictures in colour, drawn as vectors.</summary>
    internal static class Sky
    {
        static readonly Brush SunFill = Down(0xFFE17A, 0xFFB02E), MoonFill = Down(0xFFFFFF, 0xC4CDEB), CloudFill = Down(0xFFFFFF, 0xC3D0E6), DarkCloud = Down(0xB9C4D8, 0x8392AD), Bolt = Down(0xFFE17A, 0xFFA41C);
        static readonly Brush Halo = Round(Theme.Rgb(0xFFC84A), 0.45), MoonHalo = Round(Theme.Rgb(0xCBD6FF), 0.35);
        static readonly Pen Drop = Stroke(0x6CB8FF, 1.5), Flake = Stroke(0xE8F3FF, 1.7), Mist = Stroke(0xC3D0E6, 1.7);
        static readonly Geometry CloudShape = Shape("M7.2 18.2 A4.2 4.2 0 0 1 6.6 9.9 A5.8 5.8 0 0 1 17.6 8.7 A4.8 4.8 0 0 1 17.4 18.2 Z");
        static readonly Geometry MoonShape = Shape("M19.4 14.6 A8.2 8.2 0 1 1 10 4.4 A6.6 6.6 0 0 0 19.4 14.6 Z");
        static readonly Geometry BoltShape = Shape("M12.9 13.6 L9.4 18.6 H11.7 L10.7 22.6 L14.8 17.2 H12.4 L13.7 13.6 Z");

        static Geometry Shape(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }
        internal static Brush Down(int a, int b) { var g = new LinearGradientBrush(Theme.Rgb(a), Theme.Rgb(b), 90); g.Freeze(); return g; }
        static Brush Round(Color c, double a) { var g = new RadialGradientBrush(Theme.Alpha(c, a), Theme.Alpha(c, 0)); g.Freeze(); return g; }
        static Pen Stroke(int c, double w) { var p = new Pen(Theme.Solid(Theme.Rgb(c)), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }

        public static void Draw(DrawingContext dc, Rect r, int code, bool night)
        {
            double k = r.Width / 24;
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, r.X, r.Y));
            if (code <= 1) Star(dc, night, 12, 12, 1);
            else
            {
                bool wet = code >= 51, snow = code >= 71 && code <= 77 || code == 85 || code == 86, storm = code >= 95, fog = code == 45 || code == 48;
                if (code == 2 || code >= 80 && code <= 86) Star(dc, night, 16.4, 7.4, 0.62);
                dc.PushTransform(new TranslateTransform(0, wet || fog ? -3 : 0));
                dc.DrawGeometry(storm || code == 65 || code == 82 ? DarkCloud : CloudFill, null, CloudShape);
                dc.Pop();
                if (storm) { dc.DrawGeometry(Bolt, null, BoltShape); dc.DrawLine(Drop, new Point(7.6, 17.6), new Point(6.6, 20.4)); dc.DrawLine(Drop, new Point(17.6, 17.6), new Point(16.6, 20.4)); }
                else if (snow) foreach (var x in new[] { 7.6, 12, 16.4 }) dc.DrawLine(Flake, new Point(x, x == 12 ? 20.6 : 18.4), new Point(x, x == 12 ? 20.65 : 18.45));
                else if (wet) foreach (var x in new[] { 8.2, 12.4, 16.6 }) dc.DrawLine(Drop, new Point(x, 17.6), new Point(x - 1.2, code >= 61 ? 21.4 : 19.4));
                else if (fog) { dc.DrawLine(Mist, new Point(6, 18.4), new Point(18, 18.4)); dc.DrawLine(Mist, new Point(8.5, 21.4), new Point(15.5, 21.4)); }
            }
            dc.Pop();
        }

        static void Star(DrawingContext dc, bool night, double x, double y, double s)
        {
            dc.DrawEllipse(night ? MoonHalo : Halo, null, new Point(x, y), 11.5 * s, 11.5 * s);
            if (!night) { dc.DrawEllipse(SunFill, null, new Point(x, y), 6 * s, 6 * s); return; }
            dc.PushTransform(new MatrixTransform(s, 0, 0, s, x - 12 * s, y - 12 * s));
            dc.DrawGeometry(MoonFill, null, MoonShape);
            dc.Pop();
        }
    }

    internal sealed class SkyIcon : FrameworkElement
    {
        int code = -1;
        bool night;
        public SkyIcon(double size) { Width = Height = size; HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center; }
        public void Set(int c, bool n) { if (c == code && n == night) return; code = c; night = n; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc) { if (code >= 0) Sky.Draw(dc, new Rect(0, 0, Width, Height), code, night); }
    }

    /// <summary>A record with the album cover in the middle. Only the cover turns, on the render thread, and only while music plays.</summary>
    internal sealed class Vinyl : Grid
    {
        readonly Border cover = new Border();
        readonly Glyph note;
        readonly RotateTransform turn = new RotateTransform();
        bool spinning;
        static readonly Brush Blank = Sky.Down(0xFF7FB0, 0x8A4DFF);

        sealed class Disc : FrameworkElement
        {
            protected override void OnRender(DrawingContext dc)
            {
                double s = Width, c = s / 2;
                dc.DrawEllipse(new RadialGradientBrush(new GradientStopCollection { new GradientStop(Theme.Rgb(0x2A2C33), 0), new GradientStop(Theme.Rgb(0x121317), 0.7), new GradientStop(Theme.Rgb(0x202229), 1) }), new Pen(Theme.Solid(0x30FFFFFF), 1), new Point(c, c), c - 1, c - 1);
                var groove = new Pen(Theme.Solid(0x12FFFFFF), 0.8);
                for (double r = c * 0.52; r < c - 5; r += c * 0.065) dc.DrawEllipse(null, groove, new Point(c, c), r, r);
                // Light caught by the grooves: two soft wedges that stay still while the record turns.
                foreach (var a in new[] { -52, 128 })
                {
                    var g = new StreamGeometry();
                    using (var x = g.Open())
                    {
                        x.BeginFigure(new Point(c, c), true, true);
                        x.LineTo(On(c, a - 17), true, false);
                        x.ArcTo(On(c, a + 17), new Size(c - 2, c - 2), 0, false, SweepDirection.Clockwise, true, false);
                    }
                    var b = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = On(c, a), GradientOrigin = On(c, a), RadiusX = c * 0.62, RadiusY = c * 0.62 };
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(46, 255, 255, 255), 0));
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
                    dc.DrawGeometry(b, null, g);
                }
            }
            static Point On(double c, double deg) { double r = deg * Math.PI / 180; return new Point(c + (c - 2) * Math.Cos(r), c + (c - 2) * Math.Sin(r)); }
        }

        public Vinyl(double size)
        {
            Width = Height = size;
            Children.Add(new Disc { Width = size, Height = size });
            double d = Math.Round(size * 0.46);
            cover.Width = cover.Height = d;
            cover.CornerRadius = new CornerRadius(d / 2);
            cover.RenderTransform = turn;
            cover.RenderTransformOrigin = new Point(0.5, 0.5);
            cover.Child = note = Ui.Icon("music", size * 0.16, Theme.Text);
            Children.Add(cover);
            double h = Math.Round(size * 0.045);
            Children.Add(new Border { Width = h, Height = h, CornerRadius = new CornerRadius(h / 2), Background = Theme.Solid(0xFF0B0C0E), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            IsVisibleChanged += delegate { Update(); };
        }

        public void Update()
        {
            var m = App.Media;
            cover.Background = m.Art == null ? Blank : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill };
            note.Visibility = m.Art == null ? Visibility.Visible : Visibility.Collapsed;
            bool on = m.Playing && IsVisible;
            if (on == spinning) return;
            spinning = on;
            double a = turn.Angle % 360;
            if (on)
            {
                var t = new DoubleAnimation(a, a + 360, TimeSpan.FromSeconds(9)) { RepeatBehavior = RepeatBehavior.Forever };
                Timeline.SetDesiredFrameRate(t, 30);
                turn.BeginAnimation(RotateTransform.AngleProperty, t);
            }
            else { turn.BeginAnimation(RotateTransform.AngleProperty, null); turn.Angle = a; }
        }
    }

    /// <summary>Lyrics that glide so the current line stays in the middle.</summary>
    internal sealed class LyricsView : FrameworkElement
    {
        readonly Spring y = new Spring(0, 0.55, 1, 0.2);
        readonly double size;
        int now = -2;
        public LyricsView(double size) { this.size = size; ClipToBounds = true; }

        public void Reset() { now = -2; y.Snap(0); InvalidateVisual(); }

        public void Follow()
        {
            int n = Lyrics.Now();
            if (n == now) return;
            now = n;
            y.Target = Math.Max(0, n) * Row;
            Ticker.Add(Step);
        }

        double Row { get { return size * 1.95; } }
        bool Step(double dt) { bool m = y.Step(dt); InvalidateVisual(); return m && IsVisible; }

        protected override void OnRender(DrawingContext dc)
        {
            double h = ActualHeight, w = ActualWidth, ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (int i = 0; i < Lyrics.Lines.Count; i++)
            {
                double at = h / 2 + i * Row - y.Value, far = Math.Abs(at - h / 2) / (h / 2 - size * 0.7);
                if (far >= 1 || Lyrics.Lines[i].Text.Length == 0) continue;
                dc.PushOpacity(i == now ? 1 : Math.Max(0, 0.6 * (1 - far * far)));
                var t = Ui.Ft(Lyrics.Lines[i].Text, i == now ? Theme.Semi : Theme.Regular, i == now ? size * 1.14 : size, Theme.Text, w, ppd);
                dc.DrawText(t, new Point(0, at - t.Height / 2));
                dc.Pop();
            }
        }
    }

    /// <summary>Clock made of dots, five by seven per digit.</summary>
    internal sealed class DotClock : FrameworkElement
    {
        static readonly int[][] Rows =
        {
            new[] { 14, 17, 17, 17, 17, 17, 14 }, new[] { 4, 12, 4, 4, 4, 4, 14 }, new[] { 14, 17, 1, 2, 4, 8, 31 }, new[] { 14, 17, 1, 6, 1, 17, 14 }, new[] { 2, 6, 10, 18, 31, 2, 2 },
            new[] { 31, 16, 30, 1, 1, 17, 14 }, new[] { 6, 8, 16, 30, 17, 17, 14 }, new[] { 31, 1, 2, 4, 8, 8, 8 }, new[] { 14, 17, 17, 14, 17, 17, 14 }, new[] { 14, 17, 17, 15, 1, 2, 12 }
        };
        readonly double pitch;
        string shown = "";

        public DotClock(double pitch) { this.pitch = pitch; Width = pitch * 25; Height = pitch * 7; }

        public void Update()
        {
            var n = DateTime.Now;
            var s = n.ToString(Settings.Clock24 ? "HHmm" : "hhmm", CultureInfo.InvariantCulture);
            if (!Settings.Clock24 && s[0] == '0') s = " " + s.Substring(1);
            if (s == shown) return;
            shown = s;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (shown.Length < 4) return;
            double r = pitch * 0.4;
            var off = Theme.Solid(0x16FFFFFF);
            for (int d = 0; d < 4; d++)
            {
                double x0 = (d * 6 + (d > 1 ? 2 : 0)) * pitch + r;
                for (int y = 0; y < 7; y++)
                    for (int x = 0; x < 5; x++)
                    {
                        bool on = shown[d] != ' ' && (Rows[shown[d] - '0'][y] >> (4 - x) & 1) == 1;
                        dc.DrawEllipse(on ? Theme.Text : off, null, new Point(x0 + x * pitch, y * pitch + r), r, r);
                    }
            }
            foreach (var y in new[] { 2, 4 }) dc.DrawEllipse(Theme.Accent, null, new Point(12 * pitch + r, y * pitch + r), r, r);
        }
    }

    /// <summary>Ten little blocks that fill up.</summary>
    internal sealed class Blocks : FrameworkElement
    {
        readonly Brush on;
        int lit = -1;
        public Blocks(Color c) { on = Theme.Solid(c); Height = 6; }
        public void Set(double p) { int n = (int)Math.Round(Math.Max(0, Math.Min(1, p)) * 10); if (n == lit) return; lit = n; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            double w = (ActualWidth - 18) / 10;
            for (int i = 0; i < 10; i++) dc.DrawRoundedRectangle(i < lit ? on : Theme.Track, null, new Rect(i * (w + 2), 0, w, 6), 1.8, 1.8);
        }
    }

    /// <summary>City search used by the weather and prayer pages.</summary>
    internal sealed class CityPicker : StackPanel
    {
        readonly TextBox box = new TextBox { MaxLength = 60 };
        readonly StackPanel found = new StackPanel();
        readonly DispatcherTimer wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        readonly Action done;
        int id;

        public CityPicker(Action done)
        {
            this.done = done;
            Children.Add(Make.Field(box, "Type your city", "search"));
            Children.Add(found.With(0, 6, 0, 0));
            box.TextChanged += delegate { wait.Stop(); found.Children.Clear(); if (box.Text.Trim().Length > 1) wait.Start(); };
            wait.Tick += async delegate
            {
                wait.Stop();
                int mine = ++id;
                var list = await Weather.Search(box.Text.Trim());
                if (mine != id) return;
                found.Children.Clear();
                if (list == null || list.Count == 0) { found.Children.Add(Ui.Text(list == null ? "No connection. Try again in a moment." : "No city with that name", 12, Theme.Dim, false).With(12, 8, 0, 0)); return; }
                foreach (var p in list)
                {
                    var place = p;
                    var g = new Grid();
                    g.Cols(-1, 8, 0);
                    g.Children.Add(Ui.Text(p.Name, 12.5, Theme.Text, true).At(0, 0));
                    g.Children.Add(Ui.Text((p.Region.Length > 0 ? p.Region + ", " : "") + p.Country, 11.5, Theme.Dim, false).At(0, 2));
                    var b = new Button { Style = (Style)Theme.Res["Row"], Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 0, 4), Content = g };
                    AutomationProperties.SetName(b, p.Name + ", " + p.Region + ", " + p.Country);
                    b.Click += delegate { box.Clear(); found.Children.Clear(); Weather.Use(place); if (this.done != null) this.done(); };
                    found.Children.Add(b);
                }
            };
        }
    }
}
