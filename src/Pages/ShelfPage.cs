using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using IOPath = System.IO.Path;

namespace VectoNotch
{
    /// <summary>A place to park files while moving between windows. Holds paths only and never touches the files.</summary>
    internal sealed class ShelfPage : NotchPage
    {
        readonly List<string> files = new List<string>();
        readonly WrapPanel list = new WrapPanel();
        readonly TextBlock count = Ui.Text("", 12, Theme.Dim, false);
        readonly Grid empty = new Grid();
        readonly FrameworkElement top;

        public ShelfPage()
        {
            Body = 196;
            this.Rows(30, 8, -1);
            var t = new Grid();
            t.Cols(-1, 0, 8, 0);
            t.Children.Add(count.With(2, 0, 0, 0).At(0, 0));
            t.Children.Add(Ui.TextButton("Copy all", false, CopyAll).At(0, 1));
            t.Children.Add(Ui.TextButton("Clear", false, delegate { files.Clear(); Build(); }).At(0, 3));
            top = t;
            Children.Add(t.At(0, 0));
            Children.Add(new SmoothScroll { Content = list }.At(2, 0));

            empty.Children.Add(new Rectangle { RadiusX = 16, RadiusY = 16, Stroke = Theme.Track, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 4 }, Fill = Theme.Card });
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var h = Ui.Text("Drop files here", 13.5, Theme.Text, true);
            h.HorizontalAlignment = HorizontalAlignment.Center;
            var d = Ui.Text("Drag them onto the notch from anywhere, then drag them out where you need them.", 12, Theme.Dim, false);
            d.HorizontalAlignment = HorizontalAlignment.Center;
            s.Children.Add(Ui.Icon("tray", 26, Theme.Faint));
            s.Children.Add(h.With(0, 12, 0, 3));
            s.Children.Add(d);
            empty.Children.Add(s);
            Grid.SetRowSpan(empty, 3);
            Children.Add(empty);
            Build();
        }

        public void Add(string[] paths)
        {
            foreach (var p in paths) if (!files.Contains(p)) files.Add(p);
            Build();
        }

        void CopyAll()
        {
            var c = new System.Collections.Specialized.StringCollection();
            c.AddRange(files.ToArray());
            try { Clipboard.SetFileDropList(c); App.Window.Say("Files copied"); }
            catch { App.Window.Say("Clipboard is busy, try again"); }
        }

        public override void Shown()
        {
            if (files.RemoveAll(f => !File.Exists(f) && !Directory.Exists(f)) > 0) Build();
        }

        void Build()
        {
            list.Children.Clear();
            foreach (var f in files) list.Children.Add(Tile(f));
            bool none = files.Count == 0;
            empty.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
            top.Visibility = none ? Visibility.Hidden : Visibility.Visible;
            count.Text = files.Count == 1 ? "1 file. Drag it out or double click to open." : files.Count + " files. Drag them out or double click to open.";
        }

        Border Tile(string path)
        {
            var g = new Grid();
            g.Rows(-1, 0);
            g.Children.Add(new Image { Source = Icons.FromShell(path), Width = 34, Height = 34, Margin = new Thickness(0, 12, 0, 4) }.At(0, 0));
            var name = Ui.Text(IOPath.GetFileName(path.TrimEnd('\\')), 11, Theme.Text, false);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(name.With(6, 0, 6, 9).At(1, 0));
            var x = Ui.IconButton("x", 9, 22, "Remove from shelf", delegate { files.Remove(path); Build(); });
            x.HorizontalAlignment = HorizontalAlignment.Right;
            x.VerticalAlignment = VerticalAlignment.Top;
            x.Margin = new Thickness(3);
            x.Visibility = Visibility.Hidden;
            g.Children.Add(x);

            var b = new Border { Width = 94, Height = 86, Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 7, 7), Child = g, ToolTip = path, Cursor = Cursors.Hand };
            AutomationProperties.SetName(b, name.Text);
            var from = new Point();
            bool down = false;
            b.MouseEnter += delegate { b.Background = Theme.CardHover; x.Visibility = Visibility.Visible; };
            b.MouseLeave += delegate { b.Background = Theme.Card; x.Visibility = Visibility.Hidden; };
            b.MouseLeftButtonDown += (s, e) =>
            {
                down = true;
                from = e.GetPosition(null);
                if (e.ClickCount == 2) { down = false; try { Process.Start(path); } catch { App.Window.Say("Could not open that file"); } }
            };
            b.MouseLeftButtonUp += delegate { down = false; };
            b.MouseMove += (s, e) =>
            {
                if (!down || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(null) - from).Length < 5) return;
                down = false;
                App.Window.InnerDrag = true;
                try
                {
                    var data = new DataObject(DataFormats.FileDrop, new[] { path });
                    if (DragDrop.DoDragDrop(b, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link) != DragDropEffects.None)
                    {
                        files.Remove(path);
                        Build();
                    }
                }
                finally { App.Window.InnerDrag = false; }
            };
            return b;
        }
    }
}
