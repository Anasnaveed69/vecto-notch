using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VectoNotch
{
    /// <summary>Names, sharp icons and identities of programs, for the dock.</summary>
    internal static class ShellItems
    {
        public const string Apps = "shell:AppsFolder\\";

        /// <summary>Large icon with transparency, from the same source as Explorer. Needs an STA thread.</summary>
        public static ImageSource Icon(string id, int size)
        {
            IntPtr bmp = IntPtr.Zero;
            try
            {
                object o;
                var iid = typeof(IShellItemImageFactory).GUID;
                SHCreateItemFromParsingName(id, IntPtr.Zero, ref iid, out o);
                if (((IShellItemImageFactory)o).GetImage(new SIZE { cx = size, cy = size }, 4, out bmp) != 0) return Icons.FromExe(id, size);
                var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
                var px = new byte[size * size * 4];
                var dc = Native.GetDC(IntPtr.Zero);
                int lines = Native.GetDIBits(dc, bmp, 0, (uint)size, px, ref bi, 0);
                Native.ReleaseDC(IntPtr.Zero, dc);
                if (lines == 0) return null;
                var s = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, px, size * 4);
                s.Freeze();
                return s;
            }
            catch { return File.Exists(id) ? Icons.FromExe(id, size) : null; }
            finally { if (bmp != IntPtr.Zero) Native.DeleteObject(bmp); }
        }

        public static string Name(string id)
        {
            try
            {
                if (id.StartsWith(Apps, StringComparison.OrdinalIgnoreCase))
                {
                    object o;
                    var iid = typeof(IShellItem).GUID;
                    SHCreateItemFromParsingName(id, IntPtr.Zero, ref iid, out o);
                    string n;
                    ((IShellItem)o).GetDisplayName(0, out n);
                    return n;
                }
                if (Directory.Exists(id)) return Path.GetFileName(id.TrimEnd('\\')).Length > 0 ? Path.GetFileName(id.TrimEnd('\\')) : id;
                var d = FileVersionInfo.GetVersionInfo(id).FileDescription;
                return string.IsNullOrWhiteSpace(d) ? Path.GetFileNameWithoutExtension(id) : d.Trim();
            }
            catch { return Path.GetFileNameWithoutExtension(id); }
        }

        /// <summary>Program path of a window, or its Store app id when it belongs to a packaged app.</summary>
        public static string IdOf(IntPtr hwnd)
        {
            int pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            string path = null;
            var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h != IntPtr.Zero)
            {
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                if (Native.QueryFullProcessImageName(h, 0, sb, ref n)) path = sb.ToString();
                Native.CloseHandle(h);
            }
            if (path == null) return null;
            if (path.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) < 0
                && !path.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)
                && path.IndexOf("\\SystemApps\\", StringComparison.OrdinalIgnoreCase) < 0
                && path.IndexOf("\\ImmersiveControlPanel\\", StringComparison.OrdinalIgnoreCase) < 0) return path;
            var app = AppId(hwnd);
            return string.IsNullOrEmpty(app) || app.IndexOf('!') < 0 ? path : Apps + app;
        }

        static string AppId(IntPtr hwnd)
        {
            try
            {
                IPropertyStore s;
                var iid = typeof(IPropertyStore).GUID;
                if (SHGetPropertyStoreForWindow(hwnd, ref iid, out s) != 0) return null;
                var key = new PropKey { Id = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = 5 };
                PropVariant v;
                s.GetValue(ref key, out v);
                var r = v.Type == 31 ? Marshal.PtrToStringUni(v.Ptr) : null;
                PropVariantClear(ref v);
                Marshal.ReleaseComObject(s);
                return r;
            }
            catch { return null; }
        }

        // ---- pins of the Windows taskbar -----------------------------------------------------

        const string Taskband = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";

        static byte[] Favorites()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Taskband)) return k == null ? null : k.GetValue("Favorites") as byte[];
        }

        /// <summary>Changes whenever something is pinned to the taskbar or removed from it. Cheap enough to ask every second.</summary>
        public static int TaskbarMark()
        {
            try
            {
                var b = Favorites();
                if (b == null) return 0;
                uint h = 2166136261;
                foreach (var x in b) h = (h ^ x) * 16777619;
                return (int)h;
            }
            catch { return 0; }
        }

        /// <summary>Everything pinned to the taskbar, in its order. complete is false when something could not be read just now.</summary>
        public static List<string> OnTaskbar(out bool complete)
        {
            var list = new List<string>();
            complete = false;
            try
            {
                var b = Favorites();
                if (b == null) return list;
                complete = true;
                // For every pin a zero, a length, and the shell's own id of the item. 255 ends the list.
                for (int i = 0; i + 5 < b.Length && b[i] == 0;)
                {
                    int n = BitConverter.ToInt32(b, i + 1);
                    if (n <= 0 || i + 5 + n > b.Length) { complete = false; break; }
                    try
                    {
                        var id = Pinned(b, i + 5, n);
                        if (id == null) complete = false;
                        else if (!Has(list, id)) list.Add(id);
                    }
                    catch (Exception) { complete = false; }           // its program is gone, or not ready yet
                    i += 5 + n;
                }
            }
            catch (Exception ex) { Log.Write(ex); complete = false; }
            return list;
        }

        static string Pinned(byte[] b, int at, int n)
        {
            var p = Marshal.AllocHGlobal(n + 2);
            try
            {
                Marshal.Copy(b, at, p, n);
                Marshal.WriteInt16(p, n, 0);
                object o;
                var iid = typeof(IShellItem).GUID;
                if (SHCreateItemFromIDList(p, ref iid, out o) != 0) return null;
                string name;
                ((IShellItem)o).GetDisplayName(0x80028000, out name);
                if (string.IsNullOrEmpty(name)) return null;
                if (name.IndexOf(":\\") < 0) return AppOf(name);
                if (!File.Exists(name)) return null;
                // The shortcut of the File Explorer points to nothing at all.
                if (Path.GetFileName(name).IndexOf("File Explorer", StringComparison.OrdinalIgnoreCase) >= 0) return Explorer;
                dynamic link = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(name);
                return Direct((string)link.TargetPath, (string)link.Arguments) ?? PinOf(name);
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        /// <summary>
        /// Windows adds options to its own pins, such as the browser profile. Those still stand for the program, or it
        /// would show up a second time while it runs. Web apps and games name what they start: "--app-id", "-applaunch".
        /// </summary>
        internal static string Direct(string target, string options)
        {
            bool program = !string.IsNullOrEmpty(target) && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && target.IndexOf("\\Windows\\Installer\\", StringComparison.OrdinalIgnoreCase) < 0 && File.Exists(target);
            return program && (options ?? "").IndexOf("-app", StringComparison.OrdinalIgnoreCase) < 0 ? target : null;
        }

        /// <summary>Used to fill the dock the first time.</summary>
        public static List<string> TaskbarPins()
        {
            bool all;
            var list = OnTaskbar(out all);
            if (!Has(list, Explorer)) list.Insert(0, Explorer);
            return list;
        }

        /// <summary>
        /// What the dock should add because it is new on the taskbar. seen is what the taskbar had last time, so
        /// something the user took off the dock does not come back. Null means that an older version never noted it:
        /// that one left out Store apps, so only those are caught up on.
        /// </summary>
        internal static List<string> NewPins(string[] pins, string[] seen, List<string> now)
        {
            var have = new List<string>(pins ?? new string[0]);
            return now.FindAll(id => !Has(have, id) && (seen == null ? id.StartsWith(Apps, StringComparison.OrdinalIgnoreCase) : !Has(new List<string>(seen), id)));
        }

        // ---- things dropped on the dock ------------------------------------------------------

        static readonly string PinFolder = Path.Combine(Settings.Folder, "pins");
        const string IdList = "Shell IDList Array";

        /// <summary>True for programs, shortcuts, folders and Store apps. Quick, because it is asked while dragging.</summary>
        public static bool CanPin(System.Windows.IDataObject d)
        {
            try
            {
                var f = d.GetDataPresent(System.Windows.DataFormats.FileDrop) ? d.GetData(System.Windows.DataFormats.FileDrop) as string[] : null;
                return f != null && f.Length > 0 ? Array.Exists(f, Fits) : d.GetDataPresent(IdList);
            }
            catch (Exception ex) { Log.Write(ex); return false; }
        }

        static bool Fits(string path)
        {
            if (Directory.Exists(path)) return true;
            var e = Path.GetExtension(path).ToLowerInvariant();
            return File.Exists(path) && (e == ".exe" || e == ".lnk" || e == ".url" || e == ".appref-ms");
        }

        /// <summary>The dock ids of what was dropped. The dropped files themselves are only read.</summary>
        public static List<string> Dropped(System.Windows.IDataObject d)
        {
            var ids = new List<string>();
            try
            {
                var f = d.GetDataPresent(System.Windows.DataFormats.FileDrop) ? d.GetData(System.Windows.DataFormats.FileDrop) as string[] : null;
                if (f != null && f.Length > 0) { foreach (var p in f) if (Fits(p)) { var id = PinOf(p); if (id != null && !Has(ids, id)) ids.Add(id); } }
                else if (d.GetDataPresent(IdList))
                {
                    var m = d.GetData(IdList) as MemoryStream;
                    if (m != null) foreach (var id in FromIdList(m.ToArray())) if (!Has(ids, id)) ids.Add(id);
                }
            }
            catch (Exception ex) { Log.Write(ex); }
            return ids;
        }

        /// <summary>
        /// A plain shortcut stands for its program, so that the running program lights up the same icon. A shortcut
        /// that carries more, such as a web app or a game, is kept as a copy of its own and survives if the original goes.
        /// </summary>
        internal static string PinOf(string path)
        {
            var e = Path.GetExtension(path).ToLowerInvariant();
            if (Directory.Exists(path) || e == ".exe") return path;
            if (e == ".lnk")
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                var link = sh.CreateShortcut(path);
                string target = link.TargetPath, args = link.Arguments;
                bool plain = string.IsNullOrWhiteSpace(args) && !string.IsNullOrEmpty(target) && target.IndexOf("\\Windows\\Installer\\", StringComparison.OrdinalIgnoreCase) < 0;
                if (plain && Directory.Exists(target)) return target;
                if (plain && File.Exists(target) && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return target;
            }
            if (path.StartsWith(PinFolder, StringComparison.OrdinalIgnoreCase)) return path;
            Directory.CreateDirectory(PinFolder);
            var bytes = File.ReadAllBytes(path);
            string name = Path.GetFileNameWithoutExtension(path), copy = Path.Combine(PinFolder, name + e);
            for (int n = 2; File.Exists(copy) && !Same(File.ReadAllBytes(copy), bytes); n++) copy = Path.Combine(PinFolder, name + " " + n + e);
            File.WriteAllBytes(copy, bytes);
            return copy;
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>Removes our own copy of a shortcut after it was unpinned. Never touches anything else.</summary>
        public static void Forget(string id)
        {
            try { if (id.StartsWith(PinFolder + "\\", StringComparison.OrdinalIgnoreCase) && File.Exists(id)) File.Delete(id); }
            catch (Exception ex) { Log.Write(ex); }
        }

        /// <summary>Items dragged out of the list of all apps carry no files, only shell ids.</summary>
        static List<string> FromIdList(byte[] b)
        {
            var list = new List<string>();
            var h = GCHandle.Alloc(b, GCHandleType.Pinned);
            try
            {
                var start = h.AddrOfPinnedObject();
                int count = BitConverter.ToInt32(b, 0);
                var parent = new IntPtr(start.ToInt64() + BitConverter.ToInt32(b, 4));
                for (int i = 0; i < count && i < 20; i++)
                {
                    IntPtr full = ILCombine(parent, new IntPtr(start.ToInt64() + BitConverter.ToInt32(b, 8 + i * 4)));
                    try
                    {
                        object o;
                        var iid = typeof(IShellItem).GUID;
                        if (SHCreateItemFromIDList(full, ref iid, out o) != 0) continue;
                        string name;
                        ((IShellItem)o).GetDisplayName(0x80018001, out name);          // the app id, relative to its folder
                        var id = AppOf(name);
                        if (id != null) list.Add(id);
                    }
                    finally { ILFree(full); }
                }
            }
            finally { h.Free(); }
            return list;
        }

        /// <summary>Classic programs in that list know their path, which is the better id. Store apps keep their app id.</summary>
        internal static string AppOf(string app)
        {
            if (string.IsNullOrEmpty(app)) return null;
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            var item = sh.NameSpace("shell:AppsFolder").ParseName(app);
            if (item == null) return null;
            string target = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
            return !string.IsNullOrEmpty(target) && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target) ? target : Apps + app;
        }

        static bool Has(List<string> l, string s) { return l.Exists(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)); }
        static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

        public static void Launch(string id)
        {
            // Without a desktop, "explorer.exe" would become the desktop instead of opening something.
            if (!Taskbar.Ready) { App.Window.Say("Windows is still starting"); return; }
            try
            {
                if (id.StartsWith(Apps, StringComparison.OrdinalIgnoreCase)) Process.Start("explorer.exe", id);
                else Process.Start(new ProcessStartInfo(id) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(id) });
            }
            catch (Exception ex) { Log.Write(ex); App.Window.Say("Could not open that"); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [DllImport("shell32.dll")] static extern int SHCreateItemFromIDList(IntPtr pidl, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [DllImport("shell32.dll")] static extern IntPtr ILCombine(IntPtr a, IntPtr b);
        [DllImport("shell32.dll")] static extern void ILFree(IntPtr p);
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore s);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Type, r1, r2, r3; public IntPtr Ptr, Ptr2; }

        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bmp); }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr ctx, ref Guid bh, ref Guid iid, out IntPtr o);
            void GetParent(out IShellItem i);
            void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(out uint n);
            void GetAt(uint i, out PropKey k);
            void GetValue(ref PropKey k, out PropVariant v);
        }
    }

    /// <summary>
    /// Takes the Windows taskbar off the screen while the dock is used, and always puts back what was there.
    /// Auto-hide gives its space to programs, and hiding its window stops it from sliding up over the dock.
    /// </summary>
    internal static class Taskbar
    {
        const string Auto = "auto-hide was off";
        static readonly string Marker = Path.Combine(Settings.Folder, "taskbar.touched");
        static bool gone;
        static Process guard;

        static bool AutoHide
        {
            get { var d = new Native.APPBARDATA(); d.cbSize = Marshal.SizeOf(d); return (Native.SHAppBarMessage(4, ref d).ToInt64() & 1) != 0; }
            set
            {
                var d = new Native.APPBARDATA { hWnd = Native.FindWindow("Shell_TrayWnd", null), lParam = new IntPtr(value ? 1 : 0) };
                d.cbSize = Marshal.SizeOf(d);
                Native.SHAppBarMessage(10, ref d);
            }
        }

        /// <summary>The main bar and the ones on other monitors.</summary>
        static List<IntPtr> Bars()
        {
            var l = new List<IntPtr>();
            foreach (var c in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
                for (var h = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, c, null); h != IntPtr.Zero; h = Native.FindWindowEx(IntPtr.Zero, h, c, null)) l.Add(h);
            return l;
        }

        /// <summary>The marker file survives a crash, so the guard or the next start can still restore the taskbar.</summary>
        public static void Apply(bool hide)
        {
            try
            {
                if (hide)
                {
                    if (!gone) { gone = true; early = !Ready; DesktopWatch.Changed += Keep; }
                    Watch(early ? 90 : 1.5);
#if !PREVIEW
                    if (guard == null) guard = Process.Start(new ProcessStartInfo(Program.ExePath, "--guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
#endif
                    return;
                }
                if (gone) { gone = false; soon.Stop(); DesktopWatch.Changed -= Keep; }
                if (File.Exists(Marker))
                {
                    bool auto = File.ReadAllText(Marker).Contains(Auto);
                    foreach (var h in Bars()) Native.ShowWindow(h, 8);
                    if (auto) AutoHide = false;
                    File.Delete(Marker);
                }
                marked = false;
                if (guard != null) { try { guard.Kill(); } catch (InvalidOperationException) { } guard = null; }
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        /// <summary>False for a short while after sign-in, until Windows has made its desktop.</summary>
        public static bool Ready { get { return Native.FindWindow("Shell_TrayWnd", null) != IntPtr.Zero; } }

        static readonly System.Windows.Threading.DispatcherTimer soon = MakeSoon();
        static DateTime until;

        static System.Windows.Threading.DispatcherTimer MakeSoon()
        {
            var t = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(30) };
            t.Tick += delegate
            {
                Keep();
                if (DateTime.UtcNow > until) { early = false; t.Stop(); }
            };
            return t;
        }

        /// <summary>The desktop is complete now, after sign-in or after Explorer was restarted.</summary>
        public static void Again() { early = false; if (gone) Watch(1.5); }

        /// <summary>
        /// Hides the bar now and looks closely for a while, because Windows shows it once more after auto-hide
        /// starts. Before the desktop exists it keeps looking, so the bar is gone as soon as it is born.
        /// </summary>
        static void Watch(double seconds)
        {
            until = DateTime.UtcNow.AddSeconds(seconds);
            Keep();
            soon.Start();
        }

        static bool marked, early;

        /// <summary>What Windows will start with. Unlike AutoHide this does not wait for Explorer.</summary>
        static bool SavedAutoHide
        {
            get
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3"))
                {
                    var b = k == null ? null : k.GetValue("Settings") as byte[];
                    return b != null && b.Length > 8 && (b[8] & 1) != 0;
                }
            }
        }

        /// <summary>Explorer shows the bar again now and then, for example after it restarts.</summary>
        static void Keep()
        {
            if (!marked && Ready)
            {
                marked = true;
                if (!File.Exists(Marker))
                {
                    Directory.CreateDirectory(Settings.Folder);
                    File.WriteAllText(Marker, "Vecto Notch hid the taskbar and will bring it back. " + ((early ? SavedAutoHide : AutoHide) ? "" : Auto));
                }
            }
            if (early)
            {
                // Explorer is still busy starting. A question to it would hold up the whole notch, so the bar is only hidden.
                foreach (var h in Bars()) if (Native.IsWindowVisible(h)) Native.ShowWindowAsync(h, 0);
                return;
            }
            foreach (var h in Bars())
                if (Native.IsWindowVisible(h)) { if (!AutoHide) AutoHide = true; Native.ShowWindow(h, 0); }
        }

        /// <summary>A second, sleeping copy of the program. It brings the taskbar back if the first one is ended by force.</summary>
        public static void Guard(int pid)
        {
            try { Process.GetProcessById(pid).WaitForExit(); } catch (ArgumentException) { }
            Mutex m;
            if (Mutex.TryOpenExisting("VectoNotch.SingleInstance", out m)) { m.Dispose(); return; }      // already started again
            Apply(false);
        }
    }
}
