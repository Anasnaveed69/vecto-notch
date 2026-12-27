using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>Master volume, microphone mute and output level through Windows Core Audio.</summary>
    internal sealed class AudioService : IAudioEndpointVolumeCallback, IMMNotificationClient
    {
        readonly Dispatcher ui;
        IMMDeviceEnumerator devices;
        IAudioEndpointVolume output;
        IAudioMeterInformation meter;
        static readonly Guid VolumeId = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly Guid MeterId = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");

        public float Volume;
        public bool Muted;
        /// <summary>Raised on the UI thread. True when the level or mute state really moved.</summary>
        public event Action<bool> Changed;

        public AudioService(Dispatcher ui)
        {
            this.ui = ui;
            try
            {
                devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                devices.RegisterEndpointNotificationCallback(this);
                Attach();
                // Right after sign-in the sound service may still be starting.
                foreach (int ms in new[] { 4000, 12000, 30000 }) Tools.Later(ms, delegate { if (output == null) Attach(); });
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        void Attach()
        {
            try
            {
                if (output != null) { try { output.UnregisterControlChangeNotify(this); } catch { } }
                output = null;
                meter = null;
                IMMDevice d;
                if (devices.GetDefaultAudioEndpoint(0, 1, out d) != 0) return;   // PC without speakers
                object o;
                var id = VolumeId;
                d.Activate(ref id, 23, IntPtr.Zero, out o);
                output = (IAudioEndpointVolume)o;
                id = MeterId;
                d.Activate(ref id, 23, IntPtr.Zero, out o);
                meter = (IAudioMeterInformation)o;
                output.RegisterControlChangeNotify(this);
                output.GetMasterVolumeLevelScalar(out Volume);
                output.GetMute(out Muted);
            }
            catch (Exception ex) { Log.Write(ex); }
            if (Changed != null) Changed(false);
        }

        public float Peak
        {
            get
            {
                float p = 0;
                try { if (meter != null) meter.GetPeakValue(out p); } catch { }
                return p;
            }
        }

        public void SetVolume(double v)
        {
            var g = Guid.Empty;
            try { if (output != null) output.SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, v)), ref g); } catch { }
        }

        public void Step(int steps)
        {
            if (Muted && steps > 0) ToggleMute();
            SetVolume(Math.Round((Volume + steps * 0.02) * 50) / 50);
        }

        public void ToggleMute()
        {
            var g = Guid.Empty;
            try { if (output != null) output.SetMute(!Muted, ref g); } catch { }
        }

        // The microphone is opened briefly for each request, on a worker thread: drivers can take
        // tens of milliseconds to answer, which would show up as a dropped frame.
        static IAudioEndpointVolume Mic()
        {
            try
            {
                IMMDevice d;
                if (((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(1, 2, out d) != 0) return null;
                object o;
                var id = VolumeId;
                d.Activate(ref id, 23, IntPtr.Zero, out o);
                return (IAudioEndpointVolume)o;
            }
            catch { return null; }
        }

        /// <summary>True = muted, null = no microphone.</summary>
        public static Task<bool?> MicState(bool toggle)
        {
            return Task.Run<bool?>(delegate
            {
                var v = Mic();
                if (v == null) return null;
                bool m;
                v.GetMute(out m);
                if (!toggle) return m;
                var g = Guid.Empty;
                return v.SetMute(!m, ref g) == 0 ? !m : m;
            });
        }

        internal sealed class Output { public string Id, Name; public bool Bluetooth, Now; }

        static readonly PropKey Friendly = new PropKey { Id = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 };
        static readonly PropKey Container = new PropKey { Id = new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), Pid = 2 };

        static string FriendlyName(IMMDevice d)
        {
            IDeviceProperties p;
            if (d.OpenPropertyStore(0, out p) != 0) return null;
            PropText v;
            var key = Friendly;
            if (p.GetValue(ref key, out v) != 0) return null;
            var s = v.Type == 31 ? Marshal.PtrToStringUni(v.Ptr) : null;
            PropVariantClear(ref v);
            return s;
        }

        /// <summary>
        /// Windows says "Headphones (My Buds Stereo)". For Bluetooth the name of the device is the useful part, for
        /// everything else it is the part in front.
        /// </summary>
        internal static string ShortName(string s, out bool bluetooth)
        {
            bluetooth = false;
            if (string.IsNullOrEmpty(s)) return "Speakers";
            int at = s.IndexOf(" (");
            if (at <= 0) return s;
            var inner = s.Substring(at + 2).TrimEnd(')');
            foreach (var end in new[] { " Stereo", " Hands-Free AG Audio", " Hands-Free" })
                if (inner.Length > end.Length && inner.EndsWith(end, StringComparison.OrdinalIgnoreCase))
                {
                    bluetooth = true;
                    return inner.Substring(0, inner.Length - end.Length) + (end == " Stereo" ? "" : " (calls)");
                }
            return s.Substring(0, at);
        }

        static List<Output> List(out int now)
        {
            var list = new List<Output>();
            now = -1;
            var e = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice d;
            string cur = null;
            if (e.GetDefaultAudioEndpoint(0, 1, out d) == 0) d.GetId(out cur);
            IMMDeviceCollection c;
            int n;
            if (e.EnumAudioEndpoints(0, 1, out c) != 0 || c.GetCount(out n) != 0) return list;
            for (int i = 0; i < n; i++)
            {
                var o = new Output();
                if (c.Item(i, out d) != 0 || d.GetId(out o.Id) != 0) continue;
                o.Name = ShortName(FriendlyName(d), out o.Bluetooth);
                o.Now = o.Id == cur;
                if (o.Id == cur) now = list.Count;
                list.Add(o);
            }
            return list;
        }

        /// <summary>Name of the speaker in use and how many there are. The answer comes back on the calling thread.</summary>
        public static async void Outputs(Action<string, int> done)
        {
            string name = null;
            int count = 0;
            await Task.Run(delegate
            {
                try { int now; var l = List(out now); count = l.Count; if (now >= 0) name = l[now].Name; }
                catch (Exception ex) { Log.Write(ex); }
            });
            done(name, count);
        }

        /// <summary>Every speaker and pair of headphones that can play now.</summary>
        public static Task<List<Output>> OutputList()
        {
            return Task.Run(delegate
            {
                try { int now; return List(out now); }
                catch (Exception ex) { Log.Write(ex); return new List<Output>(); }
            });
        }

        public static Task<bool> Use(string id)
        {
            return Task.Run(delegate
            {
                try { return Default(id); }
                catch (Exception ex) { Log.Write(ex); return false; }
            });
        }

        static bool Default(string id)
        {
            var p = (IPolicyConfig)new PolicyConfig();
            for (int role = 0; role < 3; role++) if (p.SetDefaultEndpoint(id, role) != 0) return false;
            return true;
        }

        /// <summary>
        /// Asks the Bluetooth sound driver to connect or let go of the device with this container, which is what
        /// "Connect" in the Windows settings does. False when the device has no sound.
        /// </summary>
        public static bool Bluetooth(Guid container, bool on)
        {
            IMMDeviceCollection c;
            int n;
            bool asked = false;
            var e = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            if (e.EnumAudioEndpoints(2, 0xF, out c) != 0 || c.GetCount(out n) != 0) return false;
            for (int i = 0; i < n; i++)
            {
                IMMDevice d, driver;
                IDeviceProperties p;
                PropText v;
                if (c.Item(i, out d) != 0 || d.OpenPropertyStore(0, out p) != 0) continue;
                var key = Container;
                if (p.GetValue(ref key, out v) != 0) continue;
                bool same = v.Type == 72 && v.Ptr != IntPtr.Zero && (Guid)Marshal.PtrToStructure(v.Ptr, typeof(Guid)) == container;
                PropVariantClear(ref v);
                if (!same) continue;
                object o;
                var id = typeof(IDeviceTopology).GUID;
                if (d.Activate(ref id, 23, IntPtr.Zero, out o) != 0) continue;
                IConnector plug;
                string path;
                if (((IDeviceTopology)o).GetConnector(0, out plug) != 0 || plug.GetDeviceIdConnectedTo(out path) != 0) continue;
                if (e.GetDevice(path, out driver) != 0) continue;
                id = typeof(IKsControl).GUID;
                if (driver.Activate(ref id, 23, IntPtr.Zero, out o) != 0) continue;
                // KSPROPSETID_BtAudio: 0 connects, 1 disconnects.
                var ask = new KsProperty { Set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), Id = on ? 0 : 1, Flags = 1 };
                int got;
                if (((IKsControl)o).KsProperty(ref ask, Marshal.SizeOf(ask), IntPtr.Zero, 0, out got) == 0) asked = true;
            }
            return asked;
        }

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropText v);

        int IAudioEndpointVolumeCallback.OnNotify(IntPtr data)
        {
            bool mute = Marshal.ReadInt32(data, 16) != 0;
            var f = new float[1];
            Marshal.Copy(data + 20, f, 0, 1);
            ui.BeginInvoke(new Action(delegate
            {
                bool moved = Math.Abs(f[0] - Volume) > 0.001 || mute != Muted;
                Volume = f[0];
                Muted = mute;
                if (Changed != null) Changed(moved);
            }));
            return 0;
        }

        /// <summary>Bluetooth headphones came (true) or went. Raised on the UI thread, once per device.</summary>
        public event Action<string, bool> Headphones;
        string lastName;
        bool lastOn;
        int lastAt;

        int IMMNotificationClient.OnDeviceStateChanged(string id, int state)
        {
            // Off the notification thread: Windows does not allow questions about devices from here.
            Task.Run(delegate
            {
                try
                {
                    IMMDevice d;
                    if (!id.StartsWith("{0.0.0") || ((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDevice(id, out d) != 0) return;
                    bool bt;
                    var name = ShortName(FriendlyName(d), out bt);
                    if (!bt || name.EndsWith(" (calls)")) return;
                    ui.BeginInvoke(new Action(delegate { Arrived(name, state == 1); }));
                }
                catch (Exception ex) { Log.Write(ex); }
            });
            return 0;
        }

        internal void Arrived(string name, bool on)
        {
            int now = Environment.TickCount;
            if (name == lastName && on == lastOn && unchecked(now - lastAt) < 4000) return;     // drivers repeat themselves
            lastName = name;
            lastOn = on;
            lastAt = now;
            if (Headphones != null) Headphones(name, on);
        }
        int IMMNotificationClient.OnDeviceAdded(string id) { return 0; }
        int IMMNotificationClient.OnDeviceRemoved(string id) { return 0; }
        int IMMNotificationClient.OnPropertyValueChanged(string id, PropKey key) { return 0; }
        int IMMNotificationClient.OnDefaultDeviceChanged(int flow, int role, string id)
        {
            if (flow == 0 && role == 1) ui.BeginInvoke(new Action(Attach));
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)] internal struct PropKey { public Guid Id; public int Pid; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] internal class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IMMDeviceCollection list);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient c);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient c);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int access, out IDeviceProperties p);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int Item(int i, out IMMDevice d);
    }

    [StructLayout(LayoutKind.Sequential)] internal struct PropText { public ushort Type, r1, r2, r3; public IntPtr Ptr, Ptr2; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDeviceProperties
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int GetAt(int i, out PropKey k);
        [PreserveSig] int GetValue(ref PropKey k, out PropText v);
    }

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDeviceTopology
    {
        [PreserveSig] int GetConnectorCount(out int n);
        [PreserveSig] int GetConnector(int i, out IConnector c);
    }

    /// <summary>Only the last method is used. The ones before it keep their place in the table.</summary>
    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IConnector
    {
        void M1(); void M2(); void M3(); void M4(); void M5(); void M6(); void M7();
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [StructLayout(LayoutKind.Sequential)] internal struct KsProperty { public Guid Set; public int Id, Flags; }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IKsControl { [PreserveSig] int KsProperty(ref KsProperty p, int size, IntPtr data, int length, out int got); }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] internal class PolicyConfig { }

    /// <summary>What the Windows sound settings use to change the default device. Only the last method is needed here.</summary>
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig
    {
        void M1(); void M2(); void M3(); void M4(); void M5(); void M6(); void M7(); void M8(); void M9(); void M10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
        [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropKey key);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(IntPtr data); }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback c);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback c);
        [PreserveSig] int GetChannelCount(out int n);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float v, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float p); }
}
