using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace VectoNotch
{
    internal sealed class BtDevice
    {
        public string Name, Id, Glyph = "bluetooth", Kind = "Device";
        public ulong Address;
        public bool Connected, LowEnergy;
        /// <summary>Percent, or -1 when the device does not tell.</summary>
        public int Battery = -1;
        /// <summary>The same for everything that belongs to one physical device, such as its speaker.</summary>
        public Guid Container;
    }

    /// <summary>Devices paired with this PC. Only reads what Windows already knows, so it never disturbs the radio by searching.</summary>
    internal static class BluetoothService
    {
        const string Level = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2", InstanceId = "System.Devices.DeviceInstanceId", ContainerId = "System.Devices.ContainerId";

        /// <summary>Connected devices first. Null when Bluetooth cannot be read.</summary>
        public static async Task<List<BtDevice>> List()
        {
            try { return await Task.Run(() => Read()); }
            catch (Exception ex) { Log.Write(ex); return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<List<BtDevice>> Read()
        {
            var by = new Dictionary<ulong, BtDevice>();
            foreach (var i in await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelector()).Wait())
            {
                var b = await BluetoothDevice.FromIdAsync(i.Id).Wait();
                if (b == null) continue;
                using (b)
                {
                    var d = new BtDevice { Id = i.Id, Name = Clean(b.Name, i.Name), Address = b.BluetoothAddress, Connected = b.ConnectionStatus == BluetoothConnectionStatus.Connected };
                    Classify(d, b.ClassOfDevice.MajorClass, b.ClassOfDevice.MinorClass);
                    by[d.Address] = d;
                }
            }
            foreach (var i in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelector()).Wait())
            {
                var b = await BluetoothLEDevice.FromIdAsync(i.Id).Wait();
                if (b == null) continue;
                using (b)
                {
                    BtDevice d;
                    bool on = b.ConnectionStatus == BluetoothConnectionStatus.Connected;
                    if (by.TryGetValue(b.BluetoothAddress, out d)) { d.Connected |= on; continue; }     // one device that speaks both kinds
                    d = new BtDevice { Id = i.Id, Name = Clean(b.Name, i.Name), Address = b.BluetoothAddress, Connected = on, LowEnergy = true };
                    int look = b.Appearance == null ? 0 : b.Appearance.Category;
                    if (look == 1) Set(d, "phone", "Phone");
                    else if (look == 3) Set(d, "watch", "Watch");
                    else if (look == 15) Input(d, b.Appearance.SubCategory == 1, b.Appearance.SubCategory == 2, b.Appearance.SubCategory == 3 || b.Appearance.SubCategory == 4);
                    else if (look == 37 || look == 33) Set(d, "headphones", "Headphones");
                    by[d.Address] = d;
                }
            }
            if (by.Count > 0) await Details(by);
            var l = new List<BtDevice>(by.Values);
            l.Sort((a, b) => a.Connected != b.Connected ? (a.Connected ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return l;
        }

        /// <summary>Battery level and container, which Windows keeps with the driver entries of each device.</summary>
        static async Task Details(Dictionary<ulong, BtDevice> by)
        {
            var nodes = await DeviceInformation.FindAllAsync(InstanceId + ":~<\"BTH\"", new[] { Level, InstanceId, ContainerId }, DeviceInformationKind.Device).Wait();
            foreach (var n in nodes)
            {
                object id, v;
                if (!n.Properties.TryGetValue(InstanceId, out id) || !(id is string)) continue;
                foreach (var d in by.Values)
                {
                    if (((string)id).IndexOf(d.Address.ToString("X12"), StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (n.Properties.TryGetValue(Level, out v) && v is byte && (byte)v <= 100) d.Battery = (byte)v;
                    if (n.Properties.TryGetValue(ContainerId, out v) && v is Guid) d.Container = (Guid)v;
                }
            }
        }

        static string Clean(string a, string b)
        {
            var s = string.IsNullOrWhiteSpace(a) ? b : a;
            return string.IsNullOrWhiteSpace(s) ? "Unnamed device" : s.Trim();
        }

        static void Set(BtDevice d, string glyph, string kind) { d.Glyph = glyph; d.Kind = kind; }

        static void Input(BtDevice d, bool keyboard, bool mouse, bool pad)
        {
            if (keyboard) Set(d, "keyboard", "Keyboard");
            else if (mouse) Set(d, "mouse", "Mouse");
            else if (pad) Set(d, "gamepad", "Controller");
            else Set(d, "mouse", "Input device");
        }

        static void Classify(BtDevice d, BluetoothMajorClass major, BluetoothMinorClass minor)
        {
            int m = (int)minor;
            switch (major)
            {
                case BluetoothMajorClass.AudioVideo:
                    if (m == 5 || m == 10) Set(d, "speaker", "Speaker");
                    else Set(d, "headphones", "Headphones");
                    break;
                case BluetoothMajorClass.Phone: Set(d, "phone", "Phone"); break;
                case BluetoothMajorClass.Computer: Set(d, "desktop", "Computer"); break;
                case BluetoothMajorClass.Wearable: Set(d, "watch", "Watch"); break;
                case BluetoothMajorClass.Peripheral: Input(d, (m & 16) != 0, (m & 32) != 0, (m & 15) == 1 || (m & 15) == 2); break;
            }
        }

        /// <summary>
        /// Connects or disconnects headphones and speakers. Null when the device has no sound: those connect by
        /// themselves as soon as they are switched on, and Windows offers no way to ask for it.
        /// </summary>
        public static async Task<bool?> Link(BtDevice d, bool on)
        {
            try
            {
                if (d.Container == Guid.Empty || !await Task.Run(() => AudioService.Bluetooth(d.Container, on))) return null;
                for (int i = 0; i < 40; i++)
                {
                    await Task.Delay(300);
                    if (await Task.Run(() => IsOn(d)) == on) return true;
                }
            }
            catch (Exception ex) { Log.Write(ex); }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<bool> IsOn(BtDevice d)
        {
            if (d.LowEnergy) { using (var b = await BluetoothLEDevice.FromIdAsync(d.Id).Wait()) return b != null && b.ConnectionStatus == BluetoothConnectionStatus.Connected; }
            using (var b = await BluetoothDevice.FromIdAsync(d.Id).Wait()) return b != null && b.ConnectionStatus == BluetoothConnectionStatus.Connected;
        }
    }
}
