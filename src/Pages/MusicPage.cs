using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>Record player with lyrics that follow the song.</summary>
    internal sealed class MusicPage : NotchPage
    {
        readonly Vinyl vinyl = new Vinyl(204);
        readonly TextBlock title = Ui.Text("", 17, Theme.Text, true), artist = Ui.Text("", 12.5, Theme.Dim, false);
        readonly LyricsView lyrics = new LyricsView(14);
        readonly StackPanel note = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock info = Ui.Text("", 12.5, Theme.Dim, false);
        readonly Button enable;
        readonly MusicControls controls = new MusicControls(true);
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };

        public MusicPage()
        {
            Body = 236;
            this.Cols(216, 20, -1);
            Children.Add(vinyl.At(0, 0));
            var r = new Grid();
            r.Rows(46, 6, -1, 6, 54);
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(title);
            names.Children.Add(artist);
            r.Children.Add(names.At(0, 0));
            r.Children.Add(lyrics.At(2, 0));
            info.TextWrapping = TextWrapping.Wrap;
            info.TextTrimming = TextTrimming.None;
            note.Children.Add(info);
            enable = Ui.TextButton("Show lyrics", false, delegate { Settings.Lyrics = true; Settings.Save(); Lyrics.Follow(); Update(); });
            enable.HorizontalAlignment = HorizontalAlignment.Left;
            note.Children.Add(enable.With(0, 10, 0, 0));
            r.Children.Add(note.At(2, 0));
            r.Children.Add(controls.At(4, 0));
            Children.Add(r.At(0, 2));
            tick.Tick += delegate { controls.Progress(); if (Lyrics.Lines.Count > 0) lyrics.Follow(); };
            App.Media.Changed += delegate { if (IsVisible) Update(); };
            Lyrics.Changed += delegate { lyrics.Reset(); if (IsVisible) Update(); };
        }

        public override void Shown() { Update(); tick.Start(); }
        public override void Hidden() { tick.Stop(); }

        void Update()
        {
            var m = App.Media;
            title.Text = m.Active ? m.Title : "Nothing playing";
            artist.Text = m.Active ? m.Artist : "Play something in any app and it shows up here";
            vinyl.Update();
            controls.Update();
            bool have = Lyrics.Lines.Count > 0;
            lyrics.Visibility = have ? Visibility.Visible : Visibility.Hidden;
            note.Visibility = have || !m.Active ? Visibility.Hidden : Visibility.Visible;
            enable.Visibility = Settings.Lyrics ? Visibility.Collapsed : Visibility.Visible;
            info.Text = !Settings.Lyrics ? "Lyrics come from lrclib.net. The song title and artist are sent there to find them."
                : Lyrics.Loading ? "Looking for lyrics..." : "No timed lyrics for this one";
            if (have) lyrics.Follow();
        }
    }

    /// <summary>Seek bar and buttons, shared by the music page, control center, dock and widget.</summary>
    internal sealed class MusicControls : Grid
    {
        readonly SliderBar seek = new SliderBar();
        readonly Button prev, play, next;
        readonly TextBlock pos = Ui.Text("", 10.5, Theme.Faint, false), dur = Ui.Text("", 10.5, Theme.Faint, false);

        public MusicControls(bool times)
        {
            VerticalAlignment = VerticalAlignment.Center;
            this.Rows(14, 0);
            Children.Add(seek.At(0, 0));
            prev = Ui.IconButton("prev", 13, 30, "Previous", () => App.Media.Previous());
            play = Ui.IconButton("play", 17, 34, "Play or pause", () => App.Media.PlayPause());
            next = Ui.IconButton("next", 13, 30, "Next", () => App.Media.Next());
            ((Glyph)play.Content).Foreground = Theme.Text;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(prev);
            row.Children.Add(play.With(8, 0, 8, 0));
            row.Children.Add(next);
            Children.Add(row.At(1, 0));
            if (times)
            {
                pos.VerticalAlignment = dur.VerticalAlignment = VerticalAlignment.Top;
                dur.HorizontalAlignment = HorizontalAlignment.Right;
                Children.Add(pos.At(1, 0));
                Children.Add(dur.At(1, 0));
            }
            seek.Committed += v => App.Media.Seek(v);
            seek.Changed += v => pos.Text = Ui.Time(TimeSpan.FromSeconds(App.Media.Duration.TotalSeconds * v));
        }

        public void Update()
        {
            var m = App.Media;
            ((Glyph)play.Content).Text = m.Playing ? "pause" : "play";
            prev.IsEnabled = play.IsEnabled = next.IsEnabled = m.Active;
            seek.Fill = m.Art == null ? (Brush)Theme.Accent : Theme.Solid(m.Tint);
            seek.Interactive = m.Active && m.CanSeek;
            seek.Cursor = seek.Interactive ? Cursors.Hand : null;
            seek.InvalidateVisual();
            Progress();
        }

        public void Progress()
        {
            var m = App.Media;
            if (seek.Dragging) return;
            bool known = m.Active && m.Duration > TimeSpan.Zero;
            seek.Value = known ? m.Position.TotalSeconds / m.Duration.TotalSeconds : 0;
            var p = known ? Ui.Time(m.Position) : "";
            if (pos.Text != p) pos.Text = p;
            dur.Text = known ? Ui.Time(m.Duration) : "";
        }
    }
}
