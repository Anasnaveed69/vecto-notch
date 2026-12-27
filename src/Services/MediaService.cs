using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace VectoNotch
{
    /// <summary>
    /// Whatever is playing in Spotify, browsers, Movies and TV and so on, via the system media controls.
    /// Purely event driven: nothing is polled.
    /// </summary>
    internal sealed class MediaService
    {
        readonly Dispatcher ui;
        GlobalSystemMediaTransportControlsSessionManager manager;
        GlobalSystemMediaTransportControlsSession session;
        TimeSpan position;
        DateTimeOffset stamp;
        double rate = 1;
        int loadId;

        public string Title = "", Artist = "";
        public ImageSource Art;
        public Color Tint = Theme.Accents[0];
        public bool Active, Playing, CanSeek;
        public TimeSpan Duration;
        public event Action Changed;

        public MediaService(Dispatcher ui) { this.ui = ui; }

        /// <summary>The media API needs Windows 10 1809. On older builds the rest of the app keeps working.</summary>
        public async void Start()
        {
            for (int n = 1; ; n++)
            {
                try { await Connect(); return; }
                catch (Exception ex) { if (n == 6) { Log.Write(ex); return; } }
                await Task.Delay(5000);             // the service behind it may still be starting
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        async Task Connect()
        {
            manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().Wait();
            manager.SessionsChanged += delegate { Post(Pick); };
            manager.CurrentSessionChanged += delegate { Post(Pick); };
            Pick();
        }

        void Post(Action a) { ui.BeginInvoke(a); }

        void Pick()
        {
            try
            {
                GlobalSystemMediaTransportControlsSession best = null;
                foreach (var s in manager.GetSessions())
                {
                    var i = s.GetPlaybackInfo();
                    if (i != null && i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) { best = s; break; }
                }
                Use(best ?? manager.GetCurrentSession());
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        void Use(GlobalSystemMediaTransportControlsSession s)
        {
            if (session != null)
            {
                session.MediaPropertiesChanged -= OnMedia;
                session.PlaybackInfoChanged -= OnPlayback;
                session.TimelinePropertiesChanged -= OnTimeline;
            }
            session = s;
            if (s == null)
            {
                Active = Playing = false;
                Title = Artist = "";
                Art = null;
                Raise();
                return;
            }
            s.MediaPropertiesChanged += OnMedia;
            s.PlaybackInfoChanged += OnPlayback;
            s.TimelinePropertiesChanged += OnTimeline;
            ReadTimeline();
            ReadPlayback();
            LoadMedia();
        }

        void OnMedia(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { Post(LoadMedia); }
        void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) { Post(delegate { ReadTimeline(); Raise(); }); }
        void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e)
        {
            Post(delegate
            {
                bool was = Playing;
                ReadPlayback();
                ReadTimeline();
                if (was && !Playing) Pick();     // something else may still be playing
                Raise();
            });
        }

        void ReadPlayback()
        {
            try
            {
                var i = session == null ? null : session.GetPlaybackInfo();
                Playing = i != null && i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                CanSeek = i != null && i.Controls.IsPlaybackPositionEnabled;
                rate = i != null && i.PlaybackRate.HasValue && i.PlaybackRate.Value > 0 ? i.PlaybackRate.Value : 1;
            }
            catch { Playing = false; }
        }

        void ReadTimeline()
        {
            try
            {
                if (session == null) return;
                var t = session.GetTimelineProperties();
                Duration = t.EndTime - t.StartTime;
                position = t.Position - t.StartTime;
                stamp = t.LastUpdatedTime;
            }
            catch { Duration = TimeSpan.Zero; }
        }

        public TimeSpan Position
        {
            get
            {
                var p = position;
                if (Playing && stamp.Year > 2000) p += TimeSpan.FromSeconds((DateTimeOffset.Now - stamp).TotalSeconds * rate);
                return p < TimeSpan.Zero ? TimeSpan.Zero : p > Duration ? Duration : p;
            }
        }

        async void LoadMedia()
        {
            int id = ++loadId;
            var s = session;
            if (s == null) return;
            try
            {
                var p = await s.TryGetMediaPropertiesAsync().Wait();
                if (id != loadId || p == null) return;
                string title = p.Title ?? "", artist = string.IsNullOrEmpty(p.Artist) ? p.AlbumArtist ?? "" : p.Artist;
                BitmapSource art = null;
                if (p.Thumbnail != null)
                {
                    try
                    {
                        using (var w = await p.Thumbnail.OpenReadAsync().Wait())
                        using (var r = new DataReader(w.GetInputStreamAt(0)))
                        {
                            var bytes = new byte[await r.LoadAsync((uint)w.Size).Wait()];
                            r.ReadBytes(bytes);
                            art = await Task.Run(delegate { return Decode(new MemoryStream(bytes)); });
                        }
                    }
                    catch { }
                }
                if (id != loadId) return;
                Title = title;
                Artist = artist;
                Active = title.Length > 0;
                Art = art;
                Tint = art == null ? Theme.Accent.Color : Vivid(art);
                Raise();
            }
            catch (Exception ex) { Log.Write(ex); }
        }

        static BitmapSource Decode(MemoryStream m)
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = 160;
            b.StreamSource = m;
            b.EndInit();
            b.Freeze();
            return b;
        }

        /// <summary>Average colour weighted by saturation, then lifted so it reads on black.</summary>
        static Color Vivid(BitmapSource src)
        {
            var c = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = c.PixelWidth, h = c.PixelHeight;
            var px = new byte[w * h * 4];
            c.CopyPixels(px, w * 4, 0);
            double r = 0, g = 0, b = 0, sum = 0;
            for (int i = 0; i < px.Length; i += 4 * 7)
            {
                double mx = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])), mn = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
                double k = 1 + (mx - mn) * (mx - mn) / 40;
                b += px[i] * k; g += px[i + 1] * k; r += px[i + 2] * k; sum += k;
            }
            r /= sum; g /= sum; b /= sum;
            double top = Math.Max(r, Math.Max(g, b)), lift = top < 1 ? 1 : 225 / top;
            Func<double, byte> f = v => (byte)Math.Min(255, v * lift);
            return top < 8 ? Theme.Accent.Color : Color.FromRgb(f(r), f(g), f(b));
        }

        void Raise() { if (Changed != null) Changed(); }

        public void PlayPause() { Do(delegate(GlobalSystemMediaTransportControlsSession s) { var _ = s.TryTogglePlayPauseAsync(); }); }
        public void Next() { Do(delegate(GlobalSystemMediaTransportControlsSession s) { var _ = s.TrySkipNextAsync(); }); }
        public void Previous() { Do(delegate(GlobalSystemMediaTransportControlsSession s) { var _ = s.TrySkipPreviousAsync(); }); }

        public void Seek(double part)
        {
            var t = TimeSpan.FromSeconds(Duration.TotalSeconds * part);
            position = t;
            stamp = DateTimeOffset.Now;
            Do(delegate(GlobalSystemMediaTransportControlsSession s) { var _ = s.TryChangePlaybackPositionAsync(t.Ticks); });
        }

        void Do(Action<GlobalSystemMediaTransportControlsSession> a)
        {
            try { if (session != null) a(session); }
            catch (Exception ex) { Log.Write(ex); }
        }
    }
}
