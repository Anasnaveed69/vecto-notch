using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VectoNotch
{
    /// <summary>Row of buttons with a highlight that glides to the selected one. Used for tabs and choices.</summary>
    internal sealed class Segmented : Grid
    {
        readonly Border pill = new Border { CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left };
        readonly TranslateTransform shift = new TranslateTransform();
        readonly List<Button> buttons = new List<Button>();
        readonly Spring x = new Spring(0, 0.28, 0.82, 0.05);
        readonly double cell;
        readonly bool icons;
        int index = -1;
        public event Action<int> Changed;

        public Segmented(string[] items, string[] labels, bool icons, double cell, double height)
        {
            this.cell = cell;
            this.icons = icons;
            Height = height;
            HorizontalAlignment = HorizontalAlignment.Left;
            pill.Width = cell;
            pill.Background = Theme.Solid(0x28FFFFFF);
            pill.RenderTransform = shift;
            if (!icons) Children.Add(new Border { Background = Theme.Card, CornerRadius = new CornerRadius(9), BorderBrush = Theme.Line, BorderThickness = new Thickness(1) });
            Children.Add(pill);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < items.Length; i++)
            {
                int n = i;
                var b = new Button
                {
                    Style = (Style)Theme.Res["Ghost"], Width = cell, Height = height,
                    Content = icons ? (UIElement)Ui.Icon(items[i], 16, Theme.Dim) : Ui.Text(items[i], 12, Theme.Dim, true)
                };
                if (labels != null) b.ToolTip = labels[i];
                AutomationProperties.SetName(b, labels != null ? labels[i] : items[i]);
                b.Click += delegate { Select(n, true); };
                buttons.Add(b);
                row.Children.Add(b);
            }
            Children.Add(row);
        }

        public int Index { get { return index; } }

        public void Select(int i, bool notify)
        {
            if (i == index) return;
            bool first = index < 0;
            index = i;
            for (int n = 0; n < buttons.Count; n++)
            {
                if (icons) ((Glyph)buttons[n].Content).Foreground = n == i ? Theme.Accent : (Brush)Theme.Dim;
                else ((TextBlock)buttons[n].Content).Foreground = n == i ? Theme.Text : (Brush)Theme.Dim;
            }
            pill.Visibility = i < 0 ? Visibility.Hidden : Visibility.Visible;
            if (i >= 0)
            {
                x.Target = i * cell;
                if (first) { x.Snap(x.Target); shift.X = x.Value; }
                else Ticker.Add(Step);
            }
            if (notify && Changed != null) Changed(i);
        }

        bool Step(double dt)
        {
            bool more = x.Step(dt);
            shift.X = x.Value;
            return more;
        }
    }

    /// <summary>Slim slider for seeking and volume.</summary>
    internal sealed class SliderBar : FrameworkElement
    {
        double value;
        bool drag;
        readonly Spring thick = new Spring(4, 0.2, 1, 0.02);
        public Brush Fill = Theme.Text;
        public bool Interactive = true;
        public event Action<double> Changed, Committed;

        public SliderBar() { Height = 14; Cursor = Cursors.Hand; }

        /// <summary>Tall version with its icon inside, for the control center.</summary>
        public SliderBar(string glyph) { this.glyph = glyph; Height = 34; Cursor = Cursors.Hand; }

        string glyph;
        public string Icon { set { if (glyph == value) return; glyph = value; InvalidateVisual(); } }

        void DrawTall(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, r = h / 2, x = h + (w - h) * value;      // never thinner than a circle, so the icon always fits
            dc.DrawRoundedRectangle(Theme.Track, null, new Rect(0, 0, w, h), r, r);
            dc.PushOpacity(Interactive ? 1 : 0.35);
            dc.DrawRoundedRectangle(Theme.Text, null, new Rect(0, 0, x, h), r, r);
            dc.Pop();
            Glyph.Draw(dc, glyph, new Rect(r - 10, r - 10, 20, 20), Theme.Solid(0xFF2A2D34));
        }

        public bool Dragging { get { return drag; } }

        public double Value
        {
            get { return value; }
            set
            {
                double v = Math.Max(0, Math.Min(1, value));
                if (drag || Math.Abs(v - this.value) < 0.0005) return;
                this.value = v;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (glyph != null) { DrawTall(dc); return; }
            double w = ActualWidth, h = ActualHeight, t = thick.Value, y = (h - t) / 2;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            dc.DrawRoundedRectangle(Theme.Track, null, new Rect(0, y, w, t), t / 2, t / 2);
            if (value > 0) dc.DrawRoundedRectangle(Fill, null, new Rect(0, y, Math.Max(t, w * value), t), t / 2, t / 2);
        }

        bool Step(double dt) { bool m = thick.Step(dt); InvalidateVisual(); return m; }
        void Thick(double v) { thick.Target = v; Ticker.Add(Step); }

        protected override void OnMouseEnter(MouseEventArgs e) { if (Interactive) Thick(7); }
        protected override void OnMouseLeave(MouseEventArgs e) { if (!drag) Thick(4); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!Interactive) return;
            drag = CaptureMouse();
            Move(e);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e) { if (drag) Move(e); }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!drag) return;
            ReleaseMouseCapture();
            if (Committed != null) Committed(value);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { drag = false; if (!IsMouseOver) Thick(4); }

        void Move(MouseEventArgs e)
        {
            double pad = glyph != null ? ActualHeight / 2 : 0;
            value = Math.Max(0, Math.Min(1, (e.GetPosition(this).X - pad) / Math.Max(1, ActualWidth - pad * 2)));
            InvalidateVisual();
            if (Changed != null) Changed(value);
        }
    }

    /// <summary>Circular gauge with a springy sweep.</summary>
    internal sealed class Ring : FrameworkElement
    {
        readonly Spring v = new Spring(0, 0.5, 1, 0.002);
        readonly Pen track, pen;
        readonly double thick;
        readonly string label;

        public Ring(double size, double thick, Color c, string label)
        {
            Width = Height = size;
            this.thick = thick;
            this.label = label;
            track = new Pen(Theme.Track, thick);       // not frozen: that would freeze the shared brush too
            pen = new Pen(Theme.Solid(c), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
        }

        public void Set(double p, bool animate)
        {
            p = Math.Max(0, Math.Min(1, p));
            if (!animate || !IsVisible)
            {
                if (Math.Abs(v.Value - p) < 0.004) return;
                v.Snap(p);
                InvalidateVisual();
                return;
            }
            v.Target = p;
            Ticker.Add(Step);
        }

        bool Step(double dt) { bool m = v.Step(dt); InvalidateVisual(); return m; }

        protected override void OnRender(DrawingContext dc)
        {
            double r = (Width - thick) / 2, c = Width / 2, p = Math.Max(0, Math.Min(0.9999, v.Value));
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Width, Height));
            dc.DrawEllipse(null, track, new Point(c, c), r, r);
            if (p > 0.004)
            {
                double a = p * 2 * Math.PI;
                var g = new StreamGeometry();
                using (var s = g.Open())
                {
                    s.BeginFigure(new Point(c, c - r), false, false);
                    s.ArcTo(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, p > 0.5, SweepDirection.Clockwise, true, false);
                }
                g.Freeze();
                dc.DrawGeometry(null, pen, g);
            }
            if (label == null) return;
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var num = Ui.Ft(Math.Round(v.Value * 100) + "%", Theme.Semi, 12.5, Theme.Text, 0, ppd);
            var cap = Ui.Ft(label, Theme.Regular, 9.5, Theme.Dim, 0, ppd);
            double top = c - (num.Height + cap.Height - 2) / 2;
            dc.DrawText(num, new Point(c - num.Width / 2, top));
            dc.DrawText(cap, new Point(c - cap.Width / 2, top + num.Height - 2));
        }
    }

    /// <summary>
    /// Area chart of the last minute. A new sample slides in over one second on the
    /// render thread, so scrolling is smooth without redrawing the curve every frame.
    /// </summary>
    internal sealed class Graph : Grid
    {
        readonly Path area = new Path(), line = new Path { StrokeThickness = 1.75, StrokeLineJoin = PenLineJoin.Round };
        readonly TranslateTransform shift = new TranslateTransform();
        readonly bool scroll;

        public Graph(bool scroll, bool grid)
        {
            this.scroll = scroll;
            ClipToBounds = true;
            if (grid)
            {
                var g = new Grid();
                g.Rows(-1, -1, -1, -1);
                for (int i = 0; i < 4; i++)
                    g.Children.Add(new Border { BorderBrush = Theme.Solid(0x14FFFFFF), BorderThickness = new Thickness(0, 0, 0, 1) }.At(i, 0));
                Children.Add(g);
            }
            var c = new Canvas { RenderTransform = shift };
            c.Children.Add(area);
            c.Children.Add(line);
            Children.Add(c);
        }

        public void Set(History h, double max, Color color, bool slide)
        {
            double w = ActualWidth, ht = ActualHeight;
            if (w < 2 || ht < 2) return;
            line.Stroke = Theme.Solid(color);
            var fill = new LinearGradientBrush(Theme.Alpha(color, 0.30), Theme.Alpha(color, 0.0), 90);
            fill.Freeze();
            area.Fill = fill;

            int first = History.Size - h.Count;
            if (first > History.Size - 2) { line.Data = area.Data = null; return; }
            // One extra step sits off the right edge and is revealed by the slide.
            int n = History.Size;
            double step = w / (n - 2), pad = 2;
            var pts = new Point[n - first];         // starts where the samples start, instead of a false line at zero
            for (int i = first; i < n; i++)
                pts[i - first] = new Point(i * step, pad + (ht - pad * 2) * (1 - Math.Min(1, h[i] / Math.Max(max, 1e-6))));

            var l = new StreamGeometry();
            using (var s = l.Open()) { s.BeginFigure(pts[0], false, false); Curve(s, pts); }
            l.Freeze();
            var a = new StreamGeometry();
            using (var s = a.Open())
            {
                s.BeginFigure(new Point(pts[0].X, ht), true, true);
                s.LineTo(pts[0], false, false);
                Curve(s, pts);
                s.LineTo(new Point(pts[pts.Length - 1].X, ht), false, false);
            }
            a.Freeze();
            line.Data = l;
            area.Data = a;

            if (scroll && slide)
                shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -step, TimeSpan.FromSeconds(1)));
            else
            {
                shift.BeginAnimation(TranslateTransform.XProperty, null);
                shift.X = -step;
            }
        }

        static void Curve(StreamGeometryContext s, Point[] p)
        {
            for (int i = 1; i < p.Length; i++)
            {
                double mx = (p[i - 1].X + p[i].X) / 2;
                s.BezierTo(new Point(mx, p[i - 1].Y), new Point(mx, p[i].Y), p[i], true, true);
            }
        }
    }

    /// <summary>ScrollViewer whose wheel movement glides instead of jumping.</summary>
    internal sealed class SmoothScroll : ScrollViewer
    {
        readonly Spring y = new Spring(0, 0.32, 1, 0.3);
        bool moving;

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (ScrollableHeight <= 0) return;
            e.Handled = true;
            if (!moving) y.Snap(VerticalOffset);
            y.Target = Math.Max(0, Math.Min(ScrollableHeight, y.Target - e.Delta * 0.6));
            moving = true;
            Ticker.Add(Step);
        }

        bool Step(double dt)
        {
            moving = y.Step(dt);
            ScrollToVerticalOffset(y.Value);
            return moving;
        }
    }

    /// <summary>Four bars driven by the real output level of the PC.</summary>
    internal sealed class Bars : FrameworkElement
    {
        readonly double[] level = new double[4];
        static readonly double[] Weight = { 0.65, 1.0, 0.8, 0.55 };
        readonly Random rnd = new Random();
        public Brush Fill = Theme.Accent;

        public Bars() { Width = 18; Height = 14; }

        public void Feed(double peak)
        {
            bool changed = false;
            for (int i = 0; i < 4; i++)
            {
                double t = Math.Min(1, Math.Sqrt(Math.Max(0, peak)) * Weight[i] * (0.65 + rnd.NextDouble() * 0.6));
                double n = level[i] + (t - level[i]) * (t > level[i] ? 0.55 : 0.28);
                if (Math.Abs(n - level[i]) > 0.01) changed = true;
                level[i] = n;
            }
            if (changed) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            for (int i = 0; i < 4; i++)
            {
                double h = 3 + level[i] * (Height - 3);
                dc.DrawRoundedRectangle(Fill, null, new Rect(i * 5, (Height - h) / 2, 3, h), 1.5, 1.5);
            }
        }
    }

    /// <summary>The Vecto mark: a folded V.</summary>
    internal sealed class Mark : FrameworkElement
    {
        public Mark(double size) { Width = Height = size; }

        protected override void OnRender(DrawingContext dc)
        {
            double s = Width;
            dc.DrawGeometry(Theme.Accent, null, Poly(s, 0.06, 0.14, 0.34, 0.14, 0.58, 0.88, 0.42, 0.88));
            dc.PushOpacity(0.55);
            dc.DrawGeometry(Theme.Accent, null, Poly(s, 0.94, 0.14, 0.66, 0.14, 0.50, 0.63, 0.58, 0.88));
            dc.Pop();
        }

        static Geometry Poly(double s, params double[] p)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(p[0] * s, p[1] * s), true, true);
                for (int i = 2; i < p.Length; i += 2) c.LineTo(new Point(p[i] * s, p[i + 1] * s), true, true);
            }
            g.Freeze();
            return g;
        }
    }

    internal static class Make
    {
        public static ToggleButton Switch(string name, bool on, Action<bool> set)
        {
            var t = new ToggleButton { Style = (Style)Theme.Res["Switch"], IsChecked = on, Background = Theme.Accent };
            AutomationProperties.SetName(t, name);
            t.Click += delegate { set(t.IsChecked == true); };
            return t;
        }

        /// <summary>Rounded text field with an icon and a placeholder.</summary>
        public static Border Field(TextBox box, string hint, string glyph)
        {
            AutomationProperties.SetName(box, hint);
            box.VerticalContentAlignment = VerticalAlignment.Center;
            box.Margin = new Thickness(34, 0, 10, 0);
            var g = new Grid { Height = 32 };
            var icon = Ui.Icon(glyph, 12, Theme.Faint);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            var ph = Ui.Text(hint, 12.5, Theme.Faint, false);
            ph.IsHitTestVisible = false;
            box.TextChanged += delegate { ph.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
            g.Children.Add(icon.With(11, 0, 0, 0));
            g.Children.Add(ph.With(36, 0, 0, 0));
            g.Children.Add(box);
            var b = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = g, Cursor = Cursors.IBeam };
            b.PreviewMouseLeftButtonDown += delegate { App.Window.BeginTyping(box); };
            box.GotKeyboardFocus += delegate { b.BorderBrush = Theme.Accent; };
            box.LostKeyboardFocus += delegate { b.BorderBrush = Theme.Line; };
            return b;
        }
    }
}
