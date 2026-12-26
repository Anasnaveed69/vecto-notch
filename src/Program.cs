using System;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

[assembly: AssemblyTitle("Vecto Notch")]
[assembly: AssemblyProduct("Vecto Notch")]
[assembly: AssemblyDescription("Vecto Notch")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace VectoNotch
{
    /// <summary>Services shared by the window and its pages.</summary>
    internal static class App
    {
        public static SystemMonitor Sys;
        public static ProcessMonitor Procs;
        public static AudioService Audio;
        public static MediaService Media;
        public static ClipboardService Clips;
        public static TimerService Timer;
        public static NotchWindow Window;
        static DockWindow dock;

        /// <summary>Opens or closes the dock and the taskbar to match the settings.</summary>
        public static void SyncDock()
        {
            Taskbar.Apply(Settings.Dock && Settings.HideTaskbar);
            if (Settings.Dock == (dock != null)) return;
            if (dock != null) { dock.Close(); dock = null; return; }
            dock = new DockWindow();
            dock.Show();
        }
    }

    internal static class Program
    {
        public static readonly string ExePath = Assembly.GetExecutingAssembly().Location;
        public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        public static readonly uint ShowMessage = Native.RegisterWindowMessage("VectoNotch.Show");
        public const string WindowTitle = "Vecto Notch Window";

        /// <summary>Optional arguments: --open [home|music|tasks|performance|control|weather|today|calendar|clipboard|shelf|timer|notes|settings], --quit</summary>
        [STAThread]
        static void Main(string[] args)
        {
            int page = args.Length > 1 && args[0] == "--open" ? NotchWindow.PageIndex(args[1]) : 0;
            int main;
            if (args.Length > 1 && args[0] == "--guard" && int.TryParse(args[1], out main)) { Taskbar.Guard(main); return; }
            bool quit = args.Length > 0 && args[0] == "--quit";
            bool mine;
            using (var mutex = new Mutex(true, "VectoNotch.SingleInstance", out mine))
            {
                if (!mine)
                {
                    // Already running: hand the request to that copy and leave.
                    var h = Native.FindWindow(null, WindowTitle);
                    if (h != IntPtr.Zero) Native.PostMessage(h, ShowMessage, new IntPtr(quit ? -1 : page), IntPtr.Zero);
                    return;
                }
                if (quit) return;
                Run();
                GC.KeepAlive(mutex);
            }
        }

        static void Run()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write(e.ExceptionObject as Exception ?? new Exception("Unknown error"));
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { Log.Write(e.Exception); e.Handled = true; };

            // Above normal, like the Windows Task Manager: it has to stay responsive when the PC is busy.
            try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal; } catch { }
            // WPF sets up accessibility on first focus, which takes a tenth of a second. Do it beforehand.
            System.Threading.Tasks.Task.Run(delegate { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(System.Windows.Automation.Peers.AutomationPeer).TypeHandle); });
            Settings.Load();
            // .NET remembers which methods start-up needs and compiles them on spare cores next time.
            try
            {
                System.IO.Directory.CreateDirectory(Settings.Folder);
                System.Runtime.ProfileOptimization.SetProfileRoot(Settings.Folder);
                System.Runtime.ProfileOptimization.StartProfile("startup.profile");
            }
            catch (Exception ex) { Log.Write(ex); }
            Theme.Init();
            var ui = Dispatcher.CurrentDispatcher;
            // Answers to anything awaited must come back to this thread, also before the message loop runs.
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            App.Sys = new SystemMonitor(ui);
            App.Procs = new ProcessMonitor(ui);
            App.Audio = new AudioService(ui);
            App.Media = new MediaService(ui);
            App.Clips = new ClipboardService();
            App.Timer = new TimerService();
            App.Window = new NotchWindow();
            App.Window.Show();
            DesktopWatch.Start();
            Settings.Changed += App.SyncDock;
            ui.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(App.SyncDock));
            ui.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Widgets.Start));
            ui.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(LockArt.Start));
            ui.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(LockView.Watch));
            App.Media.Changed += Lyrics.Follow;
            ui.BeginInvoke(new Action(delegate { Weather.Refresh(); Prayer.Plan(); }));
            ui.BeginInvoke(new Action(App.Media.Start));     // inside the loop, so awaits come back to this thread
#if BENCH
            Bench.WatchForStalls();
#endif
            app.Run();
        }
    }
}
