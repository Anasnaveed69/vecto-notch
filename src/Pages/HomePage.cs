using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VectoNotch
{
    internal sealed class HomePage : NotchPage
    {
        readonly Border art = new Border { Width = 80, Height = 80, CornerRadius = new CornerRadius(14), Background = Theme.Track };
        readonly Glyph note = Ui.Icon("music", 26, Theme.Faint);
        readonly TextBlock title = Ui.Text("", 14.5, Theme.Text, true), artist = Ui.Text("", 12, Theme.Text, false);
        readonly ArtScene mood = new ArtScene();
        readonly SkyScene sky = new SkyScene();
        readonly SkyIcon icon = new SkyIcon(24);
        readonly TextBlock pos = Ui.Text("", 10.5, Theme.Faint, false), dur = Ui.Text("", 10.5, Theme.Faint, false);
        readonly SliderBar seek = new SliderBar();
        readonly Button prev, play, next;
        readonly TextBlock time = Ui.Text("", 38, Theme.Text, false), day = Ui.Text("", 12, Theme.Text, false), ampm = Ui.Text("", 12, Theme.Text, true), temp = Ui.Text("", 12.5, Theme.Text, true);
        readonly TextBlock cpuText = Ui.Text("", 15, Theme.Text, true), memText = Ui.Text("", 15, Theme.Text, true);
        readonly GlowRing cpu = new GlowRing(80, 9, 0xFF7FD0FF, 0xFF2F7BFF), mem = new GlowRing(56, 9, 0xFFE0A6FF, 0xFF8B4DFF);
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        readonly ToolTile awake, mute, mic, theme;

        public HomePage()
        {
            Body = 190;
            this.Rows(108, 12, 70);
            var cards = new Grid();
            cards.Cols(-1, 10, 158, 10, 160);

            // Music
            var m = new Grid();
            m.Cols(0, 12, -1);
            art.Child = note;
            m.Children.Add(art.At(0, 0));
            var r = new Grid { VerticalAlignment = VerticalAlignment.Center };
            r.Rows(0, 0, 0);
            var names = new StackPanel();
            names.Children.Add(title);
            names.Children.Add(artist);
            r.Children.Add(names.At(0, 0));
            r.Children.Add(seek.With(0, 2, 0, 0).At(1, 0));
            var ctl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            prev = Ui.IconButton("prev", 13, 28, "Previous", () => App.Media.Previous());
            play = Ui.IconButton("play", 16, 28, "Play or pause", () => App.Media.PlayPause());
            next = Ui.IconButton("next", 13, 28, "Next", () => App.Media.Next());
            ((Glyph)play.Content).Foreground = Theme.Text;
            ctl.Children.Add(prev);
            ctl.Children.Add(play.With(6, 0, 6, 0));
            ctl.Children.Add(next);
            var low = new Grid();
            pos.VerticalAlignment = dur.VerticalAlignment = VerticalAlignment.Top;
            dur.HorizontalAlignment = HorizontalAlignment.Right;
            low.Children.Add(pos);
            low.Children.Add(ctl);
            low.Children.Add(dur);
            r.Children.Add(low.At(2, 0));
            m.Children.Add(r.At(0, 2));
            artist.Opacity = 0.75;
            m.Margin = new Thickness(14);
            cards.Children.Add(Paint.Backed(mood, m, 18).At(0, 0));
            seek.Committed += v => App.Media.Seek(v);
            seek.Changed += v => pos.Text = Ui.Time(TimeSpan.FromSeconds(App.Media.Duration.TotalSeconds * v));

            // Clock
            var c = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 12, 2) };
            var tl = new StackPanel { Orientation = Orientation.Horizontal };
            time.FontWeight = FontWeights.Light;
            tl.Children.Add(time);
            ampm.VerticalAlignment = VerticalAlignment.Bottom;
            ampm.Opacity = day.Opacity = 0.82;
            tl.Children.Add(ampm.With(5, 0, 0, 8));
            c.Children.Add(tl);
            c.Children.Add(day.With(1, -4, 0, 5));
            var wl = new StackPanel { Orientation = Orientation.Horizontal };
            wl.Children.Add(icon);
            wl.Children.Add(temp.With(7, 0, 0, 0));
            c.Children.Add(wl);
            var clock = Paint.Backed(sky, c, 18);
            clock.Cursor = Cursors.Hand;
            clock.MouseLeftButtonUp += delegate { App.Window.ShowPage(NotchWindow.WeatherTab); };
            cards.Children.Add(clock.At(0, 2));

            // Machine
            var s = new Grid();
            s.Cols(80, 12, -1);
            s.Children.Add(cpu.At(0, 0));
            s.Children.Add(mem.At(0, 0));
            var figures = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            figures.Children.Add(Ui.Text("CPU", 11, Theme.Solid(0xFF6DB8FF), true));
            figures.Children.Add(cpuText.With(0, -2, 0, 5));
            figures.Children.Add(Ui.Text("RAM", 11, Theme.Solid(0xFFC08CFF), true));
            figures.Children.Add(memText.With(0, -2, 0, 0));
            s.Children.Add(figures.At(0, 2));
            var b = new Button { Style = (Style)Theme.Res["Row"], Content = s, Padding = new Thickness(13, 0, 10, 0), ToolTip = "Open performance" };
            AutomationProperties.SetName(b, "Open performance");
            b.Click += delegate { App.Window.ShowPage(NotchWindow.PerformanceTab); };
            cards.Children.Add(b.At(0, 4));
            Children.Add(cards.At(0, 0));

            // Tools
            var tools = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-3, 0, -3, 0) };
            tools.Children.Add(new ToolTile("shot", "Screenshot", 0x5FB4FF, 0x2467E8, Tools.Screenshot));
            tools.Children.Add(new ToolTile("dropper", "Pick color", 0xFF8FC0, 0xE0347E, Tools.PickColor));
            tools.Children.Add(awake = new ToolTile("cup", "Stay awake", 0xFFC65C, 0xF0802A, ToggleAwake));
            tools.Children.Add(mute = new ToolTile("vol0", "Mute", 0xFF9488, 0xE23B4B, () => App.Audio.ToggleMute()));
            tools.Children.Add(mic = new ToolTile("mic", "Mic", 0x6FE3A6, 0x179A5E, ToggleMic));
            tools.Children.Add(theme = new ToolTile("moon", "Dark mode", 0xA9A2FF, 0x5546D6, ToggleTheme));
            tools.Children.Add(new ToolTile("desktop", "Desktop", 0x62DCEB, 0x1787C2, Tools.ShowDesktop));
            tools.Children.Add(new ToolTile("lock", "Lock", 0xA3ABBB, 0x565E70, LockView.FromButton));
            Children.Add(tools.At(2, 0));

            tick.Tick += delegate { Progress(); Clock(); };
            App.Media.Changed += OnMedia;
            App.Audio.Changed += delegate { States(); };
            Weather.Changed += Outside;
            Outside();
            OnMedia();
            Clock();
        }

        public override void Shown() { tick.Start(); Clock(); OnMedia(); States(); ReadMic(false); }
        public override void Hidden() { tick.Stop(); }
        public override void Refresh() { cpu.Set(App.Sys.CpuPct); mem.Set(App.Sys.MemPct); cpuText.Text = Math.Round(App.Sys.CpuPct * 100) + "%"; memText.Text = Math.Round(App.Sys.MemPct * 100) + "%"; }

        void Outside()
        {
            bool night = Weather.Known ? Weather.Night : DateTime.Now.Hour < 6 || DateTime.Now.Hour > 18;
            sky.Set(Weather.Known ? Weather.Code : 1, night);
            icon.Set(Weather.Known ? Weather.Code : 1, night);
            temp.Text = Weather.Known ? Weather.Degrees(Weather.Temp) + "  " + Weather.Describe(Weather.Code) : "Choose city";
        }

        void Clock()
        {
            var n = DateTime.Now;
            time.Text = Ui.Clock(n);
            ampm.Text = Settings.Clock24 ? "" : n.ToString("tt", CultureInfo.InvariantCulture);
            day.Text = n.ToString("dddd, d MMM");
        }

        void OnMedia()
        {
            var m = App.Media;
            title.Text = m.Active ? m.Title : "Nothing playing";
            artist.Text = m.Active ? m.Artist : "Play something in any app";
            artist.Visibility = artist.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            mood.Set(m.Art);
            art.Background = m.Art == null ? Theme.Solid(0x2EFFFFFF) : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill };
            note.Visibility = m.Art == null ? Visibility.Visible : Visibility.Collapsed;
            ((Glyph)play.Content).Text = m.Playing ? "pause" : "play";
            prev.IsEnabled = play.IsEnabled = next.IsEnabled = m.Active;
            seek.Fill = m.Art == null ? (Brush)Theme.Accent : Theme.Solid(m.Tint);
            seek.Interactive = m.Active && m.CanSeek;
            seek.Cursor = seek.Interactive ? Cursors.Hand : null;
            seek.InvalidateVisual();
            Progress();
        }

        void Progress()
        {
            var m = App.Media;
            bool known = m.Active && m.Duration > TimeSpan.Zero;
            if (seek.Dragging) return;
            seek.Value = known ? m.Position.TotalSeconds / m.Duration.TotalSeconds : 0;
            pos.Text = known ? Ui.Time(m.Position) : "";
            dur.Text = known ? Ui.Time(m.Duration) : "";
        }

        void States()
        {
            mute.On = App.Audio.Muted;
            theme.On = Tools.IsDark;
            awake.On = Tools.KeepAwake;
        }

        void ToggleAwake()
        {
            Tools.KeepAwake = !Tools.KeepAwake;
            awake.On = Tools.KeepAwake;
            App.Window.Say(Tools.KeepAwake ? "Screen stays on" : "Normal sleep");
        }

        void ToggleMic() { ReadMic(true); }

        async void ReadMic(bool toggle)
        {
            var muted = await AudioService.MicState(toggle);
            mic.IsEnabled = muted.HasValue;
            mic.On = muted == true;
            if (toggle && muted.HasValue) App.Window.Say(muted.Value ? "Microphone muted" : "Microphone on");
        }

        void ToggleTheme() { Tools.IsDark = !Tools.IsDark; theme.On = Tools.IsDark; }
    }

    /// <summary>Coloured round icon with a caption. A white ring shows that its feature is on.</summary>
    internal sealed class ToolTile : Button
    {
        readonly Border disc;
        readonly TextBlock text;
        bool on;

        public ToolTile(string glyph, string label, int top, int low, Action click)
        {
            Style = (Style)Theme.Res["Row"];
            Margin = new Thickness(3, 0, 3, 0);
            disc = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Sky.Down(top, low), BorderThickness = new Thickness(1), BorderBrush = Theme.Solid(0x40FFFFFF), HorizontalAlignment = HorizontalAlignment.Center, Child = Ui.Icon(glyph, 17, Theme.Text) };
            text = Ui.Text(label, 10.5, Theme.Dim, false);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(disc);
            p.Children.Add(text.With(0, 5, 0, 0));
            Content = p;
            AutomationProperties.SetName(this, label);
            Click += delegate { click(); };
        }

        public bool On
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                disc.BorderThickness = new Thickness(on ? 2.4 : 1);
                disc.BorderBrush = on ? Theme.Text : Theme.Solid(0x40FFFFFF);
                text.Foreground = on ? Theme.Text : (Brush)Theme.Dim;
                AutomationProperties.SetItemStatus(this, on ? "On" : "Off");
            }
        }
    }

    internal static class Tools
    {
        const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        static bool keepAwake;
        public static bool KeepAwake
        {
            get { return keepAwake; }
            set { keepAwake = value; Native.SetThreadExecutionState(value ? 0x80000003u : 0x80000000u); }
        }

        public static void Screenshot()
        {
            App.Window.CloseNow();
            Later(260, delegate { Process.Start("ms-screenclip:"); });
        }

        public static void PickColor()
        {
            App.Window.CloseNow();
            Later(320, delegate { new ColorPicker().Show(); });
        }

        public static void ShowDesktop()
        {
            try
            {
                var t = Type.GetTypeFromProgID("Shell.Application");
                t.InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, Activator.CreateInstance(t), null);
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        public static bool IsDark
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Personalize))
                {
                    var v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Personalize))
                {
                    k.SetValue("AppsUseLightTheme", value ? 0 : 1, RegistryValueKind.DWord);
                    k.SetValue("SystemUsesLightTheme", value ? 0 : 1, RegistryValueKind.DWord);
                }
                System.Threading.Tasks.Task.Run(delegate
                {
                    IntPtr r;
                    Native.SendMessageTimeout(Native.HWND_BROADCAST, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 500, out r);
                });
            }
        }

        public static void Later(int ms, Action a)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); try { a(); } catch (Exception ex) { Log.Write(ex); } };
            t.Start();
        }
    }
}
