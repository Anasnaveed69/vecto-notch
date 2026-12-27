using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace VectoNotch
{
    /// <summary>
    /// The wallpaper, shrunk and blurred once, as the back of every widget. Real glass would have to read
    /// the screen all the time; behind a widget there is only the wallpaper, so one still picture is enough.
    /// </summary>
    internal static class Wallpaper
    {
        public static BitmapSource Soft;
        public static event Action Changed;
        static string path;
        static DateTime stamp;

        public static async void Load(double aspect)
        {
            var sb = new StringBuilder(520);
            Native.SystemParametersInfo(0x73, 520, sb, 0);
            var p = sb.ToString();
            try
            {
                var t = File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue;
                if (Soft != null && p == path && t == stamp) return;
                path = p;
                stamp = t;
                uint c = Native.GetSysColor(1);
                Soft = await Task.Run(delegate { return Make(p, aspect, Color.FromRgb((byte)c, (byte)(c >> 8), (byte)(c >> 16))); });
                if (Changed != null) Changed();
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        internal static BitmapSource Make(string p, double aspect, Color plain)
        {
            const int H = 540;          // half the usual screen: a little soft, like clear glass, but still a picture
            int w = (int)Math.Round(H * aspect);
            var px = new byte[w * H * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = plain.B; px[i + 1] = plain.G; px[i + 2] = plain.R; }
            if (File.Exists(p))
                try
                {
                    BitmapFrame head;
                    using (var s = File.OpenRead(p)) head = BitmapFrame.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    double sa = head.PixelWidth / (double)head.PixelHeight;
                    var b = new BitmapImage();
                    b.BeginInit();
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    if (sa > aspect) b.DecodePixelHeight = H; else b.DecodePixelWidth = w;      // fills the screen, like the Windows default
                    b.UriSource = new Uri(p);
                    b.EndInit();
                    var f = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
                    int cw = Math.Min(w, f.PixelWidth), ch = Math.Min(H, f.PixelHeight);
                    f.CopyPixels(new Int32Rect((f.PixelWidth - cw) / 2, (f.PixelHeight - ch) / 2, cw, ch), px, w * 4, 0);
                }
                catch (Exception ex) { Log.Write(ex); }
            GlassLayer.Blur(px, w, H);
            var r = BitmapSource.Create(w, H, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
            r.Freeze();
            return r;
        }
    }

    /// <summary>What a widget shows. Sizes are in units of one small widget.</summary>
    internal abstract class Widget : Grid
    {
        public const double Cell = 168, Gap = 16;
        public bool Wide;
        public Color Top = Color.FromArgb(150, 38, 44, 62), Low = Color.FromArgb(196, 14, 16, 26);
        public double Pad = 16;
        /// <summary>Optional picture between the glass and the content.</summary>
        public Scene Scene;
        /// <summary>Shown as a still picture, so nothing that counts down.</summary>
        public bool Frozen;
        /// <summary>Called on a change of any service, and once a second while the widget can be seen.</summary>
        public virtual void Update() { }
        public virtual void Second() { }
        /// <summary>Stops motion while a window hides the widget. The rest stays drawn, so it is there at once when the desktop shows.</summary>
        public virtual void Rest(bool on) { }

        protected static TextBlock Mid(TextBlock t) { t.HorizontalAlignment = HorizontalAlignment.Center; return t; }
        /// <summary>Large figures look best in a light weight.</summary>
        protected static TextBlock Big(double size, Brush b) { var t = Ui.Text("", size, b, false); t.FontWeight = FontWeights.Light; return t; }
        protected static Color Tint(uint c) { return Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c); }
    }

    internal sealed class ClockWidget : Widget
    {
        sealed class Dial : FrameworkElement
        {
            protected override void OnRender(DrawingContext dc)
            {
                double c = Width / 2, ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                for (int i = 4; i > 0; i--) dc.DrawEllipse(Theme.Solid(0x16000000), null, new Point(c, c + 1.5), c + i, c + i);
                dc.DrawEllipse(Paint.Fade(90, 0xFFFFFFFF, 0xFFE3E8F0), new Pen(Theme.Solid(0x40FFFFFF), 1), new Point(c, c), c, c);
                for (int i = 0; i < 60; i++)
                {
                    double a = i * Math.PI / 30, s = Math.Sin(a), k = -Math.Cos(a), r = c - 5, l = i % 5 == 0 ? 5.5 : 3;
                    dc.DrawLine(new Pen(Theme.Solid(i % 5 == 0 ? 0xFF3A3F4B : 0xFFB3B9C5), i % 5 == 0 ? 1.8 : 1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                        new Point(c + s * r, c + k * r), new Point(c + s * (r - l), c + k * (r - l)));
                }
                for (int i = 1; i <= 12; i++)
                {
                    double a = i * Math.PI / 6;
                    var t = Ui.Ft(i.ToString(), Theme.Semi, 14, Paint.Ink, 0, ppd);
                    dc.DrawText(t, new Point(c + Math.Sin(a) * (c - 22) - t.Width / 2, c - Math.Cos(a) * (c - 22) - t.Height / 2));
                }
            }
        }

        /// <summary>A hand with a thin foot and a rounded blade, and a faint shadow on the dial.</summary>
        sealed class Hand : FrameworkElement
        {
            readonly Brush fill;
            readonly double wide, from, to, foot;
            public readonly RotateTransform Turn = new RotateTransform();
            public Hand(double size, Brush b, double wide, double from, double foot, double to)
            {
                Width = Height = size;
                fill = b;
                this.wide = wide; this.from = from; this.foot = foot; this.to = to;
                RenderTransform = Turn;
                RenderTransformOrigin = new Point(0.5, 0.5);
            }
            Pen Line(Brush b, double w) { return new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; }
            protected override void OnRender(DrawingContext dc)
            {
                double c = Width / 2;
                dc.DrawLine(Line(Theme.Solid(0x1C000000), wide + 2.4), new Point(c, c - foot), new Point(c, c - to));
                if (foot > from) dc.DrawLine(Line(fill, Math.Min(2.2, wide)), new Point(c, c - from), new Point(c, c - foot));
                dc.DrawLine(Line(fill, wide), new Point(c, c - foot), new Point(c, c - to));
            }
        }

        readonly Hand h, m, s;
        public ClockWidget()
        {
            Pad = 9;
            const double d = Cell - 22;
            var red = Theme.Solid(0xFFFF8A1F);
            Children.Add(new Dial { Width = d, Height = d });
            Children.Add(h = new Hand(d, Paint.Ink, 5.6, 0, 12, d * 0.25));
            Children.Add(m = new Hand(d, Paint.Ink, 4.6, 0, 12, d * 0.385));
            Children.Add(new Ellipse { Width = 9, Height = 9, Fill = Paint.Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            Children.Add(s = new Hand(d, red, 1.5, -13, -13, d * 0.41));
            Children.Add(new Ellipse { Width = 6, Height = 6, Fill = Theme.Solid(0xFFFFFFFF), Stroke = red, StrokeThickness = 1.6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        }
        public override void Update() { Second(); }
        public override void Second()
        {
            var n = DateTime.Now;
            s.Turn.Angle = n.Second * 6;
            m.Turn.Angle = n.Minute * 6 + n.Second * 0.1;
            h.Turn.Angle = n.Hour % 12 * 30 + n.Minute * 0.5;
        }
    }

    internal sealed class DateWidget : Widget
    {
        readonly TextBlock day = Mid(Ui.Text("", 14, Theme.Solid(0xFFF0384B), true)), num = Mid(Big(88, Paint.Ink)), month = Mid(Ui.Text("", 13, Paint.InkDim, true));
        public DateWidget()
        {
            Top = Tint(0xF6FFFFFF); Low = Tint(0xEEE9EDF4);
            Pad = 10;
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(day);
            p.Children.Add(num.With(0, -17, 0, -14));
            p.Children.Add(month);
            Children.Add(p);
        }
        public override void Update() { Second(); }
        public override void Second()
        {
            var n = DateTime.Now;
            if (num.Text == n.Day.ToString()) return;
            day.Text = n.ToString("dddd").ToUpper(); num.Text = n.Day.ToString(); month.Text = n.ToString("MMMM yyyy");
        }
    }

    internal sealed class WeatherWidget : Widget
    {
        readonly SkyScene sky = new SkyScene();
        readonly SkyIcon icon = new SkyIcon(62);
        readonly TextBlock city = Ui.Text("", 14.5, Theme.Text, true), what = Ui.Text("", 12, Theme.Text, false), range = Ui.Text("", 12, Theme.Text, false), temp = Big(50, Theme.Text);
        readonly UniformGrid hours = new UniformGrid { Rows = 1 };
        public WeatherWidget()
        {
            Wide = true;
            Scene = sky;
            Pad = 0;
            this.Rows(92, -1);
            var g = new Grid { Margin = new Thickness(18, 8, 16, 0) };
            g.Cols(0, -1, 66);
            g.Children.Add(temp.At(0, 0));
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            what.Opacity = range.Opacity = 0.82;
            p.Children.Add(city);
            p.Children.Add(what);
            p.Children.Add(range);
            g.Children.Add(p.With(14, 2, 8, 0).At(0, 1));
            g.Children.Add(icon.At(0, 2));
            Children.Add(g.At(0, 0));
            Children.Add(new Border { Background = Theme.Solid(0x1F000000), BorderBrush = Theme.Solid(0x26FFFFFF), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 0, 10, 2), Child = hours }.At(1, 0));
        }
        public override void Update()
        {
            sky.Set(Weather.Known ? Weather.Code : 2, Weather.Known && Weather.Night);
            city.Text = Settings.City.Length == 0 ? "Weather" : Settings.City;
            what.Text = Settings.City.Length == 0 ? "Click to choose your city" : Weather.Known ? Weather.Describe(Weather.Code) : "Waiting for the forecast";
            range.Text = Weather.Known && Weather.Days.Count > 0 ? "H " + Weather.Degrees(Weather.Days[0].High) + "   L " + Weather.Degrees(Weather.Days[0].Low) : "";
            temp.Text = Weather.Known ? Weather.Degrees(Weather.Temp) : "";
            icon.Set(Weather.Known ? Weather.Code : 2, Weather.Night);
            hours.Children.Clear();
            for (int i = 0; Weather.Known && i < 6 && i < Weather.Hours.Count; i++) hours.Children.Add(Hour(Weather.Hours[i], i));
        }
        static StackPanel Hour(Forecast f, int i)
        {
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = Mid(Ui.Text(Settings.Clock24 ? f.Time.ToString("HH") : f.Time.ToString("h tt", CultureInfo.InvariantCulture), 10.5, Theme.Text, false));
            t.Opacity = 0.78;
            var c = new SkyIcon(21);
            c.Set(f.Code, f.Night);
            p.Children.Add(t);
            p.Children.Add(c.With(0, 1, 0, 1));
            p.Children.Add(Mid(Ui.Text(Weather.Degrees(f.High), 12.5, Theme.Text, true)).With(3, 0, 0, 0));
            return p;
        }
    }

    internal sealed class PrayerWidget : Widget
    {
        readonly MosqueScene scene = new MosqueScene();
        readonly TextBlock name = Ui.Text("", 14.5, Theme.Text, true), at = Big(44, Theme.Text), left = Ui.Text("", 12, Theme.Text, false);
        readonly UniformGrid times = new UniformGrid { Rows = 1, Margin = new Thickness(8, 0, 8, 8), VerticalAlignment = VerticalAlignment.Bottom };
        string shown;
        public PrayerWidget()
        {
            Wide = true;
            Scene = scene;
            Pad = 0;
            var p = new StackPanel { Margin = new Thickness(18, 13, 0, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            left.Opacity = 0.85;
            p.Children.Add(name);
            p.Children.Add(at.With(-2, -9, 0, -5));
            p.Children.Add(left);
            Children.Add(p);
            Children.Add(times);
        }
        public override void Update() { shown = null; Second(); }
        public override void Second()
        {
            if (!Prayer.Ready) { name.Text = "Prayer times"; at.Text = ""; left.Text = "Click to choose city"; times.Children.Clear(); return; }
            string n; DateTime t; int i;
            Prayer.Next(out n, out t, out i);
            var l = "in " + Prayer.Left(t);
            if (l == shown) return;
            shown = l;
            left.Text = Frozen ? Settings.City : l;
            name.Text = n;
            at.Text = Ui.Clock(t);
            scene.Set(i);
            times.Children.Clear();
            var day = Prayer.Of(t.Date);
            for (int k = 0; k < 6; k++)
            {
                if (k == 1) continue;           // sunrise ends Fajr, it is not a prayer
                var c = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var a = Mid(Ui.Text(Prayer.Names[k], 11, Theme.Text, false));
                a.Opacity = k == i ? 1 : 0.72;
                c.Children.Add(a);
                c.Children.Add(Mid(Ui.Text(Ui.Clock(day[k]), 12.5, Theme.Text, true)));
                times.Children.Add(new Border { Height = 37, CornerRadius = new CornerRadius(12), Background = k == i ? Theme.Solid(0x3DFFFFFF) : null, BorderBrush = Theme.Solid(0x38FFFFFF), BorderThickness = new Thickness(k == i ? 1 : 0), Child = c });
            }
        }
    }

    internal sealed class MusicWidget : Widget
    {
        readonly ArtScene art = new ArtScene();
        readonly Vinyl vinyl = new Vinyl(136);
        readonly TextBlock title = Ui.Text("", 15.5, Theme.Text, true), artist = Ui.Text("", 12.5, Theme.Text, false);
        readonly MusicControls controls = new MusicControls(true);
        public MusicWidget()
        {
            Wide = true;
            Scene = art;
            this.Cols(136, 16, -1);
            Children.Add(vinyl.At(0, 0));
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            artist.Opacity = 0.78;
            p.Children.Add(title);
            p.Children.Add(artist);
            p.Children.Add(controls.With(0, 12, 0, 0));
            Children.Add(p.At(0, 2));
        }
        public override void Update()
        {
            var m = App.Media;
            title.Text = m.Active ? m.Title : "Nothing playing";
            artist.Text = m.Active ? m.Artist : "Play something in any app";
            art.Set(m.Art);
            vinyl.Update();
            controls.Update();
        }
        public override void Second() { if (App.Media.Playing) controls.Progress(); }
        public override void Rest(bool on) { vinyl.Visibility = on ? Visibility.Hidden : Visibility.Visible; }
    }

    internal sealed class WaterWidget : Widget
    {
        readonly WaveScene wave = new WaveScene();
        readonly TextBlock now = Big(34, Theme.Text), goal = Ui.Text("", 12, Theme.Text, false), part = Ui.Text("", 13, Theme.Text, true);
        public WaterWidget()
        {
            Scene = wave;
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            p.Children.Add(Ui.Text("Water", 13, Theme.Text, true));
            p.Children.Add(now.With(-1, -2, 0, -2));
            goal.Opacity = 0.85;
            p.Children.Add(goal);
            Children.Add(p);
            part.VerticalAlignment = VerticalAlignment.Bottom;
            Children.Add(part.With(0, 0, 0, 8));
            var b = Ui.IconButton("plus", 14, 38, "Add 250 ml", () => Water.Add(250));
            ((Glyph)b.Content).Foreground = Theme.Text;
            b.HorizontalAlignment = HorizontalAlignment.Right;
            b.VerticalAlignment = VerticalAlignment.Bottom;
            Children.Add(new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Background = Theme.Solid(0x40FFFFFF), BorderBrush = Theme.Solid(0x55FFFFFF), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom });
            Children.Add(b);
        }
        public override void Update()
        {
            now.Text = Water.Litres(Water.Today);
            goal.Text = "of " + Water.Litres(Settings.WaterGoal);
            part.Text = Math.Round(Water.Part * 100) + "%";
            wave.Set(Water.Part, true);
        }
        public override void Second() { if (DateTime.Now.Second == 0) Update(); }
    }

    internal sealed class TasksWidget : Widget
    {
        readonly TextBlock count = Mid(Big(38, Theme.Text)), of = Mid(Ui.Text("", 11.5, Theme.Dim, false));
        readonly GlowRing ring = new GlowRing(106, 9, 0xFFFFC65C, 0xFFFF7A45);
        readonly StackPanel list = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        public TasksWidget()
        {
            Wide = true;
            this.Cols(108, 18, -1);
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            count.VerticalAlignment = VerticalAlignment.Center;
            var g = new Grid();
            g.Children.Add(ring);
            p.Children.Add(count.With(0, -4, 0, -6));
            p.Children.Add(of);
            g.Children.Add(p);
            Children.Add(g.At(0, 0));
            Children.Add(list.At(0, 2));
        }
        public override void Update()
        {
            int open = Todos.Open, all = Todos.Items.Count;
            count.Text = open.ToString();
            of.Text = all == 0 ? "no tasks" : open == 0 ? "all done" : "of " + all + " left";
            ring.Set(all == 0 ? 0 : (all - open) / (double)all);
            list.Children.Clear();
            var l = Todos.Sorted();
            for (int i = 0; i < 4 && i < l.Count; i++) list.Children.Add(Row(l[i]));
            if (l.Count == 0) { var t = Ui.Text("Add tasks on the calendar page of the notch.", 12, Theme.Dim, false); t.TextWrapping = TextWrapping.Wrap; list.Children.Add(t); }
        }
        static Button Row(Todo t)
        {
            var g = new Grid { Width = 180 };
            g.Cols(17, 9, -1);
            var box = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5), BorderThickness = new Thickness(1.6), BorderBrush = Theme.Solid(Theme.Disk) };
            if (t.Done) { box.Background = Theme.Solid(Theme.Disk); box.Child = Ui.Icon("check", 9, StateTile.OnAccent); }
            g.Children.Add(box.At(0, 0));
            var x = Ui.Text(t.Text, 12.5, t.Done ? (Brush)Theme.Faint : Theme.Text, false);
            if (t.Done) x.TextDecorations = TextDecorations.Strikethrough;
            g.Children.Add(x.At(0, 2));
            var b = new Button { Style = (Style)Theme.Res["Ghost"], Height = 32, Content = g };
            AutomationProperties.SetName(b, (t.Done ? "Reopen " : "Complete ") + t.Text);
            b.Click += delegate { Todos.Toggle(t); };
            return b;
        }
    }

    internal sealed class BatteryWidget : Widget
    {
        readonly GlowRing ring = new GlowRing(116, 11, 0xFF9BF5A8, 0xFF22C268);
        readonly TextBlock pct = Mid(Big(33, Theme.Text)), state = Mid(Ui.Text("", 12, Theme.Dim, false));
        static readonly Brush Good = Theme.Solid(0xFF4FD69C), Fair = Theme.Solid(0xFFFFB454), Bad = Theme.Solid(0xFFFF7A7A);
        readonly Glyph icon = Ui.Icon("battery", 17, Good);
        public BatteryWidget()
        {
            this.Rows(-1, 18);
            Pad = 12;
            var g = new Grid();
            g.Children.Add(ring);
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            p.Children.Add(icon.With(0, 4, 0, 0));
            p.Children.Add(pct.With(0, -5, 0, 0));
            g.Children.Add(p);
            Children.Add(g.At(0, 0));
            Children.Add(state.At(1, 0));
        }
        public override void Update()
        {
            var s = App.Sys;
            bool low = s.HasBattery && !s.Plugged && s.BatteryPct <= 20, mid = s.HasBattery && !s.Plugged && s.BatteryPct <= 45;
            ring.Colours(low ? 0xFFFF9A8A : mid ? 0xFFFFE07A : 0xFF9BF5A8, low ? 0xFFF0384B : mid ? 0xFFFF9F2E : 0xFF22C268);
            icon.Foreground = low ? Bad : mid ? Fair : Good;
            ring.Set(s.HasBattery ? s.BatteryPct / 100.0 : 1);
            pct.Text = s.HasBattery ? s.BatteryPct + "%" : "AC";
            icon.Text = !s.HasBattery || (s.Plugged && !s.Charging) ? "plug" : s.Charging ? "bolt" : "battery";
            state.Text = State(s);
        }

        /// <summary>The same words everywhere the battery is shown.</summary>
        public static string State(SystemMonitor s)
        {
            if (!s.HasBattery) return "No battery";
            if (s.Charging) return "Charging";
            if (s.Plugged) return s.BatteryPct >= 95 ? "Full, plugged in" : "Plugged in, not charging";
            return s.BatteryPct <= 20 ? "Low, plug in soon" : "On battery";
        }
    }

    internal sealed class SystemWidget : Widget
    {
        readonly GlowRing outer = new GlowRing(112, 12, 0xFF7FD0FF, 0xFF2F7BFF), inner = new GlowRing(80, 12, 0xFFE0A6FF, 0xFF8B4DFF);
        readonly TextBlock cpu = Ui.Text("", 12.5, Theme.Text, true), mem = Ui.Text("", 12.5, Theme.Text, true);
        public SystemWidget()
        {
            Pad = 11;
            this.Rows(-1, 22);
            var g = new Grid();
            g.Children.Add(outer);
            g.Children.Add(inner);
            var chip = Ui.Icon("chart", 19, Theme.Text);
            chip.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(chip);
            Children.Add(g.At(0, 0));
            var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
            Label(p, "CPU ", 0xFF6DB8FF, cpu);
            Label(p, "RAM ", 0xFFC08CFF, mem);
            ((FrameworkElement)p.Children[1]).Margin = new Thickness(0, 0, 11, 0);
            Children.Add(p.At(1, 0));
        }
        static void Label(StackPanel p, string s, uint c, TextBlock value) { p.Children.Add(Ui.Text(s, 12, Theme.Solid(c), true)); p.Children.Add(value); }
        public override void Update()
        {
            cpu.Text = Math.Round(App.Sys.CpuPct * 100) + "%"; mem.Text = Math.Round(App.Sys.MemPct * 100) + "%";
            outer.Set(App.Sys.CpuPct); inner.Set(App.Sys.MemPct);
        }
    }

    internal sealed class MonthWidget : Widget
    {
        DateTime shown;
        public MonthWidget() { Pad = 12; }
        public override void Update() { if (shown != DateTime.Today) Build(); }
        public override void Second() { if (shown != DateTime.Today) Build(); }
        void Build()
        {
            shown = DateTime.Today;
            Children.Clear();
            RowDefinitions.Clear();
            this.Rows(20, 17, -1);
            var year = Ui.Text(shown.Year.ToString(), 12, Theme.Dim, false);
            year.HorizontalAlignment = HorizontalAlignment.Right;
            Children.Add(Ui.Text(shown.ToString("MMMM"), 13.5, Theme.Solid(0xFFFF7683), true).With(5, 0, 0, 0).At(0, 0));
            Children.Add(year.With(0, 0, 5, 0).At(0, 0));
            var f = CultureInfo.CurrentCulture.DateTimeFormat;
            var names = new UniformGrid { Columns = 7 };
            for (int i = 0; i < 7; i++) names.Children.Add(Mid(Ui.Text(Ui.Start(f.AbbreviatedDayNames[((int)f.FirstDayOfWeek + i) % 7], 1), 10, Theme.Faint, true)));
            Children.Add(names.At(1, 0));
            var first = shown.AddDays(1 - shown.Day);
            int skip = ((int)first.DayOfWeek - (int)f.FirstDayOfWeek + 7) % 7, n = DateTime.DaysInMonth(shown.Year, shown.Month);
            var days = new UniformGrid { Columns = 7, Rows = (skip + n + 6) / 7 };
            for (int i = 0; i < skip; i++) days.Children.Add(new Grid());
            for (int d = 1; d <= n; d++)
            {
                bool today = d == shown.Day;
                bool past = d < shown.Day, rest = shown.AddDays(d - shown.Day).DayOfWeek == DayOfWeek.Sunday;
                var t = Mid(Ui.Text(d.ToString(), 11, past ? (Brush)Theme.Dim : rest && !today ? Theme.Solid(0xFFFF9AA4) : Theme.Text, today));
                days.Children.Add(new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = today ? Paint.Fade(90, 0xFFFF7683, 0xFFE8304A) : null, Child = t });
            }
            Children.Add(days.At(2, 0));
        }
    }

    internal sealed class NotesWidget : Widget
    {
        static readonly string FilePath = IOPath.Combine(Settings.Folder, "notes.txt");
        readonly TextBlock text = Ui.Text("", 13, Paint.Ink, false);
        DateTime stamp = DateTime.MaxValue;
        public NotesWidget()
        {
            Wide = true;
            Scene = new PadScene();
            this.Rows(36, -1);
            Pad = 0;
            Children.Add(Ui.Text("Notes", 13.5, Theme.Solid(0xFF5B4206), true).With(17, 0, 0, 0).At(0, 0));
            text.LineHeight = 19;
            text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            text.TextWrapping = TextWrapping.Wrap;
            text.VerticalAlignment = VerticalAlignment.Top;
            Children.Add(text.With(17, 11, 17, 8).At(1, 0));
        }
        public override void Update() { Read(); }
        public override void Second() { if (DateTime.Now.Second % 3 == 0) Read(); }
        void Read()
        {
            try
            {
                var t = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
                if (t == stamp) return;
                stamp = t;
                var s = t == DateTime.MinValue ? "" : File.ReadAllText(FilePath);
                text.Text = s.Trim().Length == 0 ? "What you write on the notes page of the notch shows up here." : s.Substring(0, Math.Min(600, s.Length));
            }
            catch (IOException) { }
        }
    }

    internal sealed class PhotoWidget : Widget
    {
        readonly Border a = new Border(), b = new Border { Opacity = 0 };
        readonly StackPanel empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        string folder;
        string[] files = new string[0];
        int at = -1, wait;
        public PhotoWidget()
        {
            Pad = 0;
            empty.Children.Add(Ui.Icon("image", 24, Theme.Dim));
            empty.Children.Add(Mid(Ui.Text("Choose a folder", 12, Theme.Dim, false)).With(0, 8, 0, 0));
            Children.Add(empty);
            Children.Add(a);
            Children.Add(b);
        }
        public override void Update()
        {
            if (folder == Settings.PhotoFolder) return;
            folder = Settings.PhotoFolder;
            try { files = Directory.Exists(folder) ? Array.FindAll(Directory.GetFiles(folder), f => ".jpg.jpeg.png.bmp".IndexOf(IOPath.GetExtension(f).ToLowerInvariant()) >= 0 && IOPath.GetExtension(f).Length > 1) : new string[0]; }
            catch (Exception ex) { Log.Write(ex); files = new string[0]; }
            at = -1;
            a.Background = b.Background = null;
            empty.Visibility = files.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            Next();
        }
        public override void Second() { if (files.Length > 1 && ++wait >= 30) Next(); }
        async void Next()
        {
            wait = 0;
            if (files.Length == 0) return;
            var f = files[at = (at + 1) % files.Length];
            BitmapImage img = null;
            await Task.Run(delegate
            {
                try
                {
                    var i = new BitmapImage();
                    i.BeginInit();
                    i.CacheOption = BitmapCacheOption.OnLoad;
                    i.DecodePixelHeight = 420;
                    i.UriSource = new Uri(f);
                    i.EndInit();
                    i.Freeze();
                    img = i;
                }
                catch { }
            });
            if (img == null) return;
            a.Background = b.Background;
            b.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
            b.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.9)));
        }
    }

    /// <summary>One widget on the desktop, behind every program window.</summary>
    internal sealed class WidgetWindow : Window
    {
        public readonly string Id;
        readonly Widget view;
        readonly Image pane = new Image { Stretch = Stretch.Fill };
        readonly Grid body = new Grid { Background = Brushes.Transparent };
        byte[] mask;
        float[] edge;
        int maskW, maskH;
        string made;
        bool queued;
        IntPtr hwnd;
        int x, y;                  // screen pixels
        bool drag, moved, covered;
        Native.POINT grab;
        double W { get { return view.Wide ? Widget.Cell * 2 + Widget.Gap : Widget.Cell; } }

        public WidgetWindow(string id, int x, int y)
        {
            Id = id;
            this.x = x;
            this.y = y;
            view = Widgets.Create(id);
            Title = "Vecto Widget";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Background = null;
            ShowInTaskbar = false;
            ShowActivated = false;
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = W;
            Height = Widget.Cell;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(this, Widgets.Label(id) + " widget");

            body.Children.Add(pane);
            view.Margin = new Thickness(view.Pad);
            var inner = new Grid { Clip = Paint.Smooth(new Rect(0.5, 0.5, W - 1, Widget.Cell - 1), Corner) };
            inner.Children.Add(view);
            body.Children.Add(inner);
            if (view.Scene != null)
            {
                view.Scene.Alive = true;
                view.Scene.Redraw += delegate
                {
                    if (queued) return;
                    queued = true;
                    Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(delegate { queued = false; made = null; Backdrop(); }));
                };
            }
            Content = body;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            Overlay.NoActivate(hwnd, true);
            Overlay.Transparent(hwnd);
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
            // Owned by the desktop, so "Show desktop" leaves widgets in place.
            var desk = Native.FindWindow("Progman", null);
            if (desk != IntPtr.Zero) Native.SetOwner(hwnd, desk);
            Move();
            Wallpaper.Changed += Backdrop;
            Backdrop();
            Refresh();
        }

        protected override void OnClosed(EventArgs e) { Wallpaper.Changed -= Backdrop; base.OnClosed(e); }

        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x46)            // always goes to the back when Windows wants to raise it
            {
                var p = (Native.WINDOWPOS)System.Runtime.InteropServices.Marshal.PtrToStructure(lp, typeof(Native.WINDOWPOS));
                if ((p.flags & Native.SWP_NOZORDER) == 0) { p.after = new IntPtr(1); System.Runtime.InteropServices.Marshal.StructureToPtr(p, lp, false); }
            }
            return IntPtr.Zero;
        }

        void Move() { Native.SetWindowPos(hwnd, new IntPtr(1), x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); }

        public Native.RECT Area { get { Native.RECT r; Native.GetWindowRect(hwnd, out r); return r; } }

        const double Corner = 38;           // how far a corner reaches along each side

        /// <summary>Makes the glass for the place the widget lies on now.</summary>
        void Backdrop()
        {
            if (hwnd == IntPtr.Zero) return;
            Native.RECT s = Widgets.Screen(x, y), r = Area;
            if (r.Width < 10 || r.Height < 10) return;
            Glass(Wallpaper.Soft, new Rect((r.Left - s.Left) / (double)s.Width, (r.Top - s.Top) / (double)s.Height, r.Width / (double)s.Width, r.Height / (double)s.Height), r.Width, r.Height);
        }

        /// <summary>part: the place on the wallpaper, in shares of the screen. w and h: size in pixels.</summary>
        void Glass(BitmapSource wall, Rect part, int w, int h)
        {
            var key = part + "/" + w + "/" + view.Top + view.Low + (wall == null ? 0 : wall.GetHashCode());
            if (key == made) return;
            made = key;
            double k = w / W;
            if (mask == null || maskW != w || maskH != h)
            {
                maskW = w; maskH = h;
                edge = null;
                mask = LiquidGlass.Mask(Paint.Smooth(new Rect(0.5, 0.5, w - 1, h - 1), Corner * k), null, new Int32Rect(0, 0, w, h));
            }
            // Plain widgets show what lies beside them in their bent edge, so they need some of it.
            int m = view.Scene == null ? (int)(34 * k) : 0;
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.Linear);
            using (var dc = v.RenderOpen())
            {
                var all = new Rect(0, 0, w + 2 * m, h + 2 * m);
                dc.DrawRectangle(Theme.Solid(0xFF202531), null, all);
                double light = 0.4;
                if (wall != null)
                {
                    dc.DrawImage(wall, all);
                    dc.DrawImage(wall, new Rect(m - part.X / part.Width * w, m - part.Y / part.Height * h, w / part.Width, h / part.Height));
                    light = Light(wall, part);
                }
                if (view.Scene == null)
                {
                    // Dark glass gets darker over a bright wallpaper, so white text always stands out.
                    bool pale = view.Top.R > 200;
                    double a = pale ? 0.66 : 0.16 + 0.44 * light;
                    dc.DrawRectangle(new LinearGradientBrush(Theme.Alpha(view.Top, a), Theme.Alpha(view.Low, Math.Min(1, a + (pale ? -0.06 : 0.14))), 70), null, all);
                }
            }
            var t = new RenderTargetBitmap(w + 2 * m, h + 2 * m, 96, 96, PixelFormats.Pbgra32);
            t.Render(v);
            BitmapSource picture = t;
            if (view.Scene != null)
            {
                var size = new Size(W, Widget.Cell);
                view.Scene.Measure(size);
                view.Scene.Arrange(new Rect(size));
                var on = new RenderTargetBitmap(w, h, 96 * k, 96 * h / Widget.Cell, PixelFormats.Pbgra32);
                on.Render(new DrawingVisualOf(t, size).Visual);
                on.Render(view.Scene);
                picture = on;
            }
            var g = new LiquidGlass(picture, false) { Bezel = 17 * k, Bend = (view.Scene == null ? 32 : -20) * k, Rich = view.Scene == null ? 1.25 : 1, White = view.Scene == null ? 0.03 : 0, Veil = view.Scene == null ? 0.07 : 0.03, Shadow = 0 };
            pane.Source = g.Make(mask, new Int32Rect(m, m, w, h), ref edge);
        }

        /// <summary>Lets a bitmap be drawn into a target that has another resolution.</summary>
        sealed class DrawingVisualOf
        {
            public readonly DrawingVisual Visual = new DrawingVisual();
            public DrawingVisualOf(BitmapSource b, Size size) { using (var dc = Visual.RenderOpen()) dc.DrawImage(b, new Rect(size)); }
        }

        /// <summary>How bright the wallpaper is behind the widget, 0 to 1.</summary>
        static double Light(BitmapSource b, Rect part)
        {
            int x = (int)(Math.Max(0, Math.Min(0.99, part.X)) * b.PixelWidth), y = (int)(Math.Max(0, Math.Min(0.99, part.Y)) * b.PixelHeight);
            int w = Math.Max(1, Math.Min(b.PixelWidth - x, (int)(part.Width * b.PixelWidth))), h = Math.Max(1, Math.Min(b.PixelHeight - y, (int)(part.Height * b.PixelHeight)));
            var p = new byte[w * h * 4];
            b.CopyPixels(new Int32Rect(x, y, w, h), p, w * 4, 0);
            double s = 0;
            int n = 0;
            for (int i = 0; i + 2 < p.Length; i += 28, n++) s += p[i] * 0.11 + p[i + 1] * 0.59 + p[i + 2] * 0.30;
            return s / n / 255;
        }

        public void Refresh()
        {
            view.Update();
            Backdrop();
        }

        public void Second() { if (!covered) view.Second(); }

        public void Cover()
        {
            bool c = DesktopWatch.Hides(Area);
            if (c == covered) return;
            covered = c;
            view.Rest(c);
            if (!c) Refresh();
        }

        // ---- moving ----------------------------------------------------------------------------

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Native.GetCursorPos(out grab);
            grab.X -= x;
            grab.Y -= y;
            moved = false;
            drag = CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!drag) return;
            Native.POINT p;
            Native.GetCursorPos(out p);
            int nx = p.X - grab.X, ny = p.Y - grab.Y;
            if (!moved && Math.Abs(nx - x) + Math.Abs(ny - y) < 6) return;
            moved = true;
            x = nx;
            y = ny;
            Move();
            if (view.Scene == null) Backdrop();         // a painted sky hides the wallpaper, so it can wait for the drop
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!drag) return;
            ReleaseMouseCapture();
            if (!moved) { Click(); return; }
            Widgets.Snap(this, ref x, ref y);
            Move();
            Backdrop();
            Widgets.Save();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { drag = false; }

        void Click()
        {
            if (Id == "weather" || (Id == "prayer" && !Prayer.Ready)) App.Window.Open(NotchWindow.WeatherTab, 5);
            else if (Id == "prayer") App.Window.Open(NotchWindow.TodayTab, 4);
            else if (Id == "tasks" || Id == "month" || Id == "date") App.Window.Open(NotchWindow.CalendarTab, 4);
            else if (Id == "notes") App.Window.Open(NotchWindow.Notes, 4);
            else if (Id == "system") App.Window.Open(NotchWindow.TasksTab, 4);
            else if (Id == "music") App.Window.Open(NotchWindow.MusicTab, 4);
            else if (Id == "photo" && Settings.PhotoFolder.Length == 0) Widgets.PickFolder();
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            var m = Native.CreatePopupMenu();
            if (Id == "photo") Native.AppendMenu(m, 0, new IntPtr(3), "Choose photo folder...");
            Native.AppendMenu(m, 0, new IntPtr(1), "Add or remove widgets...");
            Native.AppendMenu(m, 0, new IntPtr(2), "Remove this widget");
            Native.POINT p;
            Native.GetCursorPos(out p);
            Native.SetForegroundWindow(hwnd);
            int id = Native.TrackPopupMenu(m, 0x100, p.X, p.Y, 0, hwnd, IntPtr.Zero);
            Native.DestroyMenu(m);
            if (id == 1) App.Window.Open(NotchWindow.SettingsPage, 5);
            else if (id == 2) Widgets.Toggle(Id);
            else if (id == 3) Widgets.PickFolder();
        }

        /// <summary>The finished widget without its window, for a picture. No countdown, since it would be wrong a minute later.</summary>
        internal Grid Still(BitmapSource soft, Rect part)
        {
            view.Frozen = true;
            var g = Pose(soft, part, 1.5);
            TextOptions.SetTextFormattingMode(g, TextFormattingMode.Ideal);
            return g;
        }

        internal Grid Pose(BitmapSource soft, Rect part, double k)
        {
            if (view.Scene != null) view.Scene.Alive = false;      // a still picture: nothing moves into place
            view.Update();
            made = null;
            Glass(soft, part, (int)Math.Round(W * k), (int)Math.Round(Widget.Cell * k));
            Content = null;
            body.Width = W;
            body.Height = Widget.Cell;
            return body;
        }

        public string Saved { get { return Id + "@" + x + "," + y; } }
    }

    internal static class Widgets
    {
        public static readonly string[] Ids = { "clock", "date", "weather", "prayer", "music", "water", "tasks", "month", "battery", "system", "notes", "photo" };
        static readonly string[] Labels = { "Clock", "Date", "Weather", "Prayer", "Music", "Water", "Tasks", "Month", "Battery", "System", "Notes", "Photos" };
        public static readonly string[] Glyphs = { "clock", "calendar", "cloud", "mosque", "disc", "drop", "tasks", "calendar", "battery", "chart", "note", "image" };
        static readonly List<WidgetWindow> open = new List<WidgetWindow>();
        static readonly DispatcherTimer second = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        static bool ready;
        public static event Action Changed;

        public static string Label(string id) { return Labels[Array.IndexOf(Ids, id)]; }
        public static bool Has(string id) { return open.Exists(w => w.Id == id); }

        public static Widget Create(string id)
        {
            switch (id)
            {
                case "clock": return new ClockWidget();
                case "date": return new DateWidget();
                case "weather": return new WeatherWidget();
                case "prayer": return new PrayerWidget();
                case "music": return new MusicWidget();
                case "water": return new WaterWidget();
                case "tasks": return new TasksWidget();
                case "month": return new MonthWidget();
                case "battery": return new BatteryWidget();
                case "system": return new SystemWidget();
                case "notes": return new NotesWidget();
                default: return new PhotoWidget();
            }
        }

        /// <summary>Opens the saved widgets. Called again when Explorer restarts, which takes its owned windows down with it.</summary>
        public static void Start()
        {
            foreach (var w in open) try { w.Close(); } catch (InvalidOperationException) { }
            open.Clear();
            foreach (var s in Settings.Widgets.Split(';'))
            {
                int at = s.IndexOf('@'), comma = s.IndexOf(','), x, y;
                if (at < 1 || comma < at || Array.IndexOf(Ids, s.Substring(0, at)) < 0) continue;
                if (int.TryParse(s.Substring(at + 1, comma - at - 1), out x) && int.TryParse(s.Substring(comma + 1), out y)) Show(s.Substring(0, at), x, y);
            }
        }

        static void Show(string id, int x, int y)
        {
            var s = Screen(x, y);
            if (!ready) Hook();
            Wallpaper.Load(s.Width / (double)s.Height);
            var w = new WidgetWindow(id, x, y);
            open.Add(w);
            w.Show();
            second.Start();
        }

        static void Hook()
        {
            ready = true;
            Action all = () => { foreach (var w in open) w.Refresh(); };
            Func<string, Action> one = id => () => { foreach (var w in open) if (w.Id == id) w.Refresh(); };
            second.Tick += delegate { foreach (var w in open) w.Second(); };
            DesktopWatch.Changed += delegate { foreach (var w in open) w.Cover(); };
            App.Media.Changed += one("music");
            Weather.Changed += one("weather");
            Weather.Changed += one("prayer");
            Water.Changed += one("water");
            Todos.Changed += one("tasks");
            App.Sys.Updated += delegate { foreach (var w in open) if (w.Id == "system" || w.Id == "battery") w.Refresh(); };
            Settings.Changed += all;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category == Microsoft.Win32.UserPreferenceCategory.Desktop) Application.Current.Dispatcher.BeginInvoke(new Action(delegate { if (open.Count > 0) { var r = Screen(0, 0); Wallpaper.Load(r.Width / (double)r.Height); } }));
            };
        }

        /// <summary>A good first set, placed side by side.</summary>
        public static void Starter()
        {
            foreach (var id in new[] { "weather", "prayer", "music", "clock", "date", "system" })
                if (!Has(id)) Toggle(id);
        }

        public static void Clear() { foreach (var w in open.ToArray()) Toggle(w.Id); }

        public static void Toggle(string id)
        {
            var w = open.Find(o => o.Id == id);
            if (w != null) { open.Remove(w); w.Close(); }
            else
            {
                var p = Free(Create(id).Wide);
                Show(id, p.X, p.Y);
            }
            if (open.Count == 0) second.Stop();
            Save();
            if (Changed != null) Changed();
        }

        public static void Save()
        {
            Settings.Widgets = string.Join(";", open.ConvertAll(w => w.Saved));
            Settings.Save();
        }

        static double Scale(Native.RECT s)
        {
            uint a, b;
            var m = Native.MonitorFromPoint(new Native.POINT { X = s.Left + 1, Y = s.Top + 1 }, 2);
            return Native.GetDpiForMonitor(m, 0, out a, out b) == 0 ? a / 96.0 : 1;
        }

        public static Native.RECT Screen(int x, int y)
        {
            var i = new Native.MONITORINFO { cbSize = 40 };
            Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = x + 20, Y = y + 20 }, 2), ref i);
            return i.rcMonitor;
        }

        /// <summary>First free place, filling columns from the right side of the main screen.</summary>
        static Native.POINT Free(bool wide)
        {
            var s = NotchWindow.Monitors(null)[0].rcMonitor;
            double k = Scale(s);
            int step = (int)Math.Round((Widget.Cell + Widget.Gap) * k), size = (int)Math.Round(Widget.Cell * k), edge = (int)(28 * k), top = s.Top + (int)(56 * k);
            for (int col = wide ? 1 : 0; s.Right - edge - size - col * step > s.Left; col++)
                for (int y = top; y + size < s.Bottom - (int)(90 * k); y += step)
                {
                    int x = s.Right - edge - size - col * step, w = wide ? size + step : size;
                    var r = new Native.RECT { Left = x, Top = y, Right = x + w, Bottom = y + size };
                    if (!open.Exists(o => Hit(o.Area, r))) return new Native.POINT { X = x, Y = y };
                }
            return new Native.POINT { X = s.Left + edge, Y = top };
        }

        static bool Hit(Native.RECT a, Native.RECT b) { return a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top; }

        /// <summary>Lines a dropped widget up with its neighbours and keeps it on the screen.</summary>
        public static void Snap(WidgetWindow w, ref int x, ref int y)
        {
            var a = w.Area;
            var s = Screen(x, y);
            double k = Scale(s);
            int near = (int)(18 * k), gap = (int)Math.Round(Widget.Gap * k), bx = near, by = near, nx = x, ny = y;
            foreach (var o in open)
            {
                if (o == w) continue;
                var r = o.Area;
                foreach (int c in new[] { r.Left, r.Right + gap, r.Left - gap - a.Width, r.Right - a.Width }) if (Math.Abs(c - x) < bx) { bx = Math.Abs(c - x); nx = c; }
                foreach (int c in new[] { r.Top, r.Bottom + gap, r.Top - gap - a.Height, r.Bottom - a.Height }) if (Math.Abs(c - y) < by) { by = Math.Abs(c - y); ny = c; }
            }
            x = Math.Max(s.Left, Math.Min(s.Right - a.Width, nx));
            y = Math.Max(s.Top, Math.Min(s.Bottom - a.Height, ny));
        }

        public static void PickFolder()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose any photo in the folder you want to show", Filter = "Photos|*.jpg;*.jpeg;*.png;*.bmp" };
            if (d.ShowDialog() != true) return;
            Settings.PhotoFolder = IOPath.GetDirectoryName(d.FileName);
            Settings.Save();
        }
    }
}
