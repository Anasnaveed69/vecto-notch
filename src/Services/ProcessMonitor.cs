using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VectoNotch
{
    internal struct ProcId { public int Pid; public long Created; }

    /// <summary>All processes of one program, added together (24 browser processes become one row).</summary>
    internal sealed class ProcGroup
    {
        public string Key, Name, Path;
        public ImageSource Icon;
        public double Cpu, DiskRate;
        public long Memory;
        public bool IsApp, Protected;
        public readonly List<ProcId> Members = new List<ProcId>();
    }

    internal enum EndResult { Ended, Asked, Denied, Failed }

    /// <summary>
    /// Reads every process with a single NtQuerySystemInformation call, the same source Task Manager
    /// uses. Far cheaper than opening each process, and it works without administrator rights.
    /// </summary>
    internal sealed class ProcessMonitor
    {
        struct Prev { public long Created, Cpu, Io; }
        sealed class Info { public long Created; public string Path; }
        sealed class Look { public string Name; public ImageSource Icon; }

        // Ending these logs the user out or takes Windows down, so the app never offers to.
        static readonly HashSet<string> Guarded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Registry", "Memory Compression", "Secure System", "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe",
            "services.exe", "lsass.exe", "lsaiso.exe", "svchost.exe", "dwm.exe", "fontdrvhost.exe", "sihost.exe", "explorer.exe",
            "MsMpEng.exe", "conhost.exe", "ctfmon.exe", "taskhostw.exe", "RuntimeBroker.exe", "audiodg.exe"
        };

        readonly Dispatcher ui;
        readonly Timer timer;
        readonly object gate = new object();
        readonly Dictionary<int, Info> infos = new Dictionary<int, Info>();
        readonly Dictionary<string, Look> looks = new Dictionary<string, Look>(StringComparer.OrdinalIgnoreCase);
        Dictionary<int, Prev> prev = new Dictionary<int, Prev>();
        readonly int self = Process.GetCurrentProcess().Id;
        IntPtr buf;
        int bufSize;
        long prevTicks;
        volatile bool active;

        public List<ProcGroup> Groups = new List<ProcGroup>();
        public int ProcessCount, ThreadCount;
        public event Action Updated;

        public ProcessMonitor(Dispatcher ui)
        {
            this.ui = ui;
            timer = new Timer(Sample, null, Timeout.Infinite, Timeout.Infinite);
        }

        public bool Active
        {
            set
            {
                if (active == value) return;
                active = value;
                if (value) { prevTicks = 0; timer.Change(0, 1000); }
                else timer.Change(Timeout.Infinite, Timeout.Infinite);
            }
        }

        void Sample(object _)
        {
            if (!active || !Monitor.TryEnter(gate)) return;
            try
            {
                bool first = prevTicks == 0;
                var groups = Read();
                if (first) timer.Change(350, 1000);     // a second reading straight away, so CPU numbers show at once
                ui.BeginInvoke(new Action(delegate
                {
                    Groups = groups;
                    if (Updated != null) Updated();
                }));
            }
            catch (Exception ex) { Log.Write(ex); }
            finally { Monitor.Exit(gate); }
        }

        List<ProcGroup> Read()
        {
            if (buf == IntPtr.Zero) { bufSize = 1 << 19; buf = Marshal.AllocHGlobal(bufSize); }
            int need, rc;
            while ((rc = Native.NtQuerySystemInformation(5, buf, bufSize, out need)) == unchecked((int)0xC0000004))
            {
                Marshal.FreeHGlobal(buf);
                bufSize = Math.Max(need, bufSize) + (1 << 17);
                buf = Marshal.AllocHGlobal(bufSize);
            }
            if (rc != 0) return Groups;

            long now = Stopwatch.GetTimestamp();
            double secs = prevTicks == 0 ? 0 : (now - prevTicks) / (double)Stopwatch.Frequency;
            prevTicks = now;
            var windows = WindowOwners();
            var next = new Dictionary<int, Prev>();
            var map = new Dictionary<string, ProcGroup>(StringComparer.OrdinalIgnoreCase);
            int count = 0, threads = 0;
            var type = typeof(Native.SYSTEM_PROCESS_INFORMATION);

            for (var p = buf; ;)
            {
                var s = (Native.SYSTEM_PROCESS_INFORMATION)Marshal.PtrToStructure(p, type);
                int pid = s.UniqueProcessId.ToInt32();
                if (pid != 0)
                {
                    count++;
                    threads += (int)s.NumberOfThreads;
                    var exe = s.ImageName.Buffer == IntPtr.Zero ? "System" : Marshal.PtrToStringUni(s.ImageName.Buffer, s.ImageName.Length / 2);
                    long cpu = s.KernelTime + s.UserTime, io = s.ReadTransferCount + s.WriteTransferCount;
                    double cpuPct = 0, ioRate = 0;
                    Prev o;
                    if (secs > 0 && prev.TryGetValue(pid, out o) && o.Created == s.CreateTime)
                    {
                        cpuPct = Math.Max(0, (cpu - o.Cpu) / 1e7 / secs / Environment.ProcessorCount);
                        ioRate = Math.Max(0, (io - o.Io) / secs);
                    }
                    next[pid] = new Prev { Created = s.CreateTime, Cpu = cpu, Io = io };

                    var path = PathOf(pid, s.CreateTime);
                    var key = path ?? exe;
                    ProcGroup g;
                    if (!map.TryGetValue(key, out g))
                    {
                        var look = LookOf(path, exe);
                        g = new ProcGroup { Key = key, Path = path, Name = look.Name, Icon = look.Icon };
                        g.Protected = Guarded.Contains(exe);
                        map[key] = g;
                    }
                    g.Cpu += cpuPct;
                    g.DiskRate += ioRate;
                    g.Memory += s.WorkingSetPrivateSize;
                    g.Members.Add(new ProcId { Pid = pid, Created = s.CreateTime });
                    if (windows.Contains(pid)) g.IsApp = true;
                    if (pid == self) g.Protected = true;
                }
                if (s.NextEntryOffset == 0) break;
                p += (int)s.NextEntryOffset;
            }

            prev = next;
            var dead = new List<int>();
            foreach (var id in infos.Keys) if (!next.ContainsKey(id)) dead.Add(id);
            foreach (var id in dead) infos.Remove(id);
            ProcessCount = count;
            ThreadCount = threads;
            return new List<ProcGroup>(map.Values);
        }

        string PathOf(int pid, long created)
        {
            Info i;
            if (infos.TryGetValue(pid, out i) && i.Created == created) return i.Path;
            string path = null;
            var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h != IntPtr.Zero)
            {
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                if (Native.QueryFullProcessImageName(h, 0, sb, ref n) && n > 0 && sb.ToString().IndexOf('\\') >= 0) path = sb.ToString();
                Native.CloseHandle(h);
            }
            infos[pid] = new Info { Created = created, Path = path };
            return path;
        }

        /// <summary>Pixels of a list icon on this screen. Icons are made at exactly this size.</summary>
        public static volatile int RowPixels = 25;

        Look LookOf(string path, string exe)
        {
            var key = path ?? exe;
            Look l;
            if (looks.TryGetValue(key, out l)) return l;
            l = new Look { Name = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe.Substring(0, exe.Length - 4) : exe };
            if (path != null)
            {
                try
                {
                    var d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                    if (!string.IsNullOrWhiteSpace(d)) l.Name = d.Trim();
                }
                catch { }
                l.Icon = Icons.FromExe(path, RowPixels);
            }
            looks[key] = l;
            return l;
        }

        static HashSet<int> WindowOwners()
        {
            var set = new HashSet<int>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr l) { if (IsAppWindow(h)) set.Add(PidOf(h)); return true; }, IntPtr.Zero);
            return set;
        }

        static int PidOf(IntPtr h) { int p; Native.GetWindowThreadProcessId(h, out p); return p; }

        internal static bool IsAppWindow(IntPtr h)
        {
            if (!Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero || Native.GetWindowTextLength(h) == 0) return false;
            if ((Native.GetWindowLong(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) != 0) return false;
            int cloaked;
            return Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) != 0 || cloaked == 0;
        }

        /// <summary>
        /// Apps with a window are asked to close first so they can offer to save work.
        /// force, or a program with no window, ends the processes immediately.
        /// </summary>
        public static Task<EndResult> End(ProcGroup g, bool force)
        {
            var members = g.Members.ToArray();
            bool guarded = g.Protected;
            return Task.Run(delegate
            {
                if (guarded) return EndResult.Denied;
                var ids = new HashSet<int>();
                foreach (var m in members) ids.Add(m.Pid);
                if (!force)
                {
                    bool asked = false;
                    Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                    {
                        if (IsAppWindow(h) && ids.Contains(PidOf(h))) { Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); asked = true; }
                        return true;
                    }, IntPtr.Zero);
                    if (asked) return EndResult.Asked;
                }
                int ended = 0, denied = 0;
                foreach (var m in members)
                {
                    var h = Native.OpenProcess(Native.PROCESS_TERMINATE | Native.PROCESS_QUERY_LIMITED_INFORMATION, false, m.Pid);
                    if (h == IntPtr.Zero) { if (Marshal.GetLastWin32Error() == 5) denied++; continue; }
                    try
                    {
                        long c, x, k, u;
                        bool critical;
                        // The start time check stops us hitting a new process that reused the same id.
                        if (!Native.GetProcessTimes(h, out c, out x, out k, out u) || c != m.Created || x != 0) continue;    // x: already exited
                        if (Native.IsProcessCritical(h, out critical) && critical) { denied++; continue; }
                        if (Native.TerminateProcess(h, 1)) ended++;
                        else if (Marshal.GetLastWin32Error() == 5) denied++;
                    }
                    finally { Native.CloseHandle(h); }
                }
                return denied > 0 && ended == 0 ? EndResult.Denied : ended > 0 ? EndResult.Ended : EndResult.Failed;
            });
        }
    }

    internal static class Icons
    {
        /// <summary>Safe on background threads: does not touch the shell or COM.</summary>
        public static ImageSource FromExe(string path, int size)
        {
            try
            {
                var h = new IntPtr[1];
                // The large original, reduced once with a good filter: much cleaner than what Windows returns for odd sizes.
                if (Native.PrivateExtractIcons(path, 0, 256, 256, h, IntPtr.Zero, 1, 0) == 0 || h[0] == IntPtr.Zero) return null;
                var big = (BitmapSource)Wrap(h[0]);
                if (size >= big.PixelWidth) return big;
                return AppIcon.Resize(big, size, size);
            }
            catch { return null; }
        }

        /// <summary>Icon exactly as Explorer shows it. Call on the UI thread.</summary>
        public static ImageSource FromShell(string path)
        {
            try
            {
                var i = new Native.SHFILEINFO();
                Native.SHGetFileInfo(path, 0, ref i, (uint)Marshal.SizeOf(i), 0x100);
                return i.hIcon == IntPtr.Zero ? null : Wrap(i.hIcon);
            }
            catch { return null; }
        }

        static ImageSource Wrap(IntPtr icon)
        {
            try
            {
                var s = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                s.Freeze();
                return s;
            }
            finally { Native.DestroyIcon(icon); }
        }
    }
}
