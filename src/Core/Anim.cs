using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace VectoNotch
{
    /// <summary>
    /// One shared per-frame callback, locked to the monitor refresh rate.
    /// It unhooks itself as soon as nothing is moving, so an idle notch costs no CPU.
    /// </summary>
    internal static class Ticker
    {
        static readonly List<Func<double, bool>> Items = new List<Func<double, bool>>();
        static volatile bool hooked;
        static TimeSpan last;
#if PREVIEW
        /// <summary>For measuring tools: frame times, time spent in callbacks, and parts to leave out.</summary>
        internal static readonly List<double> Frames = new List<double>();
        internal static double Work;
        internal static int Skip;
#endif
        /// <summary>True while anything is moving. Safe to read from any thread.</summary>
        public static bool Busy { get { return hooked; } }

        /// <summary>The callback gets the frame time in seconds and returns false when it is finished.</summary>
        public static void Add(Func<double, bool> step)
        {
            if (!Items.Contains(step)) Items.Add(step);
            if (hooked) return;
            hooked = true;
            last = TimeSpan.Zero;
            CompositionTarget.Rendering += OnFrame;
        }

        static void OnFrame(object sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == last) return;                       // WPF can raise this twice for one frame
            double dt = last == TimeSpan.Zero ? 1 / 60.0 : (now - last).TotalSeconds;
            last = now;
#if BENCH
            Bench.Frame(dt);
            if (Bench.Every(90)) foreach (var i in Items) Bench.Note("moving: " + i.Method.DeclaringType.Name + "." + i.Method.Name);
#endif
#if PREVIEW
            Frames.Add(dt * 1000);
            var cost = System.Diagnostics.Stopwatch.StartNew();
#endif
            if (dt > 0.05) dt = 0.05;
            for (int i = Items.Count - 1; i >= 0; i--)
                if (!Items[i](dt)) Items.RemoveAt(i);
#if PREVIEW
            Work += cost.Elapsed.TotalMilliseconds;
#endif
            if (Items.Count > 0) return;
            hooked = false;
            CompositionTarget.Rendering -= OnFrame;
#if BENCH
            Bench.Flush();
#endif
        }
    }

#if BENCH
    /// <summary>Only in "build.ps1 -Bench" builds: writes frame times of every animation to %TEMP%\vecto-bench.txt.</summary>
    internal static class Bench
    {
        static readonly List<double> T = new List<double>();
        static int seen;
        public static bool Every(int n) { return ++seen % n == 0; }
        public static void Note(string s) { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vecto-bench.txt"), DateTime.Now.ToString("HH:mm:ss ") + s + "\r\n"); }
        public static void Frame(double dt) { T.Add(dt * 1000); }
        /// <summary>Logs the UI thread's call stack whenever it is blocked for more than 100 ms.</summary>
        public static void WatchForStalls()
        {
            var ui = System.Threading.Thread.CurrentThread;
            var d = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            var t = new System.Threading.Thread(delegate()
            {
                while (true)
                {
                    System.Threading.Thread.Sleep(30);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var op = d.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send, new Action(delegate { }));
                    if (op.Wait(TimeSpan.FromMilliseconds(100)) == System.Windows.Threading.DispatcherOperationStatus.Completed) continue;
                    string stack = "";
#pragma warning disable 612, 618
                    ui.Suspend();
                    try { stack = new System.Diagnostics.StackTrace(ui, false).ToString(); } catch { }
                    ui.Resume();
#pragma warning restore 612, 618
                    op.Wait();
                    var lines = stack.Split('\n');
                    System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vecto-bench.txt"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " STALL " + sw.ElapsedMilliseconds + " ms\r\n" + string.Join("\n", lines, 0, Math.Min(14, lines.Length)) + "\r\n");
                }
            }) { IsBackground = true };
            t.Start();
        }

        static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        static double at;
        public static void Start() { at = Clock.Elapsed.TotalMilliseconds; }
        public static void Lap(string what)
        {
            double n = Clock.Elapsed.TotalMilliseconds;
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vecto-bench.txt"), string.Format("  {0}: {1:0.0} ms\r\n", what, n - at));
            at = Clock.Elapsed.TotalMilliseconds;
        }
        public static void Flush()
        {
            if (T.Count > 8)
            {
                T.RemoveAt(0);
                double sum = 0;
                foreach (var t in T) sum += t;
                T.Sort();
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vecto-bench.txt"), string.Format(
                    "tier {0}  frames {1}  fps {2:0}  median {3:0.0} ms  p95 {4:0.0}  worst {5:0.0}\r\n", RenderCapability.Tier >> 16, T.Count,
                    1000 * T.Count / sum, T[T.Count / 2], T[(int)(T.Count * 0.95)], T[T.Count - 1]));
            }
            T.Clear();
        }
    }
#endif

    /// <summary>Damped spring. Keeps its velocity when retargeted, so interrupted motion never jumps.</summary>
    internal sealed class Spring
    {
        public double Value, Velocity, Target;
        double k, c;
        readonly double eps;

        public Spring(double value, double response, double damping, double epsilon)
        {
            Value = Target = value;
            eps = epsilon;
            Tune(response, damping);
        }

        public void Tune(double response, double damping)
        {
            double w = 2 * Math.PI / response;
            k = w * w;
            c = 2 * damping * w;
        }

        public void Snap(double v) { Value = Target = v; Velocity = 0; }

        public bool Step(double dt)
        {
            int n = Math.Max(1, (int)Math.Ceiling(dt / 0.004));
            double h = dt / n;
            for (int i = 0; i < n; i++)
            {
                Velocity += (k * (Target - Value) - c * Velocity) * h;
                Value += Velocity * h;
            }
            if (Math.Abs(Target - Value) < eps && Math.Abs(Velocity) < eps * 20)
            {
                Value = Target;
                Velocity = 0;
                return false;
            }
            return true;
        }
    }
}
