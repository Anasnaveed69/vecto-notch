using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VectoNotch
{
    /// <summary>Fixed ring of the last samples. Index 0 is the oldest.</summary>
    internal sealed class History
    {
        public const int Size = 62;
        readonly double[] v = new double[Size];
        int head;
        /// <summary>Real samples so far. The rest of the ring is still empty.</summary>
        public int Count { get; private set; }
        public void Push(double x) { v[head] = x; head = (head + 1) % Size; if (Count < Size) Count++; }
        public double this[int i] { get { return v[(head + i) % Size]; } }
        public double Last { get { return v[(head + Size - 1) % Size]; } }
        public double Max { get { double m = 0; foreach (var x in v) if (x > m) m = x; return m; } }
    }

    internal enum Metric { Cpu, Memory, Gpu, Disk, Network }

    /// <summary>
    /// Samples the machine on a background thread. While the notch is closed it only reads
    /// CPU and memory every 2 s; GPU, disk and network counters run only while it is open.
    /// </summary>
    internal sealed class SystemMonitor
    {
        public readonly History Cpu = new History(), Memory = new History(), Gpu = new History(), Disk = new History(), Network = new History();
        public double CpuPct, MemPct, GpuPct, DiskPct, DiskRead, DiskWrite, NetDown, NetUp;
        public ulong MemTotal, MemUsed;
        public readonly string CpuName;
        public bool HasBattery;
        /// <summary>A charger is connected. The battery may still not be filling up, for example when it is full or worn.</summary>
        public bool Plugged;
        /// <summary>The battery is filling up right now.</summary>
        public bool Charging;
        public int BatteryPct;

        public event Action Updated;

        readonly Dispatcher ui;
        readonly Timer timer;
        readonly object gate = new object();
        bool detailed;
        long idle0, kernel0, user0, rx0, tx0;
        DateTime net0;
        IntPtr query, cGpu, buf, ifRow;
        int bufSize;
        volatile int[] adapters;                // interface numbers of real network connections, null = look again
        sealed class Drive { public IntPtr Handle; public Native.DISK_PERFORMANCE Last; public bool Known; }
        List<Drive> drives;

        public SystemMonitor(Dispatcher ui)
        {
            this.ui = ui;
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    CpuName = ((string)k.GetValue("ProcessorNameString")).Replace("(R)", "").Replace("(TM)", "").Trim();
            }
            catch { CpuName = "Processor"; }
            int at = CpuName.IndexOf(" @ ");
            if (at > 0) CpuName = CpuName.Substring(0, at);
            CpuName = CpuName.Replace(" CPU", "");
            Native.GetSystemTimes(out idle0, out kernel0, out user0);
            ReadBattery();
            NetworkChange.NetworkAddressChanged += delegate { adapters = null; };
            timer = new Timer(Sample, null, 600, 2000);
        }

        public bool Detailed
        {
            set
            {
                if (detailed == value) return;
                detailed = value;
                timer.Change(value ? 60 : 2000, value ? 1000 : 2000);
            }
        }

        volatile bool gpuReady;
        public bool GpuReady { get { return gpuReady; } }
        bool gpuAsked;

        /// <summary>
        /// Windows needs over a second of CPU time to load its GPU counters, once per run. So that is
        /// left until someone opens the performance page, and then done on a low priority thread.
        /// </summary>
        public void WantGpu()
        {
            if (gpuAsked) return;
            gpuAsked = true;
            new Thread(delegate()
            {
                IntPtr q, c;
                if (Native.PdhOpenQuery(null, IntPtr.Zero, out q) != 0) return;
                Native.PdhAddEnglishCounter(q, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out c);
                Native.PdhCollectQueryData(q);
                gpuReady = true;            // q stays open on purpose: it keeps the libraries loaded
            }) { IsBackground = true, Priority = ThreadPriority.Lowest }.Start();
        }

        void Sample(object _)
        {
            if (!Monitor.TryEnter(gate)) return;
            try
            {
                long i, k, u;
                Native.GetSystemTimes(out i, out k, out u);
                double total = (k - kernel0) + (u - user0);
                if (total > 0) CpuPct = Math.Max(0, Math.Min(1, 1 - (i - idle0) / total));
                idle0 = i; kernel0 = k; user0 = u;

                var m = new Native.MEMORYSTATUSEX();
                m.dwLength = (uint)Marshal.SizeOf(m);
                Native.GlobalMemoryStatusEx(ref m);
                MemTotal = m.ullTotalPhys;
                MemUsed = m.ullTotalPhys - m.ullAvailPhys;
                MemPct = MemTotal == 0 ? 0 : (double)MemUsed / MemTotal;

                ReadBattery();
                if (detailed) { if (gpuReady) ReadGpu(); ReadDisks(); ReadNetwork(); }
                else Pause();

                Cpu.Push(CpuPct); Memory.Push(MemPct); if (gpuReady) Gpu.Push(GpuPct); Disk.Push(DiskPct); Network.Push(NetDown + NetUp);
            }
            catch (Exception ex) { Log.Write(ex); }
            finally { Monitor.Exit(gate); }
            ui.BeginInvoke(DispatcherPriority.Normal, new Action(delegate { if (Updated != null) Updated(); }));
        }

        void ReadBattery()
        {
            Native.SYSTEM_POWER_STATUS p;
            if (!Native.GetSystemPowerStatus(out p)) return;
            HasBattery = (p.BatteryFlag & 128) == 0 && p.BatteryLifePercent <= 100;
            BatteryPct = p.BatteryLifePercent;
            Plugged = p.ACLineStatus == 1;
            Charging = Plugged && HasBattery && (p.BatteryFlag & 8) != 0;
        }

        /// <summary>Sums usage per engine across processes and reports the busiest engine, like Task Manager.</summary>
        void ReadGpu()
        {
            const uint fmt = 0x200;             // PDH_FMT_DOUBLE
            if (query == IntPtr.Zero)
            {
                if (Native.PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return;
                Native.PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out cGpu);
                Native.PdhCollectQueryData(query);
                return;
            }
            Native.PdhCollectQueryData(query);
            GpuPct = 0;
            int size = 0, count = 0;
            Native.PdhGetFormattedCounterArray(cGpu, fmt, ref size, ref count, IntPtr.Zero);
            if (size == 0) return;
            if (size > bufSize)
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                bufSize = size + 8192;
                buf = Marshal.AllocHGlobal(bufSize);
            }
            size = bufSize;
            if (Native.PdhGetFormattedCounterArray(cGpu, fmt, ref size, ref count, buf) != 0) return;
            var sums = new Dictionary<string, double>();
            const int item = 24, val = 8;   // PDH_FMT_COUNTERVALUE_ITEM has the same layout on 32 and 64 bit
            for (int i = 0; i < count; i++)
            {
                var p = buf + i * item;
                double x = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p + val + 8));
                if (Marshal.ReadInt32(p + val) > 1 || x <= 0) continue;
                // pid_123_luid_0x0_0xABC_phys_0_eng_0_engtype_3D: drop the pid so processes add up
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(p));
                int cut = name.IndexOf("luid", StringComparison.Ordinal);
                if (cut > 0) name = name.Substring(cut);
                double s;
                sums.TryGetValue(name, out s);
                sums[name] = s + x;
            }
            double best = 0;
            foreach (var s in sums.Values) if (s > best) best = s;
            GpuPct = Math.Min(1, best / 100);
        }

        /// <summary>
        /// Asks each drive directly. The performance counter library gives the same numbers but takes
        /// over a second of CPU time to load.
        /// </summary>
        void ReadDisks()
        {
            if (drives == null)
            {
                drives = new List<Drive>();
                for (int i = 0; i < 16; i++)
                {
                    var h = Native.CreateFile(@"\\.\PhysicalDrive" + i, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h != new IntPtr(-1)) drives.Add(new Drive { Handle = h });
                }
            }
            double busy = 0, read = 0, write = 0;
            foreach (var d in drives)
            {
                Native.DISK_PERFORMANCE p;
                int n;
                if (!Native.DeviceIoControl(d.Handle, 0x70020, IntPtr.Zero, 0, out p, Marshal.SizeOf(typeof(Native.DISK_PERFORMANCE)), out n, IntPtr.Zero))
                {
                    d.Known = false;
                    continue;
                }
                double span = p.QueryTime - d.Last.QueryTime;
                if (d.Known && span > 0)
                {
                    busy = Math.Max(busy, 1 - (p.IdleTime - d.Last.IdleTime) / span);
                    read += (p.BytesRead - d.Last.BytesRead) / span * 1e7;
                    write += (p.BytesWritten - d.Last.BytesWritten) / span * 1e7;
                }
                d.Last = p;
                d.Known = true;
            }
            DiskPct = Math.Max(0, Math.Min(1, busy));
            DiskRead = Math.Max(0, read);
            DiskWrite = Math.Max(0, write);
        }

        void Pause()
        {
            if (query != IntPtr.Zero) Native.PdhCloseQuery(query);
            query = IntPtr.Zero;
            if (drives != null)
            {
                foreach (var d in drives) Native.CloseHandle(d.Handle);     // never keep a drive from being ejected
                drives = null;
            }
            GpuPct = DiskPct = DiskRead = DiskWrite = NetDown = NetUp = 0;
            net0 = default(DateTime);
        }

        /// <summary>
        /// Listing adapters is slow (about 0.2 s), so it happens only when the network changes.
        /// The counters themselves come from GetIfEntry2, which takes microseconds.
        /// </summary>
        void ReadNetwork()
        {
            var list = adapters;
            if (list == null)
            {
                var found = new List<int>();
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback
                        || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var ip = n.GetIPProperties();
                    if (ip.GatewayAddresses.Count == 0) continue;       // skips virtual switches that would double count
                    try
                    {
                        found.Add(n.Supports(NetworkInterfaceComponent.IPv4) ? ip.GetIPv4Properties().Index : ip.GetIPv6Properties().Index);
                    }
                    catch (NetworkInformationException) { }
                }
                adapters = list = found.ToArray();
                net0 = default(DateTime);
            }
            const int RowSize = 1352, Index = 8, InOctets = 1208, OutOctets = 1280;     // MIB_IF_ROW2
            if (ifRow == IntPtr.Zero) ifRow = Marshal.AllocHGlobal(RowSize);
            long rx = 0, tx = 0;
            foreach (int i in list)
            {
                for (int o = 0; o < RowSize; o += 8) Marshal.WriteInt64(ifRow, o, 0);
                Marshal.WriteInt32(ifRow, Index, i);
                if (Native.GetIfEntry2(ifRow) != 0) continue;
                rx += Marshal.ReadInt64(ifRow, InOctets);
                tx += Marshal.ReadInt64(ifRow, OutOctets);
            }
            var now = DateTime.UtcNow;
            double dt = (now - net0).TotalSeconds;
            if (net0 != default(DateTime) && dt > 0.2)
            {
                NetDown = Math.Max(0, (rx - rx0) / dt);
                NetUp = Math.Max(0, (tx - tx0) / dt);
            }
            rx0 = rx; tx0 = tx; net0 = now;
        }
    }
}
