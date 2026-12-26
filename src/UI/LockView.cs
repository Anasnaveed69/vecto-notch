using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Lock = Windows.System.UserProfile.LockScreen;

namespace VectoNotch
{
    /// <summary>
    /// A full-screen clock of liquid glass over the lock screen picture. It is not a lock itself: the first
    /// click, key or loss of focus locks Windows, and the view stays up until Windows reports that it did.
    /// </summary>
    internal static class LockView
    {
        static readonly List<LockWindow> open = new List<LockWindow>();
        static readonly DispatcherTimer idle = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) };
        static bool ready, leaving, loading;
        internal static Func<bool> LockWindows = Native.LockWorkStation;        // tools replace this to test without locking the PC

        public static bool Open { get { return open.Count > 0; } }

        /// <summary>Follows the "show by itself" setting.</summary>
        public static void Watch()
        {
            if (!ready)
            {
                ready = true;
                idle.Tick += delegate
                {
                    if (!Open && Settings.LockAfter > 0 && Native.IdleSeconds() > Settings.LockAfter * 60 && !App.Media.Playing && !Tools.KeepAwake && !App.Window.AwayForFullScreen) Show();
                };
                Settings.Changed += Watch;
                Tools.Later(6000, delegate
                {
                    if (!Settings.LockLook) return;
                    var m = NotchWindow.Monitors(null)[0].rcMonitor;
                    var p = Picture();
                    Task.Run(delegate { try { Ready(p, m.Width, m.Height); } catch (Exception ex) { Log.Write(ex); } });
                });
            }
            idle.IsEnabled = Settings.LockAfter > 0;
        }

        /// <summary>What every Lock button does.</summary>
        public static void FromButton()
        {
            if (Settings.LockLook) Show(); else LockWindows();
        }

        public static async void Show()
        {
            if (Open || loading) return;
            loading = true;
            try
            {
                var screens = NotchWindow.Monitors(null);
                var main = screens[0].rcMonitor;
                var path = Picture();
                var photo = await Task.Run(() => Ready(path, main.Width, main.Height) ?? Plain(main.Width, main.Height));
                var glass = await Task.Run(() => new LiquidGlass(photo));
                if (App.Window != null) App.Window.CloseNow();
                leaving = false;
                SystemEvents.SessionSwitch -= OnSession;
                SystemEvents.SessionSwitch += OnSession;
                for (int i = screens.Count - 1; i >= 0; i--)
                {
                    var w = new LockWindow(screens[i].rcMonitor, photo, i == 0 ? glass : null);
                    open.Add(w);
                    w.Show();
                }
                Front(new WindowInteropHelper(open[open.Count - 1]).Handle);
                open[open.Count - 1].Activate();
            }
            catch (Exception ex) { Log.Write(ex); Close(); LockWindows(); }
            finally { loading = false; }
        }

        /// <summary>
        /// Takes the keyboard, also when nobody clicked here just before. Without it, keys would reach the program behind.
        /// If Windows still refuses, the view locks at once (see LockWindow).
        /// </summary>
        static void Front(IntPtr h)
        {
            int pid;
            uint other = (uint)Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid), mine = Native.GetCurrentThreadId();
            bool joined = other != 0 && other != mine && Native.AttachThreadInput(mine, other, true);
            Native.SetForegroundWindow(h);
            if (joined) Native.AttachThreadInput(mine, other, false);
        }

        /// <summary>The user's lock picture, else the wallpaper.</summary>
        static string Picture()
        {
            try
            {
                var u = Lock.OriginalImageFile;
                if (u != null && u.IsFile && File.Exists(u.LocalPath)) return u.LocalPath.StartsWith(Settings.Folder, StringComparison.OrdinalIgnoreCase) ? Settings.LockOriginal : u.LocalPath;
            }
            catch (Exception ex) { Log.Write(ex); }
            var sb = new StringBuilder(520);
            Native.SystemParametersInfo(0x73, 520, sb, 0);
            return sb.ToString();
        }

        /// <summary>
        /// The picture at the size of the screen. Photos can be huge and take a second to open, so a small copy
        /// is kept in the settings folder until the picture or the screen changes.
        /// </summary>
        static BitmapSource Ready(string path, int w, int h)
        {
            if (!File.Exists(path)) return null;
            uint key = 2166136261;
            foreach (char c in path + File.GetLastWriteTimeUtc(path).Ticks + "/" + w + "x" + h) key = (key ^ c) * 16777619;
            var copy = Path.Combine(Settings.Folder, "view-" + key.ToString("x8") + ".jpg");
            if (File.Exists(copy))
                try
                {
                    using (var f = File.OpenRead(copy)) { BitmapSource b = BitmapFrame.Create(f, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad); b.Freeze(); return b; }
                }
                catch (Exception ex) { Log.Write(ex); }
            var photo = LockArt.Photo(path, w, h);
            if (photo == null) return null;
            foreach (var old in Directory.GetFiles(Settings.Folder, "view-*.jpg")) try { File.Delete(old); } catch (IOException) { }
            var e = new JpegBitmapEncoder { QualityLevel = 96 };
            e.Frames.Add(BitmapFrame.Create(photo));
            using (var f = File.Create(copy + ".new")) e.Save(f);
            if (!File.Exists(copy)) File.Move(copy + ".new", copy);         // never leaves half a picture behind
            return photo;
        }

        static BitmapSource Plain(int w, int h)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(Paint.Fade(0, 0xFF1B2A6B, 0xFF6A3A8E, 0xFFE07A6A), null, new Rect(0, 0, w, h));
                Paint.Glow(dc, w * 0.75, h * 0.2, h * 0.7, Theme.Rgb(0xFFD0A0), 0.5);
            }
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            r.Render(v);
            r.Freeze();
            return r;
        }

        /// <summary>Any touch ends here. The windows close only after Windows has locked, so the desktop never shows in between.</summary>
        internal static void Leave()
        {
            if (leaving || !Open) return;
            leaving = true;
            if (LockWindows()) Tools.Later(4000, delegate { leaving = false; });         // not locked for some reason: the next touch tries again
            else Close();                                                           // locking is switched off on this PC, so there is nothing to protect
        }

        static void OnSession(object s, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock) Application.Current.Dispatcher.BeginInvoke(new Action(Close));
        }

        internal static void Close()
        {
            SystemEvents.SessionSwitch -= OnSession;
            leaving = true;
            foreach (var w in open.ToArray()) w.Close();
            open.Clear();
            leaving = false;
        }
    }

    internal sealed class LockWindow : Window
    {
        readonly Native.RECT place;
        readonly LockScene scene;
        readonly DispatcherTimer second = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        bool armed;

        public LockWindow(Native.RECT place, BitmapSource photo, LiquidGlass glass)
        {
            this.place = place;
            Title = "Vecto Lock View";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = Brushes.Black;
            Cursor = Cursors.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = 0;
            Width = Height = 100;
            scene = new LockScene(photo, glass, place.Width, place.Height);
            Content = scene;
            Opacity = 1;
            scene.Opacity = 0;
            Loaded += delegate
            {
                scene.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.45)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                // The click that opened the view must not close it again.
                Tools.Later(700, delegate { armed = true; if (IsVisible && glass != null && !IsActive) LockView.Leave(); });
            };
            second.Tick += delegate { scene.Update(); };
            if (glass != null) second.Start();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowPos(h, Native.HWND_TOPMOST, place.Left, place.Top, place.Width, place.Height, 0);
            double k = HwndSource.FromHwnd(h).CompositionTarget.TransformToDevice.M11;
            scene.LayoutTransform = new ScaleTransform(1 / k, 1 / k);           // the scene is laid out in real pixels
        }

        void Touch() { if (armed) LockView.Leave(); }
        protected override void OnPreviewMouseDown(MouseButtonEventArgs e) { e.Handled = true; Touch(); }
        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e) { e.Handled = true; Touch(); }
        protected override void OnPreviewKeyDown(KeyEventArgs e) { e.Handled = true; Touch(); }
        protected override void OnPreviewTouchDown(TouchEventArgs e) { e.Handled = true; Touch(); }
        protected override void OnDeactivated(EventArgs e) { base.OnDeactivated(e); Touch(); }
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { base.OnClosing(e); second.Stop(); }
        protected override void OnClosed(EventArgs e) { scene.Detach(); base.OnClosed(e); }
    }

    /// <summary>Picture, date, glass clock and glass cards, laid out in screen pixels.</summary>
    internal sealed class LockScene : Canvas
    {
        static readonly Typeface Digits = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        readonly LiquidGlass glass;
        readonly double k;                  // 1 on a screen 1080 pixels high
        readonly Image now = new Image(), before = new Image(), plates = new Image();
        readonly TextBlock date, hint;
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
        readonly SkyIcon sky = new SkyIcon(46);
        readonly TextBlock temp = Line(25, true), what = Line(14.5, false), prayer = Line(14.5, false), at = Line(25, true), left = Line(14.5, false), charge = Line(20, true), title = Line(18, true), artist = Line(14.5, false);
        readonly GlowRing ring = new GlowRing(74, 7, 0xFF9BF5A8, 0xFF22C268);
        readonly Border art = new Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(16) };
        readonly FrameworkElement weatherCard, prayerCard, batteryCard, musicCard;
        string minute, shape;
        int turn;

        static TextBlock Line(double size, bool strong) { var t = Ui.Text("", size, Theme.Text, strong); if (!strong) t.Opacity = 0.85; return t; }

        public LockScene(BitmapSource photo, LiquidGlass glass, int w, int h)
        {
            this.glass = glass;
            Width = w;
            Height = h;
            k = h / 1080.0;
            ClipToBounds = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            Children.Add(new Image { Source = photo, Width = w, Height = h, Stretch = Stretch.UniformToFill });
            if (glass == null) { Children.Add(new System.Windows.Shapes.Rectangle { Width = w, Height = h, Fill = Theme.Solid(0x66000000) }); return; }
            Children.Add(new System.Windows.Shapes.Rectangle { Width = w, Height = h, Fill = Paint.Fade(90, 0x4A000000, 0x10000000, 0x00000000, 0x52000000) });
            Children.Add(before);
            Children.Add(now);
            Children.Add(plates);
            date = Ui.Text("", 31 * k, Theme.Text, true);
            date.TextAlignment = TextAlignment.Center;
            date.Width = w;
            SetTop(date, 42 * k);
            Children.Add(date);
            hint = Ui.Text("Click or press any key to unlock", 16 * k, Theme.Text, false);
            hint.TextAlignment = TextAlignment.Center;
            hint.Width = w;
            hint.Opacity = 0.62;
            SetTop(hint, h - 58 * k);
            Children.Add(hint);

            art.Child = Ui.Icon("music", 26, Theme.Text);
            title.MaxWidth = artist.MaxWidth = 250;
            Card(musicCard = Two(art, Stack(title, artist), 26));
            Card(weatherCard = Two(sky, Stack(temp, what), 26));
            Card(prayerCard = Two(Ui.Icon("mosque", 34, Theme.Text), Stack(prayer, at, left), 26));
            var b = new Grid();
            b.Children.Add(ring);
            charge.HorizontalAlignment = HorizontalAlignment.Center;
            b.Children.Add(charge);
            Card(batteryCard = b);
            row.LayoutTransform = new ScaleTransform(k, k);
            Children.Add(row);
            App.Media.Changed += Update;
            Update();
        }

        public void Detach() { if (glass != null) App.Media.Changed -= Update; }

        static StackPanel Stack(params UIElement[] e) { var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; foreach (var x in e) p.Children.Add(x); return p; }
        static StackPanel Two(FrameworkElement a, FrameworkElement b, double gap) { var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; p.Children.Add(a); p.Children.Add(b.With(gap * 0.65, 0, 4, 0)); return p; }
        void Card(FrameworkElement e) { row.Children.Add(new Border { Height = 112, Padding = new Thickness(24, 0, 24, 0), Margin = new Thickness(9, 0, 9, 0), Child = e }); }
        static void Show(FrameworkElement e, bool on) { ((Border)e.Parent).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

        public void Update()
        {
            var n = DateTime.Now;
            var m = App.Media;
            Show(musicCard, m.Active);
            title.Text = m.Title ?? "";
            artist.Text = m.Artist ?? "";
            art.Background = m.Art == null ? Sky.Down(0xFF7FB0, 0x8A4DFF) : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill };
            art.Child.Visibility = m.Art == null ? Visibility.Visible : Visibility.Hidden;
            Show(weatherCard, Weather.Known);
            sky.Set(Weather.Code, Weather.Night);
            temp.Text = Weather.Known ? Weather.Degrees(Weather.Temp) : "";
            what.Text = Weather.Known ? Weather.Describe(Weather.Code) : "";
            Show(prayerCard, Prayer.Ready);
            if (Prayer.Ready)
            {
                string name; DateTime t; int i;
                Prayer.Next(out name, out t, out i);
                prayer.Text = name; at.Text = Ui.Clock(t); left.Text = "in " + Prayer.Left(t);
            }
            Show(batteryCard, App.Sys.HasBattery);
            ring.Set(App.Sys.BatteryPct / 100.0);
            charge.Text = App.Sys.BatteryPct + "%";

            var s = Ui.Clock(n);
            if (s != minute) { minute = s; date.Text = n.ToString("dddd, d MMMM"); Time(s); }
            Plates();
        }

        async void Time(string s)
        {
            int mine = ++turn;
            double tall = 214 * k, stretch = 1.12;
            var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Digits, 300, Brushes.White, 1);
            var g = t.BuildGeometry(new Point(0, 0));
            // Every time stands on the same line and has the same height, with or without a digit that is a little taller.
            double cap = new FormattedText("0", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Digits, 300, Brushes.White, 1).BuildGeometry(new Point(0, 0)).Bounds.Height;
            var b = g.Bounds;
            double z = tall / (cap * stretch);
            var area = new Int32Rect((int)Math.Max(0, (Width - b.Width * z) / 2 - 50 * k), (int)(78 * k), 0, (int)(tall + 90 * k));
            area.Width = (int)Math.Min(Width - area.X, b.Width * z + 100 * k);
            var move = new TransformGroup();
            move.Children.Add(new TranslateTransform(-b.X - b.Width / 2, -b.Bottom));
            move.Children.Add(new ScaleTransform(z, z * stretch));
            move.Children.Add(new TranslateTransform(Width / 2, 102 * k + tall));
            g = g.Clone();
            g.Transform = move;
            var pen = new Pen(Brushes.White, 11 * k) { LineJoin = PenLineJoin.Round };
            var mask = LiquidGlass.Mask(g, pen, area);
            glass.Bezel = 21 * k; glass.Bend = 40 * k; glass.White = 0.26;
            var made = await Task.Run(() => glass.Make(mask, area));
            if (mine != turn) return;
            before.Source = now.Source;
            SetLeft(before, GetLeft(now)); SetTop(before, GetTop(now));
            now.Source = made;
            SetLeft(now, area.X); SetTop(now, area.Y);
            now.Width = area.Width; now.Height = area.Height;
            if (before.Source == null) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            now.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.5)) { EasingFunction = ease });
            before.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.5)) { EasingFunction = ease });
        }

        /// <summary>One sheet of glass per card. Made again only when the cards change their size.</summary>
        void Plates()
        {
            row.Measure(new Size(Width, Height));
            var size = row.DesiredSize;
            double x = (Width - size.Width) / 2, y = Height - 206 * k;
            SetLeft(row, x);
            SetTop(row, y);
            var all = new GeometryGroup { FillRule = FillRule.Nonzero };
            var key = "";
            foreach (Border c in row.Children)
            {
                if (c.Visibility != Visibility.Visible) continue;
                double w = c.DesiredSize.Width * k;
                all.Children.Add(Paint.Smooth(new Rect(x + 9 * k, y, w - 18 * k, 112 * k), 46 * k));
                key += (int)w + " ";
                x += w;
            }
            if (key == shape) return;
            shape = key;
            if (key.Length == 0) { plates.Source = null; return; }
            var area = new Int32Rect((int)Math.Max(0, (Width - size.Width) / 2 - 40 * k), (int)(y - 40 * k), 0, (int)(200 * k));
            area.Width = (int)Math.Min(Width - area.X, size.Width + 80 * k);
            var mask = LiquidGlass.Mask(all, null, area);
            var other = glass.With(20 * k, 46 * k, 0.15);
            plates.Source = other.Make(mask, area);
            plates.Width = area.Width; plates.Height = area.Height;
            SetLeft(plates, area.X); SetTop(plates, area.Y);
        }
    }
}
