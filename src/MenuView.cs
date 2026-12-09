// VTZ Start - the menu itself. The same control renders the real menu and the live preview inside VTZ Studio,
// so the preview always reflects exactly what the menu will show.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace VTZStart
{
    public class MenuContext
    {
        public VtzConfig Cfg;
        public bool Edit;
        public bool Performance;
        public Action<AppEntry> Launch;
        public Action<string> OpenTarget;
        public Action<string> Power;
        public Action<string, string, bool> RunTool;  // file, args, as admin (logo menu)
        public Action<string> OpenStudio;      // category to open
        public Action<string> ApplyTheme;
        public Action SaveUser;                // persist pinned/hidden/icon changes
        public Action Rebuild;                 // rebuild after a structural change
        public Action<Action> Modal;           // run a dialog without the menu closing
        public Action<string> EditSelect;      // studio: region clicked -> category
        public Action<DecorElement> ElementSelected;
        public Action<DecorElement> ElementChanged;
        public string SelectedElementId;
        public MediaCtl Media;
    }

    public class MenuView : Grid
    {
        readonly MenuContext ctx; readonly VtzConfig cfg; readonly ThemeData T;
        readonly bool fx, anim; // effects allowed (not performance mode), animations allowed
        readonly List<Tuple<IAnimatable, DependencyProperty, AnimationTimeline>> loops = new List<Tuple<IAnimatable, DependencyProperty, AnimationTimeline>>();
        readonly List<Action> onOpen = new List<Action>();
        readonly List<DispatcherTimer> timers = new List<DispatcherTimer>();
        Brush text, text2, accent, card, cardBorder, hover, selected;
        Grid surface, mainArea; ContentControl mainContent; TextBlock mainTitle, mainTitleGlyph; Border mainLink; TextBlock mainLinkText;
        TextBox search; TextBlock searchHint; ListBox list; DispatcherTimer searchDebounce;
        string view = "home";
        StackPanel sidebarPanel; bool favoritesOpen = true;
        Canvas decor;
        public Grid Frame { get { return surface; } }
        public double ShadowPad { get; private set; }

        public MenuView(MenuContext c)
        {
            ctx = c; cfg = c.Cfg; T = cfg.Theme;
            fx = !c.Performance;
            anim = T.Anim.Enabled && !c.Performance;
            AnimImage.AnimationsAllowed = !c.Performance;
            text = Ui.B(T.Layout.TextColor); text2 = Ui.B(T.Layout.SecondaryText); accent = Ui.B(T.Layout.AccentColor);
            card = Ui.B(T.Layout.CardColor); cardBorder = Ui.B(T.Layout.CardBorder); hover = Ui.B(T.Layout.HoverColor); selected = Ui.B(T.Layout.SelectedColor);
            Resources.Add(typeof(ScrollBar), Ui.ScrollBarStyle("#40FFFFFF"));
            System.Windows.Documents.TextElement.SetFontFamily(this, FontManager.Get(T.Layout.FontFamily));
            System.Windows.Documents.TextElement.SetForeground(this, text);
            UseLayoutRounding = true;
            Build();
            IsVisibleChanged += delegate { if (IsVisible) StartLoops(); else StopLoops(); };
            Unloaded += delegate { StopLoops(); };
        }

        // ------------------------------------------------------------------ structure
        void Build()
        {
            var f = T.Frame;
            double W = f.Width, H = f.Height;
            bool translucent = T.Background.Material != "none";
            ShadowPad = (fx && !translucent) ? Math.Min(60, Math.Max(f.ShadowSize, f.GlowSize) * 1.2) : (fx && f.GlowSize > 0 ? Math.Min(60, f.GlowSize * 1.2) : 0);
            Width = W + ShadowPad * 2; Height = H + ShadowPad * 2;

            // Outer shadow / glow, clipped so it never darkens a translucent menu from below.
            if (ShadowPad > 0)
            {
                var host = new Grid { IsHitTestVisible = false };
                var outer = new RectangleGeometry(new Rect(0, 0, Width, Height));
                var inner = Ui.RoundRect(new Rect(ShadowPad, ShadowPad, W, H), f.RadiusTL, f.RadiusTR, f.RadiusBR, f.RadiusBL);
                host.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner);
                var rad = new CornerRadius(f.RadiusTL, f.RadiusTR, f.RadiusBR, f.RadiusBL);
                if (f.ShadowSize > 0 && f.ShadowOpacity > 0 && !translucent)
                    host.Children.Add(new Border { Margin = new Thickness(ShadowPad), CornerRadius = rad, Background = Brushes.Black, Effect = Ui.Shadow(Col.Parse(f.ShadowColor), f.ShadowSize, f.ShadowSize / 4, f.ShadowOpacity) });
                if (f.GlowSize > 0)
                    host.Children.Add(new Border { Margin = new Thickness(ShadowPad), CornerRadius = rad, Background = Brushes.Black, Effect = Ui.Shadow(Col.Parse(f.GlowColor), f.GlowSize, 0, 1) });
                Children.Add(host);
            }

            surface = new Grid { Width = W, Height = H, Margin = new Thickness(ShadowPad), ClipToBounds = true };
            surface.Clip = Ui.RoundRect(new Rect(0, 0, W, H), f.RadiusTL, f.RadiusTR, f.RadiusBR, f.RadiusBL);
            Children.Add(surface);

            surface.Children.Add(BuildBackground());
            EditHit(surface, "Background");
            if (T.Profile.ShowHeader && T.Profile.BannerMode != "none" && T.Profile.BannerHeight > 0) surface.Children.Add(BuildBanner());

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            surface.Children.Add(root);

            double pad = T.Layout.Padding;
            if (T.Profile.ShowHeader) root.Children.Add(BuildHeader());

            var content = new Grid { Margin = new Thickness(pad, T.Profile.ShowHeader ? 0 : pad, pad, 0) };
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(content, 1); root.Children.Add(content);
            if (T.Layout.ShowSearch) content.Children.Add(BuildSearch());
            var body = BuildBody(); Grid.SetRow(body, 1); content.Children.Add(body);

            if (T.Layout.ShowFooter) { var foot = BuildFooter(); Grid.SetRow(foot, 2); root.Children.Add(foot); }

            decor = new Canvas { ClipToBounds = false };
            if (!ctx.Edit) decor.IsHitTestVisible = false;
            foreach (var e in T.Elements.OrderBy(x => x.Z)) decor.Children.Add(BuildElement(e));
            surface.Children.Add(decor);

            var f2 = T.Frame;
            if (f2.BorderThickness > 0)
            {
                Brush bb;
                if (f2.BorderMode == "rgb") { TranslateTransform sh; bb = Ui.Rainbow(out sh); Loop(sh, TranslateTransform.XProperty, 0, 1, 4 / T.Profile.EffectSpeed); }
                else if (f2.BorderMode == "gradient") bb = Ui.Grad(Col.Parse(f2.BorderColor), Col.Parse(f2.BorderColor2), 120);
                else bb = Ui.B(f2.BorderColor);
                surface.Children.Add(new Border
                {
                    BorderThickness = new Thickness(f2.BorderThickness), BorderBrush = bb, IsHitTestVisible = false,
                    CornerRadius = new CornerRadius(f2.RadiusTL, f2.RadiusTR, f2.RadiusBR, f2.RadiusBL)
                });
            }
        }

        void EditHit(FrameworkElement el, string category)
        {
            if (!ctx.Edit || ctx.EditSelect == null) return;
            el.MouseLeftButtonDown += (s, e) => { if (e.Handled) return; ctx.EditSelect(category); e.Handled = true; };
        }

        // ------------------------------------------------------------------ background + banner
        UIElement BuildBackground()
        {
            var b = T.Background;
            var g = new Grid { IsHitTestVisible = true, Background = Brushes.Transparent };
            Color c1 = Col.Parse(b.Color1), c2 = Col.Parse(b.Color2);
            Brush baseBrush;
            if (b.Fill == "linear") baseBrush = Ui.Grad(c1, c2, b.Angle);
            else if (b.Fill == "radial") baseBrush = new RadialGradientBrush(c2, c1) { GradientOrigin = new Point(0.3, 0.2), Center = new Point(0.3, 0.2), RadiusX = 1.1, RadiusY = 1.1 };
            else baseBrush = new SolidColorBrush(c1);
            g.Children.Add(new Rectangle { Fill = baseBrush });

            string path = Paths.Resolve(b.ImagePath);
            if (b.Fill == "image" && !string.IsNullOrEmpty(path) && File.Exists(path))
            {
                var adj = new Adjust { Brightness = b.Brightness, Contrast = b.Contrast, Saturation = b.Saturation };
                int maxDim = (int)Math.Min(cfg.General.GifMaxSize * 2, Math.Max(T.Frame.Width, T.Frame.Height) * 1.5);
                FrameworkElement imgEl;
                if (b.ImageStretch == "Tile")
                {
                    var src = ImageLoader.LoadStatic(path, maxDim, adj);
                    var ib = new ImageBrush(src) { TileMode = TileMode.Tile, Stretch = Stretch.None, ViewportUnits = BrushMappingMode.Absolute, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
                    if (src != null) ib.Viewport = new Rect(0, 0, src.Width * b.ImageZoom, src.Height * b.ImageZoom);
                    imgEl = new Rectangle { Fill = ib };
                }
                else
                {
                    var img = new AnimImage { Stretch = (Stretch)Enum.Parse(typeof(Stretch), b.ImageStretch) };
                    img.HorizontalAlignment = (HorizontalAlignment)Enum.Parse(typeof(HorizontalAlignment), b.AlignX);
                    img.VerticalAlignment = (VerticalAlignment)Enum.Parse(typeof(VerticalAlignment), b.AlignY);
                    img.SetSource(path, maxDim, adj, b.AnimSpeed, b.Loop, fx);
                    img.RenderTransformOrigin = new Point(0.5, 0.5);
                    if (b.ImageZoom > 1) img.RenderTransform = new ScaleTransform(b.ImageZoom, b.ImageZoom);
                    RenderOptions.SetBitmapScalingMode(img, fx ? BitmapScalingMode.HighQuality : BitmapScalingMode.LowQuality);
                    imgEl = img;
                }
                imgEl.Opacity = b.ImageOpacity;
                if (fx && b.ImageBlur > 0)
                {
                    imgEl.Effect = new BlurEffect { Radius = b.ImageBlur, RenderingBias = RenderingBias.Performance };
                    imgEl.Margin = new Thickness(-b.ImageBlur);
                }
                g.Children.Add(imgEl);
            }
            if (b.Darken > 0) g.Children.Add(new Rectangle { Fill = new SolidColorBrush(Color.FromArgb((byte)(b.Darken * 255), 0, 0, 0)) });
            if (Col.Parse(b.OverlayColor).A > 0) g.Children.Add(new Rectangle { Fill = Ui.B(b.OverlayColor) });
            return g;
        }

        UIElement BuildBanner()
        {
            var p = T.Profile;
            var host = new Grid { Height = p.BannerHeight, VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true, IsHitTestVisible = false, Opacity = p.BannerOpacity };
            if (p.BannerMode == "color") host.Children.Add(new Rectangle { Fill = Ui.B(p.BannerColor1) });
            else if (p.BannerMode == "gradient") host.Children.Add(new Rectangle { Fill = Ui.Grad(Col.Parse(p.BannerColor1), Col.Parse(p.BannerColor2), p.BannerAngle) });
            else
            {
                var img = new AnimImage { Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5) };
                img.SetSource(Paths.Resolve(p.BannerPath), (int)Math.Min(cfg.General.GifMaxSize * 2, T.Frame.Width * 1.5), null, 1, true, fx);
                var tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(p.BannerZoom, p.BannerZoom));
                tg.Children.Add(new TranslateTransform(0, p.BannerOffsetY * p.BannerHeight * 0.5));
                img.RenderTransform = tg;
                host.Children.Add(img);
            }
            if (p.BannerFade)
            {
                var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                mask.GradientStops.Add(new GradientStop(Colors.Black, 0));
                mask.GradientStops.Add(new GradientStop(Colors.Black, 0.45));
                mask.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
                host.OpacityMask = mask;
            }
            return host;
        }

        // ------------------------------------------------------------------ header (avatar, name, subtitle)
        UIElement BuildHeader()
        {
            var p = T.Profile;
            var g = new Grid { Height = p.HeaderHeight };
            var cv = new Canvas();
            g.Children.Add(cv);
            EditHit(g, "Perfil");

            if (p.ShowAvatar)
            {
                var av = BuildAvatar();
                Canvas.SetLeft(av, p.AvatarX); Canvas.SetTop(av, p.AvatarY);
                cv.Children.Add(av);
                if (!ctx.Edit) { av.Cursor = Cursors.Hand; av.MouseLeftButtonUp += delegate { ctx.OpenStudio("Perfil"); }; av.ToolTip = "Personalizar perfil"; }
            }

            var block = new StackPanel();
            Canvas.SetLeft(block, p.NameX); Canvas.SetTop(block, p.NameY);
            block.Opacity = p.NameOpacity;
            if (Math.Abs(p.NameRotation) > 0.01) { block.RenderTransform = new RotateTransform(p.NameRotation); }
            var name = BuildName();
            block.Children.Add(name);
            if (!string.IsNullOrEmpty(p.Subtitle)) block.Children.Add(BuildSubtitle());
            cv.Children.Add(block);

            if (p.ShowTopButtons && !ctx.Edit)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 22, T.Layout.Padding, 0) };
                sp.Children.Add(TopButton("\uE70F", "Editar no VTZ Studio", delegate { ctx.OpenStudio("Perfil"); }));
                Border themeBtn = null;
                themeBtn = TopButton("\uE9E9", "Trocar tema", delegate { ThemeQuickMenu(themeBtn); });
                sp.Children.Add(themeBtn);
                g.Children.Add(sp);
            }
            return g;
        }

        Border TopButton(string glyph, string tip, Action click)
        {
            var b = new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(10), Background = Ui.B("#14FFFFFF"), BorderBrush = Ui.B("#24FFFFFF"),
                BorderThickness = new Thickness(1), Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand, ToolTip = tip,
                Child = Ui.Glyph(glyph, 15, text)
            };
            b.MouseEnter += delegate { b.Background = Ui.B("#26FFFFFF"); };
            b.MouseLeave += delegate { b.Background = Ui.B("#14FFFFFF"); };
            b.MouseLeftButtonUp += delegate { click(); };
            return b;
        }

        void ThemeQuickMenu(UIElement anchor)
        {
            var items = new List<PopupMenu.Item>();
            foreach (var t in ThemeStore.All())
            {
                string n = t.Name;
                items.Add(new PopupMenu.Item(n == T.Name ? "\uE73E" : (cfg.User.FavoriteThemes.Contains(n) ? "\uE735" : ""), n, delegate { ctx.ApplyTheme(n); }));
            }
            items.Add(PopupMenu.Item.Sep());
            items.Add(new PopupMenu.Item("\uE790", "Abrir VTZ Studio", delegate { ctx.OpenStudio("Temas"); }));
            PopupMenu.Show(anchor, items, "#F2161B26", T.Layout.TextColor, "#22FFFFFF");
        }

        FrameworkElement BuildAvatar()
        {
            var p = T.Profile; double s = p.AvatarSize;
            var host = new Grid { Width = s, Height = s, Opacity = p.AvatarOpacity, RenderTransformOrigin = new Point(0.5, 0.5) };
            if (Math.Abs(p.AvatarRotation) > 0.01) host.RenderTransform = new RotateTransform(p.AvatarRotation);
            var shape = Ui.Shape(p.AvatarShape, s);
            if (fx && (p.AvatarGlow > 0 || p.AvatarShadow))
            {
                var under = new Path { Data = shape, Fill = Brushes.Black };
                under.Effect = p.AvatarGlow > 0 ? Ui.Shadow(Col.Parse(p.AvatarGlowColor), 10 + 34 * p.AvatarGlow, 0, Math.Min(1, 0.3 + p.AvatarGlow))
                                                : Ui.Shadow(Colors.Black, 14, 3, 0.5);
                host.Children.Add(under);
            }
            var holder = new Grid { Clip = shape };
            string path = Paths.Resolve(p.AvatarPath);
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                var img = new AnimImage { Stretch = Stretch.UniformToFill, RenderTransformOrigin = new Point(0.5, 0.5) };
                img.SetSource(path, (int)Math.Min(cfg.General.GifMaxSize, Math.Max(96, s * 2.5)), null, 1, true, fx);
                var tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(p.AvatarZoom, p.AvatarZoom));
                tg.Children.Add(new TranslateTransform(p.AvatarOffsetX * s / 2, p.AvatarOffsetY * s / 2));
                img.RenderTransform = tg;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                holder.Children.Add(img);
            }
            else
            {
                holder.Children.Add(new Rectangle { Fill = Ui.Grad(Col.Parse(T.Layout.AccentColor), Col.Parse(p.AvatarBorderColor2), 135) });
                string ini = string.Concat((p.Name ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpper(w[0]).ToString()));
                holder.Children.Add(new TextBlock { Text = ini.Length > 0 ? ini : "V", FontSize = s * 0.36, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            }
            host.Children.Add(holder);
            if (p.AvatarBorder > 0)
            {
                Brush ring;
                if (p.AvatarBorderMode == "rgb")
                {
                    var rg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                    for (int i = 0; i <= 6; i++) rg.GradientStops.Add(new GradientStop(Col.FromHsv(i * 60, 0.85, 1), i / 6.0));
                    var rot = new RotateTransform(0, 0.5, 0.5); rg.RelativeTransform = rot;
                    Loop(rot, RotateTransform.AngleProperty, 0, 360, 3 / p.EffectSpeed);
                    ring = rg;
                }
                else if (p.AvatarBorderMode == "gradient")
                {
                    var rg = Ui.Grad(Col.Parse(p.AvatarBorderColor), Col.Parse(p.AvatarBorderColor2), 45);
                    var rot = new RotateTransform(0, 0.5, 0.5); rg.RelativeTransform = rot;
                    Loop(rot, RotateTransform.AngleProperty, 0, 360, 6 / p.EffectSpeed);
                    ring = rg;
                }
                else ring = Ui.B(p.AvatarBorderColor);
                host.Children.Add(new Path { Data = shape, Stroke = ring, StrokeThickness = p.AvatarBorder, IsHitTestVisible = false });
            }
            return host;
        }

        FrameworkElement BuildName()
        {
            var p = T.Profile;
            Brush fill;
            if (p.NameEffect == "gradient") fill = Ui.Grad(Col.Parse(p.NameGrad1), Col.Parse(p.NameGrad2), 0);
            else if (p.NameEffect == "rgb") { TranslateTransform sh; fill = Ui.Rainbow(out sh); Loop(sh, TranslateTransform.XProperty, 0, 1, 3 / p.EffectSpeed); }
            else fill = Ui.B(p.NameColor);
            var el = Ui.StyledText(p.Name, FontManager.Get(p.NameFont), p.NameSize, FontManager.Weight(p.NameWeight), fill, p.NameSpacing,
                                   Ui.B(p.NameOutlineColor), p.NameOutline, p.NameShadow, p.NameGlow, Col.Parse(p.NameGlowColor), fx);
            if (p.NameBreathing && anim)
            {
                var a = new DoubleAnimation(1, 0.55, TimeSpan.FromSeconds(1.6 / p.EffectSpeed)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
                loops.Add(Tuple.Create((IAnimatable)el, UIElement.OpacityProperty, (AnimationTimeline)a));
            }
            if (p.NameTyping && anim)
            {
                double w = el.Width > 0 ? el.Width : 600, h = el.Height > 0 ? el.Height : 80;
                var clip = new RectangleGeometry(new Rect(0, -20, w + 40, h + 40));
                el.Clip = clip;
                int chars = Math.Max(1, p.Name.Length);
                onOpen.Add(delegate
                {
                    var ra = new RectAnimation(new Rect(0, -20, 0, h + 40), new Rect(0, -20, w + 40, h + 40), TimeSpan.FromMilliseconds(chars * 55 / p.EffectSpeed));
                    clip.BeginAnimation(RectangleGeometry.RectProperty, ra);
                });
            }
            return el;
        }

        UIElement BuildSubtitle()
        {
            var p = T.Profile;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 6, 0, 0) };
            if (p.SubtitleLogo) { var logo = Logo(p.SubtitleSize * 1.1); logo.Margin = new Thickness(0, 0, 8, 0); sp.Children.Add(logo); }
            var phrases = p.Subtitle.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            var tb = new TextBlock { Text = phrases.Length > 0 ? phrases[0] : "", FontFamily = FontManager.Get(p.SubtitleFont), FontSize = p.SubtitleSize, Foreground = Ui.B(p.SubtitleColor), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(tb);
            if (phrases.Length > 1)
            {
                int idx = 0;
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(p.PhraseSeconds) };
                t.Tick += delegate
                {
                    idx = (idx + 1) % phrases.Length;
                    if (anim)
                    {
                        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
                        fade.Completed += delegate { tb.Text = phrases[idx]; tb.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220))); };
                        tb.BeginAnimation(UIElement.OpacityProperty, fade);
                    }
                    else tb.Text = phrases[idx];
                };
                timers.Add(t);
            }
            return sp;
        }

        /// <summary>VTZ mark: four rotated squares (original artwork).</summary>
        FrameworkElement Logo(double size)
        {
            var g = new Canvas { Width = 18, Height = 18 };
            var c1 = Col.Parse(T.Layout.AccentColor);
            Func<double, double, double, Path> sq = delegate(double x, double y, double o)
            {
                var path = new Path { Data = Geometry.Parse("M4,0 L8,4 4,8 0,4Z"), Fill = new SolidColorBrush(Col.WithAlpha(c1, o)) };
                Canvas.SetLeft(path, x); Canvas.SetTop(path, y);
                return path;
            };
            g.Children.Add(sq(5, 0, 1)); g.Children.Add(sq(0, 5, 0.75)); g.Children.Add(sq(10, 5, 0.75)); g.Children.Add(sq(5, 10, 0.55));
            return new Viewbox { Width = size, Height = size, Child = g, VerticalAlignment = VerticalAlignment.Center };
        }

        // ------------------------------------------------------------------ search
        UIElement BuildSearch()
        {
            var L = T.Layout;
            var box = new Border
            {
                Height = L.SearchHeight, CornerRadius = new CornerRadius(L.SearchRadius), Background = Ui.B(L.SearchBg),
                BorderBrush = Ui.B(L.SearchBorder), BorderThickness = new Thickness(1.4), Margin = new Thickness(0, 0, 0, L.Spacing + 4)
            };
            if (fx && Col.Parse(L.SearchBorder).A > 120) box.Effect = Ui.Shadow(Col.Parse(L.SearchBorder), 14, 0, 0.35);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(L.SearchHeight * 0.95) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Ui.Glyph("\uE721", 17, text));
            searchHint = new TextBlock { Text = L.SearchHint, Foreground = text2, FontSize = 15.5, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            Grid.SetColumn(searchHint, 1); g.Children.Add(searchHint);
            search = new TextBox
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = text, CaretBrush = accent, FontSize = 15.5,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-2, 0, 16, 0), SelectionBrush = accent
            };
            search.FocusVisualStyle = null;
            Grid.SetColumn(search, 1); g.Children.Add(search);
            box.Child = g;
            if (ctx.Edit) { search.IsHitTestVisible = false; EditHit(box, "Layout"); }
            searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            searchDebounce.Tick += delegate { searchDebounce.Stop(); RunSearch(); };
            search.TextChanged += delegate
            {
                searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                searchDebounce.Stop(); searchDebounce.Start();
            };
            search.PreviewKeyDown += SearchKeys;
            return box;
        }

        void SearchKeys(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Down)
            {
                if (list != null && list.Items.Count > 0 && (view == "search" || view == "apps"))
                {
                    int i = FirstSelectable(0);
                    if (i >= 0) { list.SelectedIndex = i; FocusItem(i); }
                }
                else FocusFirstTile();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (searchDebounce.IsEnabled) { searchDebounce.Stop(); RunSearch(); }
                if (list != null && view == "search")
                {
                    var r = (list.SelectedItem as Row) ?? list.Items.OfType<Row>().FirstOrDefault(x => !x.Header);
                    if (r != null) Activate(r);
                }
                e.Handled = true;
            }
        }

        int FirstSelectable(int from)
        {
            for (int i = from; i < list.Items.Count; i++) { var r = list.Items[i] as Row; if (r != null && !r.Header) return i; }
            return -1;
        }

        void FocusItem(int i)
        {
            list.ScrollIntoView(list.Items[i]);
            list.UpdateLayout();
            var c = list.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;
            if (c != null) c.Focus();
        }

        void RunSearch()
        {
            string q = search.Text;
            if (q.Trim().Length == 0) { ShowView(view == "search" ? "home" : view); return; }
            var results = Search.Run(q, cfg, 40);
            var rows = new List<Row>();
            foreach (var r in results)
            {
                var row = new Row { Name = r.Title, Sub = r.Subtitle, Glyph = r.Glyph ?? "\uE8A5", IconSize = T.Apps.ListIconSize, RowHeight = T.Apps.ListIconSize + 18, FontSize = 14.5, Payload = r };
                if (r.App != null) { row.IsApp = true; row.Parsing = r.App.Id; row.Override = IconOverride(r.App); }
                else if (r.Kind == "folder" || r.Kind == "favorite" || r.Kind == "file") row.Parsing = r.Target;
                rows.Add(row);
            }
            SetList(rows, "Resultados", "\uE721");
            view = "search";
            if (list.Items.Count > 0) list.SelectedIndex = FirstSelectable(0);
        }

        // ------------------------------------------------------------------ body: sidebar + main
        UIElement BuildBody()
        {
            var L = T.Layout;
            var g = new Grid();
            mainArea = BuildMain();
            if (!L.ShowSidebar) { g.Children.Add(mainArea); return g; }
            var side = BuildSidebar();
            var line = new Border { Width = 1, Background = Ui.B("#14FFFFFF"), Margin = new Thickness(L.Spacing, 0, L.Spacing, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = L.SidebarRight ? new GridLength(1, GridUnitType.Star) : new GridLength(L.SidebarWidth) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = L.SidebarRight ? new GridLength(L.SidebarWidth) : new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(side, L.SidebarRight ? 2 : 0); Grid.SetColumn(line, 1); Grid.SetColumn(mainArea, L.SidebarRight ? 0 : 2);
            g.Children.Add(side); g.Children.Add(line); g.Children.Add(mainArea);
            return g;
        }

        UIElement BuildSidebar()
        {
            sidebarPanel = new StackPanel();
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = sidebarPanel, Focusable = false };
            EditHit(sv, "Layout");
            FillSidebar();
            return sv;
        }

        void FillSidebar()
        {
            if (sidebarPanel == null) return;
            sidebarPanel.Children.Clear();
            var homeNav = Nav("\uE80F", "Início", view == "home", delegate { ShowView("home"); });
            SpringLoad(homeNav, "home");
            sidebarPanel.Children.Add(homeNav);
            sidebarPanel.Children.Add(Nav("\uE71D", "Meus Apps", view == "apps", delegate { ShowView("apps"); }));
            if (cfg.User.Recent.Count > 0) sidebarPanel.Children.Add(Nav("\uE81C", "Recentes", view == "recent", delegate { ShowView("recent"); }));
            if (T.Layout.ShowLibraries)
                foreach (var lib in Search.Libraries()) { string tg = lib.Target; sidebarPanel.Children.Add(Nav(lib.Glyph, lib.Name, false, delegate { ctx.OpenTarget(tg); })); }
            if (T.Layout.ShowFavorites)
            {
                sidebarPanel.Children.Add(new Border { Height = 1, Background = Ui.B("#14FFFFFF"), Margin = new Thickness(10, 10, 10, 8) });
                var head = Nav("\uE734", "Favoritos", false, delegate { favoritesOpen = !favoritesOpen; FillSidebar(); });
                var chev = Ui.Glyph(favoritesOpen ? "\uE70D" : "\uE76C", 11, text2);
                chev.HorizontalAlignment = HorizontalAlignment.Right; chev.Margin = new Thickness(0, 0, 10, 0);
                ((Grid)head.Child).Children.Add(chev); Grid.SetColumn(chev, 1);
                sidebarPanel.Children.Add(head);
                if (favoritesOpen)
                    foreach (var f in cfg.User.Favorites) { string tg = f.Target; sidebarPanel.Children.Add(Nav(string.IsNullOrEmpty(f.Glyph) ? "\uE8B7" : f.Glyph, f.Name, false, delegate { ctx.OpenTarget(tg); })); }
            }
        }

        Border Nav(string glyph, string label, bool active, Action click)
        {
            var g = new Grid { Height = 42 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Ui.Glyph(glyph, 17, text));
            var t = Ui.Label(label, 15, text, active ? FontWeights.SemiBold : FontWeights.Normal); Grid.SetColumn(t, 1); g.Children.Add(t);
            var b = new Border { Child = g, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand, Background = active ? selected : Brushes.Transparent, Padding = new Thickness(6, 0, 6, 0) };
            if (active) { b.BorderBrush = accent; b.BorderThickness = new Thickness(3, 0, 0, 0); }
            if (!ctx.Edit)
            {
                b.MouseEnter += delegate { if (!active) b.Background = hover; };
                b.MouseLeave += delegate { if (!active) b.Background = Brushes.Transparent; };
                b.MouseLeftButtonUp += delegate { click(); };
            }
            return b;
        }

        Grid BuildMain()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var head = new Grid { Margin = new Thickness(4, 0, 4, 10), Height = 30 };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            mainTitleGlyph = Ui.Glyph("\uE718", 16, text); mainTitleGlyph.Margin = new Thickness(0, 0, 12, 0);
            mainTitle = Ui.Label("Apps fixos", 17, text, FontWeights.SemiBold);
            left.Children.Add(mainTitleGlyph); left.Children.Add(mainTitle);
            head.Children.Add(left);
            mainLinkText = Ui.Label("Todos os apps  ›", 14.5, accent, FontWeights.Normal);
            mainLink = new Border { Child = mainLinkText, HorizontalAlignment = HorizontalAlignment.Right, Cursor = Cursors.Hand, Background = Brushes.Transparent, Padding = new Thickness(8, 2, 4, 2) };
            if (!ctx.Edit) mainLink.MouseLeftButtonUp += delegate { ShowView(view == "home" ? "apps" : "home"); };
            SpringLoad(mainLink, "home");
            head.Children.Add(mainLink);
            if (!T.Layout.ShowPinnedHeader) head.Visibility = Visibility.Collapsed;
            g.Children.Add(head);

            mainContent = new ContentControl { Focusable = false };
            Grid.SetRow(mainContent, 1); g.Children.Add(mainContent);
            EditHit(mainContent, "Aplicativos");

            if (T.Layout.ShowWidgets)
            {
                var w = BuildWidgets();
                if (w != null) { Grid.SetRow(w, 2); g.Children.Add(w); }
            }
            ShowView("home");
            return g;
        }

        void ShowView(string v)
        {
            view = v;
            if (v == "home")
            {
                mainTitle.Text = "Apps fixos"; mainTitleGlyph.Text = "\uE718"; mainLinkText.Text = "Todos os apps  ›"; mainLink.Visibility = Visibility.Visible;
                mainContent.Content = BuildPinned();
            }
            else if (v == "apps")
            {
                var hidden = new HashSet<string>(cfg.User.Hidden, StringComparer.OrdinalIgnoreCase);
                var rows = new List<Row>(); string letter = null;
                foreach (var a in AppCatalog.Apps)
                {
                    if (hidden.Contains(a.Id)) continue;
                    string l = a.Name.Length > 0 ? Search.Norm(a.Name.Substring(0, 1)).ToUpperInvariant() : "#";
                    if (!char.IsLetter(l[0])) l = "#";
                    if (l != letter) { letter = l; rows.Add(new Row { Name = l, Header = true, RowHeight = 30, FontSize = 13 }); }
                    rows.Add(new Row { Name = a.Name, IsApp = true, Parsing = a.Id, Override = IconOverride(a), IconSize = T.Apps.ListIconSize, RowHeight = T.Apps.ListIconSize + 14, FontSize = 14.5, Payload = a });
                }
                if (rows.Count == 0) rows.Add(new Row { Name = "Carregando aplicativos…", Header = true, RowHeight = 40, FontSize = 14 });
                SetList(rows, "Todos os apps", "\uE71D");
                mainLinkText.Text = "‹  Voltar";
            }
            else if (v == "recent")
            {
                var rows = new List<Row>();
                foreach (var r in cfg.User.Recent)
                {
                    var a = AppCatalog.Find(r.Id);
                    if (a == null || cfg.User.Hidden.Contains(a.Id)) continue;
                    var when = new DateTime(r.Ticks);
                    string sub = when.Date == DateTime.Today ? "Hoje, " + when.ToString("HH:mm") : when.ToString("dd/MM, HH:mm");
                    rows.Add(new Row { Name = a.Name, Sub = sub, IsApp = !AppCatalog.IsFile(a.Id), Parsing = IconParsing(a), Override = IconOverride(a), IconSize = T.Apps.ListIconSize, RowHeight = T.Apps.ListIconSize + 18, FontSize = 14.5, Payload = a });
                }
                SetList(rows, "Recentes", "\uE81C");
            }
            FillSidebar();
        }

        void SetList(List<Row> rows, string title, string glyph)
        {
            mainTitle.Text = title; mainTitleGlyph.Text = glyph;
            mainLinkText.Text = "‹  Voltar"; mainLink.Visibility = Visibility.Visible;
            if (list == null) list = BuildList();
            list.ItemsSource = new ObservableCollection<Row>(rows);
            mainContent.Content = list;
        }

        ListBox BuildList()
        {
            var lb = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = text, Focusable = true };
            lb.ItemContainerStyle = Ui.ListItemStyle(T.Layout.HoverColor, T.Layout.SelectedColor);
            ScrollViewer.SetHorizontalScrollBarVisibility(lb, ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetIsVirtualizing(lb, true);
            VirtualizingPanel.SetVirtualizationMode(lb, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(lb, ScrollUnit.Pixel);
            string item = "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:v='clr-namespace:VTZStart;assembly=VTZStart'>" +
                "<Grid Height='{Binding RowHeight}'><Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>" +
                "<Grid Width='{Binding IconSize}' Height='{Binding IconSize}' Margin='8,0,14,0' VerticalAlignment='Center'>" +
                "<v:AsyncIcon Row='{Binding}' Visibility='{Binding IconVis}'/>" +
                "<TextBlock Text='{Binding Glyph}' FontFamily='Segoe MDL2 Assets' FontSize='{Binding GlyphSize}' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='{Binding GlyphVis}'/></Grid>" +
                "<StackPanel Grid.Column='1' VerticalAlignment='Center'>" +
                "<TextBlock Text='{Binding Name}' FontSize='{Binding FontSize}' TextTrimming='CharacterEllipsis'/>" +
                "<TextBlock Text='{Binding Sub}' FontSize='11.5' Opacity='0.6' TextTrimming='CharacterEllipsis' Visibility='{Binding SubVis}'/></StackPanel></Grid></DataTemplate>";
            string header = "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
                "<TextBlock Text='{Binding Name}' FontSize='{Binding FontSize}' FontWeight='SemiBold' Foreground='" + T.Layout.AccentColor + "' Margin='10,10,0,4'/></DataTemplate>";
            lb.ItemTemplateSelector = new RowSelector { Item = Ui.ParseXaml<DataTemplate>(item), Header = Ui.ParseXaml<DataTemplate>(header) };
            // drag an app (or a file from the search) out of the list onto "Início" / the pinned grid to pin it
            Point? dragStart = null; Row dragRow = null;
            lb.PreviewMouseLeftButtonDown += (s, e) =>
            {
                dragStart = null; dragRow = null;
                if (ctx.Edit) return;
                var c = ItemsControl.ContainerFromElement(lb, e.OriginalSource as DependencyObject) as ListBoxItem;
                if (c != null && c.DataContext is Row) { dragStart = e.GetPosition(lb); dragRow = (Row)c.DataContext; }
            };
            lb.PreviewMouseMove += (s, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || !dragStart.HasValue || dragRow == null) return;
                var p = e.GetPosition(lb);
                if (Math.Abs(p.X - dragStart.Value.X) + Math.Abs(p.Y - dragStart.Value.Y) < 10) return;
                dragStart = null;
                string id = null;
                if (dragRow.Payload is AppEntry) id = ((AppEntry)dragRow.Payload).Id;
                else if (dragRow.Payload is SearchResult)
                {
                    var sr = (SearchResult)dragRow.Payload;
                    if (sr.App != null) id = sr.App.Id;
                    else if (!string.IsNullOrEmpty(sr.Target)) id = AppCatalog.IdForPath(sr.Target);
                }
                dragRow = null;
                if (id == null) return;
                try { DragDrop.DoDragDrop(lb, new DataObject("vtz-app", id), DragDropEffects.Move | DragDropEffects.Link); } catch { }
            };
            lb.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (ctx.Edit) return;
                var c = ItemsControl.ContainerFromElement(lb, e.OriginalSource as DependencyObject) as ListBoxItem;
                if (c != null && c.DataContext is Row) Activate((Row)c.DataContext);
            };
            lb.PreviewMouseRightButtonUp += (s, e) =>
            {
                if (ctx.Edit) return;
                var c = ItemsControl.ContainerFromElement(lb, e.OriginalSource as DependencyObject) as ListBoxItem;
                if (c == null) return;
                var r = c.DataContext as Row;
                if (r != null && r.Payload is AppEntry) AppMenu((AppEntry)r.Payload, c);
                else if (r != null && r.Payload is SearchResult && ((SearchResult)r.Payload).App != null) AppMenu(((SearchResult)r.Payload).App, c);
                e.Handled = true;
            };
            lb.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { var r = lb.SelectedItem as Row; if (r != null) Activate(r); e.Handled = true; }
                else if (e.Key == Key.Up && lb.SelectedIndex <= FirstSelectable(0) && search != null) { search.Focus(); e.Handled = true; }
            };
            return lb;
        }

        void Activate(Row r)
        {
            if (r == null || r.Header || ctx.Edit) return;
            var app = r.Payload as AppEntry;
            var sr = r.Payload as SearchResult;
            if (sr != null && sr.App != null) app = sr.App;
            if (app != null) { ctx.Launch(app); return; }
            if (sr != null) ctx.OpenTarget(sr.Target);
        }

        string IconOverride(AppEntry a)
        {
            string o;
            if (cfg.User.IconOverrides.TryGetValue(a.Id, out o) && !string.IsNullOrEmpty(o)) return o;
            string pack = Paths.Resolve(T.Apps.IconPackPath);
            if (!string.IsNullOrEmpty(pack) && Directory.Exists(pack))
            {
                string bn = Paths.SafeName(a.Name);
                foreach (var ext in new[] { ".png", ".ico", ".jpg" })
                {
                    string f = System.IO.Path.Combine(pack, bn + ext);
                    if (File.Exists(f)) return f;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------ pinned apps
        UIElement BuildPinned()
        {
            var hidden = new HashSet<string>(cfg.User.Hidden, StringComparer.OrdinalIgnoreCase);
            var pins = cfg.User.Pinned.Select(id => AppCatalog.Find(id)).Where(a => a != null && !hidden.Contains(a.Id)).ToList();
            if (pins.Count == 0)
            {
                var empty = new Border
                {
                    Background = Brushes.Transparent, MinHeight = 150, AllowDrop = !ctx.Edit, CornerRadius = new CornerRadius(12),
                    Child = new TextBlock
                    {
                        Text = AppCatalog.Apps.Count == 0 && cfg.User.Pinned.Count > 0 ? "Carregando aplicativos…" : "Nenhum app fixado.\nArraste um app de \"Todos os apps\" (ou da pesquisa) para cá, ou clique com o botão direito em qualquer app, atalho ou arquivo → \"Fixar no VTZ Start\".",
                        Foreground = text2, FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 12, 8, 0)
                    }
                };
                WirePinDrop(empty, -1);
                return empty;
            }
            Panel panel;
            if (T.Apps.PinnedStyle == "list") panel = new StackPanel();
            else panel = new UniformGrid { Columns = T.Apps.Columns, VerticalAlignment = VerticalAlignment.Top };
            foreach (var a in pins) panel.Children.Add(T.Apps.PinnedStyle == "list" ? PinRow(a) : Tile(a));
            KeyboardNavigation.SetDirectionalNavigation(panel, KeyboardNavigationMode.Cycle);
            var sv = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, VerticalAlignment = VerticalAlignment.Top };
            // dropping on the free area of the grid pins at the end
            panel.Background = Brushes.Transparent; sv.Background = Brushes.Transparent; sv.AllowDrop = !ctx.Edit;
            WirePinDrop(sv, -1);
            // "Linhas visíveis": extra pins scroll instead of pushing the widgets away
            var A = T.Apps;
            double rowH = A.PinnedStyle == "list" ? A.ListIconSize + 18 : A.IconSize + 18 + 14 + A.Spacing + (A.ShowLabels ? A.LabelSize * 2.75 + 7 : 0);
            sv.MaxHeight = A.Rows * rowH + 2;
            return sv;
        }

        static string IconParsing(AppEntry a) { return AppCatalog.IsFile(a.Id) ? a.Path : a.Id; }

        static bool HasPinData(IDataObject d) { return d.GetDataPresent("vtz-app") || d.GetDataPresent(DataFormats.FileDrop); }

        static List<string> PinIdsFrom(IDataObject d)
        {
            var ids = new List<string>();
            var app = d.GetData("vtz-app") as string;
            if (!string.IsNullOrEmpty(app)) ids.Add(app);
            else if (d.GetDataPresent(DataFormats.FileDrop))
            {
                var files = d.GetData(DataFormats.FileDrop) as string[];
                if (files != null) foreach (var f in files.Take(40)) { var id = AppCatalog.IdForPath(f); if (id != null) ids.Add(id); }
            }
            return ids;
        }

        /// <summary>Pins (or moves) the dropped items; index -1 = at the end, otherwise before that pin.</summary>
        void PinAt(List<string> ids, string beforeId)
        {
            if (ids.Count == 0) return;
            var pins = cfg.User.Pinned;
            foreach (var id in ids)
            {
                if (beforeId != null && string.Equals(id, beforeId, StringComparison.OrdinalIgnoreCase)) continue;
                int from = pins.FindIndex(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
                if (from >= 0) pins.RemoveAt(from);
                int target = beforeId == null ? -1 : pins.FindIndex(x => string.Equals(x, beforeId, StringComparison.OrdinalIgnoreCase));
                if (target < 0) pins.Add(id); else pins.Insert(Math.Min(target, pins.Count), id);
            }
            ctx.SaveUser();
            ShowView("home");
        }

        void WirePinDrop(FrameworkElement el, int position)
        {
            if (ctx.Edit) return;
            el.DragOver += (s, e) => { if (e.Handled) return; e.Effects = HasPinData(e.Data) ? (e.Data.GetDataPresent("vtz-app") ? DragDropEffects.Move : DragDropEffects.Link) : DragDropEffects.None; e.Handled = true; };
            el.Drop += (s, e) => { if (e.Handled) return; e.Handled = true; PinAt(PinIdsFrom(e.Data), null); };
        }

        /// <summary>Hovering a drag over "Início" (or the Voltar link) jumps to the pinned grid so it can be dropped there.</summary>
        void SpringLoad(FrameworkElement el, string target)
        {
            if (ctx.Edit) return;
            el.AllowDrop = true;
            DispatcherTimer t = null;
            el.DragEnter += (s, e) =>
            {
                if (!HasPinData(e.Data) || view == target) return;
                if (t != null) t.Stop();
                t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(380) };
                t.Tick += delegate { t.Stop(); if (view != target) ShowView(target); };
                t.Start();
            };
            el.DragLeave += delegate { if (t != null) t.Stop(); };
            el.DragOver += (s, e) => { e.Effects = HasPinData(e.Data) ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
            el.Drop += (s, e) => { if (t != null) t.Stop(); e.Handled = true; PinAt(PinIdsFrom(e.Data), null); };
        }

        // ------------------------------------------------------------------ logo menu (like right-clicking Start / Win+X)
        void SystemMenu(UIElement anchor)
        {
            Action<string, string, bool> run = (f, a, adm) => { if (ctx.RunTool != null) ctx.RunTool(f, a, adm); };
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string ps = System.IO.Path.Combine(sys, @"WindowsPowerShell\v1.0\powershell.exe"), cmd = System.IO.Path.Combine(sys, "cmd.exe");
            string wt = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
            var items = new List<PopupMenu.Item>
            {
                new PopupMenu.Item("\uE71D", "Aplicativos e recursos", delegate { run("ms-settings:appsfeatures", null, false); }),
                new PopupMenu.Item("\uE945", "Opções de energia", delegate { run("ms-settings:powersleep", null, false); }),
                new PopupMenu.Item("\uE7C3", "Visualizador de eventos", delegate { run(System.IO.Path.Combine(sys, "eventvwr.msc"), null, false); }),
                new PopupMenu.Item("\uE7F8", "Sistema", delegate { run("ms-settings:about", null, false); }),
                new PopupMenu.Item("\uE772", "Gerenciador de dispositivos", delegate { run(System.IO.Path.Combine(sys, "devmgmt.msc"), null, false); }),
                new PopupMenu.Item("\uE968", "Conexões de rede", delegate { run(System.IO.Path.Combine(sys, "control.exe"), "ncpa.cpl", false); }),
                new PopupMenu.Item("\uEDA2", "Gerenciamento de disco", delegate { run(System.IO.Path.Combine(sys, "diskmgmt.msc"), null, true); }),
                new PopupMenu.Item("\uE977", "Gerenciamento do computador", delegate { run(System.IO.Path.Combine(sys, "compmgmt.msc"), null, true); }),
                PopupMenu.Item.Sep(),
            };
            if (File.Exists(wt))
            {
                items.Add(new PopupMenu.Item("\uE756", "Terminal", delegate { run(wt, null, false); }));
                items.Add(new PopupMenu.Item("\uE7EF", "Terminal (Admin)", delegate { run(wt, null, true); }));
            }
            items.Add(new PopupMenu.Item("\uE756", "Windows PowerShell", delegate { run(ps, null, false); }));
            items.Add(new PopupMenu.Item("\uE7EF", "Windows PowerShell (Admin)", delegate { run(ps, null, true); }));
            items.Add(new PopupMenu.Item("\uE756", "Prompt de Comando", delegate { run(cmd, null, false); }));
            items.Add(new PopupMenu.Item("\uE7EF", "Prompt de Comando (Admin)", delegate { run(cmd, null, true); }));
            items.Add(PopupMenu.Item.Sep());
            items.Add(new PopupMenu.Item("\uE9D9", "Gerenciador de Tarefas", delegate { run(System.IO.Path.Combine(sys, "taskmgr.exe"), null, false); }));
            items.Add(new PopupMenu.Item("\uE713", "Configurações", delegate { run("ms-settings:", null, false); }));
            items.Add(new PopupMenu.Item("\uE80F", "Painel de controle", delegate { run(System.IO.Path.Combine(sys, "control.exe"), null, false); }));
            items.Add(new PopupMenu.Item("\uE767", "Painel de controle de som", delegate { run(System.IO.Path.Combine(sys, "control.exe"), "mmsys.cpl", false); }));
            items.Add(new PopupMenu.Item("\uE995", "Mixer de volume", delegate { run(System.IO.Path.Combine(sys, "SndVol.exe"), null, false); }));
            items.Add(new PopupMenu.Item("\uEC50", "Explorador de Arquivos", delegate { run(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), null, false); }));
            items.Add(new PopupMenu.Item("\uE721", "Pesquisar", delegate { if (search != null) search.Focus(); }));
            items.Add(new PopupMenu.Item("\uE7C4", "Executar", delegate { run(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}", false); }));
            items.Add(PopupMenu.Item.Sep());
            items.Add(new PopupMenu.Item("\uE72E", "Bloquear", delegate { ctx.Power("lock"); }));
            items.Add(new PopupMenu.Item("\uF3B1", "Sair (encerrar sessão)", delegate { ctx.Power("logoff"); }));
            items.Add(new PopupMenu.Item("\uE708", "Suspender", delegate { ctx.Power("sleep"); }));
            items.Add(new PopupMenu.Item("\uE72C", "Reiniciar", delegate { ctx.Power("restart"); }));
            items.Add(new PopupMenu.Item("\uE7E8", "Desligar", delegate { ctx.Power("shutdown"); }) { Danger = true });
            items.Add(PopupMenu.Item.Sep());
            items.Add(new PopupMenu.Item("\uE7F4", "Área de trabalho", delegate { run("::desktop", null, false); }));
            PopupMenu.Show(anchor, items, "#F2161B26", T.Layout.TextColor, "#22FFFFFF", true);
        }

        void FocusFirstTile()
        {
            var sv = mainContent.Content as ScrollViewer;
            if (sv == null) return;
            var p = sv.Content as Panel;
            if (p != null && p.Children.Count > 0) p.Children[0].Focus();
        }

        FrameworkElement Tile(AppEntry a)
        {
            var A = T.Apps;
            var tile = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 8, 4, 6), Margin = new Thickness(A.Spacing / 2), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true, AllowDrop = true, ToolTip = a.Name };
            tile.FocusVisualStyle = null;
            var sp = new StackPanel();
            var plate = new Border
            {
                Width = A.IconSize + 18, Height = A.IconSize + 18, CornerRadius = new CornerRadius(A.PlateRadius), HorizontalAlignment = HorizontalAlignment.Center,
                Background = A.Plate ? Ui.B(A.PlateColor) : Brushes.Transparent, RenderTransformOrigin = new Point(0.5, 0.5)
            };
            var scale = new ScaleTransform(1, 1); plate.RenderTransform = scale;
            var img = new Image { Width = A.IconSize, Height = A.IconSize, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            IconService.Request(IconParsing(a), !AppCatalog.IsFile(a.Id), AsyncIcon.IconBucket(A.IconSize), IconOverride(a), delegate(ImageSource s) { img.Source = s; });
            plate.Child = img; sp.Children.Add(plate);
            if (A.ShowLabels)
                sp.Children.Add(new TextBlock
                {
                    Text = a.Name, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxHeight = A.LabelSize * 2.75, TextTrimming = TextTrimming.CharacterEllipsis,
                    FontSize = A.LabelSize, Foreground = Ui.B(A.LabelColor), Margin = new Thickness(0, 7, 0, 0),
                    FontFamily = string.IsNullOrEmpty(A.LabelFont) ? FontManager.Get(T.Layout.FontFamily) : FontManager.Get(A.LabelFont)
                });
            tile.Child = sp;
            WireTile(tile, plate, scale, a);
            return tile;
        }

        FrameworkElement PinRow(AppEntry a)
        {
            var A = T.Apps;
            var g = new Grid { Height = A.ListIconSize + 16 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var img = new Image { Width = A.ListIconSize, Height = A.ListIconSize, Margin = new Thickness(8, 0, 14, 0) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            IconService.Request(IconParsing(a), !AppCatalog.IsFile(a.Id), AsyncIcon.IconBucket(A.ListIconSize), IconOverride(a), delegate(ImageSource s) { img.Source = s; });
            g.Children.Add(img);
            var t = Ui.Label(a.Name, 14.5, Ui.B(A.LabelColor), FontWeights.Normal); Grid.SetColumn(t, 1); g.Children.Add(t);
            var row = new Border { Child = g, CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true, AllowDrop = true, Margin = new Thickness(0, 1, 0, 1) };
            row.FocusVisualStyle = null;
            var scale = new ScaleTransform(1, 1); img.RenderTransformOrigin = new Point(0.5, 0.5); img.RenderTransform = scale;
            WireTile(row, img, scale, a);
            return row;
        }

        void WireTile(Border tile, FrameworkElement plate, ScaleTransform scale, AppEntry a)
        {
            var A = T.Apps;
            Point? down = null; bool dragging = false;
            Action on = delegate
            {
                if (A.Hover == "none") return;
                tile.Background = hover;
                if (anim && T.Anim.Hover && A.Hover == "scale") { Ui.Animate(scale, ScaleTransform.ScaleXProperty, A.HoverScale, 140, new QuadraticEase()); Ui.Animate(scale, ScaleTransform.ScaleYProperty, A.HoverScale, 140, new QuadraticEase()); }
                if (fx && A.Hover == "glow") plate.Effect = Ui.Shadow(Col.Parse(T.Layout.AccentColor), 18, 0, 0.8);
            };
            Action off = delegate
            {
                tile.Background = tile.IsKeyboardFocused ? selected : Brushes.Transparent;
                if (anim && T.Anim.Hover && A.Hover == "scale") { Ui.Animate(scale, ScaleTransform.ScaleXProperty, 1, 160, new QuadraticEase()); Ui.Animate(scale, ScaleTransform.ScaleYProperty, 1, 160, new QuadraticEase()); }
                plate.Effect = null;
            };
            tile.MouseEnter += delegate { on(); };
            tile.MouseLeave += delegate { off(); };
            tile.GotKeyboardFocus += delegate { tile.Background = selected; };
            tile.LostKeyboardFocus += delegate { tile.Background = tile.IsMouseOver && A.Hover != "none" ? hover : Brushes.Transparent; };
            tile.KeyDown += (s, e) => { if (e.Key == Key.Enter && !ctx.Edit) { ctx.Launch(a); e.Handled = true; } };
            tile.PreviewMouseLeftButtonDown += (s, e) =>
            {
                down = e.GetPosition(this); dragging = false;
                if (anim && T.Anim.Click) { Ui.Animate(scale, ScaleTransform.ScaleXProperty, 0.92, 80, null); Ui.Animate(scale, ScaleTransform.ScaleYProperty, 0.92, 80, null); }
            };
            tile.PreviewMouseMove += (s, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || !down.HasValue) return;
                var p = e.GetPosition(this);
                if (Math.Abs(p.X - down.Value.X) + Math.Abs(p.Y - down.Value.Y) < 8) return;
                down = null; dragging = true;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                tile.Opacity = 0.5;
                try { DragDrop.DoDragDrop(tile, new DataObject("vtz-app", a.Id), DragDropEffects.Move); }
                finally { tile.Opacity = 1; dragging = false; }
            };
            tile.MouseLeftButtonUp += (s, e) =>
            {
                if (anim && T.Anim.Click) { Ui.Animate(scale, ScaleTransform.ScaleXProperty, tile.IsMouseOver && A.Hover == "scale" ? A.HoverScale : 1, 120, null); Ui.Animate(scale, ScaleTransform.ScaleYProperty, tile.IsMouseOver && A.Hover == "scale" ? A.HoverScale : 1, 120, null); }
                if (down.HasValue && !dragging)
                {
                    down = null;
                    if (ctx.Edit) { if (ctx.EditSelect != null) ctx.EditSelect("Aplicativos"); }
                    else ctx.Launch(a);
                    e.Handled = true;
                }
                down = null;
            };
            tile.MouseRightButtonUp += (s, e) => { if (!ctx.Edit) { AppMenu(a, tile); e.Handled = true; } };
            tile.DragOver += (s, e) => { e.Effects = HasPinData(e.Data) ? (e.Data.GetDataPresent("vtz-app") ? DragDropEffects.Move : DragDropEffects.Link) : DragDropEffects.None; tile.Background = hover; e.Handled = true; };
            tile.DragLeave += delegate { tile.Background = Brushes.Transparent; };
            tile.Drop += (s, e) =>
            {
                tile.Background = Brushes.Transparent;
                e.Handled = true;
                var ids = PinIdsFrom(e.Data);
                if (ids.Count == 0 || (ids.Count == 1 && string.Equals(ids[0], a.Id, StringComparison.OrdinalIgnoreCase))) return;
                var pins = cfg.User.Pinned;
                int from = pins.FindIndex(x => string.Equals(x, ids[0], StringComparison.OrdinalIgnoreCase));
                int to = pins.FindIndex(x => string.Equals(x, a.Id, StringComparison.OrdinalIgnoreCase));
                if (to < 0) { PinAt(ids, null); return; }
                // dragging forward lands after the tile, dragging backward (or from outside) lands before it
                if (from >= 0 && from < to)
                {
                    string next = to + 1 < pins.Count ? pins[to + 1] : null;
                    PinAt(ids, next);
                }
                else PinAt(ids, a.Id);
            };
        }

        void AppMenu(AppEntry a, UIElement anchor)
        {
            var pins = cfg.User.Pinned;
            bool pinned = pins.Any(x => string.Equals(x, a.Id, StringComparison.OrdinalIgnoreCase));
            var items = new List<PopupMenu.Item>();
            items.Add(new PopupMenu.Item("\uE768", "Abrir", delegate { ctx.Launch(a); }));
            if (Launcher.CanRunAsAdmin(a)) items.Add(new PopupMenu.Item("\uE7EF", "Executar como administrador", delegate { ctx.Modal(delegate { Launcher.RunAsAdmin(a); }); }));
            if (!string.IsNullOrEmpty(a.Path)) items.Add(new PopupMenu.Item("\uE838", "Abrir local do arquivo", delegate { Launcher.OpenLocation(a.Path); }));
            items.Add(PopupMenu.Item.Sep());
            if (pinned)
            {
                items.Add(new PopupMenu.Item("\uE77A", "Desafixar", delegate { pins.RemoveAll(x => string.Equals(x, a.Id, StringComparison.OrdinalIgnoreCase)); ctx.SaveUser(); ShowView(view); }));
                items.Add(new PopupMenu.Item("\uE74A", "Mover para o início", delegate { pins.RemoveAll(x => string.Equals(x, a.Id, StringComparison.OrdinalIgnoreCase)); pins.Insert(0, a.Id); ctx.SaveUser(); ShowView(view); }));
            }
            else items.Add(new PopupMenu.Item("\uE718", "Fixar no menu", delegate { pins.Add(a.Id); ctx.SaveUser(); ShowView(view); }));
            items.Add(new PopupMenu.Item("\uE8B9", "Alterar ícone…", delegate
            {
                ctx.Modal(delegate
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Imagens|*.png;*.jpg;*.jpeg;*.ico;*.bmp;*.webp", Title = "Ícone para " + a.Name };
                    if (dlg.ShowDialog() != true) return;
                    try
                    {
                        string stored = dlg.FileName.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ? CopyIco(dlg.FileName) : ImageLoader.ImportToLibrary(dlg.FileName);
                        cfg.User.IconOverrides[a.Id] = stored; IconService.InvalidateDisk(a.Id); ctx.SaveUser(); ShowView(view);
                    }
                    catch (Exception ex) { MessageBox.Show("Não foi possível usar esta imagem: " + ex.Message, "VTZ Start"); }
                });
            }));
            if (cfg.User.IconOverrides.ContainsKey(a.Id))
                items.Add(new PopupMenu.Item("\uE777", "Restaurar ícone original", delegate { cfg.User.IconOverrides.Remove(a.Id); IconService.InvalidateDisk(a.Id); ctx.SaveUser(); ShowView(view); }));
            items.Add(new PopupMenu.Item("\uED1A", "Ocultar este app", delegate { if (!cfg.User.Hidden.Contains(a.Id)) cfg.User.Hidden.Add(a.Id); pins.RemoveAll(x => string.Equals(x, a.Id, StringComparison.OrdinalIgnoreCase)); ctx.SaveUser(); ShowView(view); }));
            PopupMenu.Show(anchor, items, "#F2161B26", T.Layout.TextColor, "#22FFFFFF");
        }

        static string CopyIco(string path)
        {
            var fi = new FileInfo(path);
            if (fi.Length > 4 * 1024 * 1024) throw new InvalidDataException("ícone grande demais");
            string dest = System.IO.Path.Combine(Paths.Media, DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Paths.SafeName(fi.Name));
            // .ico files are decoded by WPF's own codec; convert to png once so the loader only deals with validated formats
            var dec = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var best = dec.Frames.OrderByDescending(f => f.PixelWidth).First();
            dest = System.IO.Path.ChangeExtension(dest, ".png");
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(best));
            using (var fs = File.Create(dest)) enc.Save(fs);
            return Paths.Tokenize(dest);
        }

        // ------------------------------------------------------------------ widgets
        UIElement BuildWidgets()
        {
            var W = T.Widgets;
            var cards = new List<FrameworkElement>();
            if (W.Clock) cards.Add(ClockCard());
            if (W.Media) cards.Add(MediaCard());
            if (W.System) cards.Add(SystemCard());
            if (W.Volume) cards.Add(VolumeCard());
            if (W.Disk) cards.Add(DiskCard());
            if (cards.Count == 0) return null;
            var g = new Grid { Margin = new Thickness(0, T.Layout.Spacing, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < cards.Count; i++)
            {
                if (i % 2 == 0) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var c = cards[i];
                c.Margin = new Thickness(i % 2 == 0 ? 0 : T.Layout.Spacing / 2, 0, i % 2 == 0 ? T.Layout.Spacing / 2 : 0, T.Layout.Spacing);
                Grid.SetRow(c, i / 2); Grid.SetColumn(c, i % 2);
                if (i == cards.Count - 1 && i % 2 == 0) { Grid.SetColumnSpan(c, 2); c.Margin = new Thickness(0, 0, 0, T.Layout.Spacing); }
                g.Children.Add(c);
            }
            EditHit(g, "Widgets");
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(W.Seconds ? 1000 : W.IntervalMs) };
            t.Tick += delegate { RefreshWidgets(); };
            timers.Add(t);
            onOpen.Add(RefreshWidgets);
            return g;
        }

        Border Card(UIElement child, double minHeight)
        {
            return new Border
            {
                Child = child, Background = card, BorderBrush = cardBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(T.Layout.CardRadius),
                Padding = new Thickness(18, 14, 18, 14), MinHeight = minHeight, ClipToBounds = true
            };
        }

        TextBlock clockTime, clockDate; static readonly CultureInfo PtBr = new CultureInfo("pt-BR");
        FrameworkElement ClockCard()
        {
            var g = new Grid();
            var wave = new Path
            {
                Data = Geometry.Parse("M0,60 C60,20 120,70 200,30 L200,80 L0,80 Z"), Stretch = Stretch.Fill, Height = 46, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(-18, 0, -18, -14), Opacity = 0.35, IsHitTestVisible = false,
                Fill = Ui.Grad(Col.WithAlpha(Col.Parse(T.Layout.AccentColor), 0.0), Col.Parse(T.Layout.AccentColor), 0)
            };
            g.Children.Add(wave);
            var sp = new StackPanel();
            clockTime = new TextBlock { FontSize = 42, FontWeight = FontWeights.Light, Foreground = text };
            clockDate = new TextBlock { FontSize = 14, Foreground = text, Opacity = 0.85, Margin = new Thickness(0, 2, 0, 0) };
            sp.Children.Add(clockTime); sp.Children.Add(clockDate);
            g.Children.Add(sp);
            var cal = Ui.Glyph("\uE787", 16, text2); cal.HorizontalAlignment = HorizontalAlignment.Right; cal.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(cal);
            UpdateClock();
            return Card(g, 128);
        }

        void UpdateClock()
        {
            if (clockTime == null) return;
            var now = DateTime.Now;
            clockTime.Text = now.ToString(T.Widgets.Clock24 ? (T.Widgets.Seconds ? "HH:mm:ss" : "HH:mm") : (T.Widgets.Seconds ? "h:mm:ss tt" : "h:mm tt"), PtBr);
            string day = now.ToString("dddd", PtBr);
            clockDate.Text = char.ToUpper(day[0]) + day.Substring(1) + ",\n" + now.ToString("d 'de' MMMM 'de' yyyy", PtBr);
        }

        TextBlock mediaTitle, mediaArtist, playGlyph; Border mediaArt; Ellipse mediaDot; int mediaBusy;
        FrameworkElement MediaCard()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            mediaArt = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Top, Background = Ui.Grad(Col.Parse("#FF2B3A67"), Col.Parse(T.Layout.AccentColor), 135) };
            mediaArt.Child = Ui.Glyph("\uE8D6", 24, Brushes.White);
            g.Children.Add(mediaArt);
            var right = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            Grid.SetColumn(right, 1);
            var titleRow = new Grid();
            mediaTitle = Ui.Label("Nada tocando", 15, text, FontWeights.SemiBold);
            mediaDot = new Ellipse { Width = 10, Height = 10, Fill = Ui.B("#FF1DB954"), HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed, Margin = new Thickness(6, 0, 0, 0) };
            titleRow.Children.Add(mediaTitle); titleRow.Children.Add(mediaDot);
            mediaArtist = Ui.Label("", 12.5, text2, FontWeights.Normal);
            right.Children.Add(titleRow); right.Children.Add(mediaArtist);
            var ctl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            ctl.Children.Add(MediaButton("\uE892", 32, false, "TrySkipPreviousAsync"));
            var play = MediaButton("\uE768", 42, true, "TryTogglePlayPauseAsync"); playGlyph = (TextBlock)play.Child;
            ctl.Children.Add(play);
            ctl.Children.Add(MediaButton("\uE893", 32, false, "TrySkipNextAsync"));
            right.Children.Add(ctl);
            g.Children.Add(right);
            return Card(g, 128);
        }

        Border MediaButton(string glyph, double size, bool ring, string method)
        {
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Margin = new Thickness(8, 0, 8, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent, Child = Ui.Glyph(glyph, size * 0.38, text) };
            if (ring) { b.BorderBrush = accent; b.BorderThickness = new Thickness(1.6); }
            b.MouseEnter += delegate { b.Background = hover; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate
            {
                if (ctx.Edit || ctx.Media == null) return;
                var m = ctx.Media;
                ThreadPool.QueueUserWorkItem(delegate { m.Send(method); Thread.Sleep(350); Dispatcher.BeginInvoke(new Action(PollMedia)); });
            };
            return b;
        }

        void PollMedia()
        {
            if (mediaTitle == null || ctx.Media == null || ctx.Edit) return;
            if (Interlocked.Exchange(ref mediaBusy, 1) == 1) return;
            var m = ctx.Media;
            ThreadPool.QueueUserWorkItem(delegate
            {
                MediaCtl.State st = null;
                try { st = m.Poll(); } catch { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    mediaBusy = 0;
                    if (st == null || !st.Has) { mediaTitle.Text = "Nada tocando"; mediaArtist.Text = ""; playGlyph.Text = "\uE768"; mediaDot.Visibility = Visibility.Collapsed; SetArt(null); return; }
                    mediaTitle.Text = st.Title.Length > 0 ? st.Title : "Reproduzindo";
                    mediaArtist.Text = st.Artist;
                    playGlyph.Text = st.Playing ? "\uE769" : "\uE768";
                    mediaDot.Visibility = st.App.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0 ? Visibility.Visible : Visibility.Collapsed;
                    SetArt(st.Thumb);
                }));
            });
        }

        byte[] lastArt;
        void SetArt(byte[] bytes)
        {
            if (bytes == lastArt) return;
            lastArt = bytes;
            if (bytes == null) { mediaArt.Background = Ui.Grad(Col.Parse("#FF2B3A67"), Col.Parse(T.Layout.AccentColor), 135); mediaArt.Child = Ui.Glyph("\uE8D6", 24, Brushes.White); return; }
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit(); bi.StreamSource = new MemoryStream(bytes); bi.DecodePixelWidth = 128; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze();
                mediaArt.Background = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
                mediaArt.Child = null;
            }
            catch { }
        }

        Grid cpuBar, ramBar, diskBar; TextBlock cpuText, ramText, diskText;
        FrameworkElement SystemCard()
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(StatRow("\uE9D9", "CPU", out cpuText, out cpuBar));
            var r2 = StatRow("\uE964", "RAM", out ramText, out ramBar); r2.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(r2);
            return Card(sp, 80);
        }

        FrameworkElement DiskCard()
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(StatRow("\uEDA2", "Disco C:", out diskText, out diskBar));
            return Card(sp, 60);
        }

        FrameworkElement StatRow(string glyph, string label, out TextBlock value, out Grid bar)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(label.Length > 4 ? 70 : 46) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Ui.Glyph(glyph, 15, text2));
            var l = Ui.Label(label, 14, text, FontWeights.Normal); Grid.SetColumn(l, 1); g.Children.Add(l);
            value = Ui.Label("–", 14, text, FontWeights.Normal); Grid.SetColumn(value, 2); g.Children.Add(value);
            bar = new Grid { Height = 7, VerticalAlignment = VerticalAlignment.Center };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var track = new Border { CornerRadius = new CornerRadius(3.5), Background = Ui.B("#22FFFFFF") }; Grid.SetColumnSpan(track, 2);
            var fill = new Border { CornerRadius = new CornerRadius(3.5), Background = Ui.Grad(Col.WithAlpha(Col.Parse(T.Layout.AccentColor), 0.75), Col.Parse(T.Layout.AccentColor), 0) };
            bar.Children.Add(track); bar.Children.Add(fill);
            Grid.SetColumn(bar, 3); g.Children.Add(bar);
            return g;
        }

        static void SetBar(Grid bar, double pct)
        {
            if (bar == null) return;
            pct = Math.Max(0, Math.Min(100, pct));
            bar.ColumnDefinitions[0].Width = new GridLength(pct, GridUnitType.Star);
            bar.ColumnDefinitions[1].Width = new GridLength(100 - pct, GridUnitType.Star);
        }

        VSlider volSlider; TextBlock volText, volGlyph; bool volDragging;
        FrameworkElement VolumeCard()
        {
            var g = new Grid { VerticalAlignment = VerticalAlignment.Center };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            volGlyph = Ui.Glyph("\uE767", 18, text);
            var mute = new Border { Child = volGlyph, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Silenciar" };
            mute.MouseLeftButtonUp += delegate { if (ctx.Edit) return; AudioVolume.ToggleMute(); RefreshVolume(); };
            g.Children.Add(mute);
            volSlider = new VSlider(Ui.Grad(Col.WithAlpha(Col.Parse(T.Layout.AccentColor), 0.8), Col.Parse(T.Layout.AccentColor), 0), Ui.B("#2EFFFFFF"), 5, 16) { Margin = new Thickness(6, 0, 10, 0) };
            volSlider.Set(50, false);
            volSlider.Changed += v => { if (ctx.Edit) return; AudioVolume.Set(v); volText.Text = Math.Round(v) + "%"; };
            volSlider.DragStarted += delegate { volDragging = true; };
            volSlider.DragCompleted += delegate { volDragging = false; };
            Grid.SetColumn(volSlider, 1); g.Children.Add(volSlider);
            volText = Ui.Label("–", 14, text, FontWeights.Normal); volText.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(volText, 2); g.Children.Add(volText);
            return Card(g, 80);
        }

        void RefreshVolume()
        {
            if (volSlider == null || volDragging) return;
            double v = ctx.Edit ? 70 : AudioVolume.Get();
            if (v < 0) { volText.Text = "–"; return; }
            volSlider.Set(v, false);
            volText.Text = Math.Round(v) + "%";
            volGlyph.Text = !ctx.Edit && AudioVolume.Muted() ? "\uE74F" : "\uE767";
        }

        void RefreshWidgets()
        {
            UpdateClock();
            if (cpuBar != null)
            {
                double cpu = ctx.Edit ? 12 : SystemStats.Cpu(), ram = ctx.Edit ? 58 : SystemStats.Ram();
                cpuText.Text = Math.Round(cpu) + "%"; ramText.Text = Math.Round(ram) + "%";
                SetBar(cpuBar, cpu); SetBar(ramBar, ram);
            }
            if (diskBar != null)
            {
                string t; double d = SystemStats.Disk("C", out t);
                diskText.Text = Math.Round(d) + "%"; SetBar(diskBar, d);
                diskBar.ToolTip = t;
            }
            RefreshVolume();
            PollMedia();
            if (ctx.Edit && mediaTitle != null) { mediaTitle.Text = "Heat Waves"; mediaArtist.Text = "Glass Animals"; }
        }

        // ------------------------------------------------------------------ footer
        UIElement BuildFooter()
        {
            var L = T.Layout;
            var g = new Grid { Margin = new Thickness(L.Padding, 0, L.Padding, 18) };
            var line = new Border { Height = 1, Background = Ui.B("#14FFFFFF"), VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumnSpan(line, 3);
            var inner = new Grid { Margin = new Thickness(0, 16, 0, 0) };
            bool side = L.ShowSidebar && !L.SidebarRight && L.ShowBrand;
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = side ? new GridLength(L.SidebarWidth) : GridLength.Auto });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inner.ColumnDefinitions.Add(new ColumnDefinition());
            if (L.ShowBrand)
            {
                var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                var mark = new UniformGrid { Rows = 2, Columns = 2, Width = 22, Height = 22, Margin = new Thickness(0, 0, 12, 0) };
                var ac = Col.Parse(L.AccentColor);
                foreach (var o in new[] { 1.0, 0.8, 0.8, 0.6 }) mark.Children.Add(new Border { Margin = new Thickness(1.2), CornerRadius = new CornerRadius(2.5), Background = new SolidColorBrush(Col.WithAlpha(ac, o)) });
                brand.Children.Add(mark);
                brand.Children.Add(Ui.Label("VTZ Start", 15, text, FontWeights.SemiBold));
                brand.Children.Add(new Border { Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(9, 2, 9, 3), CornerRadius = new CornerRadius(9), Background = Ui.B("#1AFFFFFF"), Child = Ui.Label("v" + App.Version, 12, text2, FontWeights.Normal) });
                if (!ctx.Edit)
                {
                    // the logo works like right-clicking the Start button: system tools, terminals, power
                    brand.Children.Remove(mark); // detach first: an element can only have one parent
                    mark.Margin = new Thickness(0);
                    var markHit = new Border { Child = mark, Background = Brushes.Transparent, Cursor = Cursors.Hand, CornerRadius = new CornerRadius(6), Padding = new Thickness(4), Margin = new Thickness(-4, -4, 8, -4), ToolTip = "Ferramentas do sistema (clique ou botão direito)" };
                    brand.Children.Insert(0, markHit);
                    markHit.MouseEnter += delegate { markHit.Background = hover; };
                    markHit.MouseLeave += delegate { markHit.Background = Brushes.Transparent; };
                    MouseButtonEventHandler open = (s, e) => { e.Handled = true; markHit.Background = Brushes.Transparent; SystemMenu(markHit); };
                    markHit.MouseLeftButtonUp += open;
                    markHit.MouseRightButtonUp += open;
                    brand.MouseRightButtonUp += (s, e) => { if (!e.Handled) { e.Handled = true; SystemMenu(brand); } };
                }
                inner.Children.Add(brand);
                if (side) { var sep = new Border { Width = 1, Background = Ui.B("#14FFFFFF"), Margin = new Thickness(L.Spacing, 2, L.Spacing, 2) }; Grid.SetColumn(sep, 1); inner.Children.Add(sep); }
            }
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = side ? HorizontalAlignment.Left : HorizontalAlignment.Right };
            foreach (var act in (L.PowerButtons ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
                buttons.Children.Add(PowerButton(act));
            Grid.SetColumn(buttons, 2); inner.Children.Add(buttons);
            g.Children.Add(line); g.Children.Add(inner);
            EditHit(g, "Layout");
            return g;
        }

        Border PowerButton(string act)
        {
            bool pill = T.Layout.PowerStyle == "pill";
            FrameworkElement content;
            if (pill)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(Ui.Glyph(Launcher.PowerGlyph(act), 16, text));
                var t = Ui.Label(Launcher.PowerLabel(act), 14.5, text, FontWeights.Normal); t.Margin = new Thickness(12, 0, 0, 1);
                sp.Children.Add(t);
                content = sp;
            }
            else content = Ui.Glyph(Launcher.PowerGlyph(act), 16, text);
            var b = new Border
            {
                Child = content, CornerRadius = new CornerRadius(pill ? 22 : 20), Padding = pill ? new Thickness(20, 10, 22, 10) : new Thickness(0),
                Width = pill ? double.NaN : 40, Height = pill ? double.NaN : 40, Background = card, BorderBrush = cardBorder, BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0), Cursor = Cursors.Hand, ToolTip = Launcher.PowerLabel(act)
            };
            if (!ctx.Edit)
            {
                b.MouseEnter += delegate { b.Background = hover; };
                b.MouseLeave += delegate { b.Background = card; };
                b.MouseLeftButtonUp += delegate { ctx.Power(act); };
            }
            return b;
        }

        // ------------------------------------------------------------------ free decorative elements
        FrameworkElement BuildElement(DecorElement e)
        {
            FrameworkElement el;
            var brush = string.IsNullOrEmpty(e.Color2) || !Col.Valid(e.Color2) ? (Brush)Ui.B(e.Color) : Ui.Grad(Col.Parse(e.Color), Col.Parse(e.Color2), 0);
            switch (e.Type)
            {
                case "image":
                    {
                        var img = new AnimImage { Stretch = Stretch.Uniform, Width = e.W, Height = e.H };
                        img.SetSource(Paths.Resolve(e.Path), (int)Math.Min(cfg.General.GifMaxSize, Math.Max(e.W, e.H) * 2), null, 1, true, fx);
                        if (e.Radius > 0) img.Clip = new RectangleGeometry(new Rect(0, 0, e.W, e.H), e.Radius, e.Radius);
                        el = img; break;
                    }
                case "clock":
                case "date":
                    {
                        var tb = new TextBlock { FontFamily = FontManager.Get(e.FontFamily), FontSize = e.FontSize, Foreground = brush };
                        Action upd = delegate { tb.Text = e.Type == "clock" ? DateTime.Now.ToString(T.Widgets.Clock24 ? "HH:mm" : "h:mm tt", PtBr) : DateTime.Now.ToString(string.IsNullOrWhiteSpace(e.Text) || e.Text == "Texto" ? "dd/MM/yyyy" : e.Text, PtBr); };
                        try { upd(); } catch { tb.Text = DateTime.Now.ToString("dd/MM/yyyy"); }
                        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                        t.Tick += delegate { try { upd(); } catch { } };
                        timers.Add(t);
                        el = tb; break;
                    }
                case "divider":
                    el = new Border { Width = e.W, Height = Math.Max(1, e.H), Background = brush, CornerRadius = new CornerRadius(Math.Min(e.Radius, e.H / 2)) };
                    break;
                case "rect":
                    el = new Border { Width = e.W, Height = e.H, Background = brush, CornerRadius = new CornerRadius(e.Radius) };
                    break;
                default:
                    el = Ui.StyledText(e.Text, FontManager.Get(e.FontFamily), e.FontSize, FontWeights.SemiBold, brush, 0, null, 0, false, e.Glow, Col.Parse(e.Color), fx);
                    break;
            }
            el.Opacity = e.Opacity;
            if (Math.Abs(e.Rotation) > 0.01) { el.RenderTransformOrigin = new Point(0.5, 0.5); el.RenderTransform = new RotateTransform(e.Rotation); }
            if (fx && e.Glow > 0 && e.Type != "text") el.Effect = Ui.Shadow(Col.Parse(e.Color), 8 + 30 * e.Glow, 0, 0.9);

            var wrap = new Border { Child = el, Visibility = e.Visible ? Visibility.Visible : (ctx.Edit ? Visibility.Visible : Visibility.Collapsed) };
            if (ctx.Edit && !e.Visible) wrap.Opacity = 0.3;
            Canvas.SetLeft(wrap, e.X); Canvas.SetTop(wrap, e.Y); Panel.SetZIndex(wrap, e.Z);
            if (ctx.Edit) WireEditable(wrap, e);
            return wrap;
        }

        void WireEditable(Border wrap, DecorElement e)
        {
            bool sel = ctx.SelectedElementId == e.Id;
            wrap.BorderThickness = new Thickness(sel ? 1.5 : 0);
            wrap.BorderBrush = Ui.B("#FF3B9EFF");
            wrap.Background = Brushes.Transparent;
            wrap.Cursor = e.Locked ? Cursors.Arrow : Cursors.SizeAll;
            Point start = new Point(); double ox = 0, oy = 0; bool pressed = false, moved = false;
            wrap.MouseLeftButtonDown += (s, ev) =>
            {
                ev.Handled = true;
                wrap.BorderThickness = new Thickness(1.5);
                start = ev.GetPosition(decor); ox = e.X; oy = e.Y; pressed = true; moved = false;
                wrap.CaptureMouse();
            };
            wrap.MouseMove += (s, ev) =>
            {
                if (!pressed || e.Locked) return;
                var p = ev.GetPosition(decor);
                if (!moved && Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) < 3) return;
                moved = true;
                double nx = ox + p.X - start.X, ny = oy + p.Y - start.Y;
                if (StudioState.Snap) { double gsz = StudioState.Grid; nx = Math.Round(nx / gsz) * gsz; ny = Math.Round(ny / gsz) * gsz; }
                e.X = nx; e.Y = ny;
                Canvas.SetLeft(wrap, nx); Canvas.SetTop(wrap, ny);
            };
            wrap.MouseLeftButtonUp += (s, ev) =>
            {
                if (!pressed) return;
                pressed = false; wrap.ReleaseMouseCapture(); ev.Handled = true;
                // the studio rebuilds the preview after these calls, so they run only once the gesture is over
                if (moved) { if (ctx.ElementChanged != null) ctx.ElementChanged(e); }
                else if (ctx.ElementSelected != null) ctx.ElementSelected(e);
            };
        }

        // ------------------------------------------------------------------ lifecycle
        void Loop(IAnimatable target, DependencyProperty dp, double from, double to, double seconds)
        {
            if (!anim) return;
            var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(Math.Max(0.2, seconds))) { RepeatBehavior = RepeatBehavior.Forever };
            loops.Add(Tuple.Create(target, dp, (AnimationTimeline)a));
        }

        bool running;
        void StartLoops()
        {
            if (running) return;
            running = true;
            foreach (var l in loops) l.Item1.BeginAnimation(l.Item2, l.Item3);
            foreach (var t in timers) t.Start();
        }

        void StopLoops()
        {
            if (!running) return;
            running = false;
            foreach (var l in loops) l.Item1.BeginAnimation(l.Item2, null);
            foreach (var t in timers) t.Stop();
        }

        /// <summary>Called by the window each time the menu is shown.</summary>
        public void OnOpened()
        {
            if (search != null && search.Text.Length > 0) search.Text = "";
            if (view != "home") ShowView("home"); else FillSidebar();
            foreach (var a in onOpen) { try { a(); } catch (Exception ex) { Log.Error("onOpen", ex); } }
            FocusSearch();
        }

        public void FocusSearch()
        {
            if (search != null) { search.Focus(); Keyboard.Focus(search); }
        }

        public void ReloadApps() { if (view == "home" || view == "apps") ShowView(view); }

        /// <summary>Letters typed while focus is elsewhere in the menu go to the search box.</summary>
        public bool RouteText(string s)
        {
            if (ctx.Edit || search == null || string.IsNullOrEmpty(s) || char.IsControl(s[0]) || search.IsKeyboardFocused) return false;
            search.Focus(); search.Text += s; search.CaretIndex = search.Text.Length;
            return true;
        }

        /// <summary>Esc clears the search first; returns false when the menu should close.</summary>
        public bool HandleEscape()
        {
            if (search != null && search.Text.Length > 0) { search.Text = ""; FocusSearch(); return true; }
            if (view != "home") { ShowView("home"); FocusSearch(); return true; }
            return false;
        }
    }

    internal static class StudioState
    {
        public static bool Snap = true;
        public static double Grid = 8;
    }
}
