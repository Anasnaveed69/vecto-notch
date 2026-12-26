using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lock = Windows.System.UserProfile.LockScreen;

namespace VectoNotch
{
    /// <summary>
    /// Puts the month and today's prayer times on the lock screen. Windows allows no live content there from
    /// a desktop program, so this makes a new copy of the user's own picture whenever something on it changes.
    /// The original is remembered and put back when the option is turned off and when the program quits.
    /// </summary>
    internal static class LockArt
    {
        static readonly DispatcherTimer minute = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        static string shown;
        static bool busy, hooked;

        public static void Start()
        {
            if (!hooked) { hooked = true; minute.Tick += delegate { Check(); }; Weather.Changed += delegate { if (Settings.LockArt) Check(); }; }
            if (!Settings.LockArt) return;
            minute.Start();
            Check();
        }

        public static void Turn(bool on)
        {
            Settings.LockArt = on;
            if (on) { shown = null; Start(); }
            else { minute.Stop(); Restore(); }
        }

        static async void Check()
        {
            if (busy) return;
            busy = true;
            try
            {
                int next = -1;
                string name;
                DateTime at;
                if (Prayer.Ready) Prayer.Next(out name, out at, out next);
                var key = DateTime.Today.ToString("yyyyMMdd") + next + Settings.City + Settings.Clock24;
                if (key == shown) return;
                var now = Lock.OriginalImageFile;
                var path = now != null && now.IsFile ? now.LocalPath : null;
                if (path != null && !path.StartsWith(Settings.Folder, StringComparison.OrdinalIgnoreCase)) { Settings.LockOriginal = path; Settings.Save(); }
                var s = NotchWindow.Monitors(null)[0].rcMonitor;
                int w = s.Width, h = s.Height;
                var photo = await Task.Run(() => Photo(Settings.LockOriginal, w, h));
                if (photo == null || !Settings.LockArt) return;
                var soft = await Task.Run(() => Soften(photo));
                var done = Compose(photo, soft);
                // Windows keeps the old picture when the file name stays the same.
                var file = Path.Combine(Settings.Folder, "lock" + DateTime.Now.Ticks % 100000000 + ".jpg");
                await Task.Run(delegate
                {
                    foreach (var old in Directory.GetFiles(Settings.Folder, "lock*.jpg")) try { File.Delete(old); } catch (IOException) { }
                    var e = new JpegBitmapEncoder { QualityLevel = 95 };
                    e.Frames.Add(BitmapFrame.Create(done));
                    using (var f = File.Create(file)) e.Save(f);
                });
                if (!Settings.LockArt) return;
                await Set(file);
                shown = key;
            }
            catch (Exception ex) { Log.Write(ex); }
            finally { busy = false; }
        }

        static async Task Set(string path) { await Lock.SetImageFileAsync(await Windows.Storage.StorageFile.GetFileFromPathAsync(path).Wait()).Wait(); }

        /// <summary>Puts the user's own picture back. Waits a moment for Windows, because the program may be closing.</summary>
        public static void Restore()
        {
            var path = Settings.LockOriginal;
            try { var now = Lock.OriginalImageFile; if (path.Length == 0 || now == null || !now.IsFile || !now.LocalPath.StartsWith(Settings.Folder, StringComparison.OrdinalIgnoreCase)) return; }
            catch (Exception ex) { Log.Write(ex); return; }
            if (!File.Exists(path)) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Screen\img100.jpg");
            shown = null;
            try { Task.Run(() => Set(path)).Wait(2500); }
            catch (Exception ex) { Log.Write(ex); }
        }

        /// <summary>The original, cut to the shape of the screen like Windows does.</summary>
        internal static BitmapSource Photo(string path, int w, int h)
        {
            if (!File.Exists(path)) return null;
            int fw, fh;
            using (var t = File.OpenRead(path)) { var head = BitmapFrame.Create(t, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None); fw = head.PixelWidth; fh = head.PixelHeight; }
            // Photos can have 50 million pixels. Reading them at the size of the screen keeps memory small.
            var b = new BitmapImage();
            using (var s = File.OpenRead(path))
            {
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                if (fw * (double)h > fh * (double)w) b.DecodePixelHeight = h; else b.DecodePixelWidth = w;
                b.StreamSource = s;
                b.EndInit();
            }
            b.Freeze();
            int cw = Math.Min(w, b.PixelWidth), ch = Math.Min(h, b.PixelHeight);
            BitmapSource cut = new CroppedBitmap(b, new Int32Rect((b.PixelWidth - cw) / 2, (b.PixelHeight - ch) / 2, cw, ch));
            if (cw != w || ch != h) return AppIcon.Resize(cut, w, h);
            cut = new CachedBitmap(new FormatConvertedBitmap(cut, PixelFormats.Bgr32, null, 0), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            cut.Freeze();
            return cut;
        }

        internal static BitmapSource Soften(BitmapSource photo)
        {
            int w = 320, h = Math.Max(1, 320 * photo.PixelHeight / photo.PixelWidth);
            var px = new byte[w * h * 4];
            AppIcon.Resize(photo, w, h).CopyPixels(px, w * 4, 0);
            GlassLayer.Blur(px, w, h);
            GlassLayer.Blur(px, w, h);
            var r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
            r.Freeze();
            return r;
        }

        internal static BitmapSource Compose(BitmapSource photo, BitmapSource soft)
        {
            int w = photo.PixelWidth, h = photo.PixelHeight;
            double k = h / 1080.0 * 1.5, right = w - 64 * k / 1.5, top = h - (118 * k / 1.5) - Widget.Cell * k;
            var all = new Canvas { Width = w, Height = h, Background = new ImageBrush(photo) };
            TextOptions.SetTextFormattingMode(all, TextFormattingMode.Ideal);
            // The clock that Windows draws at the lower left stays readable on bright pictures.
            all.Children.Add(new System.Windows.Shapes.Rectangle { Width = w, Height = h, Fill = Paint.Fade(90, 0x18000000, 0x00000000, 0x18000000, 0x7A000000) });
            foreach (var id in Prayer.Ready ? new[] { "prayer", "month" } : new[] { "month" })
            {
                var win = new WidgetWindow(id, 0, 0);
                double cw = (id == "prayer" ? Widget.Cell * 2 + Widget.Gap : Widget.Cell) * k, ch = Widget.Cell * k;
                right -= cw;
                var g = win.Still(soft, new Rect(right / w, top / h, cw / w, ch / h));
                g.LayoutTransform = new ScaleTransform(k, k);
                Canvas.SetLeft(g, right);
                Canvas.SetTop(g, top);
                all.Children.Add(g);
                right -= Widget.Gap * k;
            }
            all.Measure(new Size(w, h));
            all.Arrange(new Rect(0, 0, w, h));
            all.UpdateLayout();
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            r.Render(all);
            r.Freeze();
            return r;
        }
    }
}
