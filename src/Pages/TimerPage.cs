using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VectoNotch
{
    internal sealed class TimerPage : NotchPage
    {
        readonly TextBlock left = Ui.Text("", 40, Theme.Text, true), watch = Ui.Text("", 40, Theme.Text, true);
        readonly Button go, watchGo;
        readonly SliderBar bar = new SliderBar { Interactive = false, Cursor = null, Fill = Theme.Solid(Theme.Disk) };

        public TimerPage()
        {
            Body = 184;
            this.Cols(-1.55, 10, -1);

            var t = new Grid();
            t.Rows(0, -1, 0);
            var head = new Grid();
            head.Children.Add(Ui.Text("Timer", 12, Theme.Dim, true));
            var presets = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var m in new[] { 5, 10, 15, 25, 45, 60 })
            {
                int n = m;
                var b = Ui.TextButton(m + "m", false, () => App.Timer.Set(TimeSpan.FromMinutes(n)));
                b.Height = 26;
                b.Padding = new Thickness(9, 0, 9, 0);
                presets.Children.Add(b.With(4, 0, 0, 0));
            }
            head.Children.Add(presets);
            t.Children.Add(head.At(0, 0));

            var mid = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            left.MinWidth = 150;
            left.TextAlignment = TextAlignment.Center;
            mid.Children.Add(Ui.IconButton("minus", 13, 34, "One minute less", () => App.Timer.Set(App.Timer.Length - TimeSpan.FromMinutes(1))));
            mid.Children.Add(left);
            mid.Children.Add(Ui.IconButton("plus", 13, 34, "One minute more", () => App.Timer.Set(App.Timer.Length + TimeSpan.FromMinutes(1))));
            t.Children.Add(mid.At(1, 0));

            var foot = new Grid();
            foot.Cols(-1, 14, 0, 8, 0);
            foot.Children.Add(bar.At(0, 0));
            foot.Children.Add(Ui.TextButton("Reset", false, () => App.Timer.Reset()).At(0, 2));
            go = Ui.TextButton("Start", true, () => App.Timer.Toggle());
            go.MinWidth = 74;
            foot.Children.Add(go.At(0, 4));
            t.Children.Add(foot.At(2, 0));
            Children.Add(Ui.Card(t, 14).At(0, 0));

            var s = new Grid();
            s.Rows(26, -1, 0);
            s.Children.Add(Ui.Text("Stopwatch", 12, Theme.Dim, true).At(0, 0));
            watch.HorizontalAlignment = HorizontalAlignment.Center;
            s.Children.Add(watch.At(1, 0));
            var sf = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            sf.Children.Add(Ui.TextButton("Reset", false, () => App.Timer.ResetWatch()).With(0, 0, 8, 0));
            watchGo = Ui.TextButton("Start", true, () => App.Timer.ToggleWatch());
            watchGo.MinWidth = 74;
            sf.Children.Add(watchGo);
            s.Children.Add(sf.At(2, 0));
            Children.Add(Ui.Card(s, 14).At(0, 2));

            App.Timer.Tick += delegate { if (IsVisible) Draw(); };
            Draw();
        }

        public override void Shown() { Draw(); }

        void Draw()
        {
            var t = App.Timer;
            left.Text = Ui.Time(t.Running ? t.Left + TimeSpan.FromSeconds(0.999) : t.Left);
            bar.Value = t.Part;
            go.Content = t.Running ? "Pause" : t.Left < t.Length ? "Resume" : "Start";
            watch.Text = Ui.Time(t.Watch);
            watchGo.Content = t.WatchRunning ? "Pause" : t.Watch > TimeSpan.Zero ? "Resume" : "Start";
        }
    }
}
