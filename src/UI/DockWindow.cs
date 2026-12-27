using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>Glass dock at the bottom of the screen: pinned and running programs, with magnification.</summary>
    internal sealed class DockWindow : Window
    {
        const double Size = 48, Gap = 10, PadX = 12, PadY = 9, Lift = 8, Grow = 0.52, Reach = 128, WinH = 226, SepW = 13, ModGap = 12;
        const double BarH = Size + PadY * 2;

        sealed class Item
        {
            public string Id, Name, Glyph;          // Glyph is set for the built-in buttons
            public AppIcon Image;
            public bool Pinned, Separator;
            public List<IntPtr> Windows = new List<IntPtr>();
            public double X, Scale = 1;             // centre and size, refreshed on every draw
            public readonly Spring Hop = new Spring(0, 0.42, 0.5, 0.05);
            public readonly Spring Slide = new Spring(0, 0.30, 0.86, 0.1);     // way still to go after the order changed
        }

        List<Item> items = new List<Item>();
        readonly Dictionary<IntPtr, string> ids = new Dictionary<IntPtr, string>();
        readonly Dictionary<string, Item> known = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        readonly GlassLayer glass = new GlassLayer(), shelfGlass = new GlassLayer();
        readonly DockModules mods = new DockModules();
        readonly TranslateTransform modShift = new TranslateTransform();
        readonly DockPreview preview = new DockPreview();
        readonly System.Windows.Controls.Border shelfSolid = new System.Windows.Controls.Border { Background = Theme.Solid(0xFF0B0C0E), BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(24), Height = DockModules.Row, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        readonly Spring shelf = new Spring(Settings.DockShelf ? 1 : 0, 0.34, 0.86, 0.003);
        DateTime hotSince;
        readonly Face face;
        readonly System.Windows.Controls.Grid root = new System.Windows.Controls.Grid();
        readonly Spring zoom = new Spring(0, 0.26, 1, 0.003), drop = new Spring(0, 0.38, 0.9, 0.1), width = new Spring(100, 0.34, 0.85, 0.1), aim = new Spring(0, 0.09, 1, 0.1);
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        IntPtr hwnd, front;
        string signature = "";
        double mouse;
        bool inside, covered, down, menu;
        DateTime since;
        int hot = -1, regionKey = -1;
        Native.RECT place;          // where the window sits, in pixels

        public DockWindow()
        {
            Title = "Vecto Dock Window";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Background = null;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            AllowDrop = true;
            Width = 400;
            Height = WinH;
            WindowStartupLocation = WindowStartupLocation.Manual;
            face = new Face(this);
            glass.Twin = shelfGlass;
            mods.RenderTransform = shelfSolid.RenderTransform = modShift;
            mods.Resized += delegate { if (hwnd != IntPtr.Zero) { Place(); Go(); } };
            preview.Picked += Show;
            root.Children.Add(shelfGlass);
            root.Children.Add(shelfSolid);
            root.Children.Add(glass);
            root.Children.Add(mods);
            root.Children.Add(face);
            Content = root;
            watch.Tick += delegate { Watch(); };
            glass.FirstFrame += delegate { Ticker.Add(Step); };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            Overlay.NoActivate(hwnd, true);
            Overlay.Transparent(hwnd);
            if (Settings.Pins == null)
            {
                var t = new Thread(delegate()
                {
                    var pins = ShellItems.TaskbarPins().ToArray();
                    Dispatcher.BeginInvoke(new Action(delegate { Settings.Pins = Settings.TaskbarSeen = pins; Settings.Save(); Refresh(); }));
                }) { IsBackground = true };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
            }
            DesktopWatch.Changed += Refresh;
            Settings.Changed += OnSettings;
            Refresh();
            width.Snap(width.Target);
            if (Settings.Glass) glass.Start(hwnd);
            Apply();
            Region(false);
        }

        protected override void OnClosed(EventArgs e)
        {
            DesktopWatch.Changed -= Refresh;
            Settings.Changed -= OnSettings;
            watch.Stop();
            glass.Stop(hwnd);
            mods.Detach();
            preview.Close();
            base.OnClosed(e);
        }

        void OnSettings()
        {
            mods.Build();
            Repaint();
            if (Settings.Glass != glass.Ready) { if (Settings.Glass) glass.Start(hwnd); else glass.Stop(hwnd); }
            Go();
        }

        // ---- contents ------------------------------------------------------------------------

        int mark = Settings.TaskbarSeen == null ? 0 : Settings.TaskbarMark;
        readonly DateTime follow = DateTime.UtcNow.AddSeconds(Taskbar.Ready ? 3 : 25);      // right after sign-in Store apps cannot be read yet

        /// <summary>Adds what was newly pinned to the Windows taskbar, which is how many programs and people do it.</summary>
        void Follow()
        {
            if (Settings.Pins == null || trial != null || DateTime.UtcNow < follow) return;
            int now = ShellItems.TaskbarMark();
            if (now == mark) return;
            mark = now;
            var t = new Thread(delegate()
            {
                bool all;
                var list = ShellItems.OnTaskbar(out all);
                Dispatcher.BeginInvoke(new Action(delegate { Merge(list, all, now); }));
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        internal void Merge(List<string> list, bool all, int at)
        {
            if (trial != null) { mark = 0; return; }            // an icon is being carried: look again afterwards
            var fresh = ShellItems.NewPins(Settings.Pins, Settings.TaskbarSeen, list);
            // Something that could not be read just now must not look new the next time.
            var seen = new List<string>(list);
            if (!all && Settings.TaskbarSeen != null) foreach (var s in Settings.TaskbarSeen) if (!seen.Contains(s)) seen.Add(s);
            bool same = Settings.TaskbarSeen != null && string.Join("|", seen) == string.Join("|", Settings.TaskbarSeen);
            if (!all) at = 0;                                   // the next start looks again
            if (same && fresh.Count == 0 && at == Settings.TaskbarMark) return;
            Settings.TaskbarSeen = seen.ToArray();
            Settings.TaskbarMark = at;
            if (fresh.Count > 0) Settings.Pins = Insert(Settings.Pins, fresh, -1);
            Settings.Save();
            Refresh();
            foreach (var id in fresh) Get(id).Hop.Velocity = -220;
            if (fresh.Count > 0) Ticker.Add(Step);
        }

        void Refresh()
        {
#if !PREVIEW
            Follow();
#endif
            var fg = Native.GetForegroundWindow();
            if (fg != hwnd) front = fg;
            var windows = new List<IntPtr>();
#if !PREVIEW
            Native.EnumWindows(delegate(IntPtr h, IntPtr l) { if (ProcessMonitor.IsAppWindow(h)) windows.Add(h); return true; }, IntPtr.Zero);
#endif

            var groups = new Dictionary<string, List<IntPtr>>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            foreach (var h in windows)
            {
                string id;
                if (!ids.TryGetValue(h, out id)) ids[h] = id = ShellItems.IdOf(h);
                if (id == null) continue;
                List<IntPtr> g;
                if (!groups.TryGetValue(id, out g)) { groups[id] = g = new List<IntPtr>(); order.Add(id); }
                g.Add(h);
            }
            foreach (var h in new List<IntPtr>(ids.Keys)) if (!windows.Contains(h)) ids.Remove(h);

            var next = new List<Item> { Button("start", "Start"), Button("tasks", "Task manager"), Button("control", "Control center"), Get("|0") };
            foreach (var p in trial ?? Settings.Pins ?? new string[0]) { var i = Get(p); i.Pinned = true; next.Add(i); }
            var extra = new List<Item>();
            // Keep running programs in the order they first appeared, so icons do not shuffle on every click.
            foreach (var old in items) if (old.Id != null && !old.Pinned && groups.ContainsKey(old.Id) && !next.Contains(old)) extra.Add(old);
            foreach (var id in order) { var i = Get(id); if (!next.Contains(i) && !extra.Contains(i)) { i.Pinned = false; extra.Add(i); } }
            if (extra.Count > 0) { next.Add(Get("|1")); next.AddRange(extra); }
            next.Add(Get("|2"));
            next.Add(Button("widgets", "Widgets"));
            next.Add(Button("download", "Downloads"));
            next.Add(Button("trash", "Recycle Bin"));

            var sig = new StringBuilder();
            foreach (var i in next)
            {
                List<IntPtr> g;
                i.Windows = i.Id != null && groups.TryGetValue(i.Id, out g) ? g : new List<IntPtr>();
                sig.Append(i.Id ?? i.Glyph).Append(i.Windows.Count).Append(i.Windows.Contains(front) ? '*' : ' ');
            }
            var before = new Dictionary<Item, double>();
            foreach (var i in items) before[i] = i.X - Width / 2;
            bool moved = sig.ToString() != signature && items.Count > 0;
            // The pointer stays on the same icon when others come or go. A click must never reach its neighbour.
            var under = hot >= 0 && hot < items.Count ? items[hot] : null;
            items = next;
            hot = under == null ? -1 : items.IndexOf(under);
            width.Target = Wide(0);
            Place();
            if (moved) Glide(before);
#if BENCH
            covered = false;            // always on show in bench builds, magnified in the middle, to be photographed
            inside = true;
            aim.Target = Width / 2;
#else
            covered = DesktopWatch.Covers(BarArea());
#endif
            if (sig.ToString() != signature) { signature = sig.ToString(); Go(); }
            else if (drop.Target != WantedDrop) Go();
        }

        Item Button(string glyph, string name) { var i = Get("*" + glyph); i.Name = name; if (i.Glyph == null) { i.Glyph = glyph; Paint(new[] { i }); } return i; }

        Item Get(string id)
        {
            Item i;
            if (known.TryGetValue(id, out i)) return i;
            i = known[id] = new Item();
            if (id[0] == '|') { i.Separator = true; return i; }
            if (id[0] == '*') return i;
            i.Id = id;
            i.Name = "";
            var item = i;
            Paint(new[] { item });
            return i;
        }

        /// <summary>Icon sizes in screen pixels, from resting to fully magnified, so that no picture is ever enlarged.</summary>
        int[] Sizes() { return Array.ConvertAll(new[] { 1, 1.07, 1.14, 1.21, 1.28, 1.36, 1.44, 1 + Grow }, f => (int)Math.Round(Size * f * K)); }

        /// <summary>Shell icons can take a while, so they are made on their own thread and pop in when ready.</summary>
        void Paint(IEnumerable<Item> which)
        {
            var list = new List<Item>(which);
            var sizes = Sizes();
            bool plate = Settings.MacIcons;
            var t = new Thread(delegate()
            {
                foreach (var one in list)
                {
                    var item = one;
                    try
                    {
                        var img = item.Glyph != null ? AppIcon.Button(item.Glyph, Tiles[item.Glyph], sizes) : AppIcon.Load(item.Id, plate, IsLight(item.Id), sizes);
                        var name = item.Glyph != null ? null : ShellItems.Name(item.Id);
                        Dispatcher.BeginInvoke(new Action(delegate { item.Image = img; if (name != null) item.Name = name; face.InvalidateVisual(); }));
                    }
                    catch (Exception ex) { Log.Write(ex); }
                }
                Dispatcher.CurrentDispatcher.InvokeShutdown();      // drawing here made one for this thread
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        static readonly Dictionary<string, Brush> Tiles = new Dictionary<string, Brush>
        {
            { "start", Sky.Down(0x59B2FF, 0x2467E8) }, { "tasks", Sky.Down(0x55DDA6, 0x12926B) }, { "control", Sky.Down(0x9AA3B5, 0x565E70) },
            { "widgets", Sky.Down(0xC59BFF, 0x7A48E0) }, { "download", Sky.Down(0x5FD9F0, 0x1787C2) }, { "trash", Sky.Down(0x808898, 0x434957) }
        };
        static bool IsLight(string id) { return Array.IndexOf(Settings.LightIcons.Split('|'), id) >= 0; }
        /// <summary>Tries again for programs whose icon could not be read.</summary>
        public void Mend()
        {
            var l = new List<Item>(known.Values).FindAll(i => i.Id != null && i.Image == null);
            if (l.Count > 0) Paint(l);
        }

        int painted;            // the size and style the icons were made for
        void Repaint()
        {
            int key = Sizes()[0] * 2 + (Settings.MacIcons ? 1 : 0);
            if (key == painted) return;
            bool first = painted == 0;
            painted = key;
            if (!first) Paint(new List<Item>(known.Values).FindAll(i => i.Id != null || i.Glyph != null));
        }

        double Wide(double amount)
        {
            double w = PadX * 2 - Gap;
            foreach (var i in items) w += i.Separator ? SepW : Size + Gap;
            return w + amount * Size * Grow * Reach / (Size + Gap);
        }

        // ---- place and shape -------------------------------------------------------------------

        void Place()
        {
            var handles = new List<IntPtr>();
            var all = NotchWindow.Monitors(handles);
            if (all.Count == 0) return;
            int n = Settings.Monitor < all.Count ? Settings.Monitor : 0;
            uint dx, dy;
            if (Native.GetDpiForMonitor(handles[n], 0, out dx, out dy) != 0) dx = 96;
            double k = dx / 96.0, w = Math.Min(all[n].rcMonitor.Width / k, Math.Ceiling((Math.Max(Wide(1) + 90, ModW + 30)) / 20) * 20);
            if (Math.Abs(Width - w) > 1) { Width = w; regionKey = -1; }
            int pw = (int)Math.Round(w * k), ph = (int)Math.Round(WinH * k);
            var r = new Native.RECT { Left = (all[n].rcMonitor.Left + all[n].rcMonitor.Right - pw) / 2, Top = all[n].rcWork.Bottom - ph };
            r.Right = r.Left + pw;
            r.Bottom = r.Top + ph;
            if (r.Left == place.Left && r.Top == place.Top && r.Right == place.Right) return;
            place = r;
            Repaint();
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, r.Left, r.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

#if PREVIEW
        /// <summary>For tools\Preview.cs: the dock with the pointer over one of its icons.</summary>
        internal System.Windows.Controls.Grid Pose(int over, params int[] running)
        {
            Refresh();
            foreach (var n in running) items[n].Windows.Add(new IntPtr(n));
            front = new IntPtr(running[0]);
            inside = true;
            covered = false;
            Go();
            zoom.Snap(1); drop.Snap(0); width.Snap(width.Target);
            aim.Snap(Width / 2); Apply();
            zoom.Snap(0); Apply();
            aim.Snap(items[over].X); zoom.Snap(1);
            Apply();
            hot = over;
            Content = null;
            return root;
        }

        internal GlassLayer GlassForPreview { get { return glass; } }
#endif

        double ModW { get { return mods.DesiredSize.Width + 16; } }
        bool HasMods { get { return Settings.DockShelf && mods.Children.Count > 0; } }

        double K { get { return place.Width > 0 ? place.Width / Width : 1; } }

        Native.RECT BarArea()
        {
            double k = K, half = width.Target / 2;
            int mid = (place.Left + place.Right) / 2;
            if (HasMods) half = Math.Max(half, ModW / 2);
            return new Native.RECT { Left = mid - (int)(half * k), Right = mid + (int)(half * k), Top = place.Bottom - (int)((BarH + Lift + (HasMods ? ModGap + DockModules.Row : 0)) * k), Bottom = place.Bottom - (int)(Lift * k) };
        }

        double WantedDrop { get { return covered && !inside && !menu ? BarH + Lift + 6 + (HasMods ? ModGap + DockModules.Row : 0) : 0; } }

        void Region(bool moving)
        {
            double k = K, half = width.Value / 2 + 2, mid = Width / 2;
            int l = 0, t = 0, r = place.Width + 1, b = place.Height + 1;
            if (!moving && zoom.Value < 0.01)
            {
                l = (int)((mid - half) * k);
                r = (int)Math.Ceiling((mid + half) * k);
                t = (int)((WinH - Lift - BarH - 2) * k);
                if (drop.Value > 1) t = place.Height - 2;       // away: only a thin strip at the edge listens
            }
            int key = l * 7919 + r * 31 + t * 131 + b + (HasMods && drop.Value < 1 ? 7 + (int)ModW : 0);
            if (key == regionKey) return;
            regionKey = key;
            var rgn = Native.CreateRectRgn(l, t, r, b);
            if (!moving && zoom.Value < 0.01 && HasMods && drop.Value < 1)
            {
                double mh = ModW / 2 + 2;
                var up = Native.CreateRectRgn((int)((mid - mh) * k), (int)((WinH - Lift - BarH - ModGap - DockModules.Row - 2) * k), (int)Math.Ceiling((mid + mh) * k), t);
                Native.CombineRgn(rgn, rgn, up, 2);
                Native.DeleteObject(up);
            }
            Native.SetWindowRgn(hwnd, rgn, true);
        }

        void Go()
        {
            width.Target = Wide(0);
            zoom.Target = inside && onIcons && Settings.DockMagnify && trial == null ? 1 : 0;
            shelf.Target = HasMods ? 1 : 0;
            drop.Target = WantedDrop;
            glass.Pace = drop.Target > 0 ? GlassLayer.Paused : inside ? GlassLayer.Lively : GlassLayer.Resting;
            Region(true);
            Ticker.Add(Step);
        }

        bool Step(double dt)
        {
            bool m = zoom.Step(dt);
            m |= drop.Step(dt);
            m |= width.Step(dt);
            m |= aim.Step(dt);
            m |= shelf.Step(dt);
            foreach (var i in items) { m |= i.Hop.Step(dt); m |= i.Slide.Step(dt); }
            // While they move, the panels are drawn from one ready picture instead of being laid out again.
            bool slides = shelf.Value != shelf.Target || drop.Value != drop.Target || zoom.Value != zoom.Target;
            if (slides != (mods.CacheMode != null)) mods.CacheMode = slides ? new BitmapCache(K) : null;
            Apply();
            if (!m && !inside) Region(false);
            return m;
        }

        /// <summary>After a change of order every icon starts where it was and slides to its new place.</summary>
        void Glide(Dictionary<Item, double> before)
        {
            foreach (var i in items) i.Slide.Snap(0);
            Lay();
            foreach (var i in items)
            {
                double x;
                if (i != held && before.TryGetValue(i, out x)) { i.Slide.Value = x - (i.X - Width / 2); i.Slide.Target = 0; }
            }
            Ticker.Add(Step);
        }

        /// <summary>Works out where every icon is now. Returns how much wider magnified icons make the bar.</summary>
        double Lay()
        {
            double total = 0, mid = Width / 2;
            double x = mid - Wide(0) / 2 + PadX;
            foreach (var i in items)
            {
                double size = i.Separator ? SepW - Gap : Size;
                double d = Math.Abs(aim.Value - (x + size / 2));
                i.Scale = i.Separator || d > Reach ? 1 : 1 + Grow * zoom.Value * Math.Pow(Math.Cos(d / Reach * Math.PI / 2), 2);
                i.X = size * i.Scale;
                total += i.X + Gap;
                x += size + Gap;
            }
            total -= Gap;
            double extra = total - (Wide(0) - PadX * 2), at = mid - total / 2;
            foreach (var i in items) { double w = i.X; i.X = at + w / 2 + i.Slide.Value; at += w + Gap; }
            if (held != null) { held.X = Math.Max(Size / 2, Math.Min(Width - Size / 2, mouse - grab)); held.Scale = 1.1; }
            return extra;
        }

        void Apply()
        {
            double mid = Width / 2, extra = Lay();
            double half = (width.Value + extra) / 2, top = WinH - Lift - BarH + drop.Value;
            Bar = new Rect(mid - half, top, half * 2, BarH);
            glass.Clip = new RectangleGeometry(Bar, 20, 20);
            glass.SetShape(Bar.Left, Bar.Top, Bar.Right, Bar.Bottom, 20);
            glass.Visibility = drop.Value > BarH ? Visibility.Hidden : Visibility.Visible;
            // The panels slide out of the bar and make a little room while icons grow under them.
            double sv = Math.Max(0, Math.Min(1, shelf.Value)), mt = top - ModGap - DockModules.Row - zoom.Value * 7 + (1 - shelf.Value) * 34;
            Shelf = new Rect(mid - ModW / 2, mt, ModW, DockModules.Row);
            bool seen = sv > 0.01 && mt < WinH;
            mods.Visibility = shelfGlass.Visibility = seen ? Visibility.Visible : Visibility.Hidden;
            mods.Opacity = shelfGlass.Opacity = sv;
            modShift.Y = mt;
            shelfSolid.Width = ModW;
            shelfSolid.Opacity = sv;
            shelfSolid.Visibility = seen && !glass.Ready ? Visibility.Visible : Visibility.Hidden;
            shelfGlass.Clip = new RectangleGeometry(Shelf, 24, 24);
            shelfGlass.SetShape(Shelf.Left, Shelf.Top, Shelf.Right, Shelf.Bottom, 24);
            face.InvalidateVisual();
        }

        Rect Bar, Shelf;
        bool onIcons = true;        // the pointer is over the icons and not over the panels

        // ---- mouse -------------------------------------------------------------------------------

        void Watch()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            double k = K, x = (p.X - place.Left) / k, y = (p.Y - place.Top) / k;
            bool over = x >= Bar.Left - 4 && x <= Bar.Right + 4 && y <= WinH + 1 && y >= (hot >= 0 ? WinH - Lift - PadY - Size * (1 + Grow) - 4 : WinH - Lift - BarH - 2);
            bool pics = preview.Holds(p, (int)(40 * k));
            if (menu) return;
            if (held != null) { since = DateTime.UtcNow; return; }
            if (dropping)
            {
                // Windows reports a drag all the time while it is above the dock, so silence means that it left.
                if ((DateTime.UtcNow - lastOver).TotalMilliseconds < 250) { since = DateTime.UtcNow; return; }
                EndDrop();
            }
            bool icons = over;
            over |= pics || (HasMods && inside && x >= Shelf.Left - 4 && x <= Shelf.Right + 4 && y >= Shelf.Top - 4 && y <= WinH);
            if (over && (icons || pics) != onIcons) { onIcons = icons || pics; if (!onIcons) hot = -1; Go(); }
            Peek(p, pics, k);
            if (!over)
            {
                if (inside && (DateTime.UtcNow - since).TotalMilliseconds < (drop.Target == 0 && covered ? 260 : 60)) return;
                inside = false;
                hot = -1;
                onIcons = true;
                preview.Dismiss();
                watch.Stop();
                Go();
                return;
            }
            if (!inside && (!covered || (DateTime.UtcNow - since).TotalMilliseconds > 130)) { inside = true; Go(); }
            if (inside) since = DateTime.UtcNow;
        }

        /// <summary>Shows window pictures after the pointer rests on a running program.</summary>
        void Peek(Native.POINT p, bool pics, double k)
        {
            if (pics) return;
            var now = DateTime.UtcNow;
            bool ok = trial == null && Settings.DockPreviews && onIcons && hot >= 0 && hot < items.Count && items[hot].Windows.Count > 0 && !down;
            double rest = (now - hotSince).TotalMilliseconds;
            if (!ok) { if (preview.Open && rest > 160) preview.Dismiss(); return; }
            if (rest < (preview.Open ? 90 : 420)) return;
            var i = items[hot];
            preview.Present(i.Windows, place.Left + (int)(i.X * k), place.Bottom - (int)((Lift + PadY + Size * (1 + Grow) + 10) * k), Widgets.Screen(place.Left + place.Width / 2, place.Top), k);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var at = e.GetPosition(root);
            mouse = at.X;
            if (down && held == null && press != null && Math.Abs(mouse - pressX) > 7) Carry(press);
            if (held != null) { Aim(held.Id); Ticker.Add(Step); return; }
            if (HasMods && at.Y < Bar.Top - 16 && at.Y > Shelf.Top)        // over the panels: they handle the mouse themselves
            {
                if (hot >= 0) { hot = -1; hotSince = DateTime.UtcNow; face.InvalidateVisual(); }
                if (!watch.IsEnabled) { since = DateTime.UtcNow; onIcons = false; if (!covered) inside = true; watch.Start(); Go(); }
                return;
            }
            if (!watch.IsEnabled) { since = DateTime.UtcNow; aim.Snap(mouse); watch.Start(); if (!covered) inside = true; Go(); }
            aim.Target = mouse;
            int h = Hit();
            if (h != hot) { hot = h; hotSince = DateTime.UtcNow; face.InvalidateVisual(); }
            Ticker.Add(Step);
        }

        int Hit()
        {
            for (int i = 0; i < items.Count; i++)
                if (!items[i].Separator && Math.Abs(mouse - items[i].X) <= Size * items[i].Scale / 2 + Gap / 2) return i;
            return -1;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            down = true;
            press = hot >= 0 && hot < items.Count && items[hot].Id != null ? items[hot] : null;
            pressX = e.GetPosition(root).X;
            face.InvalidateVisual();
        }

        // ---- changing the order, and dropping new things -----------------------------------------

        const string Gapped = "*drop";  // stands for the place where a dropped app will go
        string[] trial;                 // the pins as they would be if the mouse were released now
        Item press, held;               // pressed, and carried along with the pointer
        double pressX, grab;
        bool dropping;
        DateTime lastOver;

        void Carry(Item i)
        {
            if (!CaptureMouse()) return;
            held = i;
            grab = pressX - i.X;
            hot = -1;
            preview.Dismiss();
            trial = Settings.Pins ?? new string[0];
            i.Slide.Snap(0);
            Aim(i.Id);
            Go();
        }

        /// <summary>Puts id between the pins to the left and right of the pointer, and lets the others make room.</summary>
        void Aim(string id)
        {
            var pins = new List<string>(trial ?? Settings.Pins ?? new string[0]);
            int was = pins.FindIndex(p => string.Equals(p, id, StringComparison.OrdinalIgnoreCase));
            if (was >= 0) pins.RemoveAt(was);
            double x = held != null ? mouse - grab : mouse;
            int at = 0;
            foreach (var p in pins) { var i = Get(p); if (i.X - i.Slide.Value < x) at++; }
            // A running program that is not pinned stays where it is until it is carried in among the pins.
            if (was < 0 && held != null && at == pins.Count)
            {
                var edge = items.Find(i => i.Separator && items.IndexOf(i) > 3);
                if (edge != null && x > edge.X - edge.Slide.Value) return;
            }
            if (at == was) return;
            pins.Insert(at, id);
            trial = pins.ToArray();
            Refresh();
        }

        /// <summary>keep: false puts everything back.</summary>
        void PutDown(bool keep)
        {
            if (held == null) return;
            var i = held;
            double x = i.X;
            var pins = trial;
            held = null;
            press = null;
            trial = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (keep && pins != null && string.Join("|", pins) != string.Join("|", Settings.Pins ?? new string[0])) { Settings.Pins = pins; Settings.Save(); }
            Refresh();
            i.Slide.Snap(0);
            Lay();
            i.Slide.Value = x - i.X;
            i.Slide.Target = 0;
            since = DateTime.UtcNow;
            Go();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { down = false; PutDown(false); }

        protected override void OnDragEnter(DragEventArgs e) { Over(e); }
        protected override void OnDragOver(DragEventArgs e) { Over(e); }

        void Over(DragEventArgs e)
        {
            e.Handled = true;
            if (!dropping)
            {
                if (!ShellItems.CanPin(e.Data)) { e.Effects = DragDropEffects.None; return; }
                dropping = true;
                hot = -1;
                preview.Dismiss();
                // The dock may be tucked away behind a window: the pointer at the screen edge brings it out.
                inside = true;
                since = DateTime.UtcNow;
                Get(Gapped).Name = "Add to dock";
                watch.Start();
            }
            // Never "move": that would make Explorer delete the original.
            e.Effects = (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
            lastOver = DateTime.UtcNow;
            mouse = e.GetPosition(root).X;
            if (trial == null) trial = Settings.Pins ?? new string[0];
            Aim(Gapped);
            int h = items.IndexOf(Get(Gapped));
            if (h != hot) { hot = h; Go(); }
        }

        void EndDrop()
        {
            dropping = false;
            trial = null;
            hot = -1;
            Refresh();
            Go();
        }

        protected override void OnDrop(DragEventArgs e)
        {
            e.Handled = true;
            int at = trial == null ? -1 : Array.IndexOf(trial, Gapped);
            var ids = dropping ? ShellItems.Dropped(e.Data) : new List<string>();
            e.Effects = ids.Count == 0 ? DragDropEffects.None : (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
            if (ids.Count > 0) Settings.Pins = Insert(Settings.Pins, ids, at);
            if (ids.Count > 0) Settings.Save();
            hotSince = DateTime.UtcNow.AddSeconds(1);
            EndDrop();
            foreach (var id in ids) Get(id).Hop.Velocity = -220;
            if (ids.Count == 0) App.Window.Say("That cannot be added");
        }

        /// <summary>Puts ids into the pins at a place. Something that is pinned already moves there.</summary>
        internal static string[] Insert(string[] pins, List<string> ids, int at)
        {
            var l = new List<string>(pins ?? new string[0]);
            if (at < 0 || at > l.Count) at = l.Count;
            foreach (var id in ids)
            {
                int was = l.FindIndex(p => string.Equals(p, id, StringComparison.OrdinalIgnoreCase));
                if (was >= 0) { l.RemoveAt(was); if (was < at) at--; }
                l.Insert(at++, id);
            }
            return l.ToArray();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            down = false;
            press = null;
            if (held != null) { hotSince = DateTime.UtcNow.AddSeconds(1); PutDown(true); return; }
            face.InvalidateVisual();
            preview.Dismiss();
            hotSince = DateTime.UtcNow.AddSeconds(1.5);
            if (hot >= 0 && hot < items.Count) Use(items[hot], false);
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.ChangedButton == MouseButton.Middle && hot >= 0 && hot < items.Count && items[hot].Id != null) Use(items[hot], true);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { preview.Dismiss(); if (hot >= 0 && hot < items.Count) Menu(items[hot]); }

        void Use(Item i, bool fresh)
        {
            if (i.Glyph == "start")
            {
                Native.keybd_event(0x5B, 0, 0, IntPtr.Zero);
                Native.keybd_event(0x5B, 0, 2, IntPtr.Zero);
                return;
            }
            if (i.Glyph == "tasks") { App.Window.Open(NotchWindow.TasksTab, 5); return; }
            if (i.Glyph == "control") { App.Window.Open(NotchWindow.ControlTab, 5); return; }
            if (i.Glyph == "widgets") { Menu(i); return; }
            if (i.Glyph == "download") { Folder("shell:Downloads"); return; }
            if (i.Glyph == "trash") { Folder("shell:RecycleBinFolder"); return; }
            if (fresh || i.Windows.Count == 0)
            {
                i.Hop.Velocity = -330;
                Ticker.Add(Step);
                ShellItems.Launch(i.Id);
                return;
            }
            // Windows come in front-to-back order. One: toggle it. Several: go round them.
            bool active = i.Windows.Contains(front);
            if (active && i.Windows.Count == 1) Native.ShowWindow(i.Windows[0], 6);
            else Show(active ? i.Windows[i.Windows.Count - 1] : i.Windows[0]);
        }

        static void Folder(string name) { if (!Taskbar.Ready) return; try { Process.Start("explorer.exe", name); } catch (Exception ex) { Log.Write(ex); } }

        static void Show(IntPtr h)
        {
            if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
            Native.SetForegroundWindow(h);
        }

        void Panels() { Settings.DockShelf = !Settings.DockShelf; Settings.Save(); }

        void Menu(Item i)
        {
            menu = true;
            var open = i.Windows;           // a refresh while the menu is up replaces the list, not this one
            var m = Native.CreatePopupMenu();
            for (int n = 0; n < open.Count && n < 20; n++)
            {
                var sb = new StringBuilder(80);
                Native.GetWindowText(open[n], sb, 70);
                Native.AppendMenu(m, 0, new IntPtr(100 + n), sb.ToString().Replace("&", "&&"));
            }
            if (open.Count > 0) Native.AppendMenu(m, 0x800, IntPtr.Zero, null);
            if (Settings.Pins == null) Settings.Pins = new string[0];
            int at = Array.FindIndex(Settings.Pins, p => string.Equals(p, i.Id, StringComparison.OrdinalIgnoreCase));
            if (i.Id != null)
            {
                Native.AppendMenu(m, 0, new IntPtr(1), open.Count > 0 ? "New window" : "Open");
                Native.AppendMenu(m, 0, new IntPtr(2), i.Pinned ? "Unpin from dock" : "Pin to dock");
                if (i.Image != null && i.Image.TwoLooks) Native.AppendMenu(m, 0, new IntPtr(14), IsLight(i.Id) ? "Black icon" : "White icon");
                if (at > 0) Native.AppendMenu(m, 0, new IntPtr(4), "Move left");
                if (at >= 0 && at < Settings.Pins.Length - 1) Native.AppendMenu(m, 0, new IntPtr(5), "Move right");
                if (open.Count > 0) Native.AppendMenu(m, 0, new IntPtr(3), open.Count > 1 ? "Close all windows" : "Close window");
            }
            else if (i.Glyph == "widgets")
            {
                if (Settings.Widgets.Length == 0) Native.AppendMenu(m, 0, new IntPtr(10), "Put widgets on the desktop");
                else { Native.AppendMenu(m, 0, new IntPtr(13), "Show the desktop"); Native.AppendMenu(m, 0, new IntPtr(11), "Remove all widgets"); }
                Native.AppendMenu(m, 0, new IntPtr(12), "Choose widgets...");
                Native.AppendMenu(m, 0, new IntPtr(9), Settings.DockShelf ? "Hide the panels above the dock" : "Show panels above the dock");
                Native.AppendMenu(m, 0x800, IntPtr.Zero, null);
            }
            else if (i.Glyph == "trash") Native.AppendMenu(m, 0, new IntPtr(6), "Empty Recycle Bin...");
            Native.AppendMenu(m, 0, new IntPtr(8), Settings.HideTaskbar ? "Show the Windows taskbar" : "Hide the Windows taskbar");
            Native.AppendMenu(m, 0, new IntPtr(7), "Dock settings...");
            Native.POINT pt;
            Native.GetCursorPos(out pt);
            Native.SetForegroundWindow(hwnd);
            int id = Native.TrackPopupMenu(m, 0x100 | 0x20 | 0x4 | 0x2, pt.X, place.Bottom - (int)((BarH + Lift + 8) * K), 0, hwnd, IntPtr.Zero);
            Native.DestroyMenu(m);
            menu = false;
            since = DateTime.UtcNow;
            var pins = new List<string>(Settings.Pins);
            if (id >= 100) Show(open[id - 100]);
            else if (id == 1) Use(i, true);
            else if (id == 6) Native.SHEmptyRecycleBin(IntPtr.Zero, null, 0);         // Windows asks for confirmation itself
            else if (id == 9) Panels();
            else if (id == 14)
            {
                var l = new List<string>(Settings.LightIcons.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
                if (!l.Remove(i.Id)) l.Add(i.Id);
                Settings.LightIcons = string.Join("|", l);
                Settings.Save();
                Paint(new[] { i });
            }
            else if (id == 10) Widgets.Starter();
            else if (id == 11) Widgets.Clear();
            else if (id == 13) Tools.ShowDesktop();
            else if (id == 7 || id == 12) App.Window.Open(NotchWindow.SettingsPage, 5);
            else if (id == 8) { Settings.HideTaskbar = !Settings.HideTaskbar; Settings.Save(); }
            else if (id == 2) { if (i.Pinned) { pins.RemoveAt(at); i.Pinned = false; ShellItems.Forget(i.Id); } else pins.Add(i.Id); }
            else if (id == 3) foreach (var h in open) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
            else if (id == 4 || id == 5) { pins.RemoveAt(at); pins.Insert(at + (id == 4 ? -1 : 1), i.Id); }
            if (id == 2 || id == 4 || id == 5) { Settings.Pins = pins.ToArray(); Settings.Save(); }
            Refresh();
            Go();
        }

        // ---- drawing -----------------------------------------------------------------------------

        sealed class Face : FrameworkElement
        {
            readonly DockWindow d;
            static readonly Brush Solid = Theme.Solid(0xFF0B0C0E), Tile = Theme.Solid(0x26FFFFFF), Sep = Theme.Solid(0x33FFFFFF), Tip = Theme.Solid(0xF01A1C21);

            static readonly Pen Place = MakePlace();
            static Pen MakePlace() { var p = new Pen(Theme.Solid(0xB0FFFFFF), 1.6) { DashStyle = new DashStyle(new double[] { 3, 2.4 }, 0), DashCap = PenLineCap.Round }; p.Freeze(); return p; }

            public Face(DockWindow d)
            {
                this.d = d;
                RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
            }

            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, d.Bar.Top - 14 < 0 ? 0 : Math.Min(ActualHeight, d.Bar.Top - 14), ActualWidth, Math.Max(0, ActualHeight - d.Bar.Top + 14)));     // the panels above keep their own mouse input
                if (d.drop.Value > BarH) return;
                if (!d.glass.Ready) dc.DrawRoundedRectangle(Solid, new Pen(Theme.Line, 1), d.Bar, 20, 20);
                double floor = d.Bar.Bottom - PadY, ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                for (int c = 0; c <= d.items.Count; c++)
                {
                    // The carried icon comes last, on top of the others.
                    int n = c < d.items.Count ? c : d.held == null ? -1 : d.items.IndexOf(d.held);
                    if (n < 0 || (c < d.items.Count && d.items[n] == d.held)) continue;
                    var i = d.items[n];
                    if (i.Separator) { dc.DrawRectangle(Sep, null, new Rect(i.X - 0.5, d.Bar.Top + 16, 1, BarH - 32)); continue; }
                    double s = Size * i.Scale;
                    var r = new Rect(i.X - s / 2, floor - s + i.Hop.Value - (i == d.held ? 5 : 0), s, s);
                    bool pressed = d.down && n == d.hot && d.held == null;
                    if (pressed) dc.PushOpacity(0.6);
                    if (i.Image != null)
                    {
                        var pic = i.Image.For(s * ppd);
                        // A resting icon covers exactly its own pixels, which keeps every edge sharp.
                        if (i.Scale == 1) r = new Rect(Math.Round(r.X * ppd) / ppd, Math.Round(r.Y * ppd) / ppd, pic.PixelWidth / ppd, pic.PixelHeight / ppd);
                        dc.DrawImage(pic, r);
                    }
                    else if (d.dropping && n == d.hot) dc.DrawRoundedRectangle(Tile, Place, Rect.Inflate(r, -4, -4), 12, 12);
                    else dc.DrawRoundedRectangle(Tile, null, Rect.Inflate(r, -4, -4), 10, 10);
                    if (pressed) dc.Pop();
                    if (i.Windows.Count > 0)
                    {
                        bool active = i.Windows.Contains(d.front);
                        double w = active ? 14 : 4;
                        dc.DrawRoundedRectangle(active ? Theme.Accent : Theme.Text, null, new Rect(i.X - w / 2, d.Bar.Bottom - 6.5, w, 3.5), 1.75, 1.75);
                    }
                }
                if (d.hot < 0 || d.hot >= d.items.Count || !d.inside || string.IsNullOrEmpty(d.items[d.hot].Name) || d.preview.Open) return;
                var h = d.items[d.hot];
                var t = Ui.Ft(h.Name, Theme.Semi, 12, Theme.Text, 0, ppd);
                double tx = Math.Max(4, Math.Min(ActualWidth - t.Width - 24, h.X - t.Width / 2 - 10)), ty = floor - Size * h.Scale - t.Height - 18;
                dc.DrawRoundedRectangle(Tip, null, new Rect(tx, ty, t.Width + 20, t.Height + 9), 9, 9);
                dc.DrawText(t, new Point(tx + 10, ty + 4));
            }
        }
    }
}
