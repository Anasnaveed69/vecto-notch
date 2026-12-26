using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VectoNotch
{
    internal enum ClipKind { Text, Link, Color, Image }

    internal sealed class ClipItem
    {
        public ClipKind Kind;
        public string Text;
        public byte[] Png;
        public BitmapSource Thumb;
        public string Info;
        public DateTime When = DateTime.Now;
        public bool Pinned;
    }

    /// <summary>
    /// Clipboard history. Kept in memory only and never written to disk. Items that password
    /// managers mark as private are skipped.
    /// </summary>
    internal sealed class ClipboardService
    {
        const int MaxItems = 40, MaxImages = 10, MaxText = 200000;
        public readonly List<ClipItem> Items = new List<ClipItem>();
        public event Action Changed;
        int tries;
        DispatcherTimer retry;

        public void OnClipboardUpdate()
        {
            if (!Settings.ClipboardHistory) return;
            tries = 0;
            if (retry == null)
            {
                retry = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                retry.Tick += delegate { retry.Stop(); Read(); };
            }
            retry.Stop();
            retry.Start();      // short delay: the program that copied often still holds the clipboard
        }

        async void Read()
        {
            try
            {
                var d = Clipboard.GetDataObject();
                if (d == null || IsPrivate(d)) return;
                if (d.GetDataPresent(DataFormats.UnicodeText))
                {
                    var t = d.GetData(DataFormats.UnicodeText) as string;
                    if (!string.IsNullOrWhiteSpace(t) && t.Length <= MaxText) AddText(t);
                }
                else if (d.GetDataPresent(DataFormats.Bitmap))
                {
                    var img = Clipboard.GetImage();
                    if (img == null) return;
                    var flat = new WriteableBitmap(new FormatConvertedBitmap(img, PixelFormats.Bgr32, null, 0));
                    flat.Freeze();
                    var item = await Task.Run(delegate { return FromImage(flat); });
                    Insert(item);
                }
            }
            catch (COMException) { if (++tries < 6) retry.Start(); }
            catch (Exception ex) { Log.Write(ex); }
        }

        static bool IsPrivate(IDataObject d)
        {
            if (d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || d.GetDataPresent("Clipboard Viewer Ignore")) return true;
            if (!d.GetDataPresent("CanIncludeInClipboardHistory")) return false;
            var s = d.GetData("CanIncludeInClipboardHistory") as MemoryStream;
            return s != null && s.Length >= 4 && s.ReadByte() == 0;
        }

        public void AddText(string t)
        {
            var old = Items.Find(i => i.Text == t);
            if (old != null)
            {
                Items.Remove(old);
                old.When = DateTime.Now;
                Insert(old);
                return;
            }
            var s = t.Trim();
            var item = new ClipItem { Text = t, Kind = ClipKind.Text };
            if (IsHex(s)) item.Kind = ClipKind.Color;
            else if (s.Length < 2000 && s.IndexOf(' ') < 0 && s.IndexOf('\n') < 0
                && (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                item.Kind = ClipKind.Link;
            Insert(item);
        }

        static bool IsHex(string s)
        {
            if (s.Length != 7 || s[0] != '#') return false;
            for (int i = 1; i < 7; i++) if (!Uri.IsHexDigit(s[i])) return false;
            return true;
        }

        static ClipItem FromImage(BitmapSource b)
        {
            var m = new MemoryStream();
            var e = new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(b));
            e.Save(m);
            double k = Math.Min(1, 160.0 / Math.Max(b.PixelWidth, b.PixelHeight));
            var th = new WriteableBitmap(new TransformedBitmap(b, new ScaleTransform(k, k)));
            th.Freeze();
            return new ClipItem { Kind = ClipKind.Image, Png = m.ToArray(), Thumb = th, Info = b.PixelWidth + " × " + b.PixelHeight };
        }

        void Insert(ClipItem i)
        {
            if (i.Kind == ClipKind.Image)
            {
                var same = Items.Find(o => o.Kind == ClipKind.Image && Same(o.Png, i.Png));
                if (same != null) { i.Pinned = same.Pinned; Items.Remove(same); }
            }
            Items.Insert(0, i);
            int images = 0;
            for (int n = 0; n < Items.Count; n++)
            {
                if (Items[n].Kind == ClipKind.Image) images++;
                bool over = n >= MaxItems || (Items[n].Kind == ClipKind.Image && images > MaxImages);
                if (over && !Items[n].Pinned) Items.RemoveAt(n--);
            }
            Raise();
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public bool Copy(ClipItem i)
        {
            try
            {
                if (i.Kind == ClipKind.Image)
                {
                    var b = new BitmapImage();
                    b.BeginInit();
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    b.StreamSource = new MemoryStream(i.Png);
                    b.EndInit();
                    Clipboard.SetImage(b);
                }
                else return CopyText(i.Text);
                return true;
            }
            catch { return false; }
        }

        public static bool CopyText(string t)
        {
            for (int n = 0; n < 4; n++)
            {
                try { Clipboard.SetDataObject(t, true); return true; }
                catch (COMException) { System.Threading.Thread.Sleep(15); }
            }
            return false;
        }

        public void Remove(ClipItem i) { Items.Remove(i); Raise(); }
        public void Clear() { Items.RemoveAll(i => !i.Pinned); Raise(); }
        void Raise() { if (Changed != null) Changed(); }
    }
}
