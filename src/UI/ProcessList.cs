using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace VectoNotch
{
    internal enum SortBy { Name, Cpu, Memory, Disk }

    /// <summary>
    /// Process table drawn by hand. Only the visible rows are drawn, so hundreds of processes cost
    /// the same as ten. While the mouse is over the list the order is frozen: rows never jump away
    /// from under the cursor just as you click End.
    /// </summary>
    internal sealed class ProcessList : FrameworkElement
    {
        const double Head = 26, RowH = 38;
        const double XCpu = 356, XMem = 440, XDisk = 524, XFolder = 532, XEnd = 562;   // right edges of the numbers, left edges of the buttons
        sealed class Pending { public DateTime Until; public bool Force; }

        List<ProcGroup> rows = new List<ProcGroup>();
        readonly List<string> frozen = new List<string>();
        readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>();
        readonly Spring scroll = new Spring(0, 0.32, 1, 0.3);
        SortBy sort = SortBy.Cpu;
        string filter = "";
        bool appsOnly;
        int hot = -1, hotPart;         // part: 0 row, 1 folder, 2 end, 10+ header column
        Point mouse = new Point(-1, -1);

        public ProcessList() { ClipToBounds = true; Focusable = false; }

        public string Filter { set { filter = value.Trim(); frozen.Clear(); scroll.Snap(0); Rebuild(); } }
        public bool AppsOnly { set { appsOnly = value; frozen.Clear(); scroll.Snap(0); Rebuild(); } }
        public int Count { get { return rows.Count; } }

        public void Rebuild()
        {
            var list = new List<ProcGroup>();
            foreach (var g in App.Procs.Groups)
            {
                if (appsOnly && !g.IsApp) continue;
                if (filter.Length > 0 && g.Name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) < 0
                    && g.Key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                list.Add(g);
            }
            list.Sort(Compare);
            if (mouse.X >= 0 && frozen.Count > 0)
            {
                var order = new Dictionary<string, int>();
                for (int i = 0; i < frozen.Count; i++) order[frozen[i]] = i;
                var at = new Dictionary<ProcGroup, int>();
                for (int i = 0; i < list.Count; i++)
                {
                    int o;
                    at[list[i]] = order.TryGetValue(list[i].Key, out o) ? o : 100000 + i;      // new programs go to the end
                }
                list.Sort((a, b) => at[a].CompareTo(at[b]));
            }
            frozen.Clear();
            foreach (var g in list) frozen.Add(g.Key);
            rows = list;
            scroll.Target = Math.Min(scroll.Target, MaxScroll);
            if (scroll.Value > MaxScroll) scroll.Snap(MaxScroll);
            Hit();
            InvalidateVisual();
        }

        int Compare(ProcGroup a, ProcGroup b)
        {
            int c = 0;
            if (sort == SortBy.Cpu) c = b.Cpu.CompareTo(a.Cpu);
            else if (sort == SortBy.Memory) c = b.Memory.CompareTo(a.Memory);
            else if (sort == SortBy.Disk) c = b.DiskRate.CompareTo(a.DiskRate);
            if (c == 0 && sort != SortBy.Name) c = b.Memory.CompareTo(a.Memory);
            return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        }

        double MaxScroll { get { return Math.Max(0, rows.Count * RowH - (ActualHeight - Head)); } }

        // ---- drawing -----------------------------------------------------------------------

        static readonly Brush HotRow = Theme.Solid(0x14FFFFFF), HotBtn = Theme.Solid(0x2AFFFFFF), DangerBg = Theme.Solid(0x33FF5C5C);

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            Header(dc, "Name", SortBy.Name, 10, false, ppd);
            Header(dc, "CPU", SortBy.Cpu, XCpu, true, ppd);
            Header(dc, "Memory", SortBy.Memory, XMem, true, ppd);
            Header(dc, "Disk", SortBy.Disk, XDisk, true, ppd);

            dc.PushClip(new RectangleGeometry(new Rect(0, Head, w, Math.Max(0, h - Head))));
            int first = Math.Max(0, (int)(scroll.Value / RowH));
            for (int i = first; i < rows.Count; i++)
            {
                double y = Head + i * RowH - scroll.Value;
                if (y > h) break;
                Row(dc, rows[i], i, y, w, ppd);
            }
            if (MaxScroll > 0)
            {
                double view = h - Head, len = Math.Max(24, view * view / (rows.Count * RowH));
                dc.DrawRoundedRectangle(Theme.Track, null, new Rect(w - 3, Head + (view - len) * scroll.Value / MaxScroll, 3, len), 1.5, 1.5);
            }
            dc.Pop();
            if (rows.Count == 0 && App.Procs.Groups.Count > 0)
            {
                var t = Ui.Ft("Nothing matches", Theme.Regular, 12.5, Theme.Faint, 0, ppd);
                dc.DrawText(t, new Point((w - t.Width) / 2, h / 2 - 8));
            }
        }

        void Header(DrawingContext dc, string text, SortBy s, double x, bool right, double ppd)
        {
            bool on = sort == s, over = hotPart == 10 + (int)s;
            var t = Ui.Ft(text, Theme.Semi, 11.5, on ? Theme.Text : over ? Theme.Dim : Theme.Faint, 0, ppd);
            double left = right ? x - t.Width : x;
            dc.DrawText(t, new Point(left, 4));
            if (!on) return;
            Glyph.Draw(dc, s == SortBy.Name ? "up" : "down", new Rect(right ? left - 15 : left + t.Width + 3, 6, 12, 12), Theme.Accent);
        }

        void Row(DrawingContext dc, ProcGroup g, int i, double y, double w, double ppd)
        {
            bool over = i == hot;
            if (over) dc.DrawRoundedRectangle(HotRow, null, new Rect(0, y + 1, w - 8, RowH - 2), 10, 10);

            var box = new Rect(10, y + 9, 20, 20);
            if (g.Icon != null) dc.DrawImage(g.Icon, box);
            else
            {
                dc.DrawRoundedRectangle(Theme.Track, null, box, 5, 5);
                var l = Ui.Ft(g.Name.Length > 0 ? g.Name.Substring(0, 1).ToUpperInvariant() : "?", Theme.Semi, 11, Theme.Dim, 0, ppd);
                dc.DrawText(l, new Point(20 - l.Width / 2, y + 19 - l.Height / 2));
            }

            var name = Ui.Ft(g.Name, Theme.Regular, 13, Theme.Text, g.Members.Count > 1 ? 210 : 245, ppd);
            dc.DrawText(name, new Point(40, y + 19 - name.Height / 2));
            if (g.Members.Count > 1)
            {
                var n = Ui.Ft(g.Members.Count.ToString(), Theme.Semi, 10.5, Theme.Dim, 0, ppd);
                double nx = 40 + name.WidthIncludingTrailingWhitespace + 8;
                dc.DrawRoundedRectangle(Theme.Track, null, new Rect(nx, y + 11.5, n.Width + 10, 15), 7.5, 7.5);
                dc.DrawText(n, new Point(nx + 5, y + 19 - n.Height / 2));
            }

            // Tint behind a number grows with how heavy it is, so the culprit stands out at a glance.
            Cell(dc, (g.Cpu * 100).ToString("0.0") + "%", XCpu, y, Theme.Cpu, Math.Min(1, g.Cpu / 0.25), g.Cpu < 0.0005, ppd);
            Cell(dc, Ui.Bytes(g.Memory), XMem, y, Theme.Mem, Math.Min(1, g.Memory / 2e9), false, ppd);
            Cell(dc, g.DiskRate < 1024 ? "0" : Ui.Bytes(g.DiskRate) + "/s", XDisk, y, Theme.Disk, Math.Min(1, g.DiskRate / 50e6), g.DiskRate < 1024, ppd);

            Pending p;
            if (pending.TryGetValue(g.Key, out p) && p.Until < DateTime.UtcNow) { pending.Remove(g.Key); p = null; }
            if (p != null)
            {
                bool on = over && hotPart == 2;
                dc.DrawRoundedRectangle(on ? Theme.Danger : DangerBg, null, EndRect(y, true), 9, 9);
                var t = Ui.Ft(p.Force ? "Force" : "End?", Theme.Semi, 11.5, on ? Theme.Solid(0xFF16090A) : Theme.Danger, 0, ppd);
                var r = EndRect(y, true);
                dc.DrawText(t, new Point(r.X + (r.Width - t.Width) / 2, y + 19 - t.Height / 2));
            }
            else if (over)
            {
                if (g.Path != null) Button(dc, "folder", new Rect(XFolder, y + 5, 28, 28), hotPart == 1, Theme.Text);
                if (!g.Protected) Button(dc, "x", EndRect(y, false), hotPart == 2, Theme.Danger);
                else
                {
                    Glyph.Draw(dc, "lock", new Rect(XEnd + 6, y + 11, 16, 16), Theme.Faint);
                }
            }
        }

        static Rect EndRect(double y, bool wide) { return wide ? new Rect(XFolder + 4, y + 6, 56, 26) : new Rect(XEnd, y + 5, 28, 28); }

        static void Button(DrawingContext dc, string glyph, Rect r, bool on, Brush hotBrush)
        {
            if (on) dc.DrawRoundedRectangle(HotBtn, null, r, 8, 8);
            Glyph.Draw(dc, glyph, new Rect(r.X + 6, r.Y + 6, 16, 16), on ? hotBrush : Theme.Dim);
        }

        static void Cell(DrawingContext dc, string s, double right, double y, Color c, double heat, bool idle, double ppd)
        {
            if (heat > 0.02)
                dc.DrawRoundedRectangle(Theme.Solid(Theme.Alpha(c, 0.07 + 0.38 * heat)), null, new Rect(right - 68, y + 7, 74, 24), 7, 7);
            var t = Ui.Ft(s, Theme.Regular, 12, idle ? Theme.Faint : Theme.Text, 0, ppd);
            dc.DrawText(t, new Point(right - t.Width, y + 19 - t.Height / 2));
        }

        // ---- input ---------------------------------------------------------------------------

        void Hit()
        {
            int oldHot = hot, oldPart = hotPart;
            hot = -1;
            hotPart = 0;
            if (mouse.X >= 0)
            {
                if (mouse.Y < Head)
                {
                    var s = mouse.X < 260 ? SortBy.Name : mouse.X < XCpu + 8 ? SortBy.Cpu : mouse.X < XMem + 8 ? SortBy.Memory : mouse.X < XDisk + 8 ? SortBy.Disk : (SortBy)(-1);
                    if ((int)s >= 0) hotPart = 10 + (int)s;
                }
                else
                {
                    int i = (int)((mouse.Y - Head + scroll.Value) / RowH);
                    if (i >= 0 && i < rows.Count)
                    {
                        hot = i;
                        double y = Head + i * RowH - scroll.Value;
                        bool wide = pending.ContainsKey(rows[i].Key);
                        if (!rows[i].Protected && EndRect(y, wide).Contains(mouse)) hotPart = 2;
                        else if (!wide && rows[i].Path != null && new Rect(XFolder, y + 5, 28, 28).Contains(mouse)) hotPart = 1;
                    }
                }
            }
            Cursor = hotPart > 0 ? Cursors.Hand : null;
            if (oldHot != hot || oldPart != hotPart) InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e) { mouse = e.GetPosition(this); Hit(); }
        protected override void OnMouseLeave(MouseEventArgs e) { mouse = new Point(-1, -1); Hit(); }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            scroll.Target = Math.Max(0, Math.Min(MaxScroll, scroll.Target - e.Delta * 0.65));
            Ticker.Add(Step);
            e.Handled = true;
        }

        bool Step(double dt) { bool m = scroll.Step(dt); Hit(); InvalidateVisual(); return m; }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ClickAt(e.GetPosition(this)); }

        internal void ClickAt(Point p)
        {
            mouse = p;
            Hit();
            if (hotPart >= 10)
            {
                sort = (SortBy)(hotPart - 10);
                frozen.Clear();
                scroll.Snap(0);
                Rebuild();
            }
            else if (hot >= 0 && hotPart == 1)
            {
                try { Process.Start("explorer.exe", "/select,\"" + rows[hot].Path + "\""); } catch (Exception ex) { Log.Write(ex); }
            }
            else if (hot >= 0 && hotPart == 2) EndClicked(rows[hot]);
        }

        async void EndClicked(ProcGroup g)
        {
            Pending p;
            // A question nobody answered in time is asked again, instead of ending the program at once.
            if (!pending.TryGetValue(g.Key, out p) || p.Until < DateTime.UtcNow)
            {
                pending[g.Key] = new Pending { Until = DateTime.UtcNow.AddSeconds(4) };
                Hit();
                InvalidateVisual();
                return;
            }
            pending.Remove(g.Key);
            var r = await ProcessMonitor.End(g, p.Force);
            if (r == EndResult.Asked)
            {
                // It may be showing "save changes?". Offer the hard way instead of killing it silently.
                pending[g.Key] = new Pending { Until = DateTime.UtcNow.AddSeconds(8), Force = true };
                App.Window.Say("Asked " + g.Name + " to close");
            }
            else App.Window.Say(r == EndResult.Ended ? g.Name + " ended" : r == EndResult.Denied ? "Needs administrator rights" : "It already closed");
            InvalidateVisual();
        }
    }
}
