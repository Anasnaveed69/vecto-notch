using System;
using System.Management;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Windows.Devices.Radios;

namespace VectoNotch
{
    /// <summary>Screen brightness, Wi-Fi and Bluetooth. Everything here can be slow, so all of it runs off the UI thread.</summary>
    internal static class DeviceService
    {
        /// <summary>0 to 1, or null when the screen cannot be dimmed by software (most desktop monitors).</summary>
        public static Task<double?> GetBrightness()
        {
            return Task.Run<double?>(delegate
            {
                try
                {
                    using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"))
                    using (var r = s.Get())
                        foreach (ManagementObject o in r) return (byte)o["CurrentBrightness"] / 100.0;
                }
                catch (ManagementException) { }
                catch (Exception ex) { Log.Write(ex); }
                return null;
            });
        }

        static double wanted = -1;
        static bool busy;

        /// <summary>Call as often as you like while dragging: only the newest value is sent.</summary>
        public static async void SetBrightness(double v)
        {
            wanted = v;
            if (busy) return;
            busy = true;
            while (wanted >= 0)
            {
                byte p = (byte)Math.Round(Math.Max(0, Math.Min(1, wanted)) * 100);
                wanted = -1;
                await Task.Run(delegate
                {
                    try
                    {
                        using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
                        using (var r = s.Get())
                            foreach (ManagementObject o in r) o.InvokeMethod("WmiSetBrightness", new object[] { 1u, p });
                    }
                    catch (Exception ex) { Log.Write(ex); }
                });
            }
            busy = false;
        }

        /// <summary>True or false for on or off, null when the PC has no such radio.</summary>
        public static async Task<bool?> Radio(bool bluetooth, bool toggle)
        {
            try { return await RadioCore(bluetooth, toggle); }
            catch (Exception ex) { Log.Write(ex); return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<bool?> RadioCore(bool bluetooth, bool toggle)
        {
            var kind = bluetooth ? RadioKind.Bluetooth : RadioKind.WiFi;
            foreach (var r in await Windows.Devices.Radios.Radio.GetRadiosAsync().Wait())
            {
                if (r.Kind != kind) continue;
                bool on = r.State == RadioState.On;
                if (!toggle) return on;
                await Windows.Devices.Radios.Radio.RequestAccessAsync().Wait();
                var ok = await r.SetStateAsync(on ? RadioState.Off : RadioState.On).Wait();
                return ok == RadioAccessStatus.Allowed ? !on : on;
            }
            return null;
        }
    }
}
