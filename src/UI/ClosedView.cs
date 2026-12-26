using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>What the small notch shows: volume, then a message, then the timer, then music, then the clock.</summary>
    internal sealed class ClosedView : Grid
    {
        enum View { None, Idle, Media, Timer, Volume, Message, Eyes }

        readonly Grid idle = Row(), media = Row(), timer = Row(), volume = Row(), message = Row(), eyes = Row();
        readonly Eyes pair = new Eyes();
        readonly TextBlock clock = Ui.Text("", 12.5, Theme.Text, true), cpu = Ui.Text("0%", 11.5, Theme.Dim, true);
        readonly Ring cpuRing = new Ring(14, 2.5, Theme.Cpu, null), timerRing = new Ring(15, 2.5, Theme.Disk, null);
        readonly Border art = new Border { Width = 21, Height = 21, CornerRadius = new CornerRadius(6), Background = Theme.Track };
        readonly Glyph note = Ui.Icon("music", 11, Theme.Dim);
        readonly TextBlock song = Ui.Text("", 12, Theme.Text, true);
        readonly Bars bars = new Bars();
        readonly TextBlock left = Ui.Text("", 12.5, Theme.Text, true), said = Ui.Text("", 12, Theme.Text, true);
        readonly Glyph volIcon = Ui.Icon("vol3", 14, Theme.Text);
        readonly TextBlock volText = Ui.Text("", 11.5, Theme.Dim, true);
        readonly SliderBar volBar = new SliderBar { Interactive = false, Cursor = null };
        readonly DispatcherTimer meter = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(45) };
        readonly DispatcherTimer expire = new DispatcherTimer();

        View view = View.None;
        bool away;
        DateTime volUntil, msgUntil, songUntil;
        string lastSong = "";
        public double WantedWidth = 190;
        /// <summary>True while something short is on show, which is allowed to come out over a window.</summary>
        public bool Busy;
        public event Action WidthChanged;

        static Grid Row() { return new Grid { Margin = new Thickness(14, 0, 14, 0), Opacity = 0, Visibility = Visibility.Collapsed }; }

        public ClosedView()
        {
            idle.Cols(0, -1, 0);
            idle.Children.Add(clock.At(0, 0));
            var stat = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            stat.Children.Add(cpuRing.With(0, 0, 6, 0));
            stat.Children.Add(cpu);
            idle.Children.Add(stat.At(0, 2));

            media.Cols(0, -1, 0);
            media.Margin = new Thickness(9, 0, 13, 0);
            art.Child = note;
            media.Children.Add(art.At(0, 0));
            song.HorizontalAlignment = HorizontalAlignment.Center;
            media.Children.Add(song.With(10, 0, 10, 0).At(0, 1));
            media.Children.Add(bars.At(0, 2));

            timer.Cols(0, -1, 0);
            timer.Children.Add(timerRing.At(0, 0));
            timer.Children.Add(left.At(0, 2));

            volume.Cols(20, -1, 40);
            volume.Children.Add(volIcon.At(0, 0));
            volume.Children.Add(volBar.With(10, 0, 0, 0).At(0, 1));
            volText.HorizontalAlignment = HorizontalAlignment.Right;
            volume.Children.Add(volText.At(0, 2));

            said.HorizontalAlignment = HorizontalAlignment.Center;
            message.Children.Add(said);

            eyes.Children.Add(pair);

            foreach (var g in new[] { idle, media, timer, volume, message, eyes }) Children.Add(g);

            meter.Tick += delegate { bars.Feed(App.Audio.Peak); if (Lyrics.Lines.Count > 0) Sing(); };
            Lyrics.Changed += delegate { sung = -2; };
            expire.Tick += delegate { expire.Stop(); Update(); };
            App.Media.Changed += OnMedia;
            App.Timer.Tick += delegate { if (!App.Window.Expanded) Update(); };
            IsVisibleChanged += delegate { SetMeter(); };
            UpdateClock();
            Update();
        }

        void OnMedia()
        {
            var m = App.Media;
            var brush = m.Art == null ? null : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill };
            art.Background = (Brush)brush ?? Theme.Track;
            note.Visibility = m.Art == null ? Visibility.Visible : Visibility.Collapsed;
            bars.Fill = m.Art == null ? (Brush)Theme.Accent : Theme.Solid(m.Tint);
            bars.InvalidateVisual();
            if (m.Playing && m.Title.Length > 0 && m.Title != lastSong)
            {
                lastSong = m.Title;
                song.Text = m.Title;
                songUntil = DateTime.UtcNow.AddSeconds(3);     // a new track shows its name for a moment
                ExpireIn(3.05);
            }
            Update();
        }

        void ExpireIn(double seconds)
        {
            expire.Stop();
            expire.Interval = TimeSpan.FromSeconds(seconds);
            expire.Start();
        }

        public void ShowVolume()
        {
            var a = App.Audio;
            volIcon.Text = a.Muted || a.Volume < 0.005 ? "vol0" : a.Volume < 0.34 ? "vol1" : a.Volume < 0.67 ? "vol2" : "vol3";
            volText.Text = a.Muted ? "Muted" : Math.Round(a.Volume * 100) + "%";
            volBar.Fill = a.Muted ? Theme.Faint : Theme.Text;
            volBar.Value = a.Volume;
            volBar.InvalidateVisual();
            volUntil = DateTime.UtcNow.AddSeconds(1.6);
            ExpireIn(1.65);
            Update();
        }

        int sung = -2;

        /// <summary>Puts the line being sung in the notch.</summary>
        void Sing()
        {
            int n = Lyrics.Now();
            if (n == sung) return;
            sung = n;
            if (n < 0 || DateTime.UtcNow < songUntil) return;
            song.Text = Lyrics.Lines[n].Text;
            Update();
        }

        public void ShowMessage(string s, double seconds)
        {
            said.Text = s;
            msgUntil = DateTime.UtcNow.AddSeconds(seconds);
            ExpireIn(seconds + 0.05);
            Update();
        }

        public void Update()
        {
            var now = DateTime.UtcNow;
            View v = View.Idle;
            double width = Settings.IdleContent == 0 ? 176 : Settings.IdleContent == 1 ? 104 : 124;
            if (now < volUntil) { v = View.Volume; width = 262; }
            else if (now < msgUntil) { v = View.Message; width = 250; }
            else if (App.Timer.Running)
            {
                v = View.Timer;
                width = 150;
                left.Text = Ui.Time(App.Timer.Left + TimeSpan.FromSeconds(0.999));
                timerRing.Set(App.Timer.Part, false);
            }
            else if (App.Media.Playing)
            {
                v = View.Media;
                bool named = now < songUntil;
                bool line = Settings.Lyrics && sung >= 0 && song.Text.Length > 0 && Lyrics.Lines.Count > 0;
                song.Opacity = named || line ? 1 : 0;
                width = line && !named ? 360 : named ? 300 : 168;
            }
            else if (Settings.Eyes && away) { v = View.Eyes; width = 104; }
            if (v == View.Idle)
            {
                bool both = Settings.IdleContent == 0;
                ((UIElement)idle.Children[1]).Visibility = both ? Visibility.Visible : Visibility.Collapsed;
                clock.Visibility = Settings.IdleContent == 2 ? Visibility.Hidden : Visibility.Visible;
                Grid.SetColumnSpan(clock, both ? 1 : 3);
                clock.HorizontalAlignment = both ? HorizontalAlignment.Left : HorizontalAlignment.Center;
                UpdateClock();
            }
            if (v != view)
            {
                Fade(Of(view), 0);
                view = v;
                Fade(Of(view), 1);
                SetMeter();
            }
            bool busy = now < volUntil || now < msgUntil || (v == View.Media && now < songUntil);
            if (width == WantedWidth && busy == Busy) return;
            Busy = busy;
            WantedWidth = width;
            if (WidthChanged != null) WidthChanged();
        }

        Grid Of(View v)
        {
            switch (v)
            {
                case View.Idle: return idle;
                case View.Media: return media;
                case View.Timer: return timer;
                case View.Volume: return volume;
                case View.Message: return message;
                case View.Eyes: return eyes;
                default: return null;
            }
        }

        static void Fade(Grid g, double to)
        {
            if (g == null) return;
            if (to > 0) g.Visibility = Visibility.Visible;
            var a = new DoubleAnimation(to, TimeSpan.FromSeconds(to > 0 ? 0.22 : 0.1));
            if (to == 0) a.Completed += delegate { if (g.Opacity < 0.01) g.Visibility = Visibility.Collapsed; };
            g.BeginAnimation(OpacityProperty, a);
        }

        void SetMeter() { meter.IsEnabled = IsVisible && view == View.Media && Settings.Visualizer; }

        public void UpdateClock()
        {
            // Called once a second: after a minute without a key or the mouse, the eyes come out.
            bool a = Native.IdleSeconds() > 60;
            if (a != away) { away = a; Update(); pair.Awake(a && Settings.Eyes); }
            if (away) { pair.Blink(); if (view == View.Eyes) return; }
            var t = Ui.Clock(DateTime.Now);
            if (clock.Text != t) clock.Text = t;
        }

        public void UpdateStats()
        {
            if (view != View.Idle || Settings.IdleContent != 0) return;
            var t = Math.Round(App.Sys.CpuPct * 100) + "%";
            if (cpu.Text == t) return;
            cpu.Text = t;
            cpuRing.Set(App.Sys.CpuPct, false);
        }
    }

    /// <summary>Two eyes that look around and blink now and then.</summary>
    internal sealed class Eyes : FrameworkElement
    {
        readonly Spring lid = new Spring(1, 0.16, 1, 0.01), look = new Spring(0, 0.4, 0.9, 0.05);
        readonly Random rnd = new Random();
        int wait = 3;

        public Eyes() { Width = 60; Height = 22; }
        public void Awake(bool on) { lid.Snap(1); look.Snap(0); wait = 3; InvalidateVisual(); }

        /// <summary>Called every second. Most of the time it does nothing.</summary>
        public void Blink()
        {
            if (!IsVisible || --wait > 0) return;
            wait = 3 + rnd.Next(4);
            if (rnd.Next(3) == 0) look.Target = rnd.Next(-1, 2) * 7;
            else lid.Target = 0.08;
            Ticker.Add(Step);
        }

        bool Step(double dt)
        {
            bool m = lid.Step(dt) | look.Step(dt);
            if (lid.Target < 1 && lid.Value < 0.14) { lid.Target = 1; m = true; }
            InvalidateVisual();
            return m;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double h = 15 * lid.Value;
            foreach (var x in new[] { 18, 42 }) dc.DrawRoundedRectangle(Theme.Text, null, new Rect(x - 4.5 + look.Value, 11 - h / 2, 9, h), 4.5, Math.Min(4.5, h / 2));
        }
    }

    internal sealed class BatteryView : FrameworkElement
    {
        int shown = -1;
        bool charging;

        public BatteryView() { Height = 14; VerticalAlignment = VerticalAlignment.Center; }

        public void Update()
        {
            var s = App.Sys;
            Visibility = s.HasBattery ? Visibility.Visible : Visibility.Collapsed;
            if (shown == s.BatteryPct && charging == s.Charging) return;
            shown = s.BatteryPct;
            charging = s.Charging;
            Width = 60;
            ToolTip = charging ? "Plugged in" : "On battery";
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var t = Ui.Ft(shown + "%", Theme.Semi, 11.5, Theme.Dim, 0, ppd);
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Width, Height));
            dc.DrawText(t, new Point(31 - t.Width, (Height - t.Height) / 2));
            Brush fill = charging ? Theme.Solid(Theme.Gpu) : shown <= 20 ? Theme.Danger : Theme.Text;
            dc.DrawRoundedRectangle(Theme.Track, null, new Rect(36, 1.5, 21, 11), 3.5, 3.5);
            dc.DrawRoundedRectangle(fill, null, new Rect(38, 3.5, Math.Max(2, 17 * shown / 100.0), 7), 1.8, 1.8);
            dc.DrawRoundedRectangle(Theme.Track, null, new Rect(58, 5, 1.8, 4), 0.9, 0.9);
        }
    }
}
