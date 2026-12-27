using System;
using System.Collections.Generic;
using System.Media;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace VectoNotch
{
    internal abstract class NotchPage : Grid
    {
        /// <summary>Height of the content area, without the tab bar.</summary>
        public double Body;
        public virtual void Shown() { }
        public virtual void Hidden() { }
        /// <summary>Called on every system sample while the page is visible.</summary>
        public virtual void Refresh() { }
    }

    internal sealed class NotchWindow : Window
    {
        public const double Inner = 640, BarHeight = 50, Bottom = 16;
        const double WinW = 720, WinH = 490, ClosedH = 32;
        static readonly string[] Names = { "home", "music", "tasks", "performance", "control", "weather", "today", "calendar", "clipboard", "shelf", "timer", "notes", "settings" };
        static readonly string[] Labels = { "Home", "Music", "Tasks", "Performance", "Control center", "Weather", "Prayer and water", "Calendar and to-do", "Clipboard", "Shelf", "Timer", "Notes" };
        static readonly string[] Glyphs = { "home", "disc", "tasks", "chart", "control", "cloud", "mosque", "calendar", "clipboard", "tray", "timer", "note" };
        public const int MusicTab = 1, TasksTab = 2, PerformanceTab = 3, ControlTab = 4, WeatherTab = 5, TodayTab = 6, CalendarTab = 7, ClipboardTab = 8, Shelf = 9, TimerTab = 10, Notes = 11, SettingsPage = 12;

        readonly NotchShape shape = new NotchShape();
        readonly GlassLayer glass = new GlassLayer { Visibility = Visibility.Hidden };
        readonly Grid root = new Grid(), content = new Grid();
        readonly Grid open = new Grid { Width = Inner, Height = WinH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        readonly Grid pageHost = new Grid();
        readonly ClosedView closed = new ClosedView { Height = ClosedH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        readonly ScaleTransform openScale = new ScaleTransform(1, 1);
        readonly TranslateTransform hide = new TranslateTransform();
        readonly NotchPage[] pages = new NotchPage[SettingsPage + 1];

        // One spring per moving property. They all step together in Step().
        readonly Spring w = new Spring(190, 0.42, 0.8, 0.1), h = new Spring(ClosedH, 0.42, 0.8, 0.1);
        readonly Spring reveal = new Spring(0, 0.36, 1, 0.002), slide = new Spring(1, 0.34, 1, 0.002), clear = new Spring(0, 0.5, 1, 0.004), offY = new Spring(0, 0.4, 1, 0.1);

        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        readonly DispatcherTimer guard = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        Segmented tabs;
        Button pin, gear;
        readonly TextBlock toast = Ui.Text("", 12, Theme.Text, true);
        readonly Border toastBox = new Border { CornerRadius = new CornerRadius(14), Background = Theme.Solid(0xF026282E), Padding = new Thickness(14, 6, 14, 7), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Opacity = 0, IsHitTestVisible = false };
        BatteryView battery;

        IntPtr hwnd, lastFg, typingFrom;
        TrayIcon tray;
        uint taskbarCreated;
        bool expanded, pinned, hover, fileDrag, hidden, typing, covered;
        int page = -1, slideDir = 1, wheelAt;
        NotchPage leaving;
        DateTime enteredAt, outsideAt, holdUntil;
        public bool InnerDrag;

        public static int PageIndex(string name) { return Math.Max(0, Array.IndexOf(Names, name.ToLowerInvariant())); }

        public NotchWindow()
        {
            Title = Program.WindowTitle;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Background = null;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Width = WinW;
            Height = WinH;
            AllowDrop = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            BuildBar();
            open.RenderTransform = openScale;
            open.RenderTransformOrigin = new Point(0.5, 0);
            open.Visibility = Visibility.Hidden;       // hidden, not collapsed: layout is done before the first hover
            pageHost.Margin = new Thickness(16, BarHeight, 16, 0);
            pageHost.VerticalAlignment = VerticalAlignment.Top;
            open.Children.Add(pageHost);
            open.Children.Add(toastBox);
            content.Children.Add(closed);
            content.Children.Add(open);
            root.RenderTransform = hide;
            root.Children.Add(glass);
            root.Children.Add(shape);
            root.Children.Add(content);
            Content = root;

            closed.WidthChanged += delegate { if (!expanded) Go(); };
            glass.FirstFrame += delegate { Ticker.Add(Step); };
            DesktopWatch.Changed += Around;
            watch.Tick += delegate { Watch(); };
            guard.Tick += delegate { Guard(); };
            guard.Start();

            App.Sys.Updated += OnSample;
            App.Audio.Changed += moved => { if (moved && !expanded && Settings.ShowVolumeHud) closed.ShowVolume(); };
            App.Audio.Headphones += OnHeadphones;
            App.Timer.Finished += OnTimerFinished;
            w.Snap(closed.WantedWidth);
            Apply();
        }

        void BuildBar()
        {
            var bar = new Grid { Height = 34, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(14, 9, 14, 0) };
            bar.Cols(0, -1, 0);
            tabs = new Segmented(Glyphs, Labels, true, 37, 32);
            tabs.Changed += i => ShowPage(i);
            bar.Children.Add(tabs.At(0, 0));

            toastBox.Child = toast;

            var right = new StackPanel { Orientation = Orientation.Horizontal };
            battery = new BatteryView();
            right.Children.Add(battery.With(0, 0, 8, 0));
            pin = Ui.IconButton("pin", 14, 32, "Keep open", TogglePin);
            gear = Ui.IconButton("gear", 15, 32, "Settings", () => ShowPage(SettingsPage));
            right.Children.Add(pin);
            right.Children.Add(gear);
            bar.Children.Add(right.At(0, 2));
            open.Children.Add(bar);
        }

        // ---- window plumbing -----------------------------------------------------------

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            NoActivate(true);
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
            Overlay.Transparent(hwnd);
            Place();
            Native.AddClipboardFormatListener(hwnd);
            Native.RegisterHotKey(hwnd, 1, 0x4000 | 0x1 | 0x2, 0x20);   // Ctrl+Alt+Space
            taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
            Region(false);
            tray = new TrayIcon(hwnd)
            {
                Open = () => Open(0, 4), OpenSettings = () => Open(SettingsPage, 4), Quit = Quit, TurnOff = TurnOff
            };
            Settings.Changed += OnSettings;
            // Build the first page while idle so the very first hover is already smooth.
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate
            {
                if (page < 0) ShowPage(0);
                if (Settings.FirstRun) { Settings.FirstRun = false; Settings.Save(); Open(0, 5); Say("Hover here any time"); }
                Prepare(0);
            }));
        }

        /// <summary>Builds the other pages one at a time while nothing else is going on, so opening them never stutters.</summary>
        void Prepare(int i)
        {
            if (i >= pages.Length) return;
            var t = new DispatcherTimer(DispatcherPriority.SystemIdle) { Interval = TimeSpan.FromMilliseconds(200) };
            t.Tick += delegate
            {
                if (expanded || reveal.Value > 0) return;
                t.Stop();
                Rehearse(i);
                Tools.Later(160, delegate { EndRehearsal(); Prepare(i + 1); });
            };
            t.Start();
        }

        int rehearsing = -1;

        /// <summary>
        /// Draws a page once at a strength too faint to see, inside the closed notch. That loads its fonts,
        /// code and GPU resources, which would otherwise make the first real opening stutter.
        /// </summary>
        void Rehearse(int i)
        {
            var p = GetPage(i);
            rehearsing = i;
            p.Visibility = Visibility.Visible;
            p.Opacity = 1;
            open.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).PixelsPerDip);
            open.Opacity = 0.003;
            open.Visibility = Visibility.Visible;
            open.UpdateLayout();
            p.Refresh();
            if (i == 0 && Settings.Glass) { glass.Visibility = Visibility.Visible; glass.Warm(true); }
        }

        void EndRehearsal()
        {
            if (rehearsing < 0) return;
            if (rehearsing != page) pages[rehearsing].Visibility = Visibility.Hidden;
            if (rehearsing == 0 && glass.Warm(false)) glass.Visibility = Visibility.Hidden;
            rehearsing = -1;
            if (!expanded) { open.Visibility = Visibility.Hidden; open.CacheMode = null; }
        }

#if PREVIEW
        static readonly bool Sample = true;
#else
        static readonly bool Sample = false;
#endif
        int regionKey = -1;

        /// <summary>
        /// Limits the window to the notch so clicks beside it reach the program underneath. Opened up while
        /// the notch is moving, tightened once it rests, so it is touched only twice per animation.
        /// </summary>
        void Region(bool moving)
        {
            if (hwnd == IntPtr.Zero) return;
            double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double half = w.Value / 2 + (expanded ? 15 : 8), tall = h.Value + 1;
            int l = 0, r = (int)(WinW * k) + 1, b = (int)(WinH * k) + 1;
            if (!moving) { l = (int)((WinW / 2 - half) * k); r = (int)Math.Ceiling((WinW / 2 + half) * k); b = hidden ? 0 : (int)Math.Ceiling(tall * k); }
            int key = l * 7919 + r * 31 + b;
            if (key == regionKey) return;
            regionKey = key;
            Native.SetWindowRgn(hwnd, Native.CreateRectRgn(l, 0, r, b), true);     // Windows owns the region from here
        }

        void NoActivate(bool on) { Overlay.NoActivate(hwnd, on); }

        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x031D) App.Clips.OnClipboardUpdate();
            else if (msg == 0x0312) { if (expanded) Close(true); else Open(Math.Max(0, page), 4); }
            else if (msg == TrayIcon.Message) tray.OnMessage(lp.ToInt32() & 0xFFFF);
            else if (msg == 0x007E) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Place));
            else if (msg == taskbarCreated && tray != null) { tray.Add(); App.DesktopCame(); }
            else if (msg == Program.ShowMessage)
            {
                if (wp.ToInt32() == -2) TurnOff();
                else if (wp.ToInt32() < 0) Quit();
                else Open(Math.Min(wp.ToInt32(), SettingsPage), 4);
            }
            return IntPtr.Zero;
        }

        public static List<Native.MONITORINFO> Monitors(List<IntPtr> handles)
        {
            var list = new List<Native.MONITORINFO>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, IntPtr rc, IntPtr l)
            {
                var i = new Native.MONITORINFO { cbSize = 40 };
                if (Native.GetMonitorInfo(m, ref i))
                {
                    int at = (i.dwFlags & 1) != 0 ? 0 : list.Count;     // main display is always first
                    list.Insert(at, i);
                    if (handles != null) handles.Insert(at, m);
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        Native.RECT screen;

        void Place()
        {
            var handles = new List<IntPtr>();
            var all = Monitors(handles);
            if (all.Count == 0) return;
            int n = Settings.Monitor < all.Count ? Settings.Monitor : 0;
            screen = all[n].rcMonitor;
            uint dx, dy;
            if (Native.GetDpiForMonitor(handles[n], 0, out dx, out dy) != 0) dx = 96;
            int px = (int)Math.Round(WinW * dx / 96.0);
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, screen.Left + (screen.Width - px) / 2, screen.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        protected override void OnDpiChanged(DpiScale a, DpiScale b)
        {
            base.OnDpiChanged(a, b);
            regionKey = -1;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { Place(); Go(); }));
        }

        void OnSettings()
        {
            Theme.ApplyLook();
            Place();
            Around();
            if (expanded) UseGlass(Settings.Glass);
            closed.Update();
            if (!Settings.HideInFullscreen) Hide(false);
        }

        /// <summary>Once a second: stay on top, step aside for full screen apps, keep the clock right.</summary>
        void Guard()
        {
            var fg = Native.GetForegroundWindow();
            if (fg != lastFg && fg != hwnd)
            {
                lastFg = fg;
                Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
            }
            if (Settings.HideInFullscreen) Hide(!expanded && IsFullscreen(fg));
            if (!hidden) closed.UpdateClock();
        }

        bool IsFullscreen(IntPtr fg)
        {
            Native.RECT r;
            if (fg == IntPtr.Zero || fg == hwnd || !Native.GetWindowRect(fg, out r)) return false;
            if (r.Left > screen.Left || r.Top > screen.Top || r.Right < screen.Right || r.Bottom < screen.Bottom) return false;
            bool exact = r.Left == screen.Left && r.Top == screen.Top && r.Right == screen.Right && r.Bottom == screen.Bottom;
            bool caption = (Native.GetWindowLong(fg, Native.GWL_STYLE) & Native.WS_CAPTION) == Native.WS_CAPTION;
            if (caption && !exact) return false;                        // just a maximised window
            var s = new StringBuilder(64);
            Native.GetClassName(fg, s, 64);
            var c = s.ToString();
            return c != "Progman" && c != "WorkerW" && c != "XamlExplorerHostIslandWindow" && c != "MultitaskingViewFrame";
        }

        /// <summary>Tucks the notch away while a window, and so its tabs or title bar, is underneath.</summary>
        void Around()
        {
            double k = screen.Width > 0 ? VisualTreeHelper.GetDpi(this).DpiScaleX : 1;
            int mid = (screen.Left + screen.Right) / 2, half = (int)(96 * k);
            bool c = Settings.Tuck && DesktopWatch.Covers(new Native.RECT { Left = mid - half, Right = mid + half, Top = screen.Top, Bottom = screen.Top + (int)(ClosedH * k) });
            if (c == covered) return;
            covered = c;
            if (!expanded) Go();
        }

        void UseGlass(bool on)
        {
            if (on == (glass.Visibility == Visibility.Visible)) return;
            glass.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            if (on) glass.Start(hwnd); else { glass.Stop(hwnd); clear.Snap(0); Ticker.Add(Step); }
        }

        void Hide(bool on)
        {
            if (hidden == on) return;
            hidden = on;
            offY.Target = on ? -ClosedH - 6 : 0;
            Region(true);
            Ticker.Add(Step);
        }

        void Quit()
        {
            Native.RemoveClipboardFormatListener(hwnd);
            Native.UnregisterHotKey(hwnd, 1);
            tray.Remove();
            Taskbar.Apply(false);
            LockArt.Restore();
            if (pages[Notes] != null) pages[Notes].Hidden();        // flush notes
            Application.Current.Shutdown();
        }

        public void RequestQuit() { Quit(); }

        /// <summary>Quits and does not come back at the next sign-in. Settings, pins and notes are kept.</summary>
        public void TurnOff() { Startup.On = false; Quit(); }

        public void CloseNow() { hover = false; Close(true); }

        // ---- open and close --------------------------------------------------------------

        public bool Expanded { get { return expanded; } }
        public bool AwayForFullScreen { get { return hidden; } }

        /// <summary>Opens from code. Stays for a few seconds even when the mouse is elsewhere.</summary>
        public void Open(int index, double holdSeconds)
        {
            holdUntil = DateTime.UtcNow.AddSeconds(holdSeconds);
            Expand(index);
        }

        void Expand(int index)
        {
            outsideAt = DateTime.MaxValue;
            Hide(false);
            EndRehearsal();
            if (!expanded)
            {
                expanded = true;
                App.Sys.Detailed = true;
                UseGlass(Settings.Glass);
                w.Tune(0.42, 0.78); h.Tune(0.42, 0.78); reveal.Tune(0.36, 1);
                open.Visibility = Visibility.Visible;
                battery.Update();
#if BENCH
                Bench.Start();
#endif
                if (page == index) { pages[page].Shown(); pages[page].Refresh(); }
#if BENCH
                Bench.Lap("page shown");
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { Bench.Lap("first layout and render"); }));
#endif
            }
            ShowPage(index);
            Go();
            watch.Start();
        }

        void Close(bool force)
        {
            if (!expanded || (pinned && !force)) return;
            if (force) hover = false;       // stay closed until the mouse leaves and comes back
            expanded = false;
            if (force && pinned) TogglePin();
            EndTyping();
            App.Sys.Detailed = false;
            if (page >= 0) pages[page].Hidden();
            w.Tune(0.34, 0.92); h.Tune(0.34, 0.92); reveal.Tune(0.22, 1);
            closed.Update();
            closed.Touch(CursorInside());
            Go();
        }

        void TogglePin()
        {
            pinned = !pinned;
            var t = (Glyph)pin.Content;
            t.Text = pinned ? "pinned" : "pin";
            t.Foreground = pinned ? Theme.Accent : Theme.Dim;
            pin.ToolTip = pinned ? "Let it close" : "Keep open";
        }

        NotchPage GetPage(int i)
        {
            if (pages[i] != null) return pages[i];
            NotchPage p;
            switch (i)
            {
                case MusicTab: p = new MusicPage(); break;
                case TasksTab: p = new TasksPage(); break;
                case PerformanceTab: p = new PerformancePage(); break;
                case ControlTab: p = new ControlPage(); break;
                case WeatherTab: p = new WeatherPage(); break;
                case TodayTab: p = new TodayPage(); break;
                case CalendarTab: p = new CalendarPage(); break;
                case ClipboardTab: p = new ClipboardPage(); break;
                case Shelf: p = new ShelfPage(); break;
                case TimerTab: p = new TimerPage(); break;
                case Notes: p = new NotesPage(); break;
                case SettingsPage: p = new SettingsPageView(); break;
                default: p = new HomePage(); break;
            }
            p.Height = p.Body;
            p.VerticalAlignment = VerticalAlignment.Top;
            p.RenderTransform = new TranslateTransform();
            p.Visibility = Visibility.Hidden;       // stays attached and laid out, so switching to it is instant
            pageHost.Children.Add(p);
            return pages[i] = p;
        }

        public void ShowPage(int i)
        {
            if (i == page) return;
            EndTyping();
            if (leaving != null) leaving.Visibility = Visibility.Hidden;
            leaving = page >= 0 ? pages[page] : null;
            slideDir = i > page ? 1 : -1;
            page = i;
            var p = GetPage(i);
            if (leaving != null) { leaving.Hidden(); leaving.IsHitTestVisible = false; }
            p.IsHitTestVisible = true;
            if (p == leaving) leaving = null;
            p.Visibility = Visibility.Visible;
            slide.Snap(leaving == null || reveal.Value < 0.2 ? 1 : 0);
            slide.Target = 1;
            tabs.Select(i == SettingsPage ? -1 : i, false);
            ((Glyph)gear.Content).Foreground = i == SettingsPage ? Theme.Accent : Theme.Dim;
            if (expanded) { if (!Sample) p.Shown(); p.Refresh(); }
            Go();
        }

        /// <summary>A page calls this after changing its Body: the notch grows or shrinks to match.</summary>
        public void Fit(NotchPage p)
        {
            p.Height = p.Body;
            if (page >= 0 && p == pages[page]) Go();
        }

        void Go()
        {
            if (expanded)
            {
                w.Target = Inner;
                h.Target = BarHeight + pages[page].Body + Bottom;
                reveal.Target = 1;
            }
            else
            {
                bool tuck = covered && !closed.Busy;
                w.Target = tuck ? (hover ? 130 : 84) : closed.WantedWidth + (hover ? 8 : 0);
                h.Target = tuck ? (hover ? 6 : 3) : ClosedH + (hover ? 3 : 0);
                reveal.Target = 0;
            }
            Region(true);
            Ticker.Add(Step);
        }

        bool Step(double dt)
        {
            bool m = w.Step(dt);
            m |= h.Step(dt);
            m |= reveal.Step(dt);
            m |= slide.Step(dt);
            m |= offY.Step(dt);
            clear.Target = expanded && glass.Ready ? 1 : 0;
            m |= clear.Step(dt);
            Apply();
            if (!m) Region(false);
            return m;
        }

        void Apply()
        {
            double p = Math.Max(0, Math.Min(1, reveal.Value));
            double ear = 7 + 7 * p, r = 13 + 17 * p;
            double tuck = expanded ? 0 : Math.Max(0, Math.Min(1, 1 - (h.Value - 6) / 12));
            ear = Math.Min(ear, Math.Max(0, h.Value) * 0.5);
            // The black notch melts into glass as it opens, and is solid black again before it closes.
            double see = clear.Value * Math.Max(0, Math.Min(1, (p - 0.35) / 0.5));
            var g = shape.Draw(WinW / 2, w.Value, Math.Max(1, h.Value), ear, r, 1 - see, tuck);
            if (glass.Visibility == Visibility.Visible)
            {
                glass.Clip = g;
                glass.SetShape((WinW - w.Value) / 2, -80, (WinW + w.Value) / 2, h.Value, r);
                if (p == 0 && !expanded) UseGlass(false);
            }
            bool still = expanded && w.Value == w.Target && h.Value == h.Target;
            content.Clip = still ? null : g;            // the clip is only needed while the edges move

            closed.Width = Math.Max(0, w.Value);
            double c = Math.Max(0, 1 - p * 3.2) * (1 - tuck);
            closed.Opacity = c;
            closed.Visibility = c > 0 ? Visibility.Visible : Visibility.Hidden;

            open.Opacity = Math.Max(0, Math.Min(1, (p - 0.2) / 0.7));
            open.IsHitTestVisible = expanded;
            openScale.ScaleX = openScale.ScaleY = 0.92 + 0.08 * p;
            if (p == 0 && !expanded) open.Visibility = Visibility.Hidden;

            double s = slide.Value;
            if (page >= 0)
            {
                pages[page].Opacity = s;
                ((TranslateTransform)pages[page].RenderTransform).X = slideDir * (1 - s) * 36;
            }
            // Text is expensive to draw, so sliding pages are moved as finished pictures.
            bool sliding = slide.Value != slide.Target;
            if (page >= 0) Picture(pages[page], sliding);
            if (leaving != null)
            {
                Picture(leaving, true);
                leaving.Opacity = Math.Max(0, 1 - s * 2);
                ((TranslateTransform)leaving.RenderTransform).X = -slideDir * s * 36;
                if (s > 0.98) { leaving.Visibility = Visibility.Hidden; Picture(leaving, false); leaving = null; }
            }
            hide.Y = offY.Value;

            // While opening or closing, the content scales and fades as one texture instead of being redrawn.
            bool zooming = reveal.Value != reveal.Target;
            if (zooming != (open.CacheMode != null))
                open.CacheMode = zooming ? new BitmapCache(VisualTreeHelper.GetDpi(this).PixelsPerDip) : null;
        }

        void Picture(UIElement e, bool on)
        {
            if (on != (e.CacheMode != null)) e.CacheMode = on ? new BitmapCache(VisualTreeHelper.GetDpi(this).PixelsPerDip) : null;
        }

#if PREVIEW
        /// <summary>For tools\Preview.cs: hands over the content, to be shown in an off-screen window.</summary>
        internal Grid TakeContent() { Content = null; return root; }

        /// <summary>Jumps to a finished state. index -1 is the closed notch.</summary>
        internal void Pose(int index)
        {
            expanded = index >= 0;
            open.Visibility = expanded ? Visibility.Visible : Visibility.Hidden;
            glass.Visibility = expanded ? Visibility.Visible : Visibility.Hidden;
            if (expanded) { ShowPage(index); if (index != TasksTab) pages[index].Shown(); } else closed.Update();     // the tasks page would start listing real programs
            battery.Update();
            Go();
            foreach (var s in new[] { w, h, reveal, slide }) s.Snap(s.Target);
            clear.Snap(expanded ? 1 : 0);
            Apply();
            root.UpdateLayout();
            if (expanded) pages[index].Refresh(); else closed.UpdateStats();
        }

        internal GlassLayer GlassForPreview { get { return glass; } }
        internal NotchPage PageAt(int i) { return GetPage(i); }
#endif

        // ---- mouse -----------------------------------------------------------------------

        bool CursorInside()
        {
            Native.POINT p;
            Native.RECT r;
            if (!Native.GetCursorPos(out p) || !Native.GetWindowRect(hwnd, out r)) return false;
            double k = r.Width / WinW, x = (p.X - r.Left) / k - WinW / 2, y = (p.Y - r.Top) / k;
            double pad = expanded ? 10 : 2;
            return Math.Abs(x) <= Math.Max(w.Value, w.Target) / 2 + pad && y >= -1 && y <= Math.Max(h.Value, h.Target) + pad;
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            if (expanded || hover) return;
            hover = true;
            closed.Touch(true);
            enteredAt = DateTime.UtcNow;
            Go();
            watch.Start();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!expanded) Expand(Math.Max(0, page));
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            if (!expanded)
            {
                if (Settings.ScrollVolume) { App.Audio.Step(e.Delta > 0 ? 1 : -1); enteredAt = DateTime.UtcNow.AddSeconds(1.2); }
                e.Handled = true;
                return;
            }
            if (e.GetPosition(root).Y < BarHeight && page != SettingsPage)
            {
                e.Handled = true;
                if (Environment.TickCount - wheelAt < 160) return;
                wheelAt = Environment.TickCount;
                int n = page + (e.Delta > 0 ? -1 : 1);
                if (n >= 0 && n < Labels.Length) ShowPage(n);
            }
        }

        void Watch()
        {
            bool inside = CursorInside();
            var now = DateTime.UtcNow;
            if (!expanded)
            {
                if (!inside) { if (hover) { hover = false; Go(); } closed.Touch(false); watch.Stop(); return; }
                if (hover && Settings.OpenOnHover && (now - enteredAt).TotalMilliseconds > (covered || closed.Smiling ? 190 : 110)) Expand(Math.Max(0, page));
                return;
            }
            bool pressed = (Native.GetAsyncKeyState(1) & 0x8000) != 0;
            if (inside || pinned || InnerDrag || typing || fileDrag || (pressed && outsideAt == DateTime.MaxValue) || now < holdUntil)
            {
                // Once the mouse has been inside, normal closing rules apply, but a pointer just passing by should not cut it short.
                if (inside && holdUntil > now.AddSeconds(1.5)) holdUntil = now.AddSeconds(1.5);
                outsideAt = DateTime.MaxValue;
                return;
            }
            if (outsideAt == DateTime.MaxValue) outsideAt = now;
            else if ((now - outsideAt).TotalMilliseconds > 260) { hover = false; Close(false); }
        }

        // ---- files dragged onto the notch --------------------------------------------------

        protected override void OnDragEnter(DragEventArgs e)
        {
            bool files = e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effects = files ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            if (!files || InnerDrag) return;
            fileDrag = true;
            Expand(Shelf);
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && !InnerDrag ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        protected override void OnDragLeave(DragEventArgs e) { fileDrag = false; }

        protected override void OnDrop(DragEventArgs e)
        {
            fileDrag = false;
            var f = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (f != null && !InnerDrag) ((ShelfPage)GetPage(Shelf)).Add(f);
            e.Handled = true;
        }

        // ---- keyboard ----------------------------------------------------------------------

        /// <summary>The notch never takes focus on its own. Text boxes call this when clicked.</summary>
        public void BeginTyping(IInputElement box)
        {
            if (!typing)
            {
                typingFrom = Native.GetForegroundWindow();
                NoActivate(false);
                typing = true;
            }
            Native.SetForegroundWindow(hwnd);
            Activate();
            Keyboard.Focus(box);
        }

        public void EndTyping()
        {
            if (!typing) return;
            typing = false;
            Keyboard.ClearFocus();
            NoActivate(true);
            if (Native.GetForegroundWindow() == hwnd && Native.IsWindow(typingFrom)) Native.SetForegroundWindow(typingFrom);
        }

        protected override void OnDeactivated(EventArgs e)
        {
            base.OnDeactivated(e);
            if (typing) { typing = false; NoActivate(true); }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Key == Key.Escape) { Close(true); e.Handled = true; }
        }

        // ---- updates -----------------------------------------------------------------------

        void OnSample()
        {
            if (expanded)
            {
                battery.Update();
                if (page >= 0) pages[page].Refresh();
            }
            else closed.UpdateStats();
        }

        /// <summary>Short message, in the tab bar when open or in the notch itself when closed.</summary>
        public void Say(string text) { Say(text, 2.4); }

        public void Say(string text, double seconds) { Say(text, seconds, null); }

        public void Say(string text, double seconds, string glyph)
        {
            if (!expanded) { closed.ShowMessage(text, seconds, glyph); return; }
            toast.Text = text;
            toastBox.Margin = new Thickness(0, BarHeight + pages[page].Body - 36, 0, 0);
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromSeconds(0.12)));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromSeconds(seconds)));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(seconds + 0.4)));
            toastBox.BeginAnimation(OpacityProperty, a);
        }

        /// <summary>Bluetooth headphones say hello, and a moment later how full their battery is.</summary>
        async void OnHeadphones(string name, bool on)
        {
            if (!Settings.ShowDevices) return;
            Say(name + (on ? " connected" : " disconnected"), 3, "headphones");
            if (!on) return;
            await System.Threading.Tasks.Task.Delay(2600);          // they report the level a little later
            var all = await BluetoothService.List();
            var d = all == null ? null : all.Find(x => x.Connected && x.Battery >= 0 && x.Name == name);
            if (d != null) Say(name + "  " + d.Battery + "%", 2.6, "headphones");
        }

        void OnTimerFinished()
        {
            Open(TimerTab, 6);
            Say("Time is up");
            int n = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            t.Tick += delegate { SystemSounds.Exclamation.Play(); if (++n >= 2) t.Stop(); };
            SystemSounds.Exclamation.Play();
            t.Start();
        }
    }
}
