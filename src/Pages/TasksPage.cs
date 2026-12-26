using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VectoNotch
{
    internal sealed class TasksPage : NotchPage
    {
        readonly ProcessList list = new ProcessList();
        readonly TextBox search;
        readonly TextBlock summary = Ui.Text("", 12, Theme.Dim, false);

        public TasksPage()
        {
            Body = 368;
            this.Rows(34, 10, -1);
            var top = new Grid();
            top.Cols(210, 10, 0, -1);

            search = new TextBox { VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(32, 0, 26, 0) };
            var clear = Ui.IconButton("x", 9, 22, "Clear search", () => search.Clear());
            clear.HorizontalAlignment = HorizontalAlignment.Right;
            clear.Margin = new Thickness(0, 0, 5, 0);
            clear.Visibility = Visibility.Collapsed;
            top.Children.Add(Field(search, "Search processes", clear).At(0, 0));
            search.TextChanged += delegate
            {
                list.Filter = search.Text;
                clear.Visibility = search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            };

            var seg = new Segmented(new[] { "All", "Apps" }, null, false, 58, 34);
            seg.Select(0, false);
            seg.Changed += i => list.AppsOnly = i == 1;
            top.Children.Add(seg.At(0, 2));

            summary.HorizontalAlignment = HorizontalAlignment.Right;
            top.Children.Add(summary.At(0, 3));
            Children.Add(top.At(0, 0));
            Children.Add(list.At(2, 0));
            App.Procs.Updated += delegate { if (IsVisible) { list.Rebuild(); Summarise(); } };
        }

        /// <summary>Rounded search box with icon and placeholder.</summary>
        static Border Field(TextBox box, string hint, UIElement extra)
        {
            AutomationProperties.SetName(box, hint);
            var g = new Grid();
            var icon = Ui.Icon("search", 12, Theme.Faint);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.Margin = new Thickness(11, 0, 0, 0);
            var ph = Ui.Text(hint, 12.5, Theme.Faint, false);
            ph.Margin = new Thickness(34, 0, 0, 0);
            ph.IsHitTestVisible = false;
            box.TextChanged += delegate { ph.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
            g.Children.Add(icon);
            g.Children.Add(ph);
            g.Children.Add(box);
            g.Children.Add(extra);
            var b = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = g, Cursor = Cursors.IBeam };
            b.PreviewMouseLeftButtonDown += delegate { App.Window.BeginTyping(box); };
            box.GotKeyboardFocus += delegate { b.BorderBrush = Theme.Accent; };
            box.LostKeyboardFocus += delegate { b.BorderBrush = Theme.Line; };
            return b;
        }

        void Summarise() { summary.Text = App.Procs.ProcessCount + " processes, " + App.Procs.ThreadCount.ToString("N0") + " threads"; }

        public override void Shown() { App.Procs.Active = true; }
        public override void Hidden() { App.Procs.Active = false; }
    }
}
