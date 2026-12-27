using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace VectoNotch
{
    internal enum PanelKind { Wifi, Bluetooth, Sound }

    /// <summary>Second level of the control center: networks, Bluetooth devices or speakers, each with its name.</summary>
    internal sealed class DevicePanel : Grid
    {
        readonly TextBlock title = Ui.Text("", 15, Theme.Text, true), status = Ui.Text("", 12, Theme.Dim, false);
        readonly UniformGrid list = new UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 0, -8) };
        readonly SmoothScroll scroll = new SmoothScroll { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly StackPanel empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        readonly TextBlock emptyTitle = Ui.Text("", 13.5, Theme.Text, true), emptyText = Ui.Text("", 12, Theme.Dim, false);
        readonly Button emptyGo, again, more;
        readonly ToggleButton power;
        readonly PasswordBar ask;
        readonly DispatcherTimer poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

        PanelKind kind;
        string shown = "", busy, busyText;      // what the list was built from; the entry something is being done with
        bool loading, live, switching;
        int visit;                              // answers that arrive after the panel was left are thrown away
        Action redraw;
        public event Action Back, Resized;
        public const double Low = 232, High = 320;
        /// <summary>As tall as the list needs, within limits. Longer lists scroll.</summary>
        public double Wanted = Low;

        public DevicePanel()
        {
            this.Rows(34, 10, 0, -1);
            var head = new Grid();
            head.Cols(0, 8, 0, 10, -1, 0, 0, 10, 0);
            head.Children.Add(Ui.IconButton("left", 14, 32, "Back", delegate { if (Back != null) Back(); }).At(0, 0));
            head.Children.Add(title.At(0, 2));
            head.Children.Add(status.With(0, 2, 0, 0).At(0, 4));
            again = Ui.IconButton("refresh", 14, 32, "Search again", Search);
            more = Ui.IconButton("gear", 14, 32, "Open Windows settings", Windows);
            power = Make.Switch("On or off", false, delegate { Power(); });
            head.Children.Add(again.At(0, 5));
            head.Children.Add(more.At(0, 6));
            head.Children.Add(power.At(0, 8));
            Children.Add(head.At(0, 0));

            ask = new PasswordBar(Join, HideAsk) { Visibility = Visibility.Collapsed };
            Children.Add(ask.With(0, 0, 0, 10).At(2, 0));

            scroll.Content = list;
            Children.Add(scroll.At(3, 0));

            emptyTitle.HorizontalAlignment = emptyText.HorizontalAlignment = HorizontalAlignment.Center;
            emptyGo = Ui.TextButton("Open Windows settings", false, Windows);
            emptyGo.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(emptyTitle);
            empty.Children.Add(emptyText.With(0, 4, 0, 12));
            empty.Children.Add(emptyGo);
            Children.Add(empty.At(3, 0));
            poll.Tick += delegate { Load(); };
        }

        // ---- coming and going ----------------------------------------------------------------

        public void Open(PanelKind k)
        {
            Prepare(k);
            live = true;
            Load();
            poll.Start();
            if (k == PanelKind.Wifi) Search();
        }

        /// <summary>Clears the panel for another kind of list, without asking Windows for anything yet.</summary>
        internal void Prepare(PanelKind k)
        {
            Leave();
            kind = k;
            busy = null;
            shown = "";
            redraw = null;
            title.Text = k == PanelKind.Wifi ? "Wi-Fi" : k == PanelKind.Bluetooth ? "Bluetooth" : "Sound output";
            status.Text = "";
            list.Children.Clear();
            scroll.ScrollToTop();
            empty.Visibility = Visibility.Collapsed;
            again.Visibility = k == PanelKind.Wifi ? Visibility.Visible : Visibility.Collapsed;
            power.Visibility = k == PanelKind.Sound ? Visibility.Collapsed : Visibility.Visible;
            power.IsChecked = true;
            AutomationProperties.SetName(power, title.Text);
        }

        public void Leave()
        {
            live = loading = switching = false;
            visit++;
            poll.Stop();
            HideAsk();
        }

        void Size()
        {
            for (int i = 0; i < list.Children.Count; i++) ((FrameworkElement)list.Children[i]).Margin = new Thickness(i % 2 * 4, 0, 4 - i % 2 * 4, 8);
            double top = 44 + (ask.Visibility == Visibility.Visible ? 52 : 0), rows = (list.Children.Count + 1) / 2 * 60 - 8;
            double h = Math.Max(Low, Math.Min(High, top + rows));
            scroll.Padding = new Thickness(0, 0, top + rows > h ? 6 : 0, 0);           // room for the scroll bar only when there is one
            if (h == Wanted) return;
            Wanted = Height = h;
            if (Resized != null) Resized();
        }

        async void Load()
        {
            if (loading || switching || !live) return;
            loading = true;
            int mine = visit;
            if (kind == PanelKind.Wifi)
            {
                var on = await DeviceService.Radio(false, false);
                var nets = new List<WifiNet>();
                var state = on == false ? WifiState.Off : await WifiService.List(nets);
                if (mine == visit) { loading = false; if (!switching) Show(state, nets); }
            }
            else if (kind == PanelKind.Bluetooth)
            {
                var on = await DeviceService.Radio(true, false);
                var devices = on == true ? await BluetoothService.List() : null;
                if (mine == visit) { loading = false; if (!switching) Show(on, devices); }
            }
            else
            {
                var outs = await AudioService.OutputList();
                if (mine == visit) { loading = false; Show(outs); }
            }
        }

        async void Search()
        {
            int mine = visit;
            again.IsEnabled = false;
            await WifiService.Scan();
            again.IsEnabled = true;
            if (mine == visit) Load();
        }

        async void Power()
        {
            int mine = visit;
            switching = true;
            power.IsEnabled = false;
            HideAsk();
            var on = await DeviceService.Radio(kind == PanelKind.Bluetooth, true);
            power.IsEnabled = true;
            if (mine != visit) return;
            switching = false;
            power.IsChecked = on == true;
            Load();
            if (on == true && kind == PanelKind.Wifi) Search();
        }

        void Windows()
        {
            var page = kind == PanelKind.Wifi ? "network-wifi" : kind == PanelKind.Bluetooth ? "bluetooth" : "sound";
            if (kind == PanelKind.Wifi && blocked) page = "privacy-location";
            App.Window.CloseNow();
            try { Process.Start("ms-settings:" + page); } catch (Exception ex) { Log.Write(ex); }
        }

        // ---- lists -----------------------------------------------------------------------------

        bool blocked;

        internal void Show(WifiState state, List<WifiNet> nets)
        {
            blocked = state == WifiState.Blocked;
            power.IsChecked = state != WifiState.Off && state != WifiState.None;
            power.IsEnabled = state != WifiState.None;
            again.IsEnabled = state == WifiState.Ok;
            redraw = () => Show(state, nets);
            var now = nets.Find(n => n.Connected);
            status.Text = state != WifiState.Ok ? "" : now != null ? "Connected to " + now.Name : "Not connected";
            if (state == WifiState.Off) { Nothing("Wi-Fi is off", "Turn it on with the switch above.", false); return; }
            if (state == WifiState.None) { Nothing("No Wi-Fi adapter", "This PC has none, or its driver is missing.", false); return; }
            if (state == WifiState.Blocked) { Nothing("Windows hides the networks", "Turn on location in the Windows settings. Windows asks for it, Vecto does not use it.", true); return; }
            if (state != WifiState.Ok) { Nothing("Windows did not answer", "Try again in a moment.", true); return; }
            if (nets.Count == 0) { Nothing("Looking for networks...", "This takes a few seconds.", false); return; }

            var key = new StringBuilder("w" + busy + busyText);
            foreach (var n in nets) key.Append('|').Append(n.Name).Append(n.Connected).Append(n.Saved).Append(Bars(n.Signal));
            if (!Changed(key.ToString())) return;
            foreach (var one in nets)
            {
                var n = one;
                bool wait = busy == n.Name;
                var sub = wait ? busyText : n.Connected ? "Connected" : n.Saved ? "Saved" : !n.Secure ? "Open, no password" : n.Special ? "Sign in through Windows" : "Password needed";
                var r = new DeviceRow(Bars(n.Signal), n.Name, sub, n.Connected, wait, delegate { Pick(n); });
                if (n.Connected && !wait) r.Action("Disconnect", () => Cut(n));
                else if (n.Secure && !n.Saved) r.Mark("lock");
                list.Children.Add(r);
            }
            Size();
        }

        static string Bars(int signal) { return signal >= 66 ? "wifi" : signal >= 33 ? "wifi2" : "wifi1"; }

        internal void Show(bool? on, List<BtDevice> devices)
        {
            power.IsChecked = on == true;
            power.IsEnabled = on.HasValue;
            redraw = () => Show(on, devices);
            status.Text = "";
            if (on == null) { Nothing("No Bluetooth adapter", "This PC has none, or its driver is missing.", false); return; }
            if (on == false) { Nothing("Bluetooth is off", "Turn it on with the switch above.", false); return; }
            if (devices == null) { Nothing("Windows did not answer", "Try again in a moment.", true); return; }
            int count = devices.FindAll(d => d.Connected).Count;
            status.Text = count == 0 ? "Nothing connected" : count == 1 ? "1 device connected" : count + " devices connected";
            if (devices.Count == 0) { Nothing("No paired devices", "Pair headphones, a phone or a mouse in the Windows settings first.", true); return; }

            var key = new StringBuilder("b" + busy + busyText);
            foreach (var d in devices) key.Append('|').Append(d.Address).Append(d.Name).Append(d.Connected).Append(d.Battery);
            if (!Changed(key.ToString())) return;
            foreach (var one in devices)
            {
                var d = one;
                bool wait = busy == d.Id;
                // An old battery level says nothing about a device that is not here.
                var sub = wait ? busyText : d.Connected ? d.Battery >= 0 ? "Connected, " + d.Battery + "% battery" : "Connected" : d.Kind;
                var r = new DeviceRow(d.Glyph, d.Name, sub, d.Connected, wait, delegate { if (!d.Connected) Link(d, true); });
                if (d.Connected && !wait && (d.Glyph == "headphones" || d.Glyph == "speaker")) r.Action("Disconnect", () => Link(d, false));
                list.Children.Add(r);
            }
            list.Children.Add(new DeviceRow("plus", "Add a device", "Opens the Windows settings", false, false, Windows));
            Size();
        }

        internal void Show(List<AudioService.Output> outs)
        {
            redraw = () => Show(outs);
            status.Text = "Choose where sound plays";
            if (outs.Count == 0) { Nothing("No speakers", "Windows found nothing that can play sound.", true); return; }
            var key = new StringBuilder("s");
            foreach (var o in outs) key.Append('|').Append(o.Id).Append(o.Name).Append(o.Now);
            if (!Changed(key.ToString())) return;
            foreach (var one in outs)
            {
                var o = one;
                var r = new DeviceRow(o.Bluetooth ? "headphones" : "speaker", o.Name, o.Now ? "Playing here" : o.Bluetooth ? "Bluetooth" : "Ready", o.Now, false, delegate { Play(o); });
                if (o.Now) r.Mark("check");
                list.Children.Add(r);
            }
            Size();
        }

        /// <summary>Rows are only replaced when something is different, so nothing flickers under the pointer.</summary>
        bool Changed(string key)
        {
            empty.Visibility = Visibility.Collapsed;
            if (key == shown) return false;
            shown = key;
            list.Children.Clear();
            return true;
        }

        void Nothing(string head, string text, bool go)
        {
            shown = "";
            list.Children.Clear();
            emptyTitle.Text = head;
            emptyText.Text = text;
            emptyGo.Visibility = go ? Visibility.Visible : Visibility.Collapsed;
            empty.Visibility = Visibility.Visible;
            Size();
        }

        void Busy(string id, string text) { busy = id; busyText = text; if (redraw != null) redraw(); }

        // ---- actions -----------------------------------------------------------------------------

        void Pick(WifiNet n)
        {
            if (busy != null || n.Connected) return;
            if (n.Special && !n.Saved) { Windows(); return; }
            if (n.Secure && !n.Saved) { Ask(n, null); return; }
            Join(n, null);
        }

        void Ask(WifiNet n, string problem) { ask.For(n, problem); ask.Visibility = Visibility.Visible; Size(); ask.Type(); }

        void HideAsk()
        {
            if (ask.Visibility != Visibility.Visible) return;
            ask.Clear();
            ask.Visibility = Visibility.Collapsed;
            Size();
            App.Window.EndTyping();
        }

        async void Join(WifiNet n, string password)
        {
            if (busy != null) return;
            int mine = visit;
            HideAsk();
            Busy(n.Name, "Connecting...");
            bool ok = await WifiService.Join(n, password);
            App.Window.Say(ok ? "Connected to " + n.Name : "Could not connect to " + n.Name);
            if (mine != visit) return;
            Busy(null, null);
            Load();
            if (!ok && n.Secure && !n.Special) Ask(n, password == null ? "Could not connect. Try the password again" : "That did not work. Check the password");
        }

        async void Cut(WifiNet n)
        {
            if (busy != null) return;
            int mine = visit;
            Busy(n.Name, "Disconnecting...");
            await WifiService.Leave();
            if (mine != visit) return;
            Busy(null, null);
            Load();
        }

        async void Link(BtDevice d, bool on)
        {
            if (busy != null) return;
            int mine = visit;
            Busy(d.Id, on ? "Connecting..." : "Disconnecting...");
            var ok = await BluetoothService.Link(d, on);
            if (ok == null) App.Window.Say("Switch on " + d.Name + ", it connects by itself", 4);
            else if (ok == false) App.Window.Say(on ? "Could not reach " + d.Name + ". Is it switched on?" : "Could not disconnect " + d.Name, 4);
            if (mine != visit) return;
            Busy(null, null);
            Load();
        }

        async void Play(AudioService.Output o)
        {
            if (o.Now) return;
            int mine = visit;
            bool ok = await AudioService.Use(o.Id);
            App.Window.Say(ok ? "Playing on " + o.Name : "Windows did not switch");
            if (mine == visit) Load();
        }
    }

    /// <summary>One network, device or speaker: round icon, name, and a line that tells how it is doing.</summary>
    internal sealed class DeviceRow : Button
    {
        readonly Grid g = new Grid();

        public DeviceRow(string glyph, string name, string sub, bool on, bool waiting, Action click)
        {
            Style = (Style)Theme.Res["Row"];
            Height = 52;
            Padding = new Thickness(9, 0, 9, 0);
            g.Cols(34, 11, -1, 0);
            g.Children.Add(new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = on ? Theme.Accent : (Brush)Theme.Track, Child = Ui.Icon(glyph, 15, on ? StateTile.OnAccent : Theme.Text) }.At(0, 0));
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.Text(name, 13, Theme.Text, true));
            t.Children.Add(Ui.Text(sub, 11.5, Theme.Dim, false));
            g.Children.Add(t.At(0, 2));
            Content = g;
            if (name.Length > 22) ToolTip = name;
            if (waiting) g.Opacity = 0.6;
            AutomationProperties.SetName(this, name);
            AutomationProperties.SetHelpText(this, sub);
            Click += (s, e) => { if (e.OriginalSource == this) click(); };
        }

        public void Mark(string glyph) { g.Children.Add(Ui.Icon(glyph, 12, Theme.Dim).With(8, 0, 4, 0).At(0, 3)); }

        public void Action(string text, Action click)
        {
            var b = Ui.TextButton(text, false, click);
            b.Height = 26;
            b.Padding = new Thickness(10, 0, 10, 0);
            b.FontSize = 11.5;
            g.Children.Add(b.With(8, 0, 0, 0).At(0, 3));
        }
    }

    /// <summary>Asks for the password of one network. It is handed to Windows and forgotten here.</summary>
    internal sealed class PasswordBar : Border
    {
        readonly PasswordBox hidden = new PasswordBox { MaxLength = 64 };
        readonly TextBox plain = new TextBox { MaxLength = 64, Visibility = Visibility.Collapsed };
        readonly TextBlock hint = Ui.Text("", 12.5, Theme.Dim, false);
        readonly Button eye, go;
        readonly Action<WifiNet, string> join;
        WifiNet net;

        public PasswordBar(Action<WifiNet, string> join, Action cancel)
        {
            this.join = join;
            Height = 42;
            Background = Theme.Card;
            BorderBrush = Theme.Accent;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(12);
            Cursor = Cursors.IBeam;
            var g = new Grid();
            g.Cols(38, -1, 0, 6, 0, 2, 0, 5);
            g.Children.Add(Ui.Icon("lock", 13, Theme.Dim).At(0, 0));
            hint.IsHitTestVisible = false;
            g.Children.Add(hint.With(2, 0, 0, 0).At(0, 1));
            hidden.VerticalContentAlignment = plain.VerticalContentAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(hidden, "Password");
            AutomationProperties.SetName(plain, "Password");
            g.Children.Add(hidden.At(0, 1));
            g.Children.Add(plain.At(0, 1));
            eye = Ui.IconButton("eye", 14, 30, "Show the password", Reveal);
            g.Children.Add(eye.At(0, 2));
            go = Ui.TextButton("Connect", true, Go);
            g.Children.Add(go.At(0, 4));
            g.Children.Add(Ui.IconButton("x", 10, 30, "Cancel", cancel).At(0, 6));
            Child = g;
            hidden.PasswordChanged += delegate { Check(); };
            plain.TextChanged += delegate { Check(); };
            KeyDown += (s, e) => { if (e.Key == Key.Enter && go.IsEnabled) { e.Handled = true; Go(); } };
            hidden.PreviewMouseLeftButtonDown += delegate { Type(); };
            plain.PreviewMouseLeftButtonDown += delegate { Type(); };
        }

        bool Shown { get { return plain.Visibility == Visibility.Visible; } }
        internal string Password { get { return Shown ? plain.Text : hidden.Password; } set { if (Shown) plain.Text = value; else hidden.Password = value; } }

        public void For(WifiNet n, string problem)
        {
            Clear();
            net = n;
            hint.Text = (problem ?? "Password") + " for " + n.Name;
            Check();
        }

        public void Type() { App.Window.BeginTyping(Shown ? (IInputElement)plain : hidden); }

        public void Clear() { hidden.Clear(); plain.Clear(); Hide(true); }

        void Hide(bool on)
        {
            plain.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            hidden.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            eye.ToolTip = on ? "Show the password" : "Hide the password";
            ((Glyph)eye.Content).Foreground = on ? (Brush)Theme.Dim : Theme.Accent;
        }

        void Reveal()
        {
            var p = Password;
            bool was = Shown;
            if (was) plain.Clear(); else hidden.Clear();
            Hide(was);
            Password = p;
            Type();
            if (!was) plain.CaretIndex = p.Length;
        }

        void Check()
        {
            int n = Password.Length;
            hint.Visibility = n == 0 ? Visibility.Visible : Visibility.Hidden;
            go.IsEnabled = n >= 8;                  // Wi-Fi passwords are never shorter
        }

        void Go() { join(net, Password); }
    }
}
