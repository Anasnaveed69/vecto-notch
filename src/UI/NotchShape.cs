using System;
using System.Windows;
using System.Windows.Media;

namespace VectoNotch
{
    /// <summary>
    /// The black silhouette. It redraws one DrawingVisual per frame, so resizing the notch
    /// never triggers a layout pass on the content inside it.
    /// </summary>
    internal sealed class NotchShape : FrameworkElement
    {
        readonly DrawingVisual visual = new DrawingVisual();
        static readonly Brush Fill = Theme.Solid(0xFF000000);
        static readonly Pen Edge = MakeEdge();

        static Pen MakeEdge()
        {
            var p = new Pen(Theme.Solid(0xFF1B1D21), 1);
            p.Freeze();
            return p;
        }

        public NotchShape() { AddVisualChild(visual); }
        protected override int VisualChildrenCount { get { return 1; } }
        protected override Visual GetVisualChild(int i) { return visual; }

        static readonly Brush Sliver = Theme.Solid(0x8CFFFFFF), SliverEdge = Theme.Solid(0x66000000);

        /// <summary>black: how opaque the body is (0 lets the glass show). tuck: 1 is the sliver at the screen edge.</summary>
        public Geometry Draw(double cx, double w, double h, double ear, double r, double black, double tuck)
        {
            var g = Outline(cx, w, h, ear, r);
            using (var dc = visual.RenderOpen())
            {
                if (black > 0.004 && tuck < 1)
                {
                    dc.PushOpacity(black * (1 - tuck));
                    dc.DrawGeometry(Fill, Edge, g);
                    dc.Pop();
                }
                if (tuck > 0)
                {
                    dc.PushOpacity(tuck);
                    dc.DrawRoundedRectangle(SliverEdge, null, new Rect(cx - w / 2 - 1, -3, w + 2, h + 4), 3, 3);
                    dc.DrawRoundedRectangle(Sliver, null, new Rect(cx - w / 2, -3, w, h + 3), 2, 2);
                    dc.Pop();
                }
            }
            return g;
        }

        /// <summary>Flared at the screen edge, continuous-curvature corners at the bottom.</summary>
        static Geometry Outline(double cx, double w, double h, double e, double r)
        {
            r = Math.Max(0, Math.Min(r, Math.Min(w / 2, h - e)));
            double l = cx - w / 2, t = cx + w / 2, k = 0.36;   // k: how far the handles stop short of the corner
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(l - e, -1), true, true);
                c.LineTo(new Point(l - e, 0), false, false);
                c.BezierTo(new Point(l - e * k, 0), new Point(l, e * k), new Point(l, e), true, true);
                c.LineTo(new Point(l, h - r), true, true);
                c.BezierTo(new Point(l, h - r * k), new Point(l + r * k, h), new Point(l + r, h), true, true);
                c.LineTo(new Point(t - r, h), true, true);
                c.BezierTo(new Point(t - r * k, h), new Point(t, h - r * k), new Point(t, h - r), true, true);
                c.LineTo(new Point(t, e), true, true);
                c.BezierTo(new Point(t, e * k), new Point(t + e * k, 0), new Point(t + e, 0), true, true);
                c.LineTo(new Point(t + e, -1), false, false);
            }
            g.Freeze();
            return g;
        }
    }
}
