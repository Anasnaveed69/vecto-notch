using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace VectoNotch
{
    internal sealed class ClipboardPage : NotchPage
    {
        readonly StackPanel list = new StackPanel();
        readonly TextBlock count = Ui.Text("", 12, Theme.Dim, false);
        readonly StackPanel empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        readonly SmoothScroll scroll = new SmoothScroll();
        readonly Button clear;
        bool dirty = true;

        public ClipboardPage()
        {
            Body = 296;
            this.Rows(30, 8, -1);
            var top = new Grid();
            top.Cols(-1, 0);
            top.Children.Add(count.With(2, 0, 0, 0).At(0, 0));
            clear = Ui.TextButton("Clear", false, () => App.Clips.Clear());
            clear.ToolTip = "Pinned items stay";
            top.Children.Add(clear.At(0, 1));
            Children.Add(top.At(0, 0));
            scroll.Content = list;
            scroll.Padding = new Thickness(0, 0, 14, 0);
            Children.Add(scroll.At(2, 0));

            var t = Ui.Text("Nothing copied yet", 13.5, Theme.Text, true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var d = Ui.Text("Text, links, colors and images you copy show up here. They stay in memory only.", 12, Theme.Dim, false);
            d.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(Ui.Icon("clipboard", 26, Theme.Faint));
            empty.Children.Add(t.With(0, 12, 0, 3));
            empty.Children.Add(d);
            Children.Add(empty.At(2, 0));
            App.Clips.Changed += delegate { dirty = true; if (IsVisible) Build(); };
        }

        public override void Shown() { if (dirty) Build(); else Ages(); }

        void Build()
        {
            dirty = false;
            list.Children.Clear();
            var items = App.Clips.Items;
            foreach (var pass in new[] { true, false })
                foreach (var i in items) if (i.Pinned == pass) list.Children.Add(Row(i));
            empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            count.Text = items.Count == 0 ? "" : items.Count == 1 ? "1 item. Click it to copy it again." : items.Count + " items. Click one to copy it again.";
        }

        void Ages() { foreach (Button b in list.Children) ((TextBlock)b.Resources["age"]).Text = Age(((ClipItem)b.Tag).When); }

        static string Age(DateTime t)
        {
            var d = DateTime.Now - t;
            return d.TotalSeconds < 50 ? "now" : d.TotalMinutes < 59.5 ? Math.Round(d.TotalMinutes) + "m" : d.TotalHours < 24 ? (int)d.TotalHours + "h" : (int)d.TotalDays + "d";
        }

        Button Row(ClipItem i)
        {
            var g = new Grid();
            g.Cols(34, 12, -1, 0, 0);
            var box = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = Theme.Track };
            string text;
            if (i.Kind == ClipKind.Image)
            {
                box.Background = new ImageBrush(i.Thumb) { Stretch = Stretch.UniformToFill };
                text = "Image, " + i.Info;
            }
            else
            {
                text = i.Text.Trim();
                if (text.Length > 300) text = text.Substring(0, 300);
                text = text.Replace("\r", "").Replace('\n', ' ').Replace('\t', ' ');
                if (i.Kind == ClipKind.Color) box.Background = Theme.Solid((Color)ColorConverter.ConvertFromString(text));
                else box.Child = Ui.Icon(i.Kind == ClipKind.Link ? "link" : "text", 14, Theme.Dim);
            }
            g.Children.Add(box.At(0, 0));
            g.Children.Add(Ui.Text(text, 12.5, Theme.Text, false).At(0, 2));
            var age = Ui.Text(Age(i.When), 11, Theme.Faint, false);
            g.Children.Add(age.With(10, 0, 4, 0).At(0, 3));

            var act = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
            act.Children.Add(Ui.IconButton(i.Pinned ? "pinned" : "pin", 13, 30, i.Pinned ? "Unpin" : "Pin", delegate { i.Pinned = !i.Pinned; Build(); }));
            act.Children.Add(Ui.IconButton("trash", 13, 30, "Delete", () => App.Clips.Remove(i)));
            g.Children.Add(act.At(0, 4));

            var b = new Button { Style = (Style)Theme.Res["Row"], Content = g, Padding = new Thickness(8, 7, 8, 7), Margin = new Thickness(0, 0, 0, 6), Tag = i };
            b.Resources["age"] = age;
            AutomationProperties.SetName(b, "Copy " + (text.Length > 60 ? text.Substring(0, 60) : text));
            if (i.Pinned) age.Text = "Pinned";
            b.MouseEnter += delegate { act.Visibility = Visibility.Visible; age.Visibility = Visibility.Collapsed; };
            b.MouseLeave += delegate { act.Visibility = Visibility.Collapsed; age.Visibility = Visibility.Visible; };
            b.Click += (s, e) =>
            {
                if (e.OriginalSource != b) return;      // came from pin or delete
                App.Window.Say(App.Clips.Copy(i) ? "Copied" : "Clipboard is busy, try again");
            };
            return b;
        }
    }
}
