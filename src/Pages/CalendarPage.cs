using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace VectoNotch
{
    /// <summary>Month view and a small to-do list, saved as plain text beside the settings.</summary>
    internal sealed class CalendarPage : NotchPage
    {
        readonly TextBlock title = Ui.Text("", 14, Theme.Text, true), left = Ui.Text("", 12, Theme.Dim, false);
        readonly UniformGrid days = new UniformGrid { Columns = 7 };
        readonly StackPanel list = new StackPanel();
        readonly TextBox add = new TextBox { VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(34, 0, 10, 0), MaxLength = 200 };
        DateTime month;

        public CalendarPage()
        {
            Body = 274;
            this.Cols(276, 10, -1);

            var cal = new Grid();
            cal.Rows(28, 8, 20, -1);
            var head = new Grid();
            head.Cols(-1, 0, 0);
            head.Children.Add(title.With(6, 0, 0, 0).At(0, 0));
            head.Children.Add(Ui.IconButton("left", 11, 28, "Previous month", () => Go(-1)).At(0, 1));
            head.Children.Add(Ui.IconButton("right", 11, 28, "Next month", () => Go(1)).At(0, 2));
            cal.Children.Add(head.At(0, 0));
            var names = new UniformGrid { Columns = 7 };
            var f = CultureInfo.CurrentCulture.DateTimeFormat;
            for (int i = 0; i < 7; i++)
            {
                var t = Ui.Text(f.AbbreviatedDayNames[((int)f.FirstDayOfWeek + i) % 7].Substring(0, 2), 11, Theme.Faint, true);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                names.Children.Add(t);
            }
            cal.Children.Add(names.At(2, 0));
            cal.Children.Add(days.At(3, 0));
            Children.Add(Ui.Card(cal, 12).At(0, 0));

            var todo = new Grid();
            todo.Rows(20, 8, 34, 8, -1);
            var th = new Grid();
            th.Children.Add(Ui.Text("To-do", 14, Theme.Text, true));
            left.HorizontalAlignment = HorizontalAlignment.Right;
            th.Children.Add(left);
            todo.Children.Add(th.At(0, 0));
            todo.Children.Add(AddBox().At(2, 0));
            todo.Children.Add(new SmoothScroll { Content = list, Padding = new Thickness(0, 0, 10, 0) }.At(4, 0));
            Children.Add(Ui.Card(todo, 14).At(0, 2));
            Todos.Changed += BuildList;
            BuildList();
        }

        public override void Shown() { month = DateTime.Today.AddDays(1 - DateTime.Today.Day); BuildMonth(); }

        void Go(int n) { month = month.AddMonths(n); BuildMonth(); }

        void BuildMonth()
        {
            title.Text = month.ToString("MMMM yyyy");
            days.Children.Clear();
            int skip = ((int)month.DayOfWeek - (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
            var d = month.AddDays(-skip);
            days.Rows = 6;
            for (int i = 0; i < 42; i++, d = d.AddDays(1))
            {
                bool today = d == DateTime.Today;
                var t = Ui.Text(d.Day.ToString(), 12, today ? Theme.Solid(0xFF0B0C0E) : d.Month == month.Month ? Theme.Text : (Brush)Theme.Faint, today);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                if (d.Month != month.Month) t.Opacity = 0.55;
                days.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = today ? Theme.Accent : null, Child = t });
            }
        }

        Border AddBox()
        {
            AutomationProperties.SetName(add, "Add a task");
            var g = new Grid();
            var plus = Ui.Icon("plus", 11, Theme.Dim);
            plus.HorizontalAlignment = HorizontalAlignment.Left;
            g.Children.Add(plus.With(12, 0, 0, 0));
            var hint = Ui.Text("Add a task and press Enter", 12.5, Theme.Faint, false);
            hint.IsHitTestVisible = false;
            g.Children.Add(hint.With(36, 0, 0, 0));
            g.Children.Add(add);
            add.TextChanged += delegate { hint.Visibility = add.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
            add.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || add.Text.Trim().Length == 0) return;
                var text = add.Text.Trim();
                add.Clear();
                Todos.Add(text);
            };
            var b = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = g, Cursor = Cursors.IBeam };
            b.PreviewMouseLeftButtonDown += delegate { App.Window.BeginTyping(add); };
            add.GotKeyboardFocus += delegate { b.BorderBrush = Theme.Accent; };
            add.LostKeyboardFocus += delegate { b.BorderBrush = Theme.Line; };
            return b;
        }

        void BuildList()
        {
            list.Children.Clear();
            int open = Todos.Open;
            foreach (var t in Todos.Sorted()) list.Children.Add(Row(t));
            left.Text = Todos.Items.Count == 0 ? "" : open == 0 ? "All done" : open + " left";
        }

        Button Row(Todo t)
        {
            var g = new Grid();
            g.Cols(18, 10, -1, 0);
            var box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1.6) };
            box.BorderBrush = t.Done ? Theme.Accent : (Brush)Theme.Faint;
            if (t.Done) { box.Background = Theme.Accent; box.Child = Ui.Icon("check", 9, Theme.Solid(0xFF0B0C0E)); }
            g.Children.Add(box.At(0, 0));
            var text = Ui.Text(t.Text, 12.5, t.Done ? (Brush)Theme.Faint : Theme.Text, false);
            if (t.Done) text.TextDecorations = TextDecorations.Strikethrough;
            text.ToolTip = t.Text.Length > 34 ? t.Text : null;
            g.Children.Add(text.At(0, 2));
            var del = Ui.IconButton("x", 8, 22, "Delete task", () => Todos.Remove(t));
            del.Visibility = Visibility.Hidden;
            g.Children.Add(del.At(0, 3));
            var b = new Button { Style = (Style)Theme.Res["Ghost"], Height = 32, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            // Ghost centres its content, so give the row an explicit width through a stretching host.
            var host = new Grid { Width = 268 };
            host.Children.Add(g.With(6, 0, 4, 0));
            b.Content = host;
            AutomationProperties.SetName(b, (t.Done ? "Reopen " : "Complete ") + t.Text);
            b.MouseEnter += delegate { del.Visibility = Visibility.Visible; };
            b.MouseLeave += delegate { del.Visibility = Visibility.Hidden; };
            b.Click += (s, e) => { if (e.OriginalSource != b) return; Todos.Toggle(t); };
            return b;
        }

    }
}
