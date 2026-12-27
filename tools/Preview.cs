using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>
    /// Photographs the real UI in a window behind all others, with sample data: build.ps1 -Preview.
    /// No personal processes, files, clipboard or music can end up in the README pictures.
    /// </summary>
    internal static class PreviewTool
    {
        const double W = 720, H = 490, Zoom = 1.28;
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);

        [STAThread]
        static void Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { File.WriteAllText(Path.Combine(Path.GetTempPath(), "vecto-preview.txt"), e.Exception.ToString()); Environment.Exit(1); };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            app.Dispatcher.BeginInvoke(new Action(delegate { Run(args[0]); }));
            app.Run();
        }

        static async void Run(string folder)
        {
            Start();
            Sample();
            ControlPage.Sample = new[] { "Home 5G", "Studio Buds", "Studio Buds" };
            var root = App.Window.TakeContent();
            var names = new[] { "home", "music", "tasks", "performance", "control", "weather", "today", "calendar", "clipboard", "shelf", "timer", "notes", "settings" };
            var host = Host(root, W, H, App.Window.GlassForPreview, 0);
            for (int i = -1; i < names.Length; i++)
            {
                App.Window.Pose(i);
                await Task.Delay(i < 0 ? 1600 : names[i] == "control" ? 1500 : 350);
                App.Window.Pose(i);                 // again, now that graphs know their size and tools have answered
                await Task.Delay(150);
                double h = i < 0 ? 60 : Math.Min(H, App.Window.PageAt(i).Body + NotchWindow.BarHeight + NotchWindow.Bottom + 26);
                Save(host, h, 0, Path.Combine(folder, (i < 0 ? "closed" : names[i]) + ".png"));
            }
            // The lists behind the Wi-Fi and Bluetooth tiles, with made-up names
            var control = (ControlPage)App.Window.PageAt(NotchWindow.ControlTab);
            App.Window.Pose(NotchWindow.ControlTab);
            foreach (var kind in new[] { PanelKind.Wifi, PanelKind.Bluetooth })
            {
                control.Panel.Prepare(kind);
                control.Turn(true);
                control.Panel.Leave();
                if (kind == PanelKind.Wifi) control.Panel.Show(WifiState.Ok, new List<WifiNet>
                {
                    new WifiNet { Name = "Home 5G", Profile = "Home 5G", Signal = 96, Secure = true, Auth = 9, Connected = true }, new WifiNet { Name = "Studio", Profile = "Studio", Signal = 74, Secure = true, Auth = 7 },
                    new WifiNet { Name = "Kitchen", Signal = 81, Secure = true, Auth = 7 }, new WifiNet { Name = "Cafe Guest", Signal = 62 },
                    new WifiNet { Name = "Upstairs", Signal = 48, Secure = true, Auth = 7 }, new WifiNet { Name = "Printer", Signal = 24, Secure = true, Auth = 7 }
                });
                else control.Panel.Show(true, new List<BtDevice>
                {
                    new BtDevice { Name = "Studio Buds", Id = "1", Address = 1, Connected = true, Battery = 80, Glyph = "headphones", Kind = "Headphones" }, new BtDevice { Name = "Desk Mouse", Id = "2", Address = 2, Connected = true, Battery = 65, Glyph = "mouse", Kind = "Mouse" },
                    new BtDevice { Name = "Living Room Speaker", Id = "3", Address = 3, Glyph = "speaker", Kind = "Speaker" }, new BtDevice { Name = "Travel Keyboard", Id = "4", Address = 4, Glyph = "keyboard", Kind = "Keyboard" },
                    new BtDevice { Name = "My Phone", Id = "5", Address = 5, Glyph = "phone", Kind = "Phone" }
                });
                await Task.Delay(1500);
                Save(host, control.Body + NotchWindow.BarHeight + NotchWindow.Bottom + 26, 0, Path.Combine(folder, kind == PanelKind.Wifi ? "wifi.png" : "bluetooth.png"));
            }
            host.Close();

            var sys = Environment.GetFolderPath(Environment.SpecialFolder.System) + "\\";
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            Settings.Pins = new[] { win + "explorer.exe", sys + "mspaint.exe", sys + "notepad.exe", sys + "calc.exe", sys + "SnippingTool.exe", sys + "control.exe", sys + "WindowsPowerShell\\v1.0\\powershell.exe" };
            var dock = new DockWindow();
            var dockRoot = dock.Pose(6, 4, 6);
            host = Host(dockRoot, dock.Width, dock.Height, dock.GlassForPreview, 1);
            await Task.Delay(4000);                 // icons load on their own threads
            Save(host, dock.Height, 0, Path.Combine(folder, "dock.png"));
            host.Close();

            // Desktop widgets on the same wallpaper
            const double cell = Widget.Cell, gap = Widget.Gap;
            double ww = cell * 6 + gap * 5 + 56, wh = cell * 3 + gap * 2 + 56;
            var soft = AppIcon.Resize(Wallpaper(ww, wh, 0), (int)ww, (int)wh);
            var c = new Canvas();
            int col = 0, row = 0;
            foreach (var id in new[] { "weather", "clock", "prayer", "date", "music", "water", "battery", "tasks", "notes", "month", "system" })
            {
                bool wide = Widgets.Create(id).Wide;
                if (col + (wide ? 2 : 1) > 6) { col = 0; row++; }
                double x = 28 + col * (cell + gap), y = 28 + row * (cell + gap), w = wide ? cell * 2 + gap : cell;
                var g = new WidgetWindow(id, 0, 0).Pose(soft, new Rect(x / ww, y / wh, w / ww, cell / wh), 1.25);
                Canvas.SetLeft(g, x);
                Canvas.SetTop(g, y);
                c.Children.Add(g);
                col += wide ? 2 : 1;
            }
            var all = new Grid();
            all.Children.Add(c);
            host = Host(all, ww, wh, null, 0);
            await Task.Delay(900);
            Save(host, wh, 0, Path.Combine(folder, "widgets.png"));
            host.Close();

            // The lock view
            var scenery = Wallpaper(1600, 900, 0);
            var big = AppIcon.Resize(scenery, 1600, 900);
            var lockScene = new LockScene(big, new LiquidGlass(big), 1600, 900);
            await Task.Delay(900);
            lockScene.Measure(new Size(1600, 900));
            lockScene.Arrange(new Rect(0, 0, 1600, 900));
            lockScene.UpdateLayout();
            var picture = new RenderTargetBitmap(1600, 900, 96, 96, PixelFormats.Pbgra32);
            picture.Render(lockScene);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using (var f = File.Create(Path.Combine(folder, "lock.png"))) png.Save(f);
            Environment.Exit(0);
        }

        /// <summary>A window behind all others, with a sample wallpaper that the glass bends for real.</summary>
        static Window Host(Grid content, double w, double h, GlassLayer glass, double at)
        {
            var back = Wallpaper(w, h, at);
            var g = new Grid { Width = w, Height = h, LayoutTransform = new ScaleTransform(Zoom, Zoom), IsHitTestVisible = false };
            g.Children.Add(new Image { Source = back, Stretch = Stretch.Fill });
            g.Children.Add(content);
            var win = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, UseLayoutRounding = true,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = 20, Top = 20, Width = w * Zoom, Height = h * Zoom, Content = g
            };
            TextOptions.SetTextFormattingMode(win, TextFormattingMode.Display);
            RenderOptions.SetBitmapScalingMode(win, BitmapScalingMode.HighQuality);
            win.SourceInitialized += delegate { Native.SetWindowPos(new WindowInteropHelper(win).Handle, new IntPtr(1), 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE); };
            win.Show();
            if (glass == null) return win;
            int sw = (int)(w / 4), sh = (int)(h / 4);
            var small = new RenderTargetBitmap(sw, sh, 96, 96, PixelFormats.Pbgra32);
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) dc.DrawImage(back, new Rect(0, 0, sw, sh));
            small.Render(v);
            var px = new byte[sw * sh * 4];
            small.CopyPixels(px, sw * 4, 0);
            GlassLayer.Blur(px, sw, sh);
            glass.Show(px, sw, sh, 0.35);
            return win;
        }

        static BitmapSource Wallpaper(double w, double h, double at)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Theme.Rgb(0x16345E), Theme.Rgb(0x6C4B8F), 20), null, new Rect(0, 0, w, h));
                dc.DrawEllipse(Theme.Solid(Theme.Rgb(0xF08A5D)), null, new Point(w * 0.80, h * 0.34), 120, 120);
                dc.DrawEllipse(Theme.Solid(Theme.Rgb(0x2A9D8F)), null, new Point(w * 0.14, h * 0.72), 170, 170);
                dc.DrawEllipse(Theme.Solid(Theme.Rgb(0x3E7BD6)), null, new Point(w * 0.50, h * 1.02), 190, 150);
            }
            var b = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
            b.Render(v);
            b.Freeze();
            return b;
        }

        static void Save(Window win, double height, double top, string file)
        {
            var hwnd = new WindowInteropHelper(win).Handle;
            Native.RECT r;
            Native.GetWindowRect(hwnd, out r);
            using (var bmp = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    var dc = g.GetHdc();
                    PrintWindow(hwnd, dc, 2);
                    g.ReleaseHdc(dc);
                }
                using (var cut = bmp.Clone(new System.Drawing.Rectangle(0, 0, r.Width, Math.Min(r.Height, (int)(r.Height * height / (win.Height / Zoom)))), System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                    cut.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        internal static void Start()
        {
            Settings.FirstRun = false;
            if (Directory.Exists(Settings.Folder)) Directory.Delete(Settings.Folder, true);
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllLines(Path.Combine(Settings.Folder, "sample.txt"), new[] { "sample" });
            Settings.DockModules = "clock,music,system,battery,weather";
            Theme.Init();
            var ui = Dispatcher.CurrentDispatcher;
            App.Sys = new SystemMonitor(ui);
            var t = (Timer)typeof(SystemMonitor).GetField("timer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(App.Sys);
            t.Change(Timeout.Infinite, Timeout.Infinite);
            App.Procs = new ProcessMonitor(ui);
            App.Audio = new AudioService(ui);
            App.Media = new MediaService(ui);
            App.Clips = new ClipboardService();
            App.Timer = new TimerService();
            App.Window = new NotchWindow();
        }

        static void Sample()
        {
            var s = App.Sys;
            var r = new Random(4);
            double c = 0.3, g = 0.2, d = 0.1, n = 1e6;
            for (int i = 0; i < History.Size; i++)
            {
                c = Math.Max(0.08, Math.Min(0.8, c + (r.NextDouble() - 0.49) * 0.16));
                g = Math.Max(0.02, Math.Min(0.6, g + (r.NextDouble() - 0.5) * 0.12));
                d = Math.Max(0, Math.Min(0.7, d + (r.NextDouble() - 0.52) * 0.2));
                n = Math.Max(1e5, Math.Min(9e6, n + (r.NextDouble() - 0.5) * 2.5e6));
                s.Cpu.Push(c); s.Gpu.Push(g); s.Disk.Push(d); s.Network.Push(n);
                s.Memory.Push(0.52 + Math.Sin(i / 14.0) * 0.03);
            }
            s.CpuPct = 0.34; s.MemPct = 0.52; s.NetDown = n * 0.9; s.NetUp = n * 0.1;
            s.MemTotal = 16UL << 30; s.MemUsed = (ulong)(8.3 * (1 << 30));
            s.HasBattery = true; s.BatteryPct = 82; s.Plugged = s.Charging = true;

            App.Media.Active = App.Media.CanSeek = true;
            App.Media.Title = "Northern Lights";
            App.Media.Artist = "Sample Artist";
            App.Media.Duration = TimeSpan.FromSeconds(214);
            typeof(MediaService).GetField("position", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(App.Media, TimeSpan.FromSeconds(83));
            App.Media.Art = Art();
            App.Media.Tint = Theme.Rgb(0x4FD6C8);

            var sys = Environment.GetFolderPath(Environment.SpecialFolder.System) + "\\";
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            Add("Paint", sys + "mspaint.exe", 0.182, 1240, 3.1e6, 1);
            Add("File Explorer", win + "explorer.exe", 0.064, 486, 24e6, 4);
            Add("Notepad", sys + "notepad.exe", 0.031, 92, 0, 3);
            Add("Windows PowerShell", sys + "WindowsPowerShell\\v1.0\\powershell.exe", 0.019, 214, 8e5, 2);
            Add("Vecto Notch", Program.ExePath, 0.004, 58, 0, 1);
            Add("Resource Monitor", sys + "perfmon.exe", 0.003, 41, 0, 1);
            Add("Character Map", sys + "charmap.exe", 0.001, 12, 0, 1);
            Add("Registry Editor", win + "regedit.exe", 0, 9, 0, 1);
            Add("Calculator", sys + "calc.exe", 0, 34, 0, 1);
            Add("Remote Desktop", sys + "mstsc.exe", 0, 28, 0, 1);
            App.Procs.ProcessCount = 187;
            App.Procs.ThreadCount = 2214;
            var tasks = App.Window.PageAt(NotchWindow.TasksTab);
            var bf = BindingFlags.Instance | BindingFlags.NonPublic;
            ((ProcessList)tasks.GetType().GetField("list", bf).GetValue(tasks)).Rebuild();
            tasks.GetType().GetMethod("Summarise", bf).Invoke(tasks, null);

            App.Clips.AddText("Meeting moved to Thursday, same room");
            App.Clips.AddText("https://github.com");
            App.Clips.AddText("#4FD69C");
            App.Clips.AddText("npm run build");
            App.Timer.Set(TimeSpan.FromMinutes(25));
            Day();
        }

        static void Day()
        {
            Settings.City = "Lisbon"; Settings.Country = "PT"; Settings.Lat = 38.72; Settings.Lon = -9.14; Prayer.Zone = 0;
            Weather.Temp = 21; Weather.Feels = 20; Weather.Wind = 14; Weather.Humidity = 58; Weather.Code = 2; Weather.Night = false; Weather.Known = true;
            var t = DateTime.Today.AddHours(DateTime.Now.Hour + 1);
            double[] temp = { 22, 23, 22, 20, 19, 18, 17, 16 };
            int[] code = { 1, 2, 3, 61, 80, 3, 1, 0 };
            for (int i = 0; i < 8; i++) Weather.Hours.Add(new Forecast { Time = t.AddHours(i), High = temp[i], Code = code[i], Night = i > 5 });
            int[] day = { 2, 61, 95, 3, 0 };
            double[] hi = { 23, 19, 18, 21, 25 }, lo = { 15, 13, 12, 13, 16 };
            for (int i = 0; i < 5; i++) Weather.Days.Add(new Forecast { Time = DateTime.Today.AddDays(i), High = hi[i], Low = lo[i], Code = day[i] });
            Water.Add(1250);
            Todos.Add("Prepare the slides");
            Todos.Toggle(Todos.Items[0]);
            Todos.Add("Buy a birthday card");
            Todos.Add("Call the garage");
            File.WriteAllText(Path.Combine(Settings.Folder, "notes.txt"), "Ideas for the weekend\n- fix the bike\n- try the new pasta recipe\n- print photos for the hallway");
            Settings.Lyrics = true;
            Lyrics.Read("[01:08.00]Green light over a sleeping town\n[01:15.00]We drove until the road ran out\n[01:22.00]And counted colours in the cold\n[01:29.00]Nobody said a thing at all\n[01:36.00]The sky was talking on its own");
        }

        static void Add(string name, string path, double cpu, double mb, double disk, int count)
        {
            var g = new ProcGroup { Key = path, Name = name, Path = path, Cpu = cpu, Memory = (long)(mb * 1048576), DiskRate = disk, Icon = Icons.FromExe(path, 32) };
            for (int i = 0; i < count; i++) g.Members.Add(new ProcId());
            App.Procs.Groups.Add(g);
        }

        static ImageSource Art()
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Theme.Rgb(0x0B2A4A), Theme.Rgb(0x35D0B5), 70), null, new Rect(0, 0, 160, 160));
                dc.DrawEllipse(Theme.Solid(Theme.Alpha(Theme.Rgb(0xF4F5F7), 0.9)), null, new Point(112, 48), 16, 16);
                dc.DrawGeometry(Theme.Solid(Theme.Rgb(0x081B30)), null, Geometry.Parse("M0,160 L0,118 L46,78 L84,116 L112,92 L160,130 L160,160 Z"));
            }
            var b = new RenderTargetBitmap(160, 160, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            b.Freeze();
            return b;
        }
    }
}
