using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace VectoNotch
{
    internal sealed class GlassEffect : ShaderEffect
    {
        static readonly PixelShader Shader = Load();
        public static readonly DependencyProperty BackProperty = RegisterPixelShaderSamplerProperty("Back", typeof(GlassEffect), 0);
        public static readonly DependencyProperty AreaProperty = Constant("Area", typeof(Point), new Point(), 0);
        public static readonly DependencyProperty BoxProperty = Constant("Box", typeof(Point4D), new Point4D(), 1);
        public static readonly DependencyProperty LookProperty = Constant("Look", typeof(Point4D), new Point4D(), 2);

        static DependencyProperty Constant(string name, Type t, object d, int register)
        {
            return DependencyProperty.Register(name, t, typeof(GlassEffect), new UIPropertyMetadata(d, PixelShaderConstantCallback(register)));
        }

        static PixelShader Load()
        {
            var p = new PixelShader();
            p.SetStreamSource(Assembly.GetExecutingAssembly().GetManifestResourceStream("Glass.ps"));
            p.Freeze();
            return p;
        }

        public GlassEffect()
        {
            PixelShader = Shader;
            foreach (var p in new[] { BackProperty, AreaProperty, BoxProperty, LookProperty }) UpdateShaderValue(p);
        }
    }

    /// <summary>
    /// A live, blurred picture of what is behind the window, run through the glass shader. The screen is
    /// read at a fifth of its size on a worker thread, and nothing is redrawn while the background is still.
    /// </summary>
    internal sealed class GlassLayer : FrameworkElement
    {
        const int Shrink = 5;
        public const int Lively = 80, Resting = 1000, Paused = 0;
        readonly GlassEffect effect;
        WriteableBitmap picture;
        double tint = 0.6, tintTarget = 0.6;
        Point4D box;
        double radius;
        volatile int pace = Lively;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile int run;       // changes on every start and stop, which ends the old worker

        public GlassLayer()
        {
            IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
            if (RenderCapability.IsPixelShaderVersionSupported(3, 0)) Effect = effect = new GlassEffect();
        }

        /// <summary>A second pane that shows the same picture, so one worker serves both.</summary>
        public GlassLayer Twin;

        public bool Ready { get { return picture != null; } }
        public event Action FirstFrame;

        /// <summary>Milliseconds between looks at the background. Paused stops the worker until this changes.</summary>
        public int Pace
        {
            get { return pace; }
            set { if (pace == value) return; bool faster = pace == Paused || (value != Paused && value < pace); pace = value; if (faster) wake.Set(); }
        }

        public void Start(IntPtr hwnd)
        {
            int id = ++run;
            // Keeps our own window out of the picture. Needs Windows 10 2004; older versions get one still picture.
            bool live = Native.SetWindowDisplayAffinity(hwnd, 0x11);
            var t = new Thread(delegate() { Work(hwnd, id, live); }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Glass" };
            t.Start();
        }

        public void Stop(IntPtr hwnd)
        {
            run++;
            wake.Set();
            picture = null;
            if (Twin != null) { Twin.picture = null; Twin.InvalidateVisual(); }
            Native.SetWindowDisplayAffinity(hwnd, 0);
            InvalidateVisual();
        }

        void Work(IntPtr hwnd, int id, bool live)
        {
            try
            {
                using (var cam = new Camera())
                {
                    byte[] last = null;
#if BENCH
                    int frames = 0;
#endif
                    var held = new System.Diagnostics.Stopwatch();
                    do
                    {
                        // Reading the screen makes the compositor wait, so the picture rests while something moves.
                        // Not for long: a spinning record would hold it for ever.
                        held.Restart();
                        while (last != null && Ticker.Busy && held.ElapsedMilliseconds < 700 && id == run) Thread.Sleep(12);
                        Native.RECT r;
                        if (!Native.GetWindowRect(hwnd, out r)) return;
                        int w = Math.Max(1, r.Width / Shrink), h = Math.Max(1, r.Height / Shrink);
                        var px = cam.Take(r, w, h);
                        if (px != null && !Same(px, last))
                        {
                            last = (byte[])px.Clone();
                            Blur(px, w, h);
                            double light = Light(px);
                            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(delegate { if (id == run) Show(px, w, h, light); }));
                        }
                        int p = pace;
                        wake.WaitOne(p == Paused ? Timeout.Infinite : p);
#if BENCH
                        // Bench builds hold the picture after a second so that the glass itself can be photographed.
                        if (Environment.GetEnvironmentVariable("VECTO_LIVE") != null) continue;
                        if (++frames > 12) { Dispatcher.BeginInvoke(new Action(delegate { Native.SetWindowDisplayAffinity(hwnd, 0); })); return; }
#endif
                    }
                    while (live && id == run);
                }
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        internal void Show(byte[] px, int w, int h, double light)
        {
            if (Twin != null) Twin.Show(px, w, h, light);
            bool first = picture == null;
            if (first || picture.PixelWidth != w || picture.PixelHeight != h) picture = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
            picture.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);
            tintTarget = 0.44 + 0.30 * light;            // darker glass over bright pages keeps the text readable
            if (first) tint = tintTarget;
            if (Math.Abs(tint - tintTarget) > 0.01) Ticker.Add(Settle);
            Push();
            if (!first) return;
            InvalidateVisual();
            if (FirstFrame != null) FirstFrame();
        }

        bool Settle(double dt)
        {
            tint += (tintTarget - tint) * Math.Min(1, dt * 6);
            Push();
            return Math.Abs(tint - tintTarget) > 0.004;
        }

        /// <summary>Draws the effect once, almost invisibly, so the GPU has the shader ready. Returns false when there was nothing to undo.</summary>
        public bool Warm(bool on)
        {
            if (on)
            {
                if (picture != null) return false;
                picture = new WriteableBitmap(8, 8, 96, 96, PixelFormats.Bgr32, null);
                Opacity = 0.003;
            }
            else
            {
                if (Opacity == 1) return false;
                picture = null;
                Opacity = 1;
            }
            InvalidateVisual();
            return true;
        }

        public void SetShape(double l, double t, double r, double b, double corner)
        {
            box = new Point4D(l, t, r, b);
            radius = corner;
            Push();
        }

        void Push()
        {
            if (effect == null) return;
            effect.SetValue(GlassEffect.AreaProperty, new Point(ActualWidth, ActualHeight));
            effect.SetValue(GlassEffect.BoxProperty, box);
            effect.SetValue(GlassEffect.LookProperty, new Point4D(radius, tint, 24, 30));
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (picture == null) return;
            var r = new Rect(0, 0, ActualWidth, ActualHeight);
            dc.DrawImage(picture, r);
            if (effect == null) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(170, 8, 9, 12)), null, r);
            Push();
        }

        static double Light(byte[] p)
        {
            double s = 0;
            for (int i = 0; i < p.Length; i += 16) s += p[i] * 0.11 + p[i + 1] * 0.59 + p[i + 2] * 0.30;
            return s / (p.Length / 16) / 255;
        }

        /// <summary>Two box passes each way, close to a gaussian and very cheap at this size.</summary>
        internal static unsafe void Blur(byte[] p, int w, int h)
        {
            var tmp = new byte[p.Length];
            fixed (byte* a = p) fixed (byte* b = tmp)
                for (int n = 0; n < 2; n++)
                {
                    Pass(a, b, w, h, 4, w * 4);
                    Pass(b, a, h, w, w * 4, 4);
                }
        }

        static unsafe void Pass(byte* s, byte* d, int len, int lines, int step, int next)
        {
            const int R = 2, Mul = 65536 / (R * 2 + 1) + 1;
            for (int y = 0; y < lines; y++, s += next, d += next)
            {
                int r = 0, g = 0, b = 0;
                for (int i = -R; i <= R; i++) { byte* q = s + Math.Max(0, Math.Min(len - 1, i)) * step; b += q[0]; g += q[1]; r += q[2]; }
                byte* o = d;
                for (int x = 0; x < len; x++, o += step)
                {
                    o[0] = (byte)(b * Mul >> 16); o[1] = (byte)(g * Mul >> 16); o[2] = (byte)(r * Mul >> 16);
                    byte* i = s + (x + R + 1 < len ? x + R + 1 : len - 1) * step, u = s + (x > R ? x - R : 0) * step;
                    b += i[0] - u[0]; g += i[1] - u[1]; r += i[2] - u[2];
                }
            }
        }

        /// <summary>Reads part of the screen into a small bitmap that is reused between frames.</summary>
        sealed class Camera : IDisposable
        {
            IntPtr dc, bmp, old, bits;
            int w, h;

            /// <summary>
            /// Copies the area as it is and shrinks it here, five samples per cell. Letting GDI do a smooth
            /// shrink costs about eight times more CPU.
            /// </summary>
            public unsafe byte[] Take(Native.RECT r, int nw, int nh)
            {
                var screen = Native.GetDC(IntPtr.Zero);
                try
                {
                    if (r.Width != w || r.Height != h)
                    {
                        Free();
                        w = r.Width; h = r.Height;
                        dc = Native.CreateCompatibleDC(screen);
                        var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                        bmp = Native.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
                        old = Native.SelectObject(dc, bmp);
                    }
                    if (!Native.BitBlt(dc, 0, 0, w, h, screen, r.Left, r.Top, 0x00CC0020)) return null;
                    var px = new byte[nw * nh * 4];
                    byte* src = (byte*)bits;
                    int row = w * 4, e = Shrink - 1, m = Shrink / 2;
                    int[] at = { 0, e * 4, m * row + m * 4, e * row, e * row + e * 4 };
                    fixed (byte* d0 = px)
                    {
                        byte* d = d0;
                        for (int y = 0; y < nh; y++)
                            for (int x = 0; x < nw; x++, d += 4)
                            {
                                byte* c = src + y * Shrink * row + x * Shrink * 4;
                                int b = 0, g = 0, rd = 0;
                                for (int i = 0; i < 5; i++) { byte* q = c + at[i]; b += q[0]; g += q[1]; rd += q[2]; }
                                d[0] = (byte)(b / 5); d[1] = (byte)(g / 5); d[2] = (byte)(rd / 5);
                            }
                    }
                    return px;
                }
                finally { Native.ReleaseDC(IntPtr.Zero, screen); }
            }

            void Free()
            {
                if (dc == IntPtr.Zero) return;
                Native.SelectObject(dc, old);
                Native.DeleteObject(bmp);
                Native.DeleteDC(dc);
                dc = IntPtr.Zero;
            }

            public void Dispose() { Free(); }
        }
    }

    /// <summary>Window tricks shared by the notch and the dock.</summary>
    internal static class Overlay
    {
        /// <summary>
        /// Per-pixel transparency done by the desktop compositor. WPF's own AllowsTransparency reads every
        /// frame back from the GPU into system memory.
        /// </summary>
        public static void Transparent(IntPtr hwnd)
        {
            HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor = Colors.Transparent;
            var none = Native.CreateRectRgn(0, 0, -1, -1);
            var b = new Native.DWM_BLURBEHIND { dwFlags = 3, fEnable = true, hRgnBlur = none };
            Native.DwmEnableBlurBehindWindow(hwnd, ref b);
            Native.DeleteObject(none);
        }

        public static void NoActivate(IntPtr hwnd, bool on)
        {
            int x = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW;
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, on ? x | Native.WS_EX_NOACTIVATE : x & ~Native.WS_EX_NOACTIVATE);
        }
    }

    /// <summary>Tells the notch and the dock when windows moved, opened or closed around them.</summary>
    internal static class DesktopWatch
    {
        static readonly Native.WinEventProc Proc = OnEvent;      // kept in a field so it is never collected
        static readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        static readonly DispatcherTimer second = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        public static event Action Changed;

        public static void Start()
        {
            soon.Tick += delegate { soon.Stop(); Raise(); };
            second.Tick += delegate { Raise(); };
            second.Start();
            // Foreground change, end of a move or resize, minimise and restore.
            foreach (uint e in new uint[] { 0x3, 0xB, 0x16, 0x17 }) Native.SetWinEventHook(e, e, IntPtr.Zero, Proc, 0, 0, 2);
        }

        static void OnEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time) { soon.Stop(); soon.Start(); }
        static void Raise() { if (Changed != null) Changed(); }

        /// <summary>True when one program window hides this part of the screen completely.</summary>
        public static bool Hides(Native.RECT a)
        {
            bool hit = false;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                Native.RECT r;
                if (Native.IsIconic(h) || !ProcessMonitor.IsAppWindow(h) || !Native.GetWindowRect(h, out r)) return true;
                hit = r.Left <= a.Left && r.Right >= a.Right && r.Top <= a.Top && r.Bottom >= a.Bottom;
                return !hit;
            }, IntPtr.Zero);
            return hit;
        }

        /// <summary>True when any program window, active or not, overlaps this part of the screen.</summary>
        public static bool Covers(Native.RECT area)
        {
            bool hit = false;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                Native.RECT r;
                if (Native.IsIconic(h) || !ProcessMonitor.IsAppWindow(h) || !Native.GetWindowRect(h, out r)) return true;
                hit = r.Left < area.Right && r.Right > area.Left && r.Top < area.Bottom && r.Bottom > area.Top;
                return !hit;
            }, IntPtr.Zero);
            return hit;
        }
    }
}
