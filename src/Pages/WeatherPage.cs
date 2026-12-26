using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace VectoNotch
{
    internal sealed class WeatherPage : NotchPage
    {
        readonly Grid main = new Grid(), setup = new Grid();
        readonly SkyIcon icon = new SkyIcon(92);
        readonly TextBlock temp = Ui.Text("", 46, Theme.Text, true), what = Ui.Text("", 14, Theme.Text, true), range = Ui.Text("", 12, Theme.Dim, false);
        readonly TextBlock feels = Ui.Text("", 12.5, Theme.Text, true), wind = Ui.Text("", 12.5, Theme.Text, true), humid = Ui.Text("", 12.5, Theme.Text, true);
        readonly Button city;
        readonly UniformGrid hours = new UniformGrid { Rows = 1 };
        readonly Grid days = new Grid();

        public WeatherPage()
        {
            Body = 270;
            main.Rows(110, 10, -1);
            var now = new Grid();
            now.Cols(104, 14, 0, 16, -1, 150);
            now.Children.Add(icon.At(0, 0));
            now.Children.Add(temp.At(0, 2));
            var w = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            w.Children.Add(what);
            w.Children.Add(range.With(0, 2, 0, 0));
            now.Children.Add(w.At(0, 4));
            var side = new Grid { VerticalAlignment = VerticalAlignment.Center };
            side.Rows(30, 4, 19, 19, 19);
            side.Cols(-1, 0);
            city = Ui.TextButton("", false, delegate { Setup(setup.Visibility != Visibility.Visible); });
            city.HorizontalAlignment = HorizontalAlignment.Right;
            city.ToolTip = "Change city";
            Grid.SetColumnSpan(city, 2);
            side.Children.Add(city);
            int row = 2;
            foreach (var p in new[] { Tuple.Create("Feels like", feels), Tuple.Create("Wind", wind), Tuple.Create("Humidity", humid) })
            {
                side.Children.Add(Ui.Text(p.Item1, 12, Theme.Dim, false).At(row, 0));
                side.Children.Add(p.Item2.At(row++, 1));
            }
            now.Children.Add(side.At(0, 5));
            main.Children.Add(Ui.Card(now, 10).At(0, 0));

            var low = new Grid();
            low.Cols(-1, 10, 236);
            low.Children.Add(Ui.Card(hours, 10).At(0, 0));
            low.Children.Add(Ui.Card(days, 12).At(0, 2));
            main.Children.Add(low.At(2, 0));
            Children.Add(main);

            var s = new StackPanel { Width = 380, VerticalAlignment = VerticalAlignment.Center };
            var h = Ui.Text("Where are you?", 15, Theme.Text, true);
            h.HorizontalAlignment = HorizontalAlignment.Center;
            var t = Ui.Text("The city is sent to open-meteo.com for the forecast. Prayer times are worked out on this PC.", 12, Theme.Dim, false);
            t.TextWrapping = TextWrapping.Wrap;
            t.TextAlignment = TextAlignment.Center;
            s.Children.Add(h);
            s.Children.Add(t.With(0, 4, 0, 12));
            s.Children.Add(new CityPicker(delegate { Setup(false); }));
            setup.Children.Add(s);
            Children.Add(setup);
            Weather.Changed += Update;
            Setup(Settings.City.Length == 0);
        }

        public override void Shown() { Setup(Settings.City.Length == 0); Update(); }

        void Setup(bool on)
        {
            setup.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            main.Visibility = on ? Visibility.Hidden : Visibility.Visible;
        }

        void Update()
        {
            city.Content = Settings.City.Length == 0 ? "Choose city" : Settings.City;
            what.Text = Weather.Known ? Weather.Describe(Weather.Code) : "Getting the forecast...";
            hours.Children.Clear();
            days.Children.Clear();
            days.RowDefinitions.Clear();
            if (!Weather.Known) { temp.Text = range.Text = feels.Text = wind.Text = humid.Text = ""; icon.Set(2, false); return; }
            icon.Set(Weather.Code, Weather.Night);
            temp.Text = Weather.Degrees(Weather.Temp);
            range.Text = "High " + Weather.Degrees(Weather.Days[0].High) + "   Low " + Weather.Degrees(Weather.Days[0].Low);
            feels.Text = Weather.Degrees(Weather.Feels);
            wind.Text = Math.Round(Weather.Wind) + " km/h";
            humid.Text = Math.Round(Weather.Humidity) + "%";
            for (int i = 0; i < 7 && i < Weather.Hours.Count; i++) hours.Children.Add(Hour(Weather.Hours[i], 28));

            double lo = double.MaxValue, hi = double.MinValue;
            int n = Math.Min(5, Weather.Days.Count);
            for (int i = 0; i < n; i++) { lo = Math.Min(lo, Weather.Days[i].Low); hi = Math.Max(hi, Weather.Days[i].High); }
            for (int i = 0; i < n; i++)
            {
                var d = Weather.Days[i];
                days.Rows(-1);
                var g = new Grid();
                g.Cols(46, 26, 32, -1, 32);
                g.Children.Add(Ui.Text(i == 0 ? "Today" : d.Time.ToString("ddd"), 12, Theme.Text, i == 0).At(0, 0));
                var ic = new SkyIcon(20);
                ic.Set(d.Code, false);
                g.Children.Add(ic.At(0, 1));
                var a = Ui.Text(Weather.Degrees(d.Low), 12, Theme.Dim, false);
                a.HorizontalAlignment = HorizontalAlignment.Right;
                g.Children.Add(a.At(0, 2));
                g.Children.Add(new Span(lo, hi, d.Low, d.High).With(8, 0, 4, 0).At(0, 3));
                var b = Ui.Text(Weather.Degrees(d.High), 12, Theme.Text, true);
                b.HorizontalAlignment = HorizontalAlignment.Right;
                g.Children.Add(b.At(0, 4));
                days.Children.Add(g.At(i, 0));
            }
        }

        internal static StackPanel Hour(Forecast f, double size)
        {
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = Ui.Text(Settings.Clock24 ? f.Time.ToString("HH") : f.Time.ToString("h tt", CultureInfo.InvariantCulture), 11, Theme.Dim, false);
            var i = new SkyIcon(size);
            i.Set(f.Code, f.Night);
            var v = Ui.Text(Weather.Degrees(f.High), 13, Theme.Text, true);
            t.HorizontalAlignment = v.HorizontalAlignment = HorizontalAlignment.Center;
            p.Children.Add(t);
            p.Children.Add(i.With(0, size * 0.28, 0, size * 0.28));
            p.Children.Add(v.With(3, 0, 0, 0));
            return p;
        }

        /// <summary>The day's low to high on the week's scale.</summary>
        sealed class Span : FrameworkElement
        {
            readonly double a, b;
            public Span(double lo, double hi, double l, double h) { double r = Math.Max(1, hi - lo); a = (l - lo) / r; b = (h - lo) / r; }
            protected override void OnRender(DrawingContext dc)
            {
                double w = ActualWidth, y = ActualHeight / 2 - 2;
                dc.DrawRoundedRectangle(Theme.Track, null, new Rect(0, y, w, 4), 2, 2);
                var f = new LinearGradientBrush(Theme.Rgb(0x6CB8FF), Theme.Rgb(0xFFC14A), 0) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(w, 0) };
                dc.DrawRoundedRectangle(f, null, new Rect(a * w, y, Math.Max(5, (b - a) * w), 4), 2, 2);
            }
        }
    }

    /// <summary>Prayer times and water.</summary>
    internal sealed class TodayPage : NotchPage
    {
        readonly TextBlock name = Ui.Text("", 15, Theme.Text, true), at = Ui.Text("", 34, Theme.Text, true), left = Ui.Text("", 12, Theme.Dim, false), place = Ui.Text("", 11.5, Theme.Faint, false);
        readonly StackPanel times = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        readonly Grid pray = new Grid(), ask = new Grid();
        readonly Ring ring = new Ring(108, 10, Theme.Rgb(0x52B6FF), null);
        readonly TextBlock drunk = Ui.Text("", 21, Theme.Text, true), goal = Ui.Text("", 11.5, Theme.Dim, false);

        public TodayPage()
        {
            Body = 226;
            this.Cols(-1, 10, 212);
            var left0 = new Grid();
            pray.Cols(158, 14, -1);
            var a = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            h.Children.Add(new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = Theme.Solid(Theme.Alpha(Theme.Gpu, 0.2)), Child = Ui.Icon("mosque", 15, Theme.Solid(Theme.Gpu)) });
            h.Children.Add(Ui.Text("Next prayer", 12, Theme.Dim, false).With(10, 0, 0, 0));
            a.Children.Add(h);
            a.Children.Add(name.With(0, 14, 0, 0));
            at.Foreground = Theme.Solid(Theme.Gpu);
            a.Children.Add(at.With(0, -4, 0, 0));
            a.Children.Add(left);
            a.Children.Add(place.With(0, 8, 0, 0));
            pray.Children.Add(a.At(0, 0));
            pray.Children.Add(times.At(0, 2));
            left0.Children.Add(pray);

            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = Ui.Text("Prayer times", 15, Theme.Text, true);
            var u = Ui.Text("Choose your city to see them. They are worked out on this PC.", 12, Theme.Dim, false);
            u.TextWrapping = TextWrapping.Wrap;
            u.TextAlignment = TextAlignment.Center;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Ui.TextButton("Choose city", true, delegate { App.Window.ShowPage(NotchWindow.WeatherTab); });
            b.HorizontalAlignment = HorizontalAlignment.Center;
            s.Children.Add(Ui.Icon("mosque", 26, Theme.Faint));
            s.Children.Add(t.With(0, 8, 0, 2));
            s.Children.Add(u);
            s.Children.Add(b.With(0, 12, 0, 0));
            ask.Children.Add(s);
            left0.Children.Add(ask);
            Children.Add(Ui.Card(left0, 16).At(0, 0));

            var w = new Grid();
            w.Rows(-1, 32);
            var r = new Grid { VerticalAlignment = VerticalAlignment.Center };
            r.Children.Add(ring);
            var inside = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            drunk.HorizontalAlignment = goal.HorizontalAlignment = HorizontalAlignment.Center;
            inside.Children.Add(Ui.Icon("drop", 14, Theme.Solid(Theme.Rgb(0x52B6FF))));
            inside.Children.Add(drunk);
            inside.Children.Add(goal.With(0, -2, 0, 0));
            r.Children.Add(inside);
            w.Children.Add(r.At(0, 0));
            var add = new Grid();
            add.Cols(32, 6, -1, 6, -1);
            var minus = Ui.IconButton("minus", 12, 32, "Take back 250 ml", () => Water.Add(-250));
            var one = Ui.TextButton("+250 ml", false, () => Water.Add(250));
            var two = Ui.TextButton("+500 ml", false, () => Water.Add(500));
            one.Padding = two.Padding = new Thickness(4, 0, 4, 0);
            add.Children.Add(minus.At(0, 0));
            add.Children.Add(one.At(0, 2));
            add.Children.Add(two.At(0, 4));
            w.Children.Add(add.At(1, 0));
            Children.Add(Ui.Card(w, 14).At(0, 2));
            Water.Changed += delegate { Refresh(); };
        }

        public override void Shown() { Refresh(); }

        public override void Refresh()
        {
            ring.Set(Water.Part, true);
            drunk.Text = Water.Litres(Water.Today);
            goal.Text = "of " + Water.Litres(Settings.WaterGoal);
            pray.Visibility = Prayer.Ready ? Visibility.Visible : Visibility.Hidden;
            ask.Visibility = Prayer.Ready ? Visibility.Hidden : Visibility.Visible;
            if (!Prayer.Ready) return;
            string n; DateTime t; int i;
            Prayer.Next(out n, out t, out i);
            var l = "in " + Prayer.Left(t);
            if (left.Text == l && place.Text == Settings.City) return;
            name.Text = n;
            at.Text = Ui.Clock(t);
            left.Text = l;
            place.Text = Settings.City;
            List(times, i, t.Date, 27, 12.5);
        }

        internal static void List(StackPanel p, int next, DateTime day, double row, double size)
        {
            p.Children.Clear();
            var all = Prayer.Of(day);
            for (int k = 0; k < 6; k++)
            {
                bool on = k == next;
                var g = new Grid { Height = row };
                g.Children.Add(Ui.Text(Prayer.Names[k], size, on ? Theme.Text : (Brush)Theme.Dim, on).With(12, 0, 0, 0));
                var v = Ui.Text(Ui.Clock(all[k]), size, on ? Theme.Text : (Brush)Theme.Dim, on);
                v.HorizontalAlignment = HorizontalAlignment.Right;
                g.Children.Add(v.With(0, 0, 12, 0));
                p.Children.Add(new Border { CornerRadius = new CornerRadius(row / 2), Background = on ? Theme.Solid(Theme.Alpha(Theme.Gpu, 0.26)) : null, Child = g });
            }
        }
    }
}
