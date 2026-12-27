using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace VectoNotch
{
    internal sealed class SettingsPageView : NotchPage
    {
        readonly StackPanel list = new StackPanel();
        readonly StackPanel swatches = new StackPanel { Orientation = Orientation.Horizontal };

        readonly System.Windows.Controls.Primitives.ToggleButton start;

        /// <summary>Asks Windows only when somebody looks, because it takes a moment.</summary>
        public override async void Shown() { start.IsChecked = await System.Threading.Tasks.Task.Run(() => Startup.On); }

        public SettingsPageView()
        {
            Body = 368;
            this.Rows(44, 6, -1);

            var head = new Grid();
            head.Cols(0, 12, -1, 0);
            head.Children.Add(new Mark(28).At(0, 0));
            var n = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            n.Children.Add(Ui.Text("Vecto Notch", 14, Theme.Text, true));
            n.Children.Add(Ui.Text("Version " + Program.Version + ". Free and open source.", 11.5, Theme.Dim, false));
            head.Children.Add(n.At(0, 2));
            Children.Add(head.At(0, 0));

            Section("On and off");
            start = Make.Switch("Start with Windows", true, v => Startup.On = v);
            Row("Start with Windows", "Opens as soon as you sign in", start);
            Switch("Glass lock view", "Comes before the Windows sign-in. Off: Lock goes straight to Windows.", Settings.LockLook, v => Settings.LockLook = v, true);
            Row("Quit for now", "It comes back at the next sign-in when it starts with Windows", Ui.TextButton("Quit", false, () => App.Window.RequestQuit()));
            Row("Turn off completely", "The Windows taskbar and lock screen return, and it stays off until you open it", OffButton());
            Section("Desktop widgets");
            list.Children.Add(Chips(Widgets.Ids, Widgets.Label, Widgets.Glyphs, Widgets.Has, Widgets.Toggle, h => Widgets.Changed += h));
            Section("General");
            Choice("Open the notch by", new[] { "Hover", "Click" }, Settings.OpenOnHover ? 0 : 1, v => Settings.OpenOnHover = v == 0);
            Switch("Tuck away over windows", "Shrinks to a thin line so browser tabs stay free. Touch the line to open.", Settings.Tuck, v => Settings.Tuck = v, true);
            Choice("Look", new[] { "Glass", "Black" }, Settings.Glass ? 0 : 1, v => Settings.Glass = v == 0);
            Section("Lock screen");
            Choice("Show it when the PC is idle", new[] { "Never", "5 min", "15 min" }, Settings.LockAfter == 5 ? 1 : Settings.LockAfter == 15 ? 2 : 0, v => Settings.LockAfter = v == 1 ? 5 : v == 2 ? 15 : 0);
            Switch("Cards on the Windows lock screen", "Month and prayer times, drawn into your own picture", Settings.LockArt, LockArt.Turn, true);
            Section("Dock");
            Switch("Dock", "Pinned and running programs at the bottom of the screen", Settings.Dock, v => Settings.Dock = v, true);
            Switch("Hide the Windows taskbar", "While the dock is on. It comes back when you quit or turn this off.", Settings.HideTaskbar, v => Settings.HideTaskbar = v, true);
            Switch("Rounded app icons", "Every program on the same smooth plate, like on a Mac", Settings.MacIcons, v => Settings.MacIcons = v, true);
            Switch("Magnify dock icons", null, Settings.DockMagnify, v => Settings.DockMagnify = v, true);
            Switch("Window previews", "Point at a running program to see its windows", Settings.DockPreviews, v => Settings.DockPreviews = v, true);
            list.Children.Add(Chips(DockModules.Ids, DockModules.Label, DockModules.Glyphs, DockModules.Has, DockModules.Toggle, h => Settings.Changed += h));
            Section("Weather and day");
            var city = Ui.TextButton(Settings.City.Length > 0 ? Settings.City : "Choose", false, delegate { App.Window.ShowPage(NotchWindow.WeatherTab); });
            Weather.Changed += delegate { city.Content = Settings.City.Length > 0 ? Settings.City : "Choose"; };
            Row("City", "For the forecast and prayer times", city);
            Choice("Temperature", new[] { "\u00B0C", "\u00B0F" }, Settings.Fahrenheit ? 1 : 0, v => { Settings.Fahrenheit = v == 1; Weather.Raise(); });
            Switch("Prayer reminder", "A line in the notch when the time comes", Settings.PrayerAlert, v => { Settings.PrayerAlert = v; Prayer.Plan(); }, true);
            Choice("Asr", new[] { "Standard", "Hanafi" }, Settings.HanafiAsr ? 1 : 0, v => { Settings.HanafiAsr = v == 1; Prayer.Plan(); Weather.Raise(); });
            Choice("Water goal", new[] { "1.5 L", "2 L", "2.5 L", "3 L" }, Math.Max(0, Math.Min(3, (Settings.WaterGoal - 1500) / 500)), v => Settings.WaterGoal = 1500 + v * 500);
            Section("Notch");
            Switch("Lyrics", "Sends the song title and artist to lrclib.net", Settings.Lyrics, v => { Settings.Lyrics = v; Lyrics.Follow(); }, true);
            Switch("Bot eyes", "They follow the mouse, smile when you come near and show how the PC feels", Settings.Eyes, v => Settings.Eyes = v, true);
            Choice("When closed, show", new[] { "Clock + CPU", "Clock", "Nothing" }, Settings.IdleContent, v => Settings.IdleContent = v);
            Row("Accent color", null, swatches);
            BuildSwatches();
            Switch("24-hour clock", null, Settings.Clock24, v => Settings.Clock24 = v, true);
            Switch("Volume display", "Shows the level in the notch when it changes", Settings.ShowVolumeHud, v => Settings.ShowVolumeHud = v, true);
            Switch("Headphones", "Shows their name and battery when they connect", Settings.ShowDevices, v => Settings.ShowDevices = v, true);
            Switch("Scroll to change volume", "Use the mouse wheel over the closed notch", Settings.ScrollVolume, v => Settings.ScrollVolume = v, true);
            Switch("Music visualizer", "Bars that follow the sound", Settings.Visualizer, v => Settings.Visualizer = v, true);
            Switch("Clipboard history", "Kept in memory only, private items are skipped", Settings.ClipboardHistory, v => { Settings.ClipboardHistory = v; if (!v) { App.Clips.Items.Clear(); App.Clips.Clear(); } }, true);
            Switch("Hide in full screen", "Gets out of the way of games and videos", Settings.HideInFullscreen, v => Settings.HideInFullscreen = v, true);

            var mons = NotchWindow.Monitors(null);
            if (mons.Count > 1)
            {
                var names = new string[mons.Count];
                for (int i = 0; i < names.Length; i++) names[i] = i == 0 ? "Main" : (i + 1).ToString();
                Choice("Display", names, Math.Min(Settings.Monitor, mons.Count - 1), v => Settings.Monitor = v);
            }
            Row("Keyboard shortcut", "Opens and closes the notch from anywhere", Ui.Text("Ctrl + Alt + Space", 12, Theme.Dim, true));

            var sc = new SmoothScroll { Content = list, Padding = new Thickness(0, 0, 14, 0) };
            Children.Add(sc.At(2, 0));
        }

        /// <summary>Asks once more, because this also ends the start with Windows.</summary>
        static Button OffButton()
        {
            Button b = null;
            var calm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            b = Ui.TextButton("Turn off", false, delegate
            {
                if (calm.IsEnabled) { calm.Stop(); App.Window.TurnOff(); return; }
                b.Content = "Click again";
                b.Foreground = Theme.Danger;
                calm.Start();
            });
            calm.Tick += delegate { calm.Stop(); b.Content = "Turn off"; b.Foreground = Theme.Text; };
            return b;
        }

        void Section(string name) { list.Children.Add(Ui.Text(name, 11.5, Theme.Accent, true).With(0, list.Children.Count == 0 ? 2 : 18, 0, 6)); }

        /// <summary>A group of small buttons, lit when on.</summary>
        static WrapPanel Chips(string[] ids, Func<string, string> label, string[] glyphs, Func<string, bool> has, Action<string> toggle, Action<Action> changed)
        {
            var p = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            Action paint = null;
            for (int i = 0; i < ids.Length; i++)
            {
                var id = ids[i];
                var icon = Ui.Icon(glyphs[i], 13, Theme.Text);
                var text = Ui.Text(label(id), 12, Theme.Text, true);
                var c = new StackPanel { Orientation = Orientation.Horizontal };
                c.Children.Add(icon);
                c.Children.Add(text.With(8, 0, 0, 0));
                var b = new Button { Style = (Style)Theme.Res["Soft"], Height = 32, Padding = new Thickness(11, 0, 13, 0), Margin = new Thickness(0, 0, 7, 7), Content = c };
                AutomationProperties.SetName(b, label(id));
                b.Click += delegate { toggle(id); };
                p.Children.Add(b);
                paint += delegate
                {
                    bool on = has(id);
                    b.Background = on ? Theme.Accent : Theme.Solid(0x1EFFFFFF);
                    icon.Foreground = text.Foreground = on ? StateTile.OnAccent : Theme.Text;
                };
            }
            paint();
            changed(paint);
            return p;
        }

        void Row(string title, string note, FrameworkElement control)
        {
            var g = new Grid { MinHeight = 46 };
            g.Cols(-1, 12, 0);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.Text(title, 13, Theme.Text, false));
            if (note != null) t.Children.Add(Ui.Text(note, 11.5, Theme.Faint, false));
            g.Children.Add(t.At(0, 0));
            control.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(control.At(0, 2));
            list.Children.Add(new Border { BorderBrush = Theme.Solid(0x12FFFFFF), BorderThickness = new Thickness(0, 0, 0, 1), Child = g });
        }

        void Switch(string title, string note, bool on, Action<bool> set, bool save)
        {
            Row(title, note, Make.Switch(title, on, delegate(bool v) { set(v); if (save) Settings.Save(); }));
        }

        void Choice(string title, string[] items, int now, Action<int> set)
        {
            double cell = 62;
            foreach (var i in items) cell = Math.Max(cell, 22 + i.Length * 6.6);
            var s = new Segmented(items, null, false, cell, 30);
            s.Select(now, false);
            s.Changed += delegate(int i) { set(i); Settings.Save(); };
            Row(title, null, s);
        }

        void BuildSwatches()
        {
            string[] names = { "Blue", "Green", "Amber", "Coral", "Violet", "White" };
            swatches.Children.Clear();
            for (int i = 0; i < Theme.Accents.Length; i++)
            {
                int n = i;
                var g = new Grid();
                if (i == Settings.Accent) g.Children.Add(new Ellipse { Width = 24, Height = 24, Stroke = Theme.Text, StrokeThickness = 1.5 });
                g.Children.Add(new Ellipse { Width = 16, Height = 16, Fill = Theme.Solid(Theme.Accents[i]) });
                var b = new Button { Style = (Style)Theme.Res["Ghost"], Width = 30, Height = 30, Content = g, ToolTip = names[i] };
                AutomationProperties.SetName(b, names[i] + " accent");
                b.Click += delegate { Settings.Accent = n; Settings.Save(); BuildSwatches(); };
                swatches.Children.Add(b);
            }
        }
    }
}
