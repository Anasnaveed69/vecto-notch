using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VectoNotch
{
    /// <summary>Freezes the current screen and shows a magnifier. Click copies the colour, Esc or right click cancels.</summary>
    internal sealed class ColorPicker : Window
    {
        readonly BitmapSource shot;
        readonly Native.RECT area;
        readonly Overlay view;

        public ColorPicker()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            var mi = new Native.MONITORINFO { cbSize = 40 };
            Native.GetMonitorInfo(Native.MonitorFromPoint(p, 2), ref mi);
            area = mi.rcMonitor;
            shot = Capture(area);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = Brushes.Black;
            Cursor = Cursors.Cross;
            Title = "Pick color";
            Content = view = new Overlay(shot);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowPos(h, Native.HWND_TOPMOST, area.Left, area.Top, area.Width, area.Height, 0);
            Loaded += delegate { Activate(); Focus(); };
        }

        static BitmapSource Capture(Native.RECT r)
        {
            var dc = Native.GetDC(IntPtr.Zero);
            var mem = Native.CreateCompatibleDC(dc);
            var bmp = Native.CreateCompatibleBitmap(dc, r.Width, r.Height);
            var old = Native.SelectObject(mem, bmp);
            Native.BitBlt(mem, 0, 0, r.Width, r.Height, dc, r.Left, r.Top, 0x00CC0020);
            Native.SelectObject(mem, old);
            var s = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            s.Freeze();
            Native.DeleteObject(bmp);
            Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, dc);
            return s;
        }

        protected override void OnMouseMove(MouseEventArgs e) { view.At = e.GetPosition(view); view.InvalidateVisual(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Escape) Close(); }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { Close(); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            view.At = e.GetPosition(view);
            var hex = view.Hex;
            Close();
            if (ClipboardService.CopyText(hex)) App.Window.Say(hex + " copied");
        }

        sealed class Overlay : FrameworkElement
        {
            const int Cells = 11;
            const double Cell = 11;
            readonly BitmapSource shot;
            public Point At = new Point(-999, -999);

            public Overlay(BitmapSource s) { shot = s; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); }

            Color Pixel(int x, int y)
            {
                if (x < 0 || y < 0 || x >= shot.PixelWidth || y >= shot.PixelHeight) return Colors.Black;
                var b = new byte[4];
                shot.CopyPixels(new Int32Rect(x, y, 1, 1), b, 4, 0);
                return Color.FromRgb(b[2], b[1], b[0]);
            }

            int Px { get { return (int)(At.X * shot.PixelWidth / Math.Max(1, ActualWidth)); } }
            int Py { get { return (int)(At.Y * shot.PixelHeight / Math.Max(1, ActualHeight)); } }
            public string Hex { get { var c = Pixel(Px, Py); return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); } }

            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawImage(shot, new Rect(0, 0, ActualWidth, ActualHeight));
                if (At.X < 0) return;
                double size = Cells * Cell, x = At.X + 24, y = At.Y + 24;
                if (x + size + 12 > ActualWidth) x = At.X - size - 24;
                if (y + size + 48 > ActualHeight) y = At.Y - size - 60;
                dc.DrawRoundedRectangle(Theme.Card, new Pen(Theme.Track, 1), new Rect(x - 6, y - 6, size + 12, size + 42), 12, 12);
                for (int r = 0; r < Cells; r++)
                    for (int c = 0; c < Cells; c++)
                        dc.DrawRectangle(Theme.Solid(Pixel(Px + c - Cells / 2, Py + r - Cells / 2)), null, new Rect(x + c * Cell, y + r * Cell, Cell + 0.5, Cell + 0.5));
                double m = Cells / 2 * Cell;
                dc.DrawRectangle(null, new Pen(Brushes.Black, 3), new Rect(x + m, y + m, Cell, Cell));
                dc.DrawRectangle(null, new Pen(Brushes.White, 1.5), new Rect(x + m, y + m, Cell, Cell));
                double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                dc.DrawRoundedRectangle(Theme.Solid(Pixel(Px, Py)), new Pen(Theme.Track, 1), new Rect(x + 2, y + size + 9, 18, 18), 5, 5);
                dc.DrawText(Ui.Ft(Hex, Theme.Semi, 13, Theme.Text, 0, ppd), new Point(x + 28, y + size + 9));
            }
        }
    }
}
