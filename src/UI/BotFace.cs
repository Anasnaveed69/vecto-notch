using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace VectoNotch
{
    internal enum Mood { Calm, Curious, Happy, Wink, Wow, Busy, Sad, Asleep }

    /// <summary>
    /// The two eyes in the closed notch. They follow the mouse, blink, and show how things are going. Drawn only
    /// while something moves: a resting face costs nothing but a look at the pointer a few times a second.
    /// </summary>
    internal sealed class BotFace : FrameworkElement
    {
        const double EyeW = 8.5, EyeH = 13, Apart = 19;
        readonly double k;
        // How the eyes are held. Every property has its own spring, so one mood melts into the next.
        readonly Spring lookX = new Spring(0, 0.26, 0.85, 0.03), lookY = new Spring(0, 0.26, 0.85, 0.03);
        readonly Spring left = new Spring(1, 0.15, 1, 0.01), right = new Spring(1, 0.15, 1, 0.01);         // 1 is open
        readonly Spring smile = new Spring(0, 0.24, 0.8, 0.01), sorrow = new Spring(0, 0.3, 1, 0.01), size = new Spring(1, 0.26, 0.62, 0.004);
        readonly DispatcherTimer watch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        readonly Random rnd = new Random();
        Native.POINT last;
        Mood mood = Mood.Calm, passing = Mood.Calm;
        DateTime passingUntil;
        bool near, inside;
        int blinkIn = 3;

        static readonly Brush Fill = MakeFill();
        readonly Pen soft, glow, edge;
        static Brush MakeFill() { var b = new LinearGradientBrush(Theme.Rgb(0xFFFFFF), Theme.Rgb(0xA9DBFF), 90); b.Freeze(); return b; }

        public BotFace(double scale)
        {
            k = scale;
            soft = Line(Theme.Solid(0x1A6FBEFF), 6.5);
            glow = Line(Theme.Solid(0x2E7CC4FF), 3.2);
            edge = Line(Fill, 1.2);
            Width = 40 * scale;
            Height = 24 * scale;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            watch.Tick += delegate { Watch(); };
            IsVisibleChanged += delegate { watch.IsEnabled = IsVisible; };
        }

        /// <summary>Rounds every corner of the shape it follows.</summary>
        Pen Line(Brush b, double w) { var p = new Pen(b, w * k) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }

        public Mood Mood { get { return passing != Mood.Calm ? passing : near && mood == Mood.Calm ? Mood.Curious : mood; } }

        public Mood Resting { get { return mood; } }

        /// <summary>How things are in general: calm, busy, sad or asleep.</summary>
        public void Settle(Mood m) { if (m == mood) return; mood = m; Pose(); }

        /// <summary>A feeling that passes.</summary>
        public void Feel(Mood m, double seconds)
        {
            passing = m;
            passingUntil = DateTime.UtcNow.AddSeconds(seconds);
            Pose();
        }

        /// <summary>The pointer came onto the notch or left it.</summary>
        public void Touch(bool on)
        {
            if (inside == on) return;
            inside = on;
            if (on) Feel(Mood.Happy, 30); else Feel(Mood.Wink, 0.9);
        }

        /// <summary>Called every second. Most of the time it does nothing.</summary>
        public void Blink()
        {
            if (!IsVisible || Mood == Mood.Asleep || --blinkIn > 0) return;
            blinkIn = 3 + rnd.Next(4);
            left.Target = right.Target = 0.06;
            Ticker.Add(Step);
        }

        void Watch()
        {
            if (passing != Mood.Calm && DateTime.UtcNow > passingUntil) { passing = Mood.Calm; Pose(); }
            Native.POINT p;
            if (!Native.GetCursorPos(out p) || (p.X == last.X && p.Y == last.Y)) return;
            last = p;
            if (App.Window != null && App.Window.AwayForFullScreen) return;
            Point c;
            try { c = PointToScreen(new Point(Width / 2, Height / 2)); } catch (InvalidOperationException) { return; }
            LookAt(p.X - c.X, p.Y - c.Y);
        }

        /// <summary>
        /// Towards a point, in screen pixels from the face. The eyes know only a few directions: they move when the
        /// pointer really goes somewhere else and rest in between.
        /// </summary>
        internal void LookAt(double dx, double dy)
        {
            double x = Math.Round(Math.Tanh(dx / 420) * 3) / 3 * 4.6, y = Math.Round(Math.Tanh(dy / 380) * 2) / 2 * 2.4;
            bool n = Math.Abs(dx) < 210 && dy < 150;
            if (x == lookX.Target && y == lookY.Target && n == near) return;
            lookX.Target = x;
            lookY.Target = y;
            bool changed = n != near;
            near = n;
            if (changed) Pose(); else Ticker.Add(Step);
        }

        double Open(bool one)
        {
            switch (Mood)
            {
                case Mood.Asleep: return 0.1;
                case Mood.Busy: return 0.46;
                case Mood.Sad: return 0.86;
                case Mood.Wink: return one ? 1 : 0.1;
                default: return 1;
            }
        }

        void Pose()
        {
            var m = Mood;
            left.Target = Open(true);
            right.Target = Open(false);
            smile.Target = m == Mood.Happy ? 1 : m == Mood.Wink ? 0.45 : 0;
            sorrow.Target = m == Mood.Sad ? 1 : 0;
            size.Target = m == Mood.Wow ? 1.26 : m == Mood.Curious ? 1.12 : m == Mood.Happy ? 1.1 : 1;
            Ticker.Add(Step);
        }

        bool Step(double dt)
        {
            bool m = lookX.Step(dt) | lookY.Step(dt) | left.Step(dt) | right.Step(dt) | smile.Step(dt) | sorrow.Step(dt) | size.Step(dt);
            // The lids open again by themselves after a blink.
            if (left.Target < 0.1 && left.Value < 0.14) { left.Target = Open(true); right.Target = Open(false); m = true; }
            InvalidateVisual();
            return m && IsVisible;
        }

        protected override void OnRender(DrawingContext dc)
        {
            Eye(dc, -1, left.Value);
            Eye(dc, 1, right.Value);
        }

        void Eye(DrawingContext dc, int side, double open)
        {
            double s = size.Value * k, w = EyeW * s, h = Math.Max(1.8 * k, EyeH * s * Math.Max(0, open));
            // The eye on the side it looks to comes a little closer, which gives the face some depth.
            double depth = 1 + side * lookX.Value * 0.016;
            w *= depth;
            h = Math.Max(1.8 * k, h * depth);
            if (open < 0.3) w *= 1 + (0.3 - open) * 0.9;
            double x = Width / 2 + (side * Apart / 2 + lookX.Value) * k, y = Height / 2 + (lookY.Value - smile.Value * 0.8) * k, r = Math.Min(3.9 * s, Math.Min(w, h) / 2);
            w = Math.Max(1, w - 1.2 * k);                // the outline adds this again
            h = Math.Max(0.6 * k, h - 1.2 * k);
            var eye = new Rect(x - w / 2, y - h / 2, w, h);
            Geometry shape = new RectangleGeometry(eye, r, r);
            double up = Math.Max(0, Math.Min(1.1, smile.Value)), down = Math.Max(0, Math.Min(1.1, sorrow.Value));
            if (up > 0.02 && open > 0.3)
            {
                // A cheek pushes the eye up from below until it is a smiling arch.
                double cheek = h * 0.62 * up;
                shape = new CombinedGeometry(GeometryCombineMode.Exclude, shape, new EllipseGeometry(new Point(x, y + h / 2 + h * 0.5 - cheek), w * 0.62, h * 0.5));
            }
            if (down > 0.02)
            {
                // The outer corner of the lid hangs.
                double outer = x + side * (w / 2 + 1), inner = x - side * (w / 2 + 1), top = y - h / 2 - 1;
                var lid = new StreamGeometry();
                using (var c = lid.Open())
                {
                    c.BeginFigure(new Point(inner, top), true, true);
                    c.LineTo(new Point(outer, top), false, false);
                    c.LineTo(new Point(outer, top + h * 0.62 * down), false, false);
                }
                shape = new CombinedGeometry(GeometryCombineMode.Exclude, shape, lid);
            }
            dc.DrawGeometry(null, soft, shape);
            dc.DrawGeometry(null, glow, shape);
            dc.DrawGeometry(Fill, edge, shape);
        }

#if PREVIEW
        /// <summary>For tools: a finished pose without waiting for the springs.</summary>
        internal void Freeze(Mood m)
        {
            watch.Stop();
            passing = m;
            passingUntil = DateTime.MaxValue;
            Pose();
            foreach (var s in new[] { lookX, lookY, left, right, smile, sorrow, size }) s.Snap(s.Target);
            InvalidateVisual();
        }
#endif
    }
}
