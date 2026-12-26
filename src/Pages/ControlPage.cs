using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace VectoNotch
{
    internal sealed class ControlPage : NotchPage
    {
        readonly StateTile wifi, bt;
        readonly RoundTile awake, dark, mic, mute;
        readonly SliderBar volume = new SliderBar("vol3"), bright = new SliderBar("sun");
        readonly TextBlock volText = Ui.Text("", 12, Theme.Dim, true), brightText = Ui.Text("", 12, Theme.Dim, true);
        readonly Button speaker;
        readonly Border art = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(11) };
        readonly Glyph note = Ui.Icon("music", 18, Theme.Dim);
        readonly TextBlock title = Ui.Text("", 12.5, Theme.Text, true), artist = Ui.Text("", 11.5, Theme.Dim, false);
        readonly MusicControls music = new MusicControls(false);

        public ControlPage()
        {
            Body = 232;
            this.Cols(188, 10, -1, 10, 188);

            var a = new Grid();
            a.Rows(-1, 10, -1, 10, 58);
            a.Children.Add((wifi = new StateTile("wifi", "Wi-Fi", () => Radio(false, true))).At(0, 0));
            a.Children.Add((bt = new StateTile("bluetooth", "Bluetooth", () => Radio(true, true))).At(2, 0));
            a.Children.Add(Trio(mic = new RoundTile("mic", "Mute microphone", () => Mic(true)), mute = new RoundTile("vol0", "Mute sound", () => App.Audio.ToggleMute()),
                awake = new RoundTile("cup", "Stay awake", delegate { Tools.KeepAwake = !Tools.KeepAwake; States(); App.Window.Say(Tools.KeepAwake ? "Screen stays on" : "Normal sleep"); })).At(4, 0));
            Children.Add(a.At(0, 0));

            var b = new Grid();
            b.Rows(-1, 10, -1);
            b.Children.Add(Slider("Display", bright, brightText, null).At(0, 0));
            speaker = new Button { Style = (Style)Theme.Res["Ghost"], Height = 24, Padding = new Thickness(0), ToolTip = "Play through the next speaker or headphones" };
            speaker.Click += delegate { AudioService.NextOutput(n => { if (n != null) App.Window.Say("Playing on " + n); Outputs(); }); };
            b.Children.Add(Slider("Sound", volume, volText, speaker).At(2, 0));
            Children.Add(b.At(0, 2));

            var c = new Grid();
            c.Rows(-1, 10, 58);
            var m = new Grid();
            m.Rows(-1, 6, 50);
            var top = new Grid();
            top.Cols(0, 11, -1);
            art.Child = note;
            top.Children.Add(art.At(0, 0));
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(title);
            names.Children.Add(artist);
            top.Children.Add(names.At(0, 2));
            m.Children.Add(top.At(0, 0));
            m.Children.Add(music.At(2, 0));
            var card = Ui.Card(m, 12);
            card.CornerRadius = new CornerRadius(22);
            c.Children.Add(card.At(0, 0));
            c.Children.Add(Trio(dark = new RoundTile("moon", "Dark mode", delegate { Tools.IsDark = !Tools.IsDark; States(); }), new RoundTile("shot", "Capture the screen", Tools.Screenshot), new RoundTile("lock", "Lock", LockView.FromButton)).At(2, 0));
            Children.Add(c.At(0, 4));

            volume.Changed += v => App.Audio.SetVolume(v);
            bright.Changed += delegate(double v) { brightText.Text = Math.Round(v * 100) + "%"; DeviceService.SetBrightness(v); };
            App.Audio.Changed += delegate { if (IsVisible) States(); };
            App.Media.Changed += delegate { if (IsVisible) Music(); };
        }

        static Grid Trio(params UIElement[] t)
        {
            var g = new Grid();
            g.Cols(-1, 58, -1, 58, -1, 58, -1);
            for (int i = 0; i < 3; i++) g.Children.Add(t[i].At(0, i * 2 + 1));
            g.ColumnDefinitions[0].Width = g.ColumnDefinitions[6].Width = new GridLength(0);
            return g;
        }

        static Border Slider(string name, SliderBar bar, TextBlock value, Button extra)
        {
            AutomationProperties.SetName(bar, name);
            var g = new Grid { VerticalAlignment = VerticalAlignment.Center };
            g.Rows(24, 8, 34);
            g.Children.Add(Ui.Text(name, 13, Theme.Text, true));
            if (extra != null) { extra.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(extra.With(50, 0, 40, 0)); }
            value.HorizontalAlignment = HorizontalAlignment.Right;
            g.Children.Add(value);
            g.Children.Add(bar.At(2, 0));
            var c = Ui.Card(g, 16);
            c.CornerRadius = new CornerRadius(22);
            return c;
        }

        public override void Refresh() { music.Progress(); }

        public override async void Shown()
        {
            States();
            Music();
            Outputs();
            Radio(false, false);
            Radio(true, false);
            Mic(false);
            var b = await DeviceService.GetBrightness();
            bright.Interactive = b.HasValue;
            bright.Value = b ?? 0;
            brightText.Text = b.HasValue ? Math.Round(b.Value * 100) + "%" : "Not available";
        }

        void Outputs()
        {
            AudioService.Outputs((name, count) =>
            {
                speaker.Visibility = name == null ? Visibility.Hidden : Visibility.Visible;
                speaker.IsHitTestVisible = count > 1;
                var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 6, 0) };
                p.Children.Add(Ui.Text(name ?? "", 12, Theme.Dim, false));
                if (count > 1) p.Children.Add(Ui.Icon("right", 8, Theme.Dim).With(4, 1, 0, 0));
                speaker.Content = p;
                AutomationProperties.SetName(speaker, "Output: " + name);
            });
        }

        async void Radio(bool bluetooth, bool toggle)
        {
            var tile = bluetooth ? bt : wifi;
            var on = await DeviceService.Radio(bluetooth, toggle);
            tile.IsEnabled = on.HasValue;
            tile.Set(on == true, on.HasValue ? on.Value ? "On" : "Off" : "Not found");
        }

        async void Mic(bool toggle)
        {
            var m = await AudioService.MicState(toggle);
            mic.IsEnabled = m.HasValue;
            mic.On = m == true;
            if (toggle && m.HasValue) App.Window.Say(m.Value ? "Microphone muted" : "Microphone on");
        }

        void Music()
        {
            var m = App.Media;
            title.Text = m.Active ? m.Title : "Nothing playing";
            artist.Text = m.Active ? m.Artist : "Music shows up here";
            art.Background = m.Art == null ? (Brush)Theme.Track : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill };
            note.Visibility = m.Art == null ? Visibility.Visible : Visibility.Collapsed;
            music.Update();
        }

        void States()
        {
            var a = App.Audio;
            volume.Value = a.Volume;
            volume.Icon = a.Muted || a.Volume < 0.005 ? "vol0" : a.Volume < 0.5 ? "vol1" : "vol3";
            volText.Text = Math.Round(a.Volume * 100) + "%";
            mute.On = a.Muted;
            awake.On = Tools.KeepAwake;
            dark.On = Tools.IsDark;
        }
    }

    /// <summary>Capsule with a round icon that fills with the accent colour while on.</summary>
    internal sealed class StateTile : Button
    {
        readonly Border dot = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21) };
        readonly Glyph icon;
        readonly TextBlock state = Ui.Text("", 11.5, Theme.Dim, false);
        internal static readonly Brush OnAccent = Theme.Solid(0xFF0B0C0E);

        public StateTile(string glyph, string label, Action click)
        {
            Style = (Style)Theme.Res["Round"];
            Padding = new Thickness(13, 0, 13, 0);
            dot.Child = icon = Ui.Icon(glyph, 18, Theme.Text);
            dot.Background = Theme.Track;
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.Text(label, 13, Theme.Text, true));
            t.Children.Add(state);
            var g = new Grid();
            g.Cols(0, 12, -1);
            g.Children.Add(dot.At(0, 0));
            g.Children.Add(t.At(0, 2));
            Content = g;
            AutomationProperties.SetName(this, label);
            Click += delegate { click(); };
        }

        public void Set(bool on, string text)
        {
            dot.Background = on ? Theme.Accent : (Brush)Theme.Track;
            icon.Foreground = on ? OnAccent : Theme.Text;
            state.Text = text;
        }
    }

    /// <summary>Round button. The whole disc lights up while its feature is on.</summary>
    internal sealed class RoundTile : Button
    {
        readonly Glyph icon;
        readonly Border fill = new Border { Background = Theme.Accent, Opacity = 0 };

        public RoundTile(string glyph, string label, Action click)
        {
            Style = (Style)Theme.Res["Round"];
            Width = Height = 58;
            fill.Width = fill.Height = 56;
            fill.CornerRadius = new CornerRadius(28);
            icon = Ui.Icon(glyph, 18, Theme.Text);
            var g = new Grid();
            g.Children.Add(fill);
            g.Children.Add(icon);
            Content = g;
            ToolTip = label;
            AutomationProperties.SetName(this, label);
            Click += delegate { click(); };
        }

        public bool On { set { fill.Opacity = value ? 1 : 0; icon.Foreground = value ? StateTile.OnAccent : Theme.Text; } }
    }
}
