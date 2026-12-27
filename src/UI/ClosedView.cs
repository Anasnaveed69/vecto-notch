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
        readonly BotFace face = new BotFace(0.86), listener = new BotFace(0.8), pair = new BotFace(1.12);     // beside the clock, with music, and alone when nobody is there
        readonly TextBlock clock = Ui.Text("", 12.5, Theme.Text, true), cpu = Ui.Text("0%", 11.5, Theme.Dim, true);
        readonly Ring cpuRing = new Ring(14, 2.5, Theme.Cpu, null), timerRing = new Ring(15, 2.5, Theme.Disk, null);
        readonly Border art = new Border { Width = 21, Height = 21, CornerRadius = new CornerRadius(6), Background = Theme.Track };
        readonly Glyph note = Ui.Icon("music", 11, Theme.Dim);
        readonly TextBlock song = Ui.Text("", 12, Theme.Text, true);
        readonly Bars bars = new Bars();
        readonly TextBlock left = Ui.Text("", 12.5, Theme.Text, true), said = Ui.Text("", 12, Theme.Text, true);
        readonly Glyph saidIcon = Ui.Icon("check", 14, Theme.Accent);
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
            idle.Children.Add(face.At(0, 1));

            media.Cols(0, -1, 0);
            media.Margin = new Thickness(9, 0, 13, 0);
            art.Child = note;
            media.Children.Add(art.At(0, 0));
            song.HorizontalAlignment = HorizontalAlignment.Center;
            media.Children.Add(song.With(10, 0, 10, 0).At(0, 1));
            media.Children.Add(bars.At(0, 2));
            media.Children.Add(listener.At(0, 1));

            timer.Cols(0, -1, 0);
            timer.Children.Add(timerRing.At(0, 0));
            timer.Children.Add(left.At(0, 2));

            volume.Cols(20, -1, 40);
            volume.Children.Add(volIcon.At(0, 0));
            volume.Children.Add(volBar.With(10, 0, 0, 0).At(0, 1));
            volText.HorizontalAlignment = HorizontalAlignment.Right;
            volume.Children.Add(volText.At(0, 2));

            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            line.Children.Add(saidIcon.With(0, 0, 8, 0));
            line.Children.Add(said);
            message.Children.Add(line);

            eyes.Children.Add(pair);

            foreach (var g in new[] { idle, media, timer, volume, message, eyes }) Children.Add(g);

            meter.Tick += delegate { if (Settings.Visualizer) bars.Feed(App.Audio.Peak); if (Lyrics.Lines.Count > 0) Sing(); };
            Lyrics.Changed += delegate { sung = -2; };
            expire.Tick += delegate { Expire(); };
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
                Expire();
            }
            Update();
        }

        /// <summary>
        /// Looks again when the next short-lived thing is over. There can be several at once: turning the volume
        /// during a message must not leave the message standing.
        /// </summary>
        void Expire()
        {
            expire.Stop();
            Update();
            var now = DateTime.UtcNow;
            double first = double.MaxValue;
            foreach (var t in new[] { volUntil, msgUntil, songUntil }) if (t > now) first = Math.Min(first, (t - now).TotalSeconds);
            if (first == double.MaxValue) return;
            expire.Interval = TimeSpan.FromSeconds(first + 0.05);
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
            Expire();
        }

        int sung = -2;

        /// <summary>Puts the line being sung in the notch.</summary>
        void Sing()
        {
            if (DateTime.UtcNow < songUntil) return;        // the name of the song is still on show, the line follows after it
            int n = Lyrics.Now();
            if (n == sung) return;
            sung = n;
            if (n < 0) { Update(); return; }
            song.Text = Lyrics.Lines[n].Text;
            Update();
        }

        public void ShowMessage(string s, double seconds, string glyph)
        {
            said.Text = s;
            saidIcon.Visibility = glyph == null ? Visibility.Collapsed : Visibility.Visible;
            if (glyph != null) saidIcon.Text = glyph;
            // As wide as the words need. The text takes what is left when even that is too much.
            double w = Ui.Ft(s, Theme.Semi, 12, Theme.Text, 0, VisualTreeHelper.GetDpi(this).PixelsPerDip).Width + (glyph == null ? 0 : 26);
            msgWidth = Math.Ceiling(Math.Max(190, Math.Min(460, w + 44)));
            said.MaxWidth = msgWidth - 32 - (glyph == null ? 0 : 26);
            msgUntil = DateTime.UtcNow.AddSeconds(seconds);
            Expire();
        }

        double msgWidth = 250;

        public void Update()
        {
            var now = DateTime.UtcNow;
            View v = View.Idle;
            double width = Settings.IdleContent == 0 ? Settings.Eyes ? 214 : 176 : Settings.IdleContent == 1 ? Settings.Eyes ? 140 : 104 : 124;
            if (now < volUntil) { v = View.Volume; width = 262; }
            else if (now < msgUntil) { v = View.Message; width = msgWidth; }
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
                listener.Visibility = Settings.Eyes && !named && !line ? Visibility.Visible : Visibility.Collapsed;
                width = line && !named ? 360 : named ? 300 : 168;
            }
            else if (Settings.Eyes && away) { v = View.Eyes; width = 104; }
            if (v == View.Idle)
            {
                bool both = Settings.IdleContent == 0;
                ((UIElement)idle.Children[1]).Visibility = both ? Visibility.Visible : Visibility.Collapsed;
                clock.Visibility = Settings.IdleContent == 2 ? Visibility.Collapsed : Visibility.Visible;
                bool alone = !both && !Settings.Eyes;
                Grid.SetColumnSpan(clock, alone ? 3 : 1);
                face.Visibility = Settings.Eyes ? Visibility.Visible : Visibility.Collapsed;
                face.HorizontalAlignment = Settings.IdleContent == 1 ? HorizontalAlignment.Right : HorizontalAlignment.Center;
                clock.HorizontalAlignment = !alone ? HorizontalAlignment.Left : HorizontalAlignment.Center;
                UpdateClock();
            }
            if (v != view)
            {
                Fade(Of(view), 0);
                view = v;
                Fade(Of(view), 1);
            }
            SetMeter();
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

        void SetMeter()
        {
            bool on = IsVisible && view == View.Media && (Settings.Visualizer || Settings.Lyrics);
            if (meter.IsEnabled != on) meter.IsEnabled = on;
            bars.Visibility = Settings.Visualizer ? Visibility.Visible : Visibility.Hidden;
        }

        public void UpdateClock()
        {
            // Called once a second: after a minute without a key or the mouse, the eyes come out.
            bool a = Native.IdleSeconds() > 60;
            if (a != away)
            {
                away = a;
                Update();
                if (!a) face.Feel(Mood.Wow, 0.8);           // somebody is back
            }
            if (Settings.Eyes) Mind();
            if (view == View.Eyes) return;
            var t = Ui.Clock(DateTime.Now);
            if (clock.Text != t) clock.Text = t;
        }

        bool plugged = App.Sys.Plugged;
        int hot;

        /// <summary>Once a second: what there is to feel.</summary>
        void Mind()
        {
            var s = App.Sys;
            if (s.Plugged != plugged)
            {
                plugged = s.Plugged;
                if (plugged) face.Feel(Mood.Happy, 2.5);        // food
            }
            // A short peak is nothing to moan about.
            hot = s.CpuPct > 0.85 ? Math.Min(hot + 1, 8) : Math.Max(0, hot - 2);
            face.Settle(s.HasBattery && !s.Plugged && s.BatteryPct <= 20 ? Mood.Sad : hot >= 5 ? Mood.Busy : Mood.Calm);
            pair.Settle(Native.IdleSeconds() > 180 ? Mood.Asleep : Mood.Calm);
            listener.Settle(face.Resting);
            foreach (var f in new[] { face, listener, pair }) f.Blink();
        }

        /// <summary>The pointer is on the closed notch, or was a moment ago.</summary>
        public void Touch(bool on) { if (Settings.Eyes) foreach (var f in new[] { face, listener, pair }) f.Touch(on); }
        /// <summary>True when there is a face on show whose smile is worth a moment.</summary>
        public bool Smiling { get { return Settings.Eyes && (view == View.Idle || view == View.Media) && IsVisible; } }
#if PREVIEW
        internal BotFace FaceForPreview { get { return face; } }
#endif

        public void UpdateStats()
        {
            if (view != View.Idle || Settings.IdleContent != 0) return;
            var t = Math.Round(App.Sys.CpuPct * 100) + "%";
            if (cpu.Text == t) return;
            cpu.Text = t;
            cpuRing.Set(App.Sys.CpuPct, false);
        }
    }

    internal sealed class BatteryView : FrameworkElement
    {
        int shown = -1;
        bool charging, plugged;

        public BatteryView() { Height = 14; VerticalAlignment = VerticalAlignment.Center; }

        public void Update()
        {
            var s = App.Sys;
            Visibility = s.HasBattery ? Visibility.Visible : Visibility.Collapsed;
            if (shown == s.BatteryPct && charging == s.Charging && plugged == s.Plugged) return;
            shown = s.BatteryPct;
            charging = s.Charging;
            plugged = s.Plugged;
            Width = 60;
            ToolTip = BatteryWidget.State(s);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var t = Ui.Ft(shown + "%", Theme.Semi, 11.5, Theme.Dim, 0, ppd);
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Width, Height));
            dc.DrawText(t, new Point(31 - t.Width, (Height - t.Height) / 2));
            Brush fill = plugged ? Theme.Solid(Theme.Gpu) : shown <= 20 ? Theme.Danger : Theme.Text;
            dc.DrawRoundedRectangle(Theme.Track, null, new Rect(36, 1.5, 21, 11), 3.5, 3.5);
            dc.DrawRoundedRectangle(fill, null, new Rect(38, 3.5, Math.Max(2, 17 * shown / 100.0), 7), 1.8, 1.8);
            dc.DrawRoundedRectangle(Theme.Track, null, new Rect(58, 5, 1.8, 4), 0.9, 0.9);
        }
    }
}
