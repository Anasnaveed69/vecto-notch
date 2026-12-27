using System;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace VectoNotch
{
    /// <summary>Colours, fonts and small factory helpers shared by every page.</summary>
    internal static class Theme
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly Typeface Regular = new Typeface(Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        public static readonly Typeface Semi = new Typeface(Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        public static readonly Brush Text = Solid(0xFFF4F5F7);
        // These five change with the look (glass or solid), so they stay unfrozen and are recoloured in place.
        public static readonly SolidColorBrush Dim = new SolidColorBrush(), Faint = new SolidColorBrush();
        public static readonly SolidColorBrush Card = new SolidColorBrush(), CardHover = new SolidColorBrush();
        public static readonly SolidColorBrush Line = new SolidColorBrush(), Track = new SolidColorBrush();
        public static readonly Brush Danger = Solid(0xFFFF5C5C);

        // One fixed colour per metric, used the same way on every page.
        public static readonly Color Cpu = Rgb(0x5AA2FF), Mem = Rgb(0xB58CFF), Gpu = Rgb(0x4FD69C), Disk = Rgb(0xFFB454), Net = Rgb(0x45D0E6);

        public static readonly Color[] Accents = { Rgb(0x5AA2FF), Rgb(0x4FD69C), Rgb(0xFFB454), Rgb(0xFF7A7A), Rgb(0xB58CFF), Rgb(0xE8EAEE) };

        /// <summary>Deliberately not frozen: changing its colour recolours the whole app instantly.</summary>
        public static readonly SolidColorBrush Accent = new SolidColorBrush(Accents[0]);

        public static ResourceDictionary Res;

        public static void Init()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
            using (var t = new System.IO.StreamReader(s))
                // The styles use a class of this program, whose file has another name in test builds.
                Res = (ResourceDictionary)XamlReader.Parse(t.ReadToEnd().Replace("assembly=THIS", "assembly=" + Assembly.GetExecutingAssembly().GetName().Name));
            Application.Current.Resources = Res;
            ApplyLook();
        }

        /// <summary>On glass, surfaces are light films over the blurred background instead of grey panels.</summary>
        public static void ApplyLook()
        {
            bool g = Settings.Glass;
            Accent.Color = Accents[Settings.Accent];
            Dim.Color = Argb(g ? 0xFFCDD1D9 : 0xFFA3A7B0);
            Faint.Color = Argb(g ? 0xFFA9AEB8 : 0xFF7C808A);
            Card.Color = Argb(g ? 0x17FFFFFF : 0xFF131417);
            CardHover.Color = Argb(g ? 0x29FFFFFF : 0xFF1C1E22);
            Line.Color = Argb(g ? 0x1CFFFFFF : 0xFF22242A);
            Track.Color = Argb(g ? 0x30FFFFFF : 0xFF2A2C33);
            // Styles need their own copies: WPF freezes anything placed in application resources.
            Res["CardBrush"] = Solid(Card.Color);
            Res["CardHoverBrush"] = Solid(CardHover.Color);
            Res["LineBrush"] = Solid(Line.Color);
        }

        static Color Argb(uint v) { return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v); }

        public static Color Rgb(int v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); }

        public static Brush Solid(uint argb)
        {
            return Solid(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        }

        public static SolidColorBrush Solid(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Color Alpha(Color c, double a) { return Color.FromArgb((byte)(255 * a), c.R, c.G, c.B); }
    }

    internal static class Ui
    {
        public static TextBlock Text(string s, double size, Brush brush, bool semi)
        {
            return new TextBlock
            {
                Text = s, FontSize = size, Foreground = brush, FontFamily = Theme.Font,
                FontWeight = semi ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static Glyph Icon(string glyph, double size, Brush brush) { return new Glyph(glyph, size, brush); }

        public static Border Card(UIElement child, double pad)
        {
            return new GlassCard
            {
                Background = Theme.Card, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16), Padding = new Thickness(pad), Child = child
            };
        }

        /// <summary>Borderless icon button. The label doubles as tooltip and screen reader name.</summary>
        public static Button IconButton(string glyph, double size, double box, string label, Action click)
        {
            var b = new Button
            {
                Style = (Style)Theme.Res["Ghost"], Width = box, Height = box,
                Content = Icon(glyph, size, Theme.Dim), ToolTip = label
            };
            AutomationProperties.SetName(b, label);
            b.Click += delegate { click(); };
            return b;
        }

        public static Button TextButton(string text, bool primary, Action click)
        {
            var b = new Button
            {
                Style = (Style)Theme.Res[primary ? "Primary" : "Soft"], Height = 30, Padding = new Thickness(14, 0, 14, 0),
                Content = text, FontFamily = Theme.Font, FontSize = 12, FontWeight = FontWeights.SemiBold
            };
            if (primary) b.Background = Theme.Accent;
            b.Click += delegate { click(); };
            return b;
        }

        public static T At<T>(this T e, int row, int col) where T : UIElement
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, col);
            return e;
        }

        public static T With<T>(this T e, double l, double t, double r, double b) where T : FrameworkElement
        {
            e.Margin = new Thickness(l, t, r, b);
            return e;
        }

        public static void Cols(this Grid g, params double[] w)
        {
            foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = Len(x) });
        }

        public static void Rows(this Grid g, params double[] h)
        {
            foreach (var x in h) g.RowDefinitions.Add(new RowDefinition { Height = Len(x) });
        }

        /// <summary>Positive = pixels, 0 = auto, negative = star weight.</summary>
        static GridLength Len(double x)
        {
            return x > 0 ? new GridLength(x) : x == 0 ? GridLength.Auto : new GridLength(-x, GridUnitType.Star);
        }

        public static FormattedText Ft(string s, Typeface face, double size, Brush brush, double maxWidth, double ppd)
        {
            var f = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush, ppd);
            if (maxWidth > 0)
            {
                f.MaxTextWidth = maxWidth;
                f.MaxLineCount = 1;
                f.Trimming = TextTrimming.CharacterEllipsis;
            }
            return f;
        }

        public static string Bytes(double b)
        {
            if (b >= 1024.0 * 1024 * 1024) return (b / 1024 / 1024 / 1024).ToString("0.0") + " GB";
            if (b >= 1024 * 1024) return (b / 1024 / 1024).ToString(b >= 100.0 * 1024 * 1024 ? "0" : "0.0") + " MB";
            return (b / 1024).ToString("0") + " KB";
        }

        public static string Time(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return t.TotalHours >= 1
                ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                : string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        /// <summary>First letters. Some languages have day names of a single one.</summary>
        public static string Start(string s, int n) { return s.Length <= n ? s : s.Substring(0, n); }

        public static string Clock(DateTime t) { return t.ToString(Settings.Clock24 ? "HH:mm" : "h:mm", CultureInfo.InvariantCulture); }
    }
}
