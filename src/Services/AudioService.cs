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

        sealed class Output { public string Id, Name; }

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
                IDeviceProperties p;
                if (c.Item(i, out d) != 0 || d.GetId(out o.Id) != 0 || d.OpenPropertyStore(0, out p) != 0) continue;
                var key = new PropKey { Id = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 };
                PropText v;
                p.GetValue(ref key, out v);
                var s = v.Type == 31 ? Marshal.PtrToStringUni(v.Ptr) : "Speakers";
                PropVariantClear(ref v);
                int at = s.IndexOf(" (");
                o.Name = at > 0 ? s.Substring(0, at) : s;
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

        /// <summary>Sends sound to the next speaker, headphones or Bluetooth device, like the picker in the Windows taskbar.</summary>
        public static async void NextOutput(Action<string> done)
        {
            string name = null;
            await Task.Run(delegate
            {
                try
                {
                    int now;
                    var l = List(out now);
                    if (l.Count < 2) return;
                    var o = l[(now + 1) % l.Count];
                    var p = (IPolicyConfig)new PolicyConfig();
                    for (int role = 0; role < 3; role++) if (p.SetDefaultEndpoint(o.Id, role) != 0) return;
                    name = o.Name;
                }
                catch (Exception ex) { Log.Write(ex); }
            });
            done(name);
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

        int IMMNotificationClient.OnDeviceStateChanged(string id, int state) { return 0; }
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
