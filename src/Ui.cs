// VTZ Start - shared UI building blocks (code-only WPF: no XAML compilation step is needed to build).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace VTZStart
{
    internal static class Ui
    {
        public static readonly FontFamily Icons = new FontFamily("Segoe MDL2 Assets");

        public static TextBlock Glyph(string g, double size, Brush fg)
        {
            var t = new TextBlock { Text = g, FontFamily = Icons, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (fg != null) t.Foreground = fg;
            return t;
        }

        public static TextBlock Label(string s, double size, Brush fg, FontWeight w)
        {
            var t = new TextBlock { Text = s, FontSize = size, FontWeight = w, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            if (fg != null) t.Foreground = fg;
            return t;
        }

        public static SolidColorBrush B(string hex) { return Col.Brush(hex); }
        public static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static LinearGradientBrush Grad(Color a, Color b, double angleDeg)
        {
            double r = angleDeg * Math.PI / 180, cx = Math.Cos(r) / 2, cy = Math.Sin(r) / 2;
            return new LinearGradientBrush(a, b, new Point(0.5 - cx, 0.5 - cy), new Point(0.5 + cx, 0.5 + cy));
        }

        /// <summary>Spectrum brush; animate its RelativeTransform (TranslateTransform.X 0..1) for the "RGB" effect.</summary>
        public static LinearGradientBrush Rainbow(out TranslateTransform shift)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), SpreadMethod = GradientSpreadMethod.Repeat };
            for (int i = 0; i <= 6; i++) g.GradientStops.Add(new GradientStop(Col.FromHsv(i * 60, 0.85, 1), i / 6.0));
            shift = new TranslateTransform();
            g.RelativeTransform = shift;
            return g;
        }

        public static Geometry RoundRect(Rect r, double tl, double tr, double br, double bl)
        {
            double m = Math.Min(r.Width, r.Height) / 2;
            tl = Math.Min(tl, m); tr = Math.Min(tr, m); br = Math.Min(br, m); bl = Math.Min(bl, m);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(r.Left + tl, r.Top), true, true);
                c.LineTo(new Point(r.Right - tr, r.Top), true, false);
                c.ArcTo(new Point(r.Right, r.Top + tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(r.Right, r.Bottom - br), true, false);
                c.ArcTo(new Point(r.Right - br, r.Bottom), new Size(br, br), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(r.Left + bl, r.Bottom), true, false);
                c.ArcTo(new Point(r.Left, r.Bottom - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(r.Left, r.Top + tl), true, false);
                c.ArcTo(new Point(r.Left + tl, r.Top), new Size(tl, tl), 0, false, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        public static Geometry Shape(string shape, double s)
        {
            Geometry g;
            switch (shape)
            {
                case "rounded": g = new RectangleGeometry(new Rect(0, 0, s, s), s * 0.24, s * 0.24); break;
                case "square": g = new RectangleGeometry(new Rect(0, 0, s, s), s * 0.05, s * 0.05); break;
                case "hexagon": g = Poly(new[] { new Point(s / 2, 0), new Point(s * 0.933, s * 0.25), new Point(s * 0.933, s * 0.75), new Point(s / 2, s), new Point(s * 0.067, s * 0.75), new Point(s * 0.067, s * 0.25) }); break;
                case "diamond": g = Poly(new[] { new Point(s / 2, 0), new Point(s, s / 2), new Point(s / 2, s), new Point(0, s / 2) }); break;
                default: g = new EllipseGeometry(new Rect(0, 0, s, s)); break;
            }
            g.Freeze();
            return g;
        }

        static Geometry Poly(Point[] pts)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(pts[0], true, true); c.PolyLineTo(pts.Skip(1).ToList(), true, true); }
            return g;
        }

        public static DropShadowEffect Shadow(Color c, double blur, double depth, double opacity)
        {
            return new DropShadowEffect { Color = c, BlurRadius = blur, ShadowDepth = depth, Opacity = opacity, Direction = 270, RenderingBias = RenderingBias.Performance };
        }

        /// <summary>Text drawn as geometry: real outline, continuous gradients and letter spacing (WPF TextBlock has none).</summary>
        public static FrameworkElement StyledText(string text, FontFamily ff, double size, FontWeight weight, Brush fill, double spacing,
                                                  Brush outline, double outlineW, bool shadow, double glow, Color glowColor, bool effects)
        {
            if (string.IsNullOrEmpty(text)) text = " ";
            var tf = new Typeface(ff, FontStyles.Normal, weight, FontStretches.Normal);
            var culture = CultureInfo.CurrentUICulture;
            Geometry geo; double width, height;
            if (Math.Abs(spacing) < 0.01)
            {
                var ft = new FormattedText(text, culture, FlowDirection.LeftToRight, tf, size, Brushes.White, 1.0);
                geo = ft.BuildGeometry(new Point(0, 0)); width = ft.WidthIncludingTrailingWhitespace; height = ft.Height;
            }
            else
            {
                var grp = new GeometryGroup(); double x = 0; height = size * 1.3;
                foreach (char ch in text)
                {
                    var ft = new FormattedText(ch.ToString(), culture, FlowDirection.LeftToRight, tf, size, Brushes.White, 1.0);
                    grp.Children.Add(ft.BuildGeometry(new Point(x, 0)));
                    x += ft.WidthIncludingTrailingWhitespace + spacing;
                    height = Math.Max(height, ft.Height);
                }
                geo = grp; width = Math.Max(1, x - spacing);
            }
            if (geo.CanFreeze) geo.Freeze();
            var canvas = new Canvas { Width = Math.Max(1, width), Height = Math.Max(1, height) };
            if (outlineW > 0 && outline != null)
                canvas.Children.Add(new Path { Data = geo, Fill = outline, Stroke = outline, StrokeThickness = outlineW * 2, StrokeLineJoin = PenLineJoin.Round });
            canvas.Children.Add(new Path { Data = geo, Fill = fill });
            FrameworkElement result = canvas;
            if (effects && shadow) canvas.Effect = Shadow(Colors.Black, 10, 2, 0.45);
            if (effects && glow > 0)
            {
                var wrap = new Grid();
                wrap.Children.Add(canvas);
                wrap.Effect = Shadow(glowColor, 6 + 30 * glow, 0, Math.Min(1, 0.45 + glow));
                result = wrap;
            }
            return result;
        }

        public static IEasingFunction Ease(string name, bool easeOut)
        {
            EasingMode mode = easeOut ? EasingMode.EaseOut : EasingMode.EaseIn;
            switch (name)
            {
                case "cubic": return new CubicEase { EasingMode = mode };
                case "quint": return new QuinticEase { EasingMode = mode };
                case "back": return new BackEase { EasingMode = mode, Amplitude = 0.35 };
                case "spring": return new ElasticEase { EasingMode = mode, Oscillations = 1, Springiness = 6 };
            }
            return null;
        }

        public static T ParseXaml<T>(string xaml) where T : class
        {
            return XamlReader.Parse(xaml) as T;
        }

        public const string XNs = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

        /// <summary>Slim dark scrollbar shared by the menu and the studio.</summary>
        public static Style ScrollBarStyle(string thumb)
        {
            return ParseXaml<Style>(
"<Style TargetType='ScrollBar' " + XNs + ">" +
"<Setter Property='Width' Value='6'/><Setter Property='MinWidth' Value='6'/><Setter Property='Background' Value='Transparent'/>" +
"<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>" +
"<Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
"<Border CornerRadius='3' Background='" + thumb + "'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>" +
"</ControlTemplate></Setter.Value></Setter></Style>");
        }

        public static Style ListItemStyle(string hover, string selected)
        {
            return ParseXaml<Style>(
"<Style TargetType='ListBoxItem' " + XNs + ">" +
"<Setter Property='Padding' Value='4,0'/><Setter Property='Margin' Value='0,1'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
"<Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='IsEnabled' Value='{Binding Selectable}'/>" +
"<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>" +
"<Border x:Name='Bd' Background='Transparent' CornerRadius='10' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border>" +
"<ControlTemplate.Triggers>" +
"<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='" + hover + "'/></Trigger>" +
"<Trigger Property='IsSelected' Value='True'><Setter TargetName='Bd' Property='Background' Value='" + selected + "'/></Trigger>" +
"</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
        }

        public static void Animate(IAnimatable target, DependencyProperty dp, double to, double ms, IEasingFunction ease)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Math.Max(1, ms))) { EasingFunction = ease };
            target.BeginAnimation(dp, a);
        }
    }

    /// <summary>Dark, rounded context menu built from a Popup (the stock ContextMenu is light-themed on Windows 10).</summary>
    internal static class PopupMenu
    {
        public class Item
        {
            public string Text, Glyph; public Action Do; public bool Separator, Danger;
            public Item(string glyph, string text, Action a) { Glyph = glyph; Text = text; Do = a; }
            public static Item Sep() { return new Item(null, null, null) { Separator = true }; }
        }

        public static Popup Show(UIElement anchor, IEnumerable<Item> items, string bg, string fg, string hover)
        {
            return Show(anchor, items, bg, fg, hover, false);
        }

        public static Popup Show(UIElement anchor, IEnumerable<Item> items, string bg, string fg, string hover, bool compact)
        {
            var panel = new StackPanel { MinWidth = 220 };
            var popup = new Popup { AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.MousePoint, PlacementTarget = anchor, PopupAnimation = PopupAnimation.Fade };
            foreach (var it in items)
            {
                if (it.Separator) { panel.Children.Add(new Border { Height = 1, Margin = new Thickness(8, compact ? 3 : 4, 8, compact ? 3 : 4), Background = Ui.B("#22FFFFFF") }); continue; }
                var row = new Grid { Margin = new Thickness(0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var fgB = it.Danger ? Ui.B("#FFFF8A8A") : Ui.B(fg);
                if (!string.IsNullOrEmpty(it.Glyph)) row.Children.Add(Ui.Glyph(it.Glyph, 14, fgB));
                var t = Ui.Label(it.Text, 13.5, fgB, FontWeights.Normal); Grid.SetColumn(t, 1); row.Children.Add(t);
                var b = new Border { Child = row, Padding = compact ? new Thickness(6, 5, 14, 5) : new Thickness(6, 8, 14, 8), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                var hoverB = Ui.B(hover);
                b.MouseEnter += delegate { b.Background = hoverB; };
                b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
                var act = it.Do;
                b.MouseLeftButtonUp += delegate { popup.IsOpen = false; if (act != null) act(); };
                panel.Children.Add(b);
            }
            // long menus scroll instead of running off the screen
            var scroller = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = Math.Max(240, SystemParameters.WorkArea.Height - 60), Focusable = false };
            popup.Child = new Border
            {
                Child = scroller, Background = Ui.B(bg), BorderBrush = Ui.B("#2AFFFFFF"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(6), Margin = new Thickness(12),
                Effect = Ui.Shadow(Colors.Black, 18, 4, 0.5)
            };
            System.Windows.Documents.TextElement.SetFontFamily(popup.Child, new FontFamily("Segoe UI"));
            popup.IsOpen = true;
            return popup;
        }
    }

    /// <summary>Lightweight slider (the stock WPF slider looks out of place on a dark glass UI).</summary>
    public class VSlider : Grid
    {
        public double Min = 0, Max = 100, Step = 1;
        double value;
        public event Action<double> Changed;
        public event Action DragStarted, DragCompleted;
        readonly Border track, fill; readonly Border thumb;
        readonly double thumbSize;

        public VSlider(Brush accent, Brush trackBrush, double thickness, double thumbD)
        {
            thumbSize = thumbD;
            Height = thumbD + 6; Background = Brushes.Transparent; Cursor = Cursors.Hand; Focusable = true; MinWidth = 60;
            FocusVisualStyle = null;
            track = new Border { Height = thickness, CornerRadius = new CornerRadius(thickness / 2), Background = trackBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(thumbD / 2, 0, thumbD / 2, 0) };
            fill = new Border { Height = thickness, CornerRadius = new CornerRadius(thickness / 2), Background = accent, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(thumbD / 2, 0, 0, 0) };
            thumb = new Border { Width = thumbD, Height = thumbD, CornerRadius = new CornerRadius(thumbD / 2), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Effect = Ui.Shadow(Colors.Black, 6, 1, 0.35) };
            Children.Add(track); Children.Add(fill); Children.Add(thumb);
            SizeChanged += delegate { Layout(); };
            MouseLeftButtonDown += (s, e) => { Focus(); CaptureMouse(); var h = DragStarted; if (h != null) h(); FromMouse(e.GetPosition(this).X); e.Handled = true; };
            MouseMove += (s, e) => { if (IsMouseCaptured) FromMouse(e.GetPosition(this).X); };
            MouseLeftButtonUp += (s, e) => { if (IsMouseCaptured) { ReleaseMouseCapture(); var h = DragCompleted; if (h != null) h(); } };
            MouseWheel += (s, e) => { var h = DragStarted; if (h != null) h(); Set(value + (e.Delta > 0 ? Step : -Step), true); e.Handled = true; };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Left || e.Key == Key.Down) { Set(value - Step, true); e.Handled = true; }
                else if (e.Key == Key.Right || e.Key == Key.Up) { Set(value + Step, true); e.Handled = true; }
            };
        }

        public double Value { get { return value; } }

        void FromMouse(double x)
        {
            double w = ActualWidth - thumbSize;
            if (w <= 0) return;
            double r = Math.Max(0, Math.Min(1, (x - thumbSize / 2) / w));
            Set(Min + r * (Max - Min), true);
        }

        public void Set(double v, bool notify)
        {
            if (Step > 0) v = Math.Round((v - Min) / Step) * Step + Min;
            v = Math.Max(Min, Math.Min(Max, v));
            bool changed = Math.Abs(v - value) > 1e-9;
            value = v;
            Layout();
            if (notify && changed) { var h = Changed; if (h != null) h(v); }
        }

        void Layout()
        {
            double w = Math.Max(0, ActualWidth - thumbSize);
            double r = Max > Min ? (value - Min) / (Max - Min) : 0;
            fill.Width = Math.Max(0, w * r);
            thumb.Margin = new Thickness(w * r, 0, 0, 0);
        }
    }

    /// <summary>Row model for the virtualized lists (all apps, search results).</summary>
    public class Row
    {
        public string Name { get; set; }
        public string Sub { get; set; }
        public string Glyph { get; set; }
        public bool Header { get; set; }
        public bool Selectable { get { return !Header; } }
        public bool IsApp { get; set; }
        public string Parsing { get; set; }
        public string Override { get; set; }
        public double IconSize { get; set; }
        public double RowHeight { get; set; }
        public double FontSize { get; set; }
        public double GlyphSize { get { return IconSize * 0.62; } }
        public Visibility IconVis { get { return string.IsNullOrEmpty(Parsing) ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility GlyphVis { get { return string.IsNullOrEmpty(Parsing) ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility SubVis { get { return string.IsNullOrEmpty(Sub) ? Visibility.Collapsed : Visibility.Visible; } }
        public object Payload;
    }

    /// <summary>Image that loads its icon asynchronously for a recycled list row.</summary>
    public class AsyncIcon : Image
    {
        public static readonly DependencyProperty RowProperty = DependencyProperty.Register("Row", typeof(Row), typeof(AsyncIcon), new PropertyMetadata(null, OnRowChanged));
        public Row Row { get { return (Row)GetValue(RowProperty); } set { SetValue(RowProperty, value); } }

        public AsyncIcon() { Stretch = Stretch.Uniform; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }

        static void OnRowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var me = (AsyncIcon)d; var r = e.NewValue as Row;
            me.Source = null;
            if (r == null || string.IsNullOrEmpty(r.Parsing)) return;
            IconService.Request(r.Parsing, r.IsApp, IconBucket(r.IconSize), r.Override, delegate(ImageSource src) { if (me.Row == r) me.Source = src; });
        }

        public static int IconBucket(double size)
        {
            double want = size * 1.5;
            foreach (int b in new[] { 32, 48, 64, 96, 128, 256 }) if (b >= want) return b;
            return 256;
        }
    }

    public class RowSelector : DataTemplateSelector
    {
        public DataTemplate Item, Header;
        public override DataTemplate SelectTemplate(object item, DependencyObject container)
        {
            var r = item as Row;
            return r != null && r.Header ? Header : Item;
        }
    }
}
