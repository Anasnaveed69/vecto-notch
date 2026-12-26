using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace VectoNotch
{
    internal sealed class PerformancePage : NotchPage
    {
        static readonly string[] Names = { "CPU", "Memory", "GPU", "Disk", "Net" };
        static readonly Color[] Colors = { Theme.Cpu, Theme.Mem, Theme.Gpu, Theme.Disk, Theme.Net };
        readonly TextBlock[] values = new TextBlock[5];
        readonly Graph[] sparks = new Graph[5];
        readonly Border[] frames = new Border[5];
        readonly Graph big = new Graph(true, true);
        readonly TextBlock value = Ui.Text("", 30, Theme.Text, true), title = Ui.Text("", 12, Theme.Dim, false);
        readonly TextBlock scale = Ui.Text("", 10.5, Theme.Faint, false);
        readonly TextBlock[] keys = new TextBlock[3], vals = new TextBlock[3];
        static int selected;

        public PerformancePage()
        {
            Body = 292;
            this.Rows(82, 10, -1);
            var tiles = new Grid();
            tiles.Cols(-1, 8, -1, 8, -1, 8, -1, 8, -1);
            for (int i = 0; i < 5; i++)
            {
                int n = i;
                var g = new Grid();
                g.Rows(0, -1);
                var head = new Grid { Margin = new Thickness(10, 7, 10, 2) };
                head.Children.Add(Ui.Text(Names[i], 11.5, Theme.Dim, false));
                values[i] = Ui.Text("", 12.5, Theme.Text, true);
                values[i].HorizontalAlignment = HorizontalAlignment.Right;
                head.Children.Add(values[i]);
                sparks[i] = new Graph(false, false) { Margin = new Thickness(0, 2, 0, 0) };
                g.Children.Add(head.At(0, 0));
                g.Children.Add(sparks[i].At(1, 0));
                var b = new Button { Style = (Style)Theme.Res["Row"], Padding = new Thickness(0), Content = g, VerticalContentAlignment = VerticalAlignment.Stretch };
                g.Height = 78;
                AutomationProperties.SetName(b, Names[i]);
                b.Click += delegate { selected = n; Frame(); Draw(false); };
                var cell = new Grid();
                cell.Children.Add(b);
                frames[i] = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), IsHitTestVisible = false };
                cell.Children.Add(frames[i]);
                tiles.Children.Add(cell.At(0, i * 2));
            }
            Children.Add(tiles.At(0, 0));

            var low = new Grid();
            low.Cols(-1, 16, 176);
            // The labels have a line of their own, so a curve at 100% never runs through them.
            var plot = new Grid();
            plot.Rows(24, -1);
            plot.Children.Add(big.At(1, 0));
            scale.HorizontalAlignment = HorizontalAlignment.Right;
            scale.VerticalAlignment = VerticalAlignment.Center;
            scale.Margin = new Thickness(0, 0, 10, 0);
            plot.Children.Add(scale);
            var span = Ui.Text("60 seconds", 10.5, Theme.Faint, false);
            span.VerticalAlignment = VerticalAlignment.Center;
            span.Margin = new Thickness(10, 0, 0, 0);
            plot.Children.Add(span);
            low.Children.Add(Ui.Card(plot, 0).At(0, 0));

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(value);
            info.Children.Add(title.With(0, 0, 0, 10));
            for (int i = 0; i < 3; i++)
            {
                var r = new Grid { Margin = new Thickness(0, 5, 0, 5) };
                r.Cols(0, -1);
                keys[i] = Ui.Text("", 12, Theme.Dim, false);
                vals[i] = Ui.Text("", 12, Theme.Text, true);
                vals[i].HorizontalAlignment = HorizontalAlignment.Right;
                r.Children.Add(keys[i].At(0, 0));
                r.Children.Add(vals[i].With(10, 0, 0, 0).At(0, 1));
                info.Children.Add(r);
            }
            low.Children.Add(info.At(0, 2));
            Children.Add(low.At(2, 0));
            Frame();
            SizeChanged += delegate { Draw(false); };
        }

        public void Select(Metric m) { selected = (int)m; Frame(); Draw(false); }

        void Frame()
        {
            for (int i = 0; i < 5; i++) frames[i].BorderBrush = i == selected ? Theme.Solid(Theme.Alpha(Colors[i], 0.85)) : Brushes.Transparent;
        }

        public override void Shown() { Frame(); App.Sys.WantGpu(); }
        public override void Refresh() { Draw(true); }

        static string Rate(double b) { return Ui.Bytes(b) + "/s"; }

        void Draw(bool slide)
        {
            var s = App.Sys;
            var hist = new[] { s.Cpu, s.Memory, s.Gpu, s.Disk, s.Network };
            double netMax = Math.Max(128 * 1024, s.Network.Max * 1.15);
            for (int i = 0; i < 5; i++)
            {
                values[i].Text = i < 4 ? Math.Round(hist[i].Last * 100) + "%" : Rate(s.NetDown + s.NetUp);
                sparks[i].Set(hist[i], i < 4 ? 1 : netMax, Colors[i], false);
            }
            if (!s.GpuReady && s.Gpu.Count == 0) values[2].Text = "...";
            big.Set(hist[selected], selected < 4 ? 1 : netMax, Colors[selected], slide);
            scale.Text = selected < 4 ? "100%" : Rate(netMax);
            value.Text = values[selected].Text;
            switch (selected)
            {
                case 0:
                    var up = TimeSpan.FromMilliseconds(Native.GetTickCount64());
                    Info(s.CpuName, "Logical cores", Environment.ProcessorCount.ToString(), "Uptime",
                        up.TotalDays >= 1 ? (int)up.TotalDays + "d " + up.Hours + "h" : up.Hours + "h " + up.Minutes + "m", "", "");
                    break;
                case 1:
                    Info("of " + Ui.Bytes(s.MemTotal), "In use", Ui.Bytes(s.MemUsed), "Available", Ui.Bytes(s.MemTotal - s.MemUsed), "", "");
                    break;
                case 2: Info("Busiest engine", "", "", "", "", "", ""); break;
                case 3: Info("Active time", "Read", Rate(s.DiskRead), "Write", Rate(s.DiskWrite), "", ""); break;
                default: Info("Total traffic", "Download", Rate(s.NetDown), "Upload", Rate(s.NetUp), "", ""); break;
            }
        }

        void Info(string t, params string[] kv)
        {
            title.Text = t;
            for (int i = 0; i < 3; i++) { keys[i].Text = kv[i * 2]; vals[i].Text = kv[i * 2 + 1]; }
        }
    }
}
