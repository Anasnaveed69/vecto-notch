using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>Second row of the dock: small live panels the user can choose from.</summary>
    internal sealed class DockModules : StackPanel
    {
        public const double Row = 78;
        public static readonly string[] Ids = { "clock", "music", "system", "battery", "weather", "water", "prayer" };
        static readonly string[] Names = { "Dot clock", "Music", "CPU and memory", "Battery", "Weather", "Water", "Prayer" };
        public static readonly string[] Glyphs = { "clock", "disc", "chart", "battery", "cloud", "drop", "mosque" };
        readonly List<Action> update = new List<Action>();
        readonly DispatcherTimer tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        string built;
        public event Action Resized;

        public static string Label(string id) { return Names[Array.IndexOf(Ids, id)]; }
        static List<string> Chosen() { return new List<string>(Array.FindAll(Ids, i => Array.IndexOf(Settings.DockModules.Split(','), i) >= 0)); }
        public static bool Has(string id) { return Chosen().Contains(id); }
        public static void Toggle(string id)
        {
            var l = Chosen();
            if (!l.Remove(id)) l.Add(id);
            Settings.DockModules = string.Join(",", l);
            Settings.Save();
        }

        public DockModules()
        {
            Orientation = Orientation.Horizontal;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Top;
            Height = Row;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Build();
            tick.Tick += delegate { Refresh(); };
            IsVisibleChanged += delegate { tick.IsEnabled = IsVisible; if (IsVisible) Refresh(); };
            App.Media.Changed += Refresh;
            Weather.Changed += Refresh;
            Water.Changed += Refresh;
        }

        public void Detach()
        {
            tick.Stop();
            App.Media.Changed -= Refresh;
            Weather.Changed -= Refresh;
            Water.Changed -= Refresh;
        }

        public void Refresh() { if (IsVisible) foreach (var u in update) u(); }

        public void Build()
        {
            if (built == Settings.DockModules) return;
            built = Settings.DockModules;
            Children.Clear();
            update.Clear();
            foreach (var id in Chosen())
                switch (id)
                {
                    case "clock": Clock(); break;
                    case "music": Music(); break;
                    case "system": System(); break;
                    case "battery": Battery(); break;
                    case "weather": Sky(); break;
                    case "water": Drink(); break;
                    default: Pray(); break;
                }
            foreach (var u in update) u();
            Measure(new Size(double.PositiveInfinity, Row));
            if (Resized != null) Resized();
        }

        void Add(UIElement e, double side, string name, Action click) { Add(e, side, name, click, null); }

        void Add(UIElement e, double side, string name, Action click, FrameworkElement scene)
        {
            FrameworkElement b;
            if (scene == null)
            {
                var card = Ui.Card(e, 0);
                card.CornerRadius = new CornerRadius(17);
                card.Padding = new Thickness(side, 0, side, 0);
                b = card;
            }
            else
            {
                b = Paint.Backed(scene, e, 17);
                ((FrameworkElement)e).Margin = new Thickness(side, 0, side, 0);
                // A panel is as wide as its content; the picture only fills it.
                scene.Width = scene.Height = double.NaN;
            }
            b.Height = Row - 16;
            b.Margin = new Thickness(Children.Count == 0 ? 0 : 7, 8, 0, 8);
            AutomationProperties.SetName(b, name);
            if (click != null) { b.Cursor = Cursors.Hand; b.MouseLeftButtonUp += (s, a) => { a.Handled = true; click(); }; }
            Children.Add(b);
        }

        void Clock()
        {
            var c = new DotClock(5) { VerticalAlignment = VerticalAlignment.Center };
            Add(c, 16, "Clock", () => App.Window.Open(NotchWindow.CalendarTab, 4));
            update.Add(c.Update);
        }

        void Music()
        {
            var art = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Cursor = Cursors.Hand };
            var note = Ui.Icon("music", 17, Theme.Text);
            art.Child = note;
            art.MouseLeftButtonUp += (s, e) => { e.Handled = true; App.Window.Open(NotchWindow.MusicTab, 4); };
            var title = Ui.Text("", 12.5, Theme.Text, true);
            var artist = Ui.Text("", 11.5, Theme.Dim, false);
            var n = new StackPanel { Width = 118, VerticalAlignment = VerticalAlignment.Center };
            n.Children.Add(title);
            n.Children.Add(artist);
            var play = Ui.IconButton("play", 16, 36, "Play or pause", () => App.Media.PlayPause());
            var prev = Ui.IconButton("prev", 12, 28, "Previous", () => App.Media.Previous());
            var next = Ui.IconButton("next", 12, 28, "Next", () => App.Media.Next());
            ((Glyph)play.Content).Foreground = Theme.Text;
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(art);
            p.Children.Add(n.With(11, 0, 8, 0));
            p.Children.Add(prev);
            p.Children.Add(play);
            p.Children.Add(next);
            var mood = new ArtScene();
            Add(p, 9, "Music", null, mood);
            ImageSource shown = null;
            update.Add(delegate
            {
                var m = App.Media;
                mood.Set(m.Art);
                title.Text = m.Active ? m.Title : "Nothing playing";
                artist.Text = m.Active ? m.Artist : "Play something";
                if (shown != m.Art || art.Background == null) { shown = m.Art; art.Background = m.Art == null ? Theme.Solid(0x2EFFFFFF) : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill }; }
                note.Visibility = m.Art == null ? Visibility.Visible : Visibility.Collapsed;
                ((Glyph)play.Content).Text = m.Playing ? "pause" : "play";
                prev.IsEnabled = play.IsEnabled = next.IsEnabled = m.Active;
            });
        }

        void System()
        {
            var g = new Grid { Width = 156, VerticalAlignment = VerticalAlignment.Center };
            g.Cols(-1, 16, -1);
            var a = Meter(g, 0, "CPU", Theme.Cpu);
            var b = Meter(g, 2, "RAM", Theme.Mem);
            Add(g, 14, "CPU and memory", () => App.Window.Open(NotchWindow.TasksTab, 5));
            update.Add(delegate { a(App.Sys.CpuPct); b(App.Sys.MemPct); });
        }

        static Action<double> Meter(Grid g, int col, string name, Color c)
        {
            var v = Ui.Text("", 14, Theme.Text, true);
            v.HorizontalAlignment = HorizontalAlignment.Right;
            var top = new Grid();
            top.Children.Add(Ui.Text(name, 11.5, Theme.Solid(c), true));
            top.Children.Add(v);
            var bl = new Blocks(c);
            var p = new StackPanel();
            p.Children.Add(top);
            p.Children.Add(bl.With(0, 7, 0, 0));
            g.Children.Add(p.At(0, col));
            return x => { v.Text = Math.Round(x * 100) + "%"; bl.Set(x); };
        }

        void Battery()
        {
            var r = new GlowRing(48, 5.5, 0xFF9BF5A8, 0xFF22C268);
            var t = Ui.Text("", 13, Theme.Text, true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var power = Ui.Icon("bolt", 9, Theme.Solid(Theme.Gpu));
            var g = new Grid();
            g.Children.Add(r);
            g.Children.Add(t);
            g.Children.Add(power.With(0, 24, 0, 0));
            Add(g, 8, "Battery", null);
            var card = (FrameworkElement)Children[Children.Count - 1];
            update.Add(delegate
            {
                r.Set(App.Sys.HasBattery ? App.Sys.BatteryPct / 100.0 : 1); t.Text = App.Sys.HasBattery ? App.Sys.BatteryPct.ToString() : "AC";
                bool on = App.Sys.HasBattery && App.Sys.Plugged;
                power.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                power.Text = App.Sys.Charging ? "bolt" : "plug";
                t.Margin = new Thickness(0, 0, 0, on ? 9 : 0);
                var tip = BatteryWidget.State(App.Sys);
                if (!Equals(card.ToolTip, tip)) card.ToolTip = tip;
            });
        }

        void Sky()
        {
            var i = new SkyIcon(40);
            var t = Ui.Text("", 17, Theme.Text, true);
            var d = Ui.Text("", 11.5, Theme.Text, false);
            d.Opacity = 0.82;
            d.MaxWidth = 92;
            var n = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            n.Children.Add(t);
            n.Children.Add(d);
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(i);
            p.Children.Add(n.With(9, 0, 0, 0));
            var sky = new SkyScene();
            Add(p, 13, "Weather", () => App.Window.Open(NotchWindow.WeatherTab, 5), sky);
            update.Add(delegate
            {
                i.Set(Weather.Known ? Weather.Code : 2, Weather.Night);
                sky.Set(Weather.Known ? Weather.Code : 2, Weather.Night);
                t.Text = Weather.Known ? Weather.Degrees(Weather.Temp) : "Weather";
                d.Text = Weather.Known ? Weather.Describe(Weather.Code) : Settings.City.Length == 0 ? "Choose city" : "Waiting";
            });
        }

        void Drink()
        {
            var r = new GlowRing(48, 5.5, 0xFF8FDBFF, 0xFF2A7BF0);
            var g = new Grid();
            g.Children.Add(r);
            g.Children.Add(Ui.Icon("drop", 15, Theme.Solid(Theme.Rgb(0x52B6FF))));
            var t = Ui.Text("", 14, Theme.Text, true);
            var n = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            n.Children.Add(t);
            n.Children.Add(Ui.Text("today", 11.5, Theme.Dim, false));
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(g);
            p.Children.Add(n.With(9, 0, 6, 0));
            p.Children.Add(Ui.IconButton("plus", 12, 30, "Add 250 ml", () => Water.Add(250)));
            Add(p, 8, "Water", null);
            update.Add(delegate { r.Set(Water.Part); t.Text = Water.Litres(Water.Today); });
        }

        void Pray()
        {
            var a = Ui.Text("", 14, Theme.Text, true);
            var b = Ui.Text("", 11.5, Theme.Dim, false);
            var n = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            n.Children.Add(a);
            n.Children.Add(b);
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(Ui.Icon("mosque", 20, Theme.Solid(Theme.Gpu)));
            p.Children.Add(n.With(11, 0, 0, 0));
            Add(p, 13, "Prayer times", () => App.Window.Open(Prayer.Ready ? NotchWindow.TodayTab : NotchWindow.WeatherTab, 5));
            update.Add(delegate
            {
                if (!Prayer.Ready) { a.Text = "Prayer times"; b.Text = "Choose city"; return; }
                string s; DateTime t; int i;
                Prayer.Next(out s, out t, out i);
                a.Text = s + "  " + Ui.Clock(t);
                b.Text = "in " + Prayer.Left(t);
            });
        }
    }

    /// <summary>
    /// Live pictures of a program's windows above its dock icon. The desktop compositor draws them, so they
    /// cost this app nothing.
    /// </summary>
    internal sealed class DockPreview : Window
    {
        const double PadIn = 10, Head = 28, Space = 8;
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(PadIn - Space / 2, PadIn, PadIn - Space / 2, PadIn) };
        readonly List<IntPtr> thumbs = new List<IntPtr>();
        readonly Spring show = new Spring(0, 0.22, 1, 0.01);
        IntPtr hwnd;
        Native.RECT area;
        List<IntPtr> current;
        List<Native.RECT> places = new List<Native.RECT>();
        public event Action<IntPtr> Picked;

        public DockPreview()
        {
            Title = "Vecto Dock Preview";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Background = null;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            UseLayoutRounding = true;
            Width = Height = 10;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -4000;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Content = new Border { Background = Theme.Solid(0xF216181E), BorderBrush = Theme.Solid(0x38FFFFFF), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Child = row, Opacity = 0 };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            Overlay.NoActivate(hwnd, true);
            Overlay.Transparent(hwnd);
        }

        public bool Open { get { return current != null; } }
        /// <summary>True over the pictures or in the gap between them and the dock.</summary>
        public bool Holds(Native.POINT p, int down) { return Open && p.X >= area.Left && p.X <= area.Right && p.Y >= area.Top && p.Y <= area.Bottom + down; }

        public void Present(List<IntPtr> windows, int centre, int bottom, Native.RECT screen, double k)
        {
            if (current != null && current.Count == windows.Count && current.TrueForAll(windows.Contains) && Math.Abs((area.Left + area.Right) / 2 - centre) < 40) return;
            Release();
            if (hwnd == IntPtr.Zero) Show();
            current = new List<IntPtr>(windows);
            int n = Math.Min(6, windows.Count);
            double tw = n <= 3 ? 214 : n == 4 ? 186 : 156, th = Math.Round(tw * 0.6);
            row.Children.Clear();
            for (int i = 0; i < n; i++) row.Children.Add(Cell(windows[i], tw, th));
            Width = n * (tw + Space) + PadIn * 2 - Space;
            Height = Head + th + PadIn * 2;
            int w = (int)Math.Round(Width * k), h = (int)Math.Round(Height * k);
            int x = Math.Max(screen.Left + 6, Math.Min(screen.Right - w - 6, centre - w / 2));
            area = new Native.RECT { Left = x, Top = bottom - h, Right = x + w, Bottom = bottom };
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, bottom - h, w, h, Native.SWP_NOACTIVATE);
            Native.ShowWindow(hwnd, 8);
            for (int i = 0; i < n; i++)
            {
                IntPtr id = IntPtr.Zero;
                Native.POINT s = new Native.POINT();
                if (!Native.IsIconic(windows[i]) && Native.DwmRegisterThumbnail(hwnd, windows[i], out id) == 0) Native.DwmQueryThumbnailSourceSize(id, out s);
                double left = PadIn + i * (tw + Space), fit = s.X > 0 && s.Y > 0 ? Math.Min((tw - 8) * k / s.X, (th - 4) * k / s.Y) : 0;
                int cw = (int)(s.X * fit), ch = (int)(s.Y * fit), cx = (int)((left + tw / 2) * k) - cw / 2, cy = (int)((PadIn + Head + (th - 4) / 2) * k) - ch / 2;
                thumbs.Add(id);
                places.Add(new Native.RECT { Left = cx, Top = cy, Right = cx + cw, Bottom = cy + ch });
            }
            show.Snap(0);
            show.Target = 1;
            Ticker.Add(Step);
        }

        bool Step(double dt)
        {
            bool m = show.Step(dt);
            ((UIElement)Content).Opacity = show.Value;
            for (int i = 0; i < thumbs.Count; i++)
            {
                if (thumbs[i] == IntPtr.Zero) continue;
                var p = new Native.DWM_THUMBNAIL { flags = 0x1 | 0x4 | 0x8, to = places[i], opacity = (byte)(255 * Math.Max(0, Math.Min(1, show.Value))), visible = true };
                Native.DwmUpdateThumbnailProperties(thumbs[i], ref p);
            }
            return m && current != null;
        }

        Button Cell(IntPtr w, double tw, double th)
        {
            var sb = new StringBuilder(160);
            Native.GetWindowText(w, sb, 150);
            var g = new Grid { Width = tw, Height = Head + th };
            g.Rows(Head, -1);
            g.Children.Add(Ui.Text(sb.ToString(), 11.5, Theme.Text, true).With(10, 0, 30, 0).At(0, 0));
            var x = Ui.IconButton("x", 8, 22, "Close window", delegate { Native.PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); Dismiss(); });
            x.HorizontalAlignment = HorizontalAlignment.Right;
            g.Children.Add(x.With(0, 0, 3, 0).At(0, 0));
            if (Native.IsIconic(w)) g.Children.Add(Ui.Text("Minimised", 11.5, Theme.Faint, false).With(tw / 2 - 28, 0, 0, 0).At(1, 0));
            var b = new Button { Style = (Style)Theme.Res["Ghost"], Width = tw, Height = Head + th, Margin = new Thickness(Space / 2, 0, Space / 2, 0), Content = g };
            AutomationProperties.SetName(b, sb.ToString());
            b.Click += (s, e) => { if (e.OriginalSource != b) return; Dismiss(); if (Picked != null) Picked(w); };
            return b;
        }

        void Release()
        {
            foreach (var t in thumbs) if (t != IntPtr.Zero) Native.DwmUnregisterThumbnail(t);
            thumbs.Clear();
            places.Clear();
        }

        public void Dismiss()
        {
            if (current == null) return;
            current = null;
            Release();
            Native.ShowWindow(hwnd, 0);
        }

        protected override void OnClosed(EventArgs e) { Release(); base.OnClosed(e); }
    }
}
