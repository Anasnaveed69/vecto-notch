using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading.Tasks;

namespace VectoNotch
{
    internal sealed class WifiNet
    {
        public string Name, Profile = "";
        public int Signal;                      // 0 to 100
        public bool Secure, Connected;
        public int Auth, Cipher;
        public bool Saved { get { return Profile.Length > 0; } }
        /// <summary>Company networks ask for more than a password, and old WEP ones are left to Windows too.</summary>
        public bool Special { get { return Secure && Auth != 4 && Auth != 7 && Auth != 9; } }
    }

    internal enum WifiState { Ok, None, Off, Blocked, Failed }

    /// <summary>Networks in range, through the same Windows service the taskbar uses. Slow, so nothing here runs on the UI thread.</summary>
    internal static class WifiService
    {
        const int NetSize = 628;                // sizeof(WLAN_AVAILABLE_NETWORK)

        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(int version, IntPtr r, out int used, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid i, int flags, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid i, IntPtr ssid, IntPtr data, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr h, ref Guid i, ref Connection c, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanDisconnect(IntPtr h, ref Guid i, IntPtr r);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanSetProfile(IntPtr h, ref Guid i, int flags, string xml, string sec, bool overwrite, IntPtr r, out int reason);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanGetProfile(IntPtr h, ref Guid i, string name, IntPtr r, out IntPtr xml, ref int flags, IntPtr access);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanDeleteProfile(IntPtr h, ref Guid i, string name, IntPtr r);
        delegate void Notify(ref Notice n, IntPtr context);
        [DllImport("wlanapi.dll")] static extern int WlanRegisterNotification(IntPtr h, int source, bool ignoreDuplicate, Notify cb, IntPtr context, IntPtr r, IntPtr previous);

        [StructLayout(LayoutKind.Sequential)] struct Notice { public int Source, Code; public Guid Interface; public int Size; public IntPtr Data; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Connection { public int Mode; [MarshalAs(UnmanagedType.LPWStr)] public string Profile; public IntPtr Ssid, Bssids; public int BssType, Flags; }

        /// <summary>Opens the service and finds the adapter, preferring one that is connected.</summary>
        static WifiState Enter(out IntPtr h, out Guid adapter)
        {
            int used;
            adapter = Guid.Empty;
            if (WlanOpenHandle(2, IntPtr.Zero, out used, out h) != 0) { h = IntPtr.Zero; return WifiState.None; }
            IntPtr list;
            if (WlanEnumInterfaces(h, IntPtr.Zero, out list) != 0) return WifiState.None;
            int n = Marshal.ReadInt32(list);
            for (int i = 0; i < n; i++)
            {
                IntPtr at = list + 8 + i * 532;
                bool on = Marshal.ReadInt32(at, 528) == 1;
                if (i == 0 || on) adapter = (Guid)Marshal.PtrToStructure(at, typeof(Guid));
                if (on) break;
            }
            WlanFreeMemory(list);
            return n == 0 ? WifiState.None : WifiState.Ok;
        }

        static void Exit(IntPtr h) { if (h != IntPtr.Zero) WlanCloseHandle(h, IntPtr.Zero); }

        /// <summary>What Windows knows right now: the connected network first, then the strongest.</summary>
        public static Task<WifiState> List(List<WifiNet> into)
        {
            return Task.Run(delegate
            {
                IntPtr h = IntPtr.Zero;
                try
                {
                    Guid a;
                    var s = Enter(out h, out a);
                    if (s != WifiState.Ok) return s;
                    IntPtr p;
                    int e = WlanGetAvailableNetworkList(h, ref a, 0, IntPtr.Zero, out p);
                    if (e == 5) return WifiState.Blocked;                               // newer Windows 11 ties this to the location setting
                    if (e == unchecked((int)0x80342002) || e == 5023) return WifiState.Off;
                    if (e != 0) return WifiState.Failed;
                    try { Read(p, into); } finally { WlanFreeMemory(p); }
                    return WifiState.Ok;
                }
                catch (DllNotFoundException) { return WifiState.None; }                 // Windows Server without the Wi-Fi feature
                catch (Exception ex) { Log.Write(ex); return WifiState.Failed; }
                finally { Exit(h); }
            });
        }

        internal static void Read(IntPtr p, List<WifiNet> into)
        {
            var by = new Dictionary<string, WifiNet>();
            int n = Marshal.ReadInt32(p);
            for (int i = 0; i < n; i++)
            {
                IntPtr at = p + 8 + i * NetSize;
                int len = Math.Max(0, Math.Min(32, Marshal.ReadInt32(at, 512)));
                if (len == 0) continue;                                                 // hidden networks have no name to show
                var raw = new byte[len];
                Marshal.Copy(at + 516, raw, 0, len);
                int flags = Marshal.ReadInt32(at, 620);
                var w = new WifiNet
                {
                    Name = Encoding.UTF8.GetString(raw).TrimEnd('\0'), Profile = Marshal.PtrToStringUni(at) ?? "", Signal = Marshal.ReadInt32(at, 604),
                    Secure = Marshal.ReadInt32(at, 608) != 0, Auth = Marshal.ReadInt32(at, 612), Cipher = Marshal.ReadInt32(at, 616), Connected = (flags & 1) != 0
                };
                if (w.Name.Length == 0) continue;
                WifiNet old;
                // Windows lists a saved network twice: once with its profile and once without.
                if (by.TryGetValue(w.Name, out old) && Rank(old) >= Rank(w)) continue;
                by[w.Name] = w;
            }
            into.AddRange(by.Values);
            into.Sort((x, y) => Rank(y).CompareTo(Rank(x)));
        }

        static int Rank(WifiNet w) { return (w.Connected ? 1000 : 0) + (w.Saved ? 400 : 0) + w.Signal; }

        /// <summary>Looks around again. Returns when the adapter is done, or after four seconds.</summary>
        public static Task Scan()
        {
            return Run(4000, (h, a) => WlanScan(h, ref a, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero), delegate(Notice n) { return n.Code == 7 || n.Code == 8 ? 0 : (int?)null; });
        }

        /// <summary>
        /// Joins a network. The password is only needed the first time; it goes straight to Windows, which stores it.
        /// If it does not work out, nothing is left behind.
        /// </summary>
        public static async Task<bool> Join(WifiNet w, string password)
        {
            string old = null, name = w.Saved ? w.Profile : w.Name;
            bool wrote = password != null || !w.Saved;
            var r = await Run(20000, delegate(IntPtr h, Guid a)
            {
                if (wrote)
                {
                    if (w.Saved) old = Export(h, a, name);
                    var xml = Xml(w, name, password);
                    int why, e = WlanSetProfile(h, ref a, 0, xml, null, true, IntPtr.Zero, out why);
                    if (e == 5) e = WlanSetProfile(h, ref a, 2, xml, null, true, IntPtr.Zero, out why);     // not allowed for everyone: only for this user
                    if (e != 0) { wrote = false; return e; }
                }
                var c = new Connection { Profile = name, BssType = 1 };
                return WlanConnect(h, ref a, ref c, IntPtr.Zero);
            }, n => Joined(n, name));
            if (r == 0) return true;
            if (wrote) await Undo(name, old);
            return false;
        }

        static int? Joined(Notice n, string name)
        {
            if ((n.Code != 10 && n.Code != 11) || n.Data == IntPtr.Zero || n.Size < 564) return null;
            if (Marshal.PtrToStringUni(n.Data + 4) != name) return null;              // still the network that was left
            int reason = Marshal.ReadInt32(n.Data, 560);
            return n.Code == 10 ? reason : reason == 0 ? -1 : reason;
        }

        static Task Undo(string name, string old)
        {
            return Run(0, delegate(IntPtr h, Guid a)
            {
                int why;
                if (old == null || WlanSetProfile(h, ref a, 0, old, null, true, IntPtr.Zero, out why) != 0) WlanDeleteProfile(h, ref a, name, IntPtr.Zero);
                return 0;
            }, null);
        }

        static string Export(IntPtr h, Guid a, string name)
        {
            IntPtr p;
            int flags = 0;
            if (WlanGetProfile(h, ref a, name, IntPtr.Zero, out p, ref flags, IntPtr.Zero) != 0) return null;
            var s = Marshal.PtrToStringUni(p);
            WlanFreeMemory(p);
            return s;
        }

        public static Task Leave() { return Run(3000, (h, a) => WlanDisconnect(h, ref a, IntPtr.Zero), n => n.Code == 21 ? 0 : (int?)null); }

        /// <summary>Starts something and waits for the notification that ends it. 0 is success.</summary>
        static Task<int> Run(int wait, Func<IntPtr, Guid, int> start, Func<Notice, int?> ends)
        {
            return Task.Run(delegate
            {
                IntPtr h = IntPtr.Zero;
                Notify cb = null;
                try
                {
                    Guid a;
                    if (Enter(out h, out a) != WifiState.Ok) return -1;
                    var done = new TaskCompletionSource<int>();
                    if (ends != null)
                    {
                        cb = delegate(ref Notice n, IntPtr c) { try { var r = ends(n); if (r.HasValue) done.TrySetResult(r.Value); } catch (Exception ex) { done.TrySetException(ex); } };
                        WlanRegisterNotification(h, 8, false, cb, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    }
                    int e = start(h, a);
                    if (e != 0 || ends == null) return e;
                    return done.Task.Wait(wait) ? done.Task.Result : -2;
                }
                catch (Exception ex) { Log.Write(ex); return -3; }
                finally { Exit(h); GC.KeepAlive(cb); }
            });
        }

        internal static string Xml(WifiNet w, string profile, string password)
        {
            var b = new StringBuilder("<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>");
            b.Append(SecurityElement.Escape(profile)).Append("</name><SSIDConfig><SSID><hex>");
            foreach (var x in Encoding.UTF8.GetBytes(w.Name)) b.Append(x.ToString("X2"));
            b.Append("</hex><name>").Append(SecurityElement.Escape(w.Name)).Append("</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security><authEncryption><authentication>");
            b.Append(!w.Secure ? "open" : w.Auth == 9 ? "WPA3SAE" : w.Auth == 4 ? "WPAPSK" : "WPA2PSK").Append("</authentication><encryption>");
            b.Append(!w.Secure ? "none" : w.Cipher == 2 ? "TKIP" : "AES").Append("</encryption><useOneX>false</useOneX></authEncryption>");
            if (w.Secure)
            {
                // 64 hexadecimal digits are the key itself and not a password.
                bool key = password.Length == 64;
                foreach (char c in password) key &= Uri.IsHexDigit(c);
                b.Append("<sharedKey><keyType>").Append(key ? "networkKey" : "passPhrase").Append("</keyType><protected>false</protected><keyMaterial>").Append(SecurityElement.Escape(password)).Append("</keyMaterial></sharedKey>");
            }
            return b.Append("</security></MSM></WLANProfile>").ToString();
        }
    }
}
