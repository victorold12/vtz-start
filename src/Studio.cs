// VTZ Studio - visual editor: categories on the left, the real menu as a live, clickable preview in the centre,
// properties on the right. Users never touch JSON.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace VTZStart
{
    public class StudioWindow : Window
    {
        readonly Controller app;
        VtzConfig cfg;
        readonly Stack<string> undo = new Stack<string>(), redo = new Stack<string>();
        string committed; DateTime lastChange = DateTime.MinValue; bool dirty;
        List<string> basePins = new List<string>(); // pins as they were when the Studio last synced with the menu
        string category = "Geral", selectedElement;
        StackPanel nav, props; ScrollViewer propsScroll; Viewbox previewBox; TextBlock status, titleTheme, propsTitle;
        TextBox searchBox; Panel target; DispatcherTimer previewTimer, autoSave;
        Border undoBtn, redoBtn;

        static readonly string BG = "#FF0B0E14", PANEL = "#FF11151E", PANEL2 = "#FF161C28", LINE = "#FF222A3A", TEXT = "#FFE8EEF8", TEXT2 = "#FF8B97AD", ACCENT = "#FF3B9EFF", FIELD = "#FF1A2130";

        static readonly string[][] Categories = {
            new[] { "Geral", "\uE713" }, new[] { "Perfil", "\uE77B" }, new[] { "Aparência", "\uE790" }, new[] { "Background", "\uEB9F" },
            new[] { "Bordas", "\uE7A8" }, new[] { "Layout", "\uE8A9" }, new[] { "Componentes", "\uE74C" }, new[] { "Aplicativos", "\uE71D" },
            new[] { "Ícones", "\uE8B9" }, new[] { "Fontes", "\uE8D2" }, new[] { "Animações", "\uE916" }, new[] { "Widgets", "\uE7F4" },
            new[] { "Elementos", "\uE710" }, new[] { "Temas", "\uE771" }, new[] { "Atalhos", "\uE765" }, new[] { "Desempenho", "\uE945" },
            new[] { "Backup e restauração", "\uE777" }, new[] { "Diagnóstico", "\uE9D9" }, new[] { "Sobre", "\uE946" },
        };

        internal StudioWindow(Controller c, string startCategory)
        {
            app = c;
            cfg = Sanitizer.Fix(Json.Clone(c.Cfg));
            basePins = new List<string>(cfg.User.Pinned);
            committed = Json.Write(cfg);
            Title = "VTZ Studio";
            var wa = SystemParameters.WorkArea;
            Width = Math.Min(1460, wa.Width * 0.94); Height = Math.Min(920, wa.Height * 0.94); MinWidth = 1040; MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Ui.B(BG); Foreground = Ui.B(TEXT);
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            Resources.Add(typeof(ScrollBar), Ui.ScrollBarStyle("#3AFFFFFF"));
            try { Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName).Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); } catch { }
            SourceInitialized += delegate { Native.DarkTitleBar(new System.Windows.Interop.WindowInteropHelper(this).Handle); };
            Content = BuildLayout();
            previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
            previewTimer.Tick += delegate { previewTimer.Stop(); RenderPreview(); };
            // every change is saved on its own a moment after the last edit (survives restarts and updates)
            autoSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            autoSave.Tick += delegate { autoSave.Stop(); if (dirty) Save(true); };
            PreviewKeyDown += OnKeys;
            Closing += OnClosing;
            Select(startCategory ?? "Geral");
            RenderPreview();
        }

        // ================================================================ layout
        UIElement BuildLayout()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });
            root.RowDefinitions.Add(new RowDefinition());

            // top bar
            var top = new Border { Background = Ui.B(PANEL), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(0, 0, 0, 1) };
            var tg = new Grid { Margin = new Thickness(18, 0, 18, 0) };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var mark = new UniformGrid { Rows = 2, Columns = 2, Width = 20, Height = 20, Margin = new Thickness(0, 0, 12, 0) };
            foreach (var o in new[] { 1.0, 0.8, 0.8, 0.6 }) mark.Children.Add(new Border { Margin = new Thickness(1.1), CornerRadius = new CornerRadius(2.5), Background = new SolidColorBrush(Col.WithAlpha(Col.Parse(ACCENT), o)) });
            brand.Children.Add(mark);
            brand.Children.Add(Ui.Label("VTZ Studio", 17, Ui.B(TEXT), FontWeights.SemiBold));
            titleTheme = Ui.Label("", 13, Ui.B(TEXT2), FontWeights.Normal); titleTheme.Margin = new Thickness(14, 2, 0, 0);
            brand.Children.Add(titleTheme);
            tg.Children.Add(brand);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            status = Ui.Label("", 12.5, Ui.B(TEXT2), FontWeights.Normal); status.Margin = new Thickness(0, 0, 16, 0);
            actions.Children.Add(status);
            undoBtn = Btn("\uE7A7", "Desfazer", Undo, false); redoBtn = Btn("\uE7A6", "Refazer", Redo, false);
            actions.Children.Add(undoBtn); actions.Children.Add(redoBtn);
            actions.Children.Add(Btn("\uE8E5", "Importar tema", ImportTheme, false));
            actions.Children.Add(Btn("\uEDE1", "Exportar tema", ExportTheme, false));
            actions.Children.Add(Btn("\uE768", "Testar menu", delegate { app.Preview(cfg); }, false));
            actions.Children.Add(Btn("\uE74E", "Salvar", Save, true));
            tg.Children.Add(actions);
            top.Child = tg;
            root.Children.Add(top);

            var body = new Grid();
            Grid.SetRow(body, 1);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
            body.ColumnDefinitions.Add(new ColumnDefinition());
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(390) });
            root.Children.Add(body);

            // left: search + categories
            var left = new Border { Background = Ui.B(PANEL), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(0, 0, 1, 0) };
            var lg = new Grid();
            lg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lg.RowDefinitions.Add(new RowDefinition());
            searchBox = Field("");
            var sbHost = new Grid { Margin = new Thickness(14, 14, 14, 10) };
            sbHost.Children.Add(searchBox);
            var hint = new TextBlock { Text = "Pesquisar configurações", Foreground = Ui.B(TEXT2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, FontSize = 13 };
            sbHost.Children.Add(hint);
            searchBox.TextChanged += delegate { hint.Visibility = searchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; RefreshProps(); };
            lg.Children.Add(sbHost);
            nav = new StackPanel { Margin = new Thickness(10, 0, 10, 10) };
            var navScroll = new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetRow(navScroll, 1); lg.Children.Add(navScroll);
            left.Child = lg;
            body.Children.Add(left);
            foreach (var c in Categories) nav.Children.Add(NavItem(c[0], c[1]));

            // centre: preview on top of the user's wallpaper
            var stage = new Grid { ClipToBounds = true };
            Grid.SetColumn(stage, 1);
            stage.Children.Add(new Border { Background = Ui.Grad(Col.Parse("#FF101A2E"), Col.Parse("#FF050810"), 135) });
            var wp = Wallpaper();
            if (wp != null) stage.Children.Add(new Image { Source = wp, Stretch = Stretch.UniformToFill, Opacity = 0.9 });
            stage.Children.Add(new Border { Background = Ui.B("#40000000") });
            previewBox = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(28, 28, 28, 64) };
            stage.Children.Add(previewBox);
            var bar = new Border { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14), Padding = new Thickness(14, 6, 14, 6), CornerRadius = new CornerRadius(18), Background = Ui.B("#CC11151E"), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1) };
            var barSp = new StackPanel { Orientation = Orientation.Horizontal };
            barSp.Children.Add(Ui.Label("Clique em uma área do menu para editá-la  •  arraste elementos livres", 12.5, Ui.B(TEXT2), FontWeights.Normal));
            bar.Child = barSp;
            stage.Children.Add(bar);
            body.Children.Add(stage);

            // right: properties
            var right = new Border { Background = Ui.B(PANEL), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1, 0, 0, 0) };
            Grid.SetColumn(right, 2);
            var rg = new Grid();
            rg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rg.RowDefinitions.Add(new RowDefinition());
            propsTitle = Ui.Label("", 19, Ui.B(TEXT), FontWeights.SemiBold); propsTitle.Margin = new Thickness(22, 18, 22, 8);
            rg.Children.Add(propsTitle);
            props = new StackPanel { Margin = new Thickness(22, 0, 18, 30) };
            propsScroll = new ScrollViewer { Content = props, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Grid.SetRow(propsScroll, 1); rg.Children.Add(propsScroll);
            right.Child = rg;
            body.Children.Add(right);
            return root;
        }

        static ImageSource Wallpaper()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    string p = k == null ? null : k.GetValue("WallPaper") as string;
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) return ImageLoader.LoadStatic(p, 1600, null);
                }
            }
            catch { }
            return null;
        }

        Border Btn(string glyph, string label, Action click, bool primary)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(Ui.Glyph(glyph, 13, Ui.B(primary ? "#FFFFFFFF" : TEXT)));
            var t = Ui.Label(label, 13, Ui.B(primary ? "#FFFFFFFF" : TEXT), primary ? FontWeights.SemiBold : FontWeights.Normal); t.Margin = new Thickness(8, 0, 0, 1);
            sp.Children.Add(t);
            var normal = Ui.B(primary ? ACCENT : PANEL2);
            var b = new Border { Child = sp, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(6, 0, 0, 0), CornerRadius = new CornerRadius(9), Background = normal, BorderBrush = Ui.B(primary ? ACCENT : LINE), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            b.MouseEnter += delegate { if (b.IsEnabled) b.Background = primary ? Ui.B("#FF5AAEFF") : Ui.B("#FF1E2636"); };
            b.MouseLeave += delegate { b.Background = normal; };
            b.MouseLeftButtonUp += delegate { if (b.IsEnabled) click(); };
            b.IsEnabledChanged += delegate { b.Opacity = b.IsEnabled ? 1 : 0.4; };
            return b;
        }

        Border NavItem(string name, string glyph)
        {
            var g = new Grid { Height = 36 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Ui.Glyph(glyph, 14, Ui.B(TEXT2)));
            var t = Ui.Label(name, 13.5, Ui.B(TEXT), FontWeights.Normal); Grid.SetColumn(t, 1); g.Children.Add(t);
            var b = new Border { Child = g, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 1, 0, 1), Background = Brushes.Transparent, Cursor = Cursors.Hand, Tag = name, Padding = new Thickness(4, 0, 4, 0) };
            b.MouseEnter += delegate { if (category != name) b.Background = Ui.B("#14FFFFFF"); };
            b.MouseLeave += delegate { if (category != name) b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate { searchBox.Text = ""; Select(name); };
            return b;
        }

        public void Select(string cat)
        {
            if (string.IsNullOrEmpty(cat) || !Categories.Any(c => c[0] == cat)) cat = "Geral";
            category = cat;
            foreach (Border b in nav.Children)
            {
                bool on = (string)b.Tag == cat;
                b.Background = on ? Ui.B("#263B9EFF") : Brushes.Transparent;
                b.BorderBrush = Ui.B(ACCENT); b.BorderThickness = new Thickness(on ? 2.5 : 0, 0, 0, 0);
            }
            RefreshProps();
            propsScroll.ScrollToTop();
        }

        public void AppsChanged() { SchedulePreview(); if (category == "Aplicativos") RefreshProps(); }

        // ================================================================ change tracking, undo/redo, save
        void Before()
        {
            if ((DateTime.Now - lastChange).TotalMilliseconds > 700)
            {
                undo.Push(committed);
                if (undo.Count > 120) { var keep = undo.Take(100).Reverse().ToList(); undo.Clear(); foreach (var k in keep) undo.Push(k); }
                redo.Clear();
            }
            lastChange = DateTime.Now;
        }

        void Changed()
        {
            committed = Json.Write(cfg);
            dirty = true;
            UpdateStatus();
            SchedulePreview();
            autoSave.Stop(); autoSave.Start();
        }

        void UpdateStatus()
        {
            status.Text = dirty ? "\u25CF  Salvando…" : "Tudo salvo";
            status.Foreground = Ui.B(dirty ? "#FFFFC46B" : TEXT2);
            titleTheme.Text = "Tema: " + cfg.Theme.Name;
            undoBtn.IsEnabled = undo.Count > 0; redoBtn.IsEnabled = redo.Count > 0;
        }

        void Undo()
        {
            if (undo.Count == 0) return;
            redo.Push(committed);
            Restore(undo.Pop());
        }

        void Redo()
        {
            if (redo.Count == 0) return;
            undo.Push(committed);
            Restore(redo.Pop());
        }

        void Restore(string json)
        {
            cfg = Sanitizer.Fix(Json.Read<VtzConfig>(json));
            committed = json; dirty = true; lastChange = DateTime.MinValue;
            UpdateStatus(); RefreshProps(); SchedulePreview();
            autoSave.Stop(); autoSave.Start();
        }

        void Save() { Save(false); }

        void Save(bool auto)
        {
            try
            {
                if (autoSave != null) autoSave.Stop();
                SyncLiveUserData();
                app.Apply(cfg);
                app.SetTrayVisible(cfg.General.Tray);
                dirty = false; UpdateStatus();
                status.Text = (auto ? "Salvo automaticamente às " : "Salvo às ") + DateTime.Now.ToString("HH:mm:ss");
            }
            catch (Exception ex) { Log.Error("Salvar no Studio", ex); MessageBox.Show(this, "Não foi possível salvar: " + ex.Message, "VTZ Studio"); }
        }

        void OnKeys(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (Keyboard.FocusedElement is TextBox && !(ctrl && e.Key == Key.S)) return;
            if (ctrl && e.Key == Key.Z && !shift) { Undo(); e.Handled = true; }
            else if (ctrl && (e.Key == Key.Y || (e.Key == Key.Z && shift))) { Redo(); e.Handled = true; }
            else if (ctrl && e.Key == Key.S) { Save(); e.Handled = true; }
        }

        void OnClosing(object s, System.ComponentModel.CancelEventArgs e)
        {
            if (!dirty) return;
            if (app.Exiting) FlushOnExit(); else Save(true);
        }

        /// <summary>
        /// Things changed outside the Studio while it is open (pinned from the menu or from Explorer, recent apps)
        /// must not be overwritten by the Studio's older copy.
        /// </summary>
        void SyncLiveUserData()
        {
            var live = app.Cfg.User;
            if (cfg.User.Pinned.SequenceEqual(basePins, StringComparer.OrdinalIgnoreCase)) cfg.User.Pinned = new List<string>(live.Pinned);
            cfg.User.Recent = live.Recent; cfg.User.Uses = live.Uses;
            if (live.PinnedInitialized) cfg.User.PinnedInitialized = true;
            basePins = new List<string>(cfg.User.Pinned);
        }

        /// <summary>Shutdown, update or exit: write unsaved edits straight to disk (no UI work).</summary>
        public void FlushOnExit()
        {
            if (!dirty) return;
            if (autoSave != null) autoSave.Stop();
            SyncLiveUserData();
            app.Cfg = Sanitizer.Fix(Json.Clone(cfg));
            ConfigStore.Save(app.Cfg);
            dirty = false;
            Log.Info("Alterações do Studio salvas ao sair");
        }

        // ================================================================ preview
        void SchedulePreview() { previewTimer.Stop(); previewTimer.Start(); }

        void RenderPreview()
        {
            try
            {
                var ctx = new MenuContext
                {
                    Cfg = cfg, Edit = true, Performance = cfg.General.PerfMode == "performance",
                    Launch = a => { }, OpenTarget = t => { }, Power = p => { }, OpenStudio = c => Select(c), ApplyTheme = n => { },
                    SaveUser = () => { Before(); Changed(); }, Rebuild = SchedulePreview, Modal = a => a(),
                    EditSelect = c => { if (string.IsNullOrEmpty(searchBox.Text)) Select(c); },
                    ElementSelected = el => { selectedElement = el.Id; Select("Elementos"); SchedulePreview(); },
                    ElementChanged = el => { selectedElement = el.Id; Before(); Changed(); if (category == "Elementos") RefreshProps(); else Select("Elementos"); },
                    SelectedElementId = selectedElement, Media = null,
                };
                var v = new MenuView(ctx);
                previewBox.Child = v;
            }
            catch (Exception ex)
            {
                Log.Error("Pré-visualização", ex);
                previewBox.Child = new TextBlock { Text = "Não foi possível desenhar esta configuração:\n" + ex.Message, Foreground = Ui.B("#FFFF8A8A"), FontSize = 14, TextWrapping = TextWrapping.Wrap, Width = 500 };
            }
        }

        // ================================================================ property panel
        void RefreshProps()
        {
            props.Children.Clear();
            string q = searchBox == null ? "" : Search.Norm(searchBox.Text.Trim());
            if (q.Length == 0)
            {
                propsTitle.Text = category;
                target = props;
                BuildCategory(category);
            }
            else
            {
                propsTitle.Text = "Resultados";
                int found = 0;
                foreach (var c in Categories)
                {
                    if (c[0] == "Diagnóstico" || c[0] == "Sobre") continue;
                    var temp = new StackPanel();
                    target = temp;
                    try { BuildCategory(c[0]); } catch { }
                    var hits = temp.Children.OfType<FrameworkElement>().Where(r => r.Tag is string && (string)r.Tag != "#" && Search.Norm((string)r.Tag).Contains(q)).ToList();
                    if (hits.Count == 0 && !Search.Norm(c[0]).Contains(q)) continue;
                    if (hits.Count == 0) hits = temp.Children.OfType<FrameworkElement>().Where(r => r.Tag is string && (string)r.Tag != "#").ToList();
                    string cat = c[0];
                    var head = Ui.Label(c[0] + "  \u203A", 13, Ui.B(ACCENT), FontWeights.SemiBold);
                    head.Margin = new Thickness(0, 16, 0, 4); head.Cursor = Cursors.Hand;
                    head.MouseLeftButtonUp += delegate { searchBox.Text = ""; Select(cat); };
                    props.Children.Add(head);
                    foreach (var h in hits) { temp.Children.Remove(h); props.Children.Add(h); found++; }
                }
                if (found == 0) props.Children.Add(Note("Nenhuma configuração encontrada."));
                target = props;
            }
            UpdateStatus();
        }

        void BuildCategory(string c)
        {
            switch (c)
            {
                case "Geral": BuildGeneral(); break;
                case "Perfil": BuildProfile(); break;
                case "Aparência": BuildAppearance(); break;
                case "Background": BuildBackground(); break;
                case "Bordas": BuildFrame(); break;
                case "Layout": BuildLayoutProps(); break;
                case "Componentes": BuildComponents(); break;
                case "Aplicativos": BuildApps(); break;
                case "Ícones": BuildIcons(); break;
                case "Fontes": BuildFonts(); break;
                case "Animações": BuildAnimations(); break;
                case "Widgets": BuildWidgets(); break;
                case "Elementos": BuildElements(); break;
                case "Temas": BuildThemes(); break;
                case "Atalhos": BuildShortcuts(); break;
                case "Desempenho": BuildPerformance(); break;
                case "Backup e restauração": BuildBackup(); break;
                case "Diagnóstico": BuildDiagnostics(); break;
                case "Sobre": BuildAbout(); break;
            }
        }

        // ---------------------------------------------------------------- row builders
        void Add(FrameworkElement row, string tag) { row.Tag = tag; target.Children.Add(row); }

        void Section(string title)
        {
            var t = Ui.Label(title.ToUpperInvariant(), 11.5, Ui.B(TEXT2), FontWeights.SemiBold);
            t.Margin = new Thickness(0, 22, 0, 8);
            Add(t, "#");
        }

        FrameworkElement Note(string text)
        {
            return new TextBlock { Text = text, Foreground = Ui.B(TEXT2), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8), Tag = "#" };
        }
        void AddNote(string text) { Add(Note(text), "#"); }

        Grid RowGrid(string label, double labelWidth)
        {
            var g = new Grid { Margin = new Thickness(0, 5, 0, 5), MinHeight = 30 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = Ui.Label(label, 13, Ui.B(TEXT), FontWeights.Normal); l.TextWrapping = TextWrapping.Wrap; l.TextTrimming = TextTrimming.None;
            g.Children.Add(l);
            return g;
        }

        void Slider(string label, Func<double> get, Action<double> set, double min, double max, double step, string fmt)
        {
            var g = RowGrid(label, 128);
            var inner = new Grid(); Grid.SetColumn(inner, 1);
            inner.ColumnDefinitions.Add(new ColumnDefinition());
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            var s = new VSlider(Ui.B(ACCENT), Ui.B("#FF2A3346"), 4, 14) { Min = min, Max = max, Step = step };
            s.Set(get(), false);
            var val = Field(get().ToString(fmt)); val.Margin = new Thickness(8, 0, 0, 0); val.TextAlignment = TextAlignment.Right; val.Padding = new Thickness(4, 4, 6, 4);
            Grid.SetColumn(val, 1);
            s.Changed += v => { Before(); set(v); val.Text = v.ToString(fmt); Changed(); };
            Action commit = delegate
            {
                double v;
                if (double.TryParse(val.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
                {
                    v = Math.Max(min, Math.Min(max, v)); Before(); set(v); s.Set(v, false); Changed();
                }
                val.Text = get().ToString(fmt);
            };
            val.LostKeyboardFocus += delegate { commit(); };
            val.KeyDown += (o, e) => { if (e.Key == Key.Enter) commit(); };
            inner.Children.Add(s); inner.Children.Add(val);
            g.Children.Add(inner);
            Add(g, label);
        }

        void Toggle(string label, Func<bool> get, Action<bool> set)
        {
            var g = RowGrid(label, 250);
            bool on = get();
            var knob = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Brushes.White, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(3, 0, 3, 0) };
            var sw = new Border { Width = 42, Height = 22, CornerRadius = new CornerRadius(11), Background = Ui.B(on ? ACCENT : "#FF2A3346"), Child = knob, HorizontalAlignment = HorizontalAlignment.Right, Cursor = Cursors.Hand };
            Grid.SetColumn(sw, 1);
            sw.MouseLeftButtonUp += delegate
            {
                on = !on; Before(); set(on); Changed();
                knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                sw.Background = Ui.B(on ? ACCENT : "#FF2A3346");
            };
            g.Children.Add(sw);
            Add(g, label);
        }

        void Choice(string label, string[] values, string[] labels, Func<string> get, Action<string> set)
        {
            var g = RowGrid(label, 128);
            string cur = get();
            if (values.Length <= 4)
            {
                var seg = new UniformGrid { Rows = 1, Columns = values.Length };
                var host = new Border { Child = seg, CornerRadius = new CornerRadius(8), Background = Ui.B(FIELD), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1), Padding = new Thickness(2) };
                Grid.SetColumn(host, 1);
                var cells = new List<Border>();
                for (int i = 0; i < values.Length; i++)
                {
                    string v = values[i];
                    var cell = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(4, 5, 4, 5), Cursor = Cursors.Hand, Background = v == cur ? Ui.B(ACCENT) : Brushes.Transparent, Tag = v };
                    var t = Ui.Label(labels[i], 12, Ui.B(TEXT), FontWeights.Normal); t.HorizontalAlignment = HorizontalAlignment.Center;
                    cell.Child = t;
                    cell.MouseLeftButtonUp += delegate
                    {
                        Before(); set(v); Changed();
                        foreach (var c in cells) c.Background = (string)c.Tag == v ? Ui.B(ACCENT) : Brushes.Transparent;
                    };
                    cells.Add(cell); seg.Children.Add(cell);
                }
                g.Children.Add(host);
            }
            else
            {
                int idx = Array.IndexOf(values, cur);
                var t = Ui.Label(idx >= 0 ? labels[idx] : cur, 13, Ui.B(TEXT), FontWeights.Normal);
                var dd = new Grid();
                dd.Children.Add(t);
                var chev = Ui.Glyph("\uE70D", 10, Ui.B(TEXT2)); chev.HorizontalAlignment = HorizontalAlignment.Right; dd.Children.Add(chev);
                var b = new Border { Child = dd, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(8), Background = Ui.B(FIELD), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
                Grid.SetColumn(b, 1);
                b.MouseLeftButtonUp += delegate
                {
                    var items = new List<PopupMenu.Item>();
                    for (int i = 0; i < values.Length; i++)
                    {
                        string v = values[i], lab = labels[i];
                        items.Add(new PopupMenu.Item(v == get() ? "\uE73E" : "", lab, delegate { Before(); set(v); Changed(); t.Text = lab; }));
                    }
                    PopupMenu.Show(b, items, "#F2161B26", TEXT, "#22FFFFFF");
                };
                g.Children.Add(b);
            }
            Add(g, label);
        }

        static readonly string[] Palette = {
            "#FFFFFFFF", "#FFE8EEF8", "#FF9AA5B8", "#FF4B5568", "#FF1E2533", "#FF000000",
            "#FF3B9EFF", "#FF60CDFF", "#FF0A84FF", "#FF8B5CF6", "#FFFF6FB5", "#FFFF2A6D",
            "#FF05D9E8", "#FF22C55E", "#FF1DB954", "#FFF59E0B", "#FFEF4444", "#FFF97316",
            "#FF0B1220", "#FF081A33", "#FF1A0B2E", "#FF14161C", "#FF202020", "#FF2B3A67" };

        void ColorRow(string label, Func<string> get, Action<string> set)
        {
            var g = RowGrid(label, 128);
            var inner = new Grid(); Grid.SetColumn(inner, 1);
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            inner.ColumnDefinitions.Add(new ColumnDefinition());
            var swatch = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(7), BorderBrush = Ui.B("#40FFFFFF"), BorderThickness = new Thickness(1), Background = Ui.B(get()), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left };
            var hex = Field(get()); Grid.SetColumn(hex, 1); hex.FontFamily = new FontFamily("Consolas");
            Action<string> apply = delegate(string v)
            {
                if (!Col.Valid(v)) { hex.Text = get(); return; }
                var c = Col.Parse(v); string norm = Col.Hex(c);
                Before(); set(norm); Changed();
                swatch.Background = Ui.B(norm); hex.Text = norm;
            };
            hex.LostKeyboardFocus += delegate { if (hex.Text != get()) apply(hex.Text.Trim()); };
            hex.KeyDown += (o, e) => { if (e.Key == Key.Enter) apply(hex.Text.Trim()); };
            swatch.MouseLeftButtonUp += delegate { ColorPopup(swatch, get, apply); };
            inner.Children.Add(swatch); inner.Children.Add(hex);
            g.Children.Add(inner);
            Add(g, label);
        }

        void ColorPopup(UIElement anchor, Func<string> get, Action<string> apply)
        {
            var popup = new Popup { AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.Bottom, PlacementTarget = anchor };
            var sp = new StackPanel { Width = 236 };
            var grid = new UniformGrid { Columns = 6 };
            foreach (var p in Palette)
            {
                string pc = p;
                var sw = new Border { Width = 30, Height = 30, Margin = new Thickness(3), CornerRadius = new CornerRadius(7), Background = Ui.B(pc), BorderBrush = Ui.B("#30FFFFFF"), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
                sw.MouseLeftButtonUp += delegate
                {
                    var cur = Col.Parse(get()); var n = Col.Parse(pc);
                    apply(Col.Hex(Color.FromArgb(cur.A == 0 ? (byte)255 : cur.A, n.R, n.G, n.B)));
                };
                grid.Children.Add(sw);
            }
            sp.Children.Add(grid);
            var alphaRow = new Grid { Margin = new Thickness(4, 10, 4, 4) };
            alphaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            alphaRow.ColumnDefinitions.Add(new ColumnDefinition());
            alphaRow.Children.Add(Ui.Label("Opacidade", 12.5, Ui.B(TEXT), FontWeights.Normal));
            var a = new VSlider(Ui.B(ACCENT), Ui.B("#FF2A3346"), 4, 14) { Min = 0, Max = 255, Step = 1 };
            a.Set(Col.Parse(get()).A, false);
            a.Changed += v => { var c = Col.Parse(get()); apply(Col.Hex(Color.FromArgb((byte)v, c.R, c.G, c.B))); };
            Grid.SetColumn(a, 1); alphaRow.Children.Add(a);
            sp.Children.Add(alphaRow);
            var more = Btn("\uE790", "Mais cores…", delegate
            {
                popup.IsOpen = false;
                var cur = Col.Parse(get());
                using (var dlg = new WF.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(cur.R, cur.G, cur.B) })
                    if (dlg.ShowDialog() == WF.DialogResult.OK) apply(Col.Hex(Color.FromArgb(cur.A == 0 ? (byte)255 : cur.A, dlg.Color.R, dlg.Color.G, dlg.Color.B)));
            }, false);
            more.Margin = new Thickness(4, 8, 4, 2);
            sp.Children.Add(more);
            popup.Child = new Border { Child = sp, Background = Ui.B("#FA161B26"), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(8), Margin = new Thickness(10), Effect = Ui.Shadow(Colors.Black, 18, 4, 0.5) };
            popup.IsOpen = true;
        }

        TextBox Field(string text)
        {
            var t = new TextBox
            {
                Text = text, Background = Ui.B(FIELD), Foreground = Ui.B(TEXT), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1),
                CaretBrush = Ui.B(TEXT), Padding = new Thickness(8, 5, 8, 5), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, SelectionBrush = Ui.B(ACCENT)
            };
            return t;
        }

        void TextRow(string label, Func<string> get, Action<string> set)
        {
            var g = RowGrid(label, 128);
            var f = Field(get()); Grid.SetColumn(f, 1);
            f.TextChanged += delegate { if (f.Text == get()) return; Before(); set(f.Text); Changed(); };
            g.Children.Add(f);
            Add(g, label);
        }

        void FileRow(string label, Func<string> get, Action<string> set, string filter)
        {
            var g = RowGrid(label, 128);
            var sp = new Grid(); Grid.SetColumn(sp, 1);
            sp.ColumnDefinitions.Add(new ColumnDefinition());
            sp.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sp.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string cur = Paths.Resolve(get());
            var name = Ui.Label(string.IsNullOrEmpty(cur) ? "Nenhum" : Path.GetFileName(cur), 12.5, Ui.B(TEXT2), FontWeights.Normal);
            name.ToolTip = cur;
            sp.Children.Add(name);
            // tells right away whether the chosen file will really animate
            var info = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(128, 0, 0, 4) };
            Action<string> describe = delegate(string path)
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) { info.Visibility = Visibility.Collapsed; return; }
                string d = ImageLoader.Describe(path);
                bool anim = d.Contains("animado");
                bool warn = d.StartsWith("Atenção") || d.StartsWith("WebP (") || d.StartsWith("GIF de 1");
                if (!anim && !warn) { info.Visibility = Visibility.Collapsed; return; }
                info.Text = (anim ? "\u2714 " : "\u26A0 ") + d + (anim && (cfg.General.PerfMode == "performance" || app.Safe) ? " — mas a animação está desligada (" + (app.Safe ? "modo seguro: bandeja → Reiniciar em modo normal" : "Desempenho → Performance") + ")" : "");
                info.Foreground = Ui.B(anim && !(cfg.General.PerfMode == "performance" || app.Safe) ? "#FF6EE7A0" : "#FFFFC46B");
                info.Visibility = Visibility.Visible;
            };
            describe(cur);
            var pick = Btn("\uE8E5", "Escolher", delegate
            {
                var dlg = new OpenFileDialog { Filter = filter ?? "Imagens e GIFs|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp", Title = label };
                if (dlg.ShowDialog(this) != true) return;
                try
                {
                    string stored = ImageLoader.ImportToLibrary(dlg.FileName);
                    Before(); set(stored); Changed();
                    name.Text = Path.GetFileName(dlg.FileName);
                    describe(Paths.Resolve(stored));
                }
                catch (Exception ex) { MessageBox.Show(this, "Arquivo recusado: " + ex.Message, "VTZ Studio"); }
            }, false);
            Grid.SetColumn(pick, 1); sp.Children.Add(pick);
            var clear = Btn("\uE711", "", delegate { Before(); set(""); Changed(); name.Text = "Nenhum"; describe(null); }, false);
            clear.ToolTip = "Remover"; Grid.SetColumn(clear, 2); sp.Children.Add(clear);
            g.Children.Add(sp);
            Add(g, label);
            Add(info, "#");
        }

        void FontRow(string label, Func<string> get, Action<string> set)
        {
            var g = RowGrid(label, 128);
            var t = new TextBlock { Text = get(), FontFamily = FontManager.Get(get()), FontSize = 14, Foreground = Ui.B(TEXT), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var dd = new Grid(); dd.Children.Add(t);
            var chev = Ui.Glyph("\uE70D", 10, Ui.B(TEXT2)); chev.HorizontalAlignment = HorizontalAlignment.Right; dd.Children.Add(chev);
            var b = new Border { Child = dd, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(8), Background = Ui.B(FIELD), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            Grid.SetColumn(b, 1);
            b.MouseLeftButtonUp += delegate { FontPicker(b, get, delegate(string f) { Before(); set(f); Changed(); t.Text = f; t.FontFamily = FontManager.Get(f); }); };
            g.Children.Add(b);
            Add(g, label);
        }

        void FontPicker(UIElement anchor, Func<string> get, Action<string> apply)
        {
            var popup = new Popup { AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.Bottom, PlacementTarget = anchor };
            var root = new Grid { Width = 300, Height = 420 };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var filter = Field(""); filter.Margin = new Thickness(0, 0, 0, 8);
            root.Children.Add(filter);
            var list = new StackPanel();
            var sv = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetRow(sv, 1); root.Children.Add(sv);
            var imported = FontManager.Imported().ToList();
            var all = imported.Concat(FontManager.SystemNames().Where(n => !imported.Contains(n))).ToList();
            Action fill = delegate
            {
                list.Children.Clear();
                string q = Search.Norm(filter.Text);
                foreach (var n in all.Where(x => q.Length == 0 || Search.Norm(x).Contains(q)).Take(250))
                {
                    string name = n;
                    var row = new Border { Padding = new Thickness(8, 6, 8, 6), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, Background = name == get() ? Ui.B("#263B9EFF") : Brushes.Transparent };
                    var txt = new TextBlock { Text = name + (imported.Contains(name) ? "  (importada)" : ""), FontFamily = FontManager.Get(name), FontSize = 15, Foreground = Ui.B(TEXT) };
                    row.Child = txt;
                    row.MouseEnter += delegate { row.Background = Ui.B("#1AFFFFFF"); };
                    row.MouseLeave += delegate { row.Background = name == get() ? Ui.B("#263B9EFF") : Brushes.Transparent; };
                    row.MouseLeftButtonUp += delegate { apply(name); popup.IsOpen = false; };
                    list.Children.Add(row);
                }
            };
            filter.TextChanged += delegate { fill(); };
            fill();
            var imp = Btn("\uE8E5", "Importar fonte (TTF/OTF)…", delegate
            {
                popup.IsOpen = false;
                string f = ImportFontDialog();
                if (f != null) apply(f);
            }, false);
            imp.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(imp, 2); root.Children.Add(imp);
            popup.Child = new Border { Child = root, Background = Ui.B("#FA161B26"), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(10), Margin = new Thickness(10), Effect = Ui.Shadow(Colors.Black, 18, 4, 0.5) };
            popup.Opened += delegate { filter.Focus(); };
            popup.IsOpen = true;
        }

        string ImportFontDialog()
        {
            var dlg = new OpenFileDialog { Filter = "Fontes|*.ttf;*.otf", Title = "Importar fonte" };
            if (dlg.ShowDialog(this) != true) return null;
            try
            {
                var names = FontManager.Import(dlg.FileName);
                if (names.Count == 0) { MessageBox.Show(this, "A fonte foi copiada, mas nenhuma família foi reconhecida.", "VTZ Studio"); return null; }
                return names[0];
            }
            catch (Exception ex) { MessageBox.Show(this, "Fonte recusada: " + ex.Message, "VTZ Studio"); return null; }
        }

        void Buttons(params object[] pairs)
        {
            var wrap = new WrapPanel { Margin = new Thickness(-6, 6, 0, 6) };
            var tags = new StringBuilder();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                string label = (string)pairs[i]; var act = (Action)pairs[i + 1];
                var b = Btn("", label, act, false);
                ((StackPanel)b.Child).Children.RemoveAt(0);
                ((TextBlock)((StackPanel)b.Child).Children[0]).Margin = new Thickness(0, 0, 0, 1);
                b.Margin = new Thickness(6, 0, 0, 6);
                wrap.Children.Add(b);
                tags.Append(label).Append(' ');
            }
            Add(wrap, tags.ToString());
        }

        FrameworkElement ListRow(string text, string sub, params object[] pairs)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Ui.Label(text, 13, Ui.B(TEXT), FontWeights.Normal));
            if (!string.IsNullOrEmpty(sub)) sp.Children.Add(Ui.Label(sub, 11.5, Ui.B(TEXT2), FontWeights.Normal));
            g.Children.Add(sp);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                var b = Btn((string)pairs[i], "", (Action)pairs[i + 1], false);
                b.Padding = new Thickness(9, 7, 9, 7);
                ((StackPanel)b.Child).Children.RemoveAt(1);
                btns.Children.Add(b);
            }
            Grid.SetColumn(btns, 1); g.Children.Add(btns);
            var card = new Border { Child = g, Padding = new Thickness(10, 6, 6, 6), CornerRadius = new CornerRadius(9), Background = Ui.B(PANEL2), BorderBrush = Ui.B(LINE), BorderThickness = new Thickness(1), Margin = new Thickness(0, 2, 0, 2) };
            card.Tag = text;
            return card;
        }

        string Ask(string title, string initial)
        {
            var w = new Window { Title = title, Width = 420, SizeToContent = SizeToContent.Height, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Background = Ui.B(PANEL), Foreground = Ui.B(TEXT) };
            w.SourceInitialized += delegate { Native.DarkTitleBar(new System.Windows.Interop.WindowInteropHelper(w).Handle); };
            var sp = new StackPanel { Margin = new Thickness(18) };
            sp.Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 0, 0, 8), Foreground = Ui.B(TEXT) });
            var f = Field(initial); sp.Children.Add(f);
            string result = null;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            row.Children.Add(Btn("", "Cancelar", delegate { w.Close(); }, false));
            row.Children.Add(Btn("", "OK", delegate { result = f.Text; w.Close(); }, true));
            sp.Children.Add(row);
            f.KeyDown += (s, e) => { if (e.Key == Key.Enter) { result = f.Text; w.Close(); } else if (e.Key == Key.Escape) w.Close(); };
            w.Content = sp;
            w.Loaded += delegate { f.Focus(); f.SelectAll(); };
            w.ShowDialog();
            return string.IsNullOrWhiteSpace(result) ? null : result.Trim();
        }

        // ================================================================ categories
        ProfileCfg P { get { return cfg.Theme.Profile; } }
        BackgroundCfg BGc { get { return cfg.Theme.Background; } }
        FrameCfg F { get { return cfg.Theme.Frame; } }
        LayoutCfg L { get { return cfg.Theme.Layout; } }
        AppsCfg A { get { return cfg.Theme.Apps; } }
        GeneralCfg G { get { return cfg.General; } }

        void BuildGeneral()
        {
            Section("Menu Iniciar nativo do Windows");
            Toggle("Nunca abrir o menu nativo com a tecla Windows", () => G.BlockNative, v => G.BlockNative = v);
            Toggle("Ctrl+Esc também abre o VTZ Start (desligado: Ctrl+Esc abre o menu nativo)", () => G.BlockCtrlEsc, v => G.BlockCtrlEsc = v);
            AddNote("O menu nativo não é removido: ele abre com Ctrl+Esc, pela bandeja → \"Abrir menu nativo do Windows\" ou quando o VTZ Start não está rodando. Com o bloqueio ligado, a tecla Windows sozinha nunca o abre, em nenhum estado do VTZ Start. Win+E, Win+R, Win+D e as outras combinações continuam funcionando.");
            Buttons("Abrir menu nativo agora", (Action)delegate { InputHooks.OpenNativeMenu(); });
            Section("Fixar pelo botão direito do Windows");
            Toggle("Mostrar \"Fixar no VTZ Start\" ao clicar com o botão direito em arquivos, atalhos, programas e pastas", () => G.ExplorerPin, v => G.ExplorerPin = v);
            AddNote("No Windows 11 a opção fica em \"Mostrar mais opções\" (ou Shift+F10). Dentro do menu também dá para arrastar um app de \"Todos os apps\" ou da pesquisa até \"Início\" e soltar na grade de fixados.");
            Section("Barra de tarefas do Windows");
            Toggle("Ocultar a barra de tarefas (não aparece nem ao encostar o mouse embaixo)", () => G.HideTaskbar, v => G.HideTaskbar = v);
            AddNote("A barra fica escondida enquanto o VTZ Start estiver aberto e as janelas maximizadas usam a tela inteira. Ela volta sozinha ao desligar esta opção, ao sair do VTZ Start ou com restaurar-menu-nativo.bat. Com ela oculta, o ícone da bandeja some junto: abra o VTZ Start pela tecla Windows ou Ctrl+Alt+Espaço. Se o MyDockFinder também estiver ocultando a barra, deixe só um dos dois fazendo isso.");
            Section("Proteção contra falhas");
            Toggle("Reiniciar o VTZ Start automaticamente se ele travar", () => G.Guard, v => G.Guard = v);
            AddNote("Um processo guardião, leve e sem interface, reabre o VTZ Start em cerca de 1 segundo se ele fechar por erro. Fechar pela bandeja ou pelo Gerenciador de Tarefas é respeitado.");
            Section("Janelas de administrador");
            AddNote("O Windows não entrega as teclas digitadas sobre uma janela de administrador (Gerenciador de Tarefas, instaladores, Prompt como admin) a programas comuns. Nessas janelas, a tecla Windows abriria o menu nativo. O modo administrador resolve isso: o VTZ Start passa a iniciar por uma tarefa agendada com privilégios elevados (uma confirmação do UAC só ao ativar). Os apps continuam abrindo como usuário normal.");
            AddNote(G.Elevated ? (Elevation.IsElevated ? "Estado: ATIVO (executando como administrador)." : "Estado: ativado, mas esta instância não está elevada. Reinicie o PC ou use o botão abaixo.") : "Estado: desativado.");
            if (!G.Elevated)
                Buttons("Ativar modo administrador", (Action)delegate
                {
                    if (dirty) Save();
                    if (!app.SetElevated(true)) status.Text = "Modo administrador não ativado (UAC cancelado ou erro)";
                });
            else
                Buttons("Desativar modo administrador", (Action)delegate
                {
                    if (dirty) Save();
                    if (app.SetElevated(false)) { cfg.General.Elevated = false; committed = Json.Write(cfg); RefreshProps(); }
                    else status.Text = "Não foi possível desativar (UAC cancelado ou erro)";
                }, "Reiniciar como administrador", (Action)delegate { Guard.RequestStop(); Elevation.RelaunchAfterExit(true); app.Exit(); });

            Section("Abrir o VTZ Start");
            Toggle("Tecla Windows abre o VTZ Start", () => G.WinKey, v => G.WinKey = v);
            Toggle("Clique no botão Iniciar abre o VTZ Start", () => G.StartButton, v => G.StartButton = v);
            Toggle("Atalho alternativo Ctrl+Alt+Espaço", () => G.AltHotkey, v => G.AltHotkey = v);
            Toggle("Fechar ao clicar fora", () => G.CloseOnDeactivate, v => G.CloseOnDeactivate = v);
            Toggle("Abrir no monitor onde está o cursor", () => G.CursorMonitor, v => G.CursorMonitor = v);
            Toggle("Confirmar antes de desligar/reiniciar", () => G.ConfirmPower, v => G.ConfirmPower = v);
            Section("Sistema");
            Toggle("Iniciar com o Windows", () => G.Autostart, v => G.Autostart = v);
            Toggle("Ícone na bandeja do sistema", () => G.Tray, v => G.Tray = v);
            Toggle("Manter nome e foto ao trocar de tema", () => G.KeepIdentity, v => G.KeepIdentity = v);
            Section("Emergência");
            AddNote("Ctrl+Alt+Shift+F12 encerra o VTZ Start (o guardião respeita) e o menu nativo volta a abrir pela tecla Windows. O VTZ Start não altera arquivos do Windows.");
            Buttons("Pausar (Win não abre nada)", (Action)delegate { app.SetPaused(true); status.Text = "Pausado"; },
                    "Retomar", (Action)delegate { app.SetPaused(false); status.Text = "VTZ Start ativo"; },
                    "Sair do VTZ Start", (Action)delegate { app.Exit(); });
        }

        void BuildProfile()
        {
            Section("Nome");
            TextRow("Nome exibido", () => P.Name, v => P.Name = v);
            FontRow("Fonte", () => P.NameFont, v => P.NameFont = v);
            Slider("Tamanho", () => P.NameSize, v => P.NameSize = v, 8, 120, 1, "0");
            Choice("Peso", new[] { "Light", "Normal", "Medium", "SemiBold", "Bold", "Black" }, new[] { "Fino", "Normal", "Médio", "Semi-negrito", "Negrito", "Black" }, () => P.NameWeight, v => P.NameWeight = v);
            ColorRow("Cor", () => P.NameColor, v => P.NameColor = v);
            Slider("Posição horizontal", () => P.NameX, v => P.NameX = v, -100, F.Width, 1, "0");
            Slider("Posição vertical", () => P.NameY, v => P.NameY = v, -100, 400, 1, "0");
            Slider("Rotação", () => P.NameRotation, v => P.NameRotation = v, -180, 180, 1, "0");
            Slider("Espaço entre letras", () => P.NameSpacing, v => P.NameSpacing = v, -5, 30, 0.5, "0.0");
            Slider("Opacidade", () => P.NameOpacity, v => P.NameOpacity = v, 0, 1, 0.01, "0.00");

            Section("Efeitos do nome (todos opcionais)");
            Choice("Preenchimento", new[] { "none", "gradient", "rgb" }, new[] { "Cor", "Gradiente", "RGB animado" }, () => P.NameEffect, v => P.NameEffect = v);
            ColorRow("Gradiente: início", () => P.NameGrad1, v => P.NameGrad1 = v);
            ColorRow("Gradiente: fim", () => P.NameGrad2, v => P.NameGrad2 = v);
            Toggle("Sombra", () => P.NameShadow, v => P.NameShadow = v);
            Slider("Glow / neon", () => P.NameGlow, v => P.NameGlow = v, 0, 1, 0.01, "0.00");
            ColorRow("Cor do glow", () => P.NameGlowColor, v => P.NameGlowColor = v);
            Slider("Contorno", () => P.NameOutline, v => P.NameOutline = v, 0, 6, 0.5, "0.0");
            ColorRow("Cor do contorno", () => P.NameOutlineColor, v => P.NameOutlineColor = v);
            Toggle("Efeito respiração", () => P.NameBreathing, v => P.NameBreathing = v);
            Toggle("Efeito digitação ao abrir", () => P.NameTyping, v => P.NameTyping = v);
            Slider("Velocidade dos efeitos", () => P.EffectSpeed, v => P.EffectSpeed = v, 0.2, 4, 0.1, "0.0");
            Buttons("Preset Neon", (Action)delegate { Before(); P.NameGlow = 0.85; P.NameGlowColor = L.AccentColor; P.NameColor = "#FFFFFFFF"; P.NameEffect = "none"; Changed(); RefreshProps(); },
                    "Preset Gradiente", (Action)delegate { Before(); P.NameEffect = "gradient"; P.NameGrad1 = "#FFFFFFFF"; P.NameGrad2 = L.AccentColor; Changed(); RefreshProps(); },
                    "Limpar efeitos", (Action)delegate { Before(); P.NameEffect = "none"; P.NameGlow = 0; P.NameOutline = 0; P.NameBreathing = false; P.NameTyping = false; Changed(); RefreshProps(); });

            Section("Subtítulo e frases");
            TextRow("Texto", () => P.Subtitle, v => P.Subtitle = v);
            AddNote("Separe várias frases com | para alterná-las automaticamente. Ex.: Bom dia|Foco total|VTZ Start");
            FontRow("Fonte", () => P.SubtitleFont, v => P.SubtitleFont = v);
            Slider("Tamanho", () => P.SubtitleSize, v => P.SubtitleSize = v, 6, 60, 0.5, "0.0");
            ColorRow("Cor", () => P.SubtitleColor, v => P.SubtitleColor = v);
            Toggle("Mostrar logo VTZ", () => P.SubtitleLogo, v => P.SubtitleLogo = v);
            Slider("Troca de frase (s)", () => P.PhraseSeconds, v => P.PhraseSeconds = v, 1, 30, 0.5, "0.0");

            Section("Foto de perfil");
            FileRow("Foto (PNG, JPG, WebP, GIF)", () => P.AvatarPath, v => P.AvatarPath = v, null);
            Toggle("Mostrar foto", () => P.ShowAvatar, v => P.ShowAvatar = v);
            Choice("Formato", new[] { "circle", "rounded", "square", "hexagon", "diamond" }, new[] { "Circular", "Arredondado", "Quadrado", "Hexágono", "Losango" }, () => P.AvatarShape, v => P.AvatarShape = v);
            Slider("Tamanho", () => P.AvatarSize, v => P.AvatarSize = v, 16, 300, 1, "0");
            Slider("Posição horizontal", () => P.AvatarX, v => P.AvatarX = v, -100, F.Width, 1, "0");
            Slider("Posição vertical", () => P.AvatarY, v => P.AvatarY = v, -100, 400, 1, "0");
            Slider("Zoom", () => P.AvatarZoom, v => P.AvatarZoom = v, 0.5, 5, 0.05, "0.00");
            Slider("Recorte horizontal", () => P.AvatarOffsetX, v => P.AvatarOffsetX = v, -1, 1, 0.01, "0.00");
            Slider("Recorte vertical", () => P.AvatarOffsetY, v => P.AvatarOffsetY = v, -1, 1, 0.01, "0.00");
            Slider("Rotação", () => P.AvatarRotation, v => P.AvatarRotation = v, -180, 180, 1, "0");
            Slider("Opacidade", () => P.AvatarOpacity, v => P.AvatarOpacity = v, 0, 1, 0.01, "0.00");
            Slider("Espessura da borda", () => P.AvatarBorder, v => P.AvatarBorder = v, 0, 20, 0.5, "0.0");
            Choice("Borda", new[] { "solid", "gradient", "rgb" }, new[] { "Sólida", "Gradiente", "RGB" }, () => P.AvatarBorderMode, v => P.AvatarBorderMode = v);
            ColorRow("Cor da borda", () => P.AvatarBorderColor, v => P.AvatarBorderColor = v);
            ColorRow("Cor da borda 2", () => P.AvatarBorderColor2, v => P.AvatarBorderColor2 = v);
            Slider("Brilho (glow)", () => P.AvatarGlow, v => P.AvatarGlow = v, 0, 1, 0.01, "0.00");
            ColorRow("Cor do brilho", () => P.AvatarGlowColor, v => P.AvatarGlowColor = v);
            Toggle("Sombra", () => P.AvatarShadow, v => P.AvatarShadow = v);

            Section("Banner");
            Choice("Tipo", new[] { "none", "color", "gradient", "image" }, new[] { "Nenhum", "Cor", "Gradiente", "Imagem/GIF" }, () => P.BannerMode, v => P.BannerMode = v);
            FileRow("Imagem ou GIF", () => P.BannerPath, v => { P.BannerPath = v; if (!string.IsNullOrEmpty(v)) P.BannerMode = "image"; }, null);
            ColorRow("Cor 1", () => P.BannerColor1, v => P.BannerColor1 = v);
            ColorRow("Cor 2", () => P.BannerColor2, v => P.BannerColor2 = v);
            Slider("Ângulo", () => P.BannerAngle, v => P.BannerAngle = v, 0, 360, 1, "0");
            Slider("Altura", () => P.BannerHeight, v => P.BannerHeight = v, 0, 600, 1, "0");
            Slider("Opacidade", () => P.BannerOpacity, v => P.BannerOpacity = v, 0, 1, 0.01, "0.00");
            Toggle("Desvanecer na parte de baixo", () => P.BannerFade, v => P.BannerFade = v);
            Slider("Zoom", () => P.BannerZoom, v => P.BannerZoom = v, 1, 5, 0.05, "0.00");
            Slider("Posição vertical", () => P.BannerOffsetY, v => P.BannerOffsetY = v, -1, 1, 0.01, "0.00");

            Section("Cabeçalho");
            Toggle("Mostrar cabeçalho", () => P.ShowHeader, v => P.ShowHeader = v);
            Slider("Altura do cabeçalho", () => P.HeaderHeight, v => P.HeaderHeight = v, 40, 400, 1, "0");
            Toggle("Botões editar / trocar tema", () => P.ShowTopButtons, v => P.ShowTopButtons = v);
        }

        void BuildAppearance()
        {
            Section("Cores");
            ColorRow("Destaque (accent)", () => L.AccentColor, v => L.AccentColor = v);
            ColorRow("Texto", () => L.TextColor, v => L.TextColor = v);
            ColorRow("Texto secundário", () => L.SecondaryText, v => L.SecondaryText = v);
            ColorRow("Cards", () => L.CardColor, v => L.CardColor = v);
            ColorRow("Borda dos cards", () => L.CardBorder, v => L.CardBorder = v);
            ColorRow("Hover", () => L.HoverColor, v => L.HoverColor = v);
            ColorRow("Selecionado", () => L.SelectedColor, v => L.SelectedColor = v);
            Section("Tipografia");
            FontRow("Fonte da interface", () => L.FontFamily, v => L.FontFamily = v);
            Section("Personalização inteligente (local, sem IA online)");
            Buttons("Criar cores a partir de uma imagem…", (Action)PaletteFromImage,
                    "Corrigir contraste do texto", (Action)FixContrast,
                    "Cores harmônicas do destaque", (Action)Harmonize);
            AddNote("A paleta é extraída localmente da imagem. O contraste segue a recomendação WCAG (mínimo 4,5:1).");
        }

        void PaletteFromImage()
        {
            var dlg = new OpenFileDialog { Filter = "Imagens|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp", Title = "Imagem para gerar o tema (ex.: seu wallpaper)" };
            if (dlg.ShowDialog(this) != true) return;
            Color avg;
            var pal = ImageLoader.Palette(dlg.FileName, out avg);
            if (pal.Count == 0) { MessageBox.Show(this, "Não foi possível ler a imagem.", "VTZ Studio"); return; }
            Before();
            Func<Color, double> sat = c => { double mx = Math.Max(c.R, Math.Max(c.G, c.B)), mn = Math.Min(c.R, Math.Min(c.G, c.B)); return mx == 0 ? 0 : (mx - mn) / mx * (mx / 255.0); };
            var accentC = pal.OrderByDescending(sat).First();
            if (Col.Luminance(accentC) < 0.12) accentC = Col.FromHsv(Hue(accentC), 0.7, 1);
            var dark = Color.FromArgb(0xE6, (byte)(avg.R * 0.18), (byte)(avg.G * 0.18), (byte)(avg.B * 0.18));
            L.AccentColor = Col.Hex(accentC); L.SearchBorder = Col.Hex(Col.WithAlpha(accentC, 0.8)); L.SelectedColor = Col.Hex(Col.WithAlpha(accentC, 0.18));
            BGc.Color1 = Col.Hex(dark); BGc.Color2 = Col.Hex(Color.FromArgb(0xE6, (byte)(avg.R * 0.3), (byte)(avg.G * 0.3), (byte)(avg.B * 0.3)));
            P.AvatarBorderColor = L.AccentColor; P.AvatarGlowColor = L.AccentColor;
            Changed(); FixContrast(); RefreshProps();
        }

        static double Hue(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
            if (d == 0) return 0;
            double h = mx == r ? ((g - b) / d) % 6 : mx == g ? (b - r) / d + 2 : (r - g) / d + 4;
            return h * 60;
        }

        void FixContrast()
        {
            var bg = Col.Parse(BGc.Color1);
            var opaque = Color.FromRgb((byte)(bg.R * bg.A / 255), (byte)(bg.G * bg.A / 255), (byte)(bg.B * bg.A / 255));
            Before();
            if (Col.Contrast(Col.Parse(L.TextColor), opaque) < 4.5) L.TextColor = Col.Luminance(opaque) > 0.4 ? "#FF111318" : "#FFF2F5FA";
            if (Col.Contrast(Col.Parse(L.SecondaryText), opaque) < 3) L.SecondaryText = Col.Luminance(opaque) > 0.4 ? "#CC2A303A" : "#B3C2CCDD";
            if (Col.Contrast(Col.Parse(A.LabelColor), opaque) < 4.5) A.LabelColor = L.TextColor;
            Changed(); RefreshProps();
            status.Text = "Contraste verificado";
        }

        void Harmonize()
        {
            var a = Col.Parse(L.AccentColor); double h = Hue(a);
            Before();
            P.AvatarBorderColor = L.AccentColor;
            P.AvatarBorderColor2 = Col.Hex(Col.FromHsv(h + 40, 0.65, 1));
            P.NameGrad2 = Col.Hex(Col.FromHsv(h - 20, 0.45, 1));
            F.BorderColor2 = Col.Hex(Col.WithAlpha(Col.FromHsv(h + 180, 0.5, 1), 0.2));
            L.SelectedColor = Col.Hex(Col.WithAlpha(a, 0.18));
            L.SearchBorder = Col.Hex(Col.WithAlpha(a, 0.8));
            Changed(); RefreshProps();
        }

        void BuildBackground()
        {
            Section("Material");
            Choice("Efeito do sistema", new[] { "none", "blur", "acrylic" }, new[] { "Nenhum", "Desfoque", "Acrylic" }, () => BGc.Material, v => BGc.Material = v);
            ColorRow("Tinta do Acrylic", () => BGc.AcrylicTint, v => BGc.AcrylicTint = v);
            AddNote("Desfoque e Acrylic usam a composição do próprio Windows 10 e só aparecem no menu real (botão Testar menu). Mica é exclusivo do Windows 11 e não é simulado. Com esses efeitos a sombra externa fica desativada.");
            Section("Preenchimento");
            Choice("Tipo", new[] { "solid", "linear", "radial", "image" }, new[] { "Cor", "Linear", "Radial", "Imagem/GIF" }, () => BGc.Fill, v => BGc.Fill = v);
            ColorRow("Cor 1", () => BGc.Color1, v => BGc.Color1 = v);
            ColorRow("Cor 2", () => BGc.Color2, v => BGc.Color2 = v);
            Slider("Ângulo do gradiente", () => BGc.Angle, v => BGc.Angle = v, 0, 360, 1, "0");
            AddNote("Use transparência (canal alfa) nas cores para deixar o Acrylic aparecer.");
            Section("Imagem ou GIF");
            FileRow("Arquivo", () => BGc.ImagePath, v => { BGc.ImagePath = v; if (!string.IsNullOrEmpty(v)) BGc.Fill = "image"; }, null);
            Choice("Ajuste", new[] { "Fill", "Uniform", "UniformToFill", "Tile" }, new[] { "Esticar", "Caber", "Preencher", "Repetir" }, () => BGc.ImageStretch, v => BGc.ImageStretch = v);
            Choice("Alinhamento H", new[] { "Left", "Center", "Right" }, new[] { "Esquerda", "Centro", "Direita" }, () => BGc.AlignX, v => BGc.AlignX = v);
            Choice("Alinhamento V", new[] { "Top", "Center", "Bottom" }, new[] { "Topo", "Centro", "Base" }, () => BGc.AlignY, v => BGc.AlignY = v);
            Slider("Zoom", () => BGc.ImageZoom, v => BGc.ImageZoom = v, 1, 5, 0.05, "0.00");
            Slider("Opacidade", () => BGc.ImageOpacity, v => BGc.ImageOpacity = v, 0, 1, 0.01, "0.00");
            Slider("Desfoque", () => BGc.ImageBlur, v => BGc.ImageBlur = v, 0, 60, 1, "0");
            Slider("Brilho", () => BGc.Brightness, v => BGc.Brightness = v, -1, 1, 0.01, "0.00");
            Slider("Contraste", () => BGc.Contrast, v => BGc.Contrast = v, -1, 1, 0.01, "0.00");
            Slider("Saturação", () => BGc.Saturation, v => BGc.Saturation = v, -1, 1, 0.01, "0.00");
            Slider("Velocidade do GIF", () => BGc.AnimSpeed, v => BGc.AnimSpeed = v, 0.1, 4, 0.1, "0.0");
            Toggle("Repetir GIF em loop", () => BGc.Loop, v => BGc.Loop = v);
            AddNote("GIFs pausam sozinhos quando o menu está fechado. Vídeo MP4/WebM não é suportado nesta versão.");
            Section("Sobreposição");
            Slider("Escurecer", () => BGc.Darken, v => BGc.Darken = v, 0, 1, 0.01, "0.00");
            ColorRow("Cor sobreposta", () => BGc.OverlayColor, v => BGc.OverlayColor = v);
        }

        void BuildFrame()
        {
            Section("Formatos prontos");
            Buttons("Retangular", (Action)delegate { Shape(980, 760, 0, null, null); }, "Quadrado", (Action)delegate { Shape(760, 760, 12, null, null); },
                    "Compacto", (Action)delegate { Shape(640, 620, 14, null, null); }, "Alongado", (Action)delegate { Shape(620, 900, 16, null, null); },
                    "Arredondado", (Action)delegate { Shape(F.Width, F.Height, 32, null, null); }, "Flutuante", (Action)delegate { Shape(F.Width, F.Height, 22, null, 24); },
                    "Centralizado", (Action)delegate { Shape(F.Width, F.Height, F.RadiusTL, "center", null); }, "Clássico", (Action)delegate { Shape(560, 680, 8, "bottomleft", 0); },
                    "Estilo macOS", (Action)delegate { Shape(760, 660, 22, "bottomcenter", 16); }, "Estilo Windows 11", (Action)delegate { Shape(660, 720, 8, "bottomcenter", 12); },
                    "Mockup VTZ", (Action)delegate { Shape(980, 830, 18, "bottomleft", 12); });
            Section("Dimensões");
            Slider("Largura", () => F.Width, v => F.Width = v, 320, 2000, 2, "0");
            Slider("Altura", () => F.Height, v => F.Height = v, 300, 1400, 2, "0");
            Section("Posição na tela");
            Choice("Posição", new[] { "bottomleft", "bottomcenter", "bottomright", "center", "topleft" }, new[] { "Inferior esquerda", "Inferior central", "Inferior direita", "Centro", "Superior esquerda" }, () => F.Position, v => F.Position = v);
            Slider("Margem horizontal", () => F.OffsetX, v => F.OffsetX = v, -200, 800, 1, "0");
            Slider("Distância da barra", () => F.OffsetY, v => F.OffsetY = v, -200, 600, 1, "0");
            Choice("Ancorar em", new[] { "auto", "bottom", "top" }, new[] { "Automático", "Embaixo", "Em cima" }, () => F.Anchor, v => F.Anchor = v);
            Slider("Espaço para o dock", () => F.DockGap, v => F.DockGap = v, 0, 300, 1, "0");
            AddNote("Automático segue a barra de tarefas do Windows. Com ela escondida (MyDockFinder e outros docks), o menu fica embaixo, acima do dock, deixando o espaço acima livre. Ajuste \"Espaço para o dock\" até o menu encostar no dock como você quer. Use o botão Testar menu para conferir.");
            Section("Cantos");
            Slider("Todos os cantos", () => F.RadiusTL, v => { F.RadiusTL = F.RadiusTR = F.RadiusBR = F.RadiusBL = v; }, 0, 120, 1, "0");
            Slider("Superior esquerdo", () => F.RadiusTL, v => F.RadiusTL = v, 0, 120, 1, "0");
            Slider("Superior direito", () => F.RadiusTR, v => F.RadiusTR = v, 0, 120, 1, "0");
            Slider("Inferior direito", () => F.RadiusBR, v => F.RadiusBR = v, 0, 120, 1, "0");
            Slider("Inferior esquerdo", () => F.RadiusBL, v => F.RadiusBL = v, 0, 120, 1, "0");
            Section("Borda");
            Slider("Espessura", () => F.BorderThickness, v => F.BorderThickness = v, 0, 10, 0.5, "0.0");
            Choice("Tipo", new[] { "solid", "gradient", "rgb" }, new[] { "Sólida", "Gradiente", "RGB" }, () => F.BorderMode, v => F.BorderMode = v);
            ColorRow("Cor", () => F.BorderColor, v => F.BorderColor = v);
            ColorRow("Cor 2 (gradiente)", () => F.BorderColor2, v => F.BorderColor2 = v);
            Section("Sombra e brilho externos");
            Slider("Sombra", () => F.ShadowSize, v => F.ShadowSize = v, 0, 80, 1, "0");
            Slider("Opacidade da sombra", () => F.ShadowOpacity, v => F.ShadowOpacity = v, 0, 1, 0.01, "0.00");
            ColorRow("Cor da sombra", () => F.ShadowColor, v => F.ShadowColor = v);
            Slider("Glow externo", () => F.GlowSize, v => F.GlowSize = v, 0, 80, 1, "0");
            ColorRow("Cor do glow", () => F.GlowColor, v => F.GlowColor = v);
        }

        void Shape(double w, double h, double r, string pos, double? offset)
        {
            Before();
            F.Width = w; F.Height = h; F.RadiusTL = F.RadiusTR = F.RadiusBR = F.RadiusBL = r;
            if (pos != null) F.Position = pos;
            if (offset.HasValue) { F.OffsetX = offset.Value; F.OffsetY = offset.Value; }
            Changed(); RefreshProps();
        }

        void BuildLayoutProps()
        {
            Section("Espaçamento");
            Slider("Margem interna", () => L.Padding, v => L.Padding = v, 0, 80, 1, "0");
            Slider("Espaço entre blocos", () => L.Spacing, v => L.Spacing = v, 0, 60, 1, "0");
            Slider("Arredondamento dos cards", () => L.CardRadius, v => L.CardRadius = v, 0, 40, 1, "0");
            Section("Barra de pesquisa");
            Toggle("Mostrar pesquisa", () => L.ShowSearch, v => L.ShowSearch = v);
            Slider("Altura", () => L.SearchHeight, v => L.SearchHeight = v, 28, 90, 1, "0");
            Slider("Arredondamento", () => L.SearchRadius, v => L.SearchRadius = v, 0, 45, 1, "0");
            ColorRow("Fundo", () => L.SearchBg, v => L.SearchBg = v);
            ColorRow("Borda", () => L.SearchBorder, v => L.SearchBorder = v);
            TextRow("Texto de dica", () => L.SearchHint, v => L.SearchHint = v);
            Section("Barra lateral");
            Toggle("Mostrar barra lateral", () => L.ShowSidebar, v => L.ShowSidebar = v);
            Toggle("Do lado direito", () => L.SidebarRight, v => L.SidebarRight = v);
            Slider("Largura", () => L.SidebarWidth, v => L.SidebarWidth = v, 120, 420, 1, "0");
            Toggle("Pastas (Documentos, Downloads…)", () => L.ShowLibraries, v => L.ShowLibraries = v);
            Toggle("Favoritos", () => L.ShowFavorites, v => L.ShowFavorites = v);
            Section("Rodapé e energia");
            Toggle("Mostrar rodapé", () => L.ShowFooter, v => L.ShowFooter = v);
            Toggle("Marca VTZ Start", () => L.ShowBrand, v => L.ShowBrand = v);
            Choice("Estilo dos botões", new[] { "pill", "icon" }, new[] { "Com texto", "Só ícone" }, () => L.PowerStyle, v => L.PowerStyle = v);
            foreach (var act in new[] { "shutdown", "restart", "sleep", "lock", "logoff", "settings" })
            {
                string a = act;
                Toggle("Botão " + Launcher.PowerLabel(a), () => PowerList().Contains(a), v =>
                {
                    var l = PowerList();
                    if (v && !l.Contains(a)) l.Add(a); else if (!v) l.Remove(a);
                    var order = new[] { "lock", "logoff", "shutdown", "restart", "sleep", "settings" };
                    L.PowerButtons = string.Join(",", l.OrderBy(x => L.PowerButtons.IndexOf(x) >= 0 ? L.PowerButtons.IndexOf(x) : 100 + Array.IndexOf(order, x)));
                });
            }
        }

        List<string> PowerList() { return (L.PowerButtons ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); }

        void BuildComponents()
        {
            AddNote("Liga e desliga blocos inteiros do menu. Elementos estruturais podem ser ocultados mas não excluídos, para o menu nunca ficar inutilizável.");
            Section("Estrutura");
            Toggle("Cabeçalho (foto, nome, banner)", () => P.ShowHeader, v => P.ShowHeader = v);
            Toggle("Foto de perfil", () => P.ShowAvatar, v => P.ShowAvatar = v);
            Toggle("Banner", () => P.BannerMode != "none", v => P.BannerMode = v ? (string.IsNullOrEmpty(P.BannerPath) ? "gradient" : "image") : "none");
            Toggle("Pesquisa", () => L.ShowSearch, v => L.ShowSearch = v);
            Toggle("Barra lateral", () => L.ShowSidebar, v => L.ShowSidebar = v);
            Toggle("Título \"Apps fixos\"", () => L.ShowPinnedHeader, v => L.ShowPinnedHeader = v);
            Toggle("Área de widgets", () => L.ShowWidgets, v => L.ShowWidgets = v);
            Toggle("Rodapé com energia", () => L.ShowFooter, v => L.ShowFooter = v);
            Buttons("Modo minimalista (só pesquisa e apps)", (Action)delegate
            {
                Before(); P.ShowHeader = false; L.ShowSidebar = false; L.ShowWidgets = false; L.ShowBrand = false; L.PowerStyle = "icon"; Changed(); RefreshProps();
            }, "Mostrar tudo", (Action)delegate
            {
                Before(); P.ShowHeader = true; L.ShowSidebar = true; L.ShowWidgets = true; L.ShowSearch = true; L.ShowFooter = true; L.ShowBrand = true; L.ShowPinnedHeader = true; Changed(); RefreshProps();
            });
        }

        void BuildApps()
        {
            Section("Apps fixados");
            Choice("Estilo", new[] { "grid", "list" }, new[] { "Grade", "Lista" }, () => A.PinnedStyle, v => A.PinnedStyle = v);
            Slider("Colunas", () => A.Columns, v => A.Columns = (int)v, 1, 12, 1, "0");
            Slider("Linhas visíveis", () => A.Rows, v => A.Rows = (int)v, 1, 10, 1, "0");
            Slider("Espaçamento", () => A.Spacing, v => A.Spacing = v, 0, 40, 1, "0");
            Toggle("Mostrar nomes", () => A.ShowLabels, v => A.ShowLabels = v);
            Slider("Tamanho dos nomes", () => A.LabelSize, v => A.LabelSize = v, 8, 24, 0.5, "0.0");
            ColorRow("Cor dos nomes", () => A.LabelColor, v => A.LabelColor = v);
            FontRow("Fonte dos nomes", () => string.IsNullOrEmpty(A.LabelFont) ? L.FontFamily : A.LabelFont, v => A.LabelFont = v);
            Choice("Ao passar o mouse", new[] { "none", "highlight", "scale", "glow" }, new[] { "Nada", "Destacar", "Ampliar", "Brilho" }, () => A.Hover, v => A.Hover = v);
            Slider("Ampliação", () => A.HoverScale, v => A.HoverScale = v, 1, 1.4, 0.01, "0.00");

            Section("Organizar fixados");
            AddNote("Também dá para arrastar os ícones na pré-visualização ou no menu para reordenar, e clicar com o botão direito em qualquer app para fixar, ocultar ou trocar o ícone.");
            var pins = cfg.User.Pinned;
            for (int i = 0; i < pins.Count; i++)
            {
                int idx = i; string id = pins[i];
                var app = AppCatalog.Find(id);
                target.Children.Add(ListRow(app != null ? app.Name : id, app == null ? "não encontrado neste PC" : null,
                    "\uE70E", (Action)delegate { if (idx > 0) { Before(); pins.RemoveAt(idx); pins.Insert(idx - 1, id); Changed(); RefreshProps(); } },
                    "\uE70D", (Action)delegate { if (idx < pins.Count - 1) { Before(); pins.RemoveAt(idx); pins.Insert(idx + 1, id); Changed(); RefreshProps(); } },
                    "\uE711", (Action)delegate { Before(); pins.RemoveAt(idx); Changed(); RefreshProps(); }));
            }
            Buttons("Adicionar arquivo, atalho ou programa…", (Action)delegate
            {
                var dlg = new OpenFileDialog { Title = "Fixar no VTZ Start", Filter = "Programas e atalhos|*.exe;*.lnk;*.url;*.bat;*.cmd;*.msc|Todos os arquivos|*.*", Multiselect = true };
                if (dlg.ShowDialog(this) != true) return;
                Before();
                foreach (var f in dlg.FileNames) { var id = AppCatalog.IdForPath(f); if (id != null && !cfg.User.Pinned.Contains(id)) cfg.User.Pinned.Add(id); }
                Changed(); RefreshProps();
            });
            Buttons("Adicionar app…", (Action)AddPinnedDialog, "Restaurar fixados padrão", (Action)delegate { Before(); cfg.User.Pinned = Search.DefaultPins(); Changed(); RefreshProps(); });

            Section("Apps ocultos");
            if (cfg.User.Hidden.Count == 0) AddNote("Nenhum app oculto.");
            foreach (var id in cfg.User.Hidden.ToList())
            {
                string hid = id; var a = AppCatalog.Find(id);
                target.Children.Add(ListRow(a != null ? a.Name : id, null, "\uE7B3", (Action)delegate { Before(); cfg.User.Hidden.Remove(hid); Changed(); RefreshProps(); }));
            }

            Section("Favoritos da barra lateral");
            foreach (var f in cfg.User.Favorites.ToList())
            {
                var fav = f;
                target.Children.Add(ListRow(f.Name, f.Target,
                    "\uE8AC", (Action)delegate { string n = Ask("Novo nome", fav.Name); if (n != null) { Before(); fav.Name = n; Changed(); RefreshProps(); } },
                    "\uE711", (Action)delegate { Before(); cfg.User.Favorites.Remove(fav); Changed(); RefreshProps(); }));
            }
            Buttons("Adicionar pasta…", (Action)delegate
            {
                using (var d = new WF.FolderBrowserDialog { Description = "Pasta para os favoritos" })
                    if (d.ShowDialog() == WF.DialogResult.OK) { Before(); cfg.User.Favorites.Add(new Shortcut { Name = Path.GetFileName(d.SelectedPath.TrimEnd('\\')), Target = d.SelectedPath, Glyph = "\uE8B7" }); Changed(); RefreshProps(); }
            }, "Adicionar arquivo…", (Action)delegate
            {
                var d = new OpenFileDialog { Title = "Arquivo para os favoritos" };
                if (d.ShowDialog(this) == true) { Before(); cfg.User.Favorites.Add(new Shortcut { Name = Path.GetFileNameWithoutExtension(d.FileName), Target = d.FileName, Glyph = "\uE8A5" }); Changed(); RefreshProps(); }
            }, "Adicionar site/URL…", (Action)delegate
            {
                string url = Ask("Endereço (https://…) ou comando (ms-settings:…)", "https://");
                if (url == null) return;
                string n = Ask("Nome do atalho", url.Replace("https://", "").Replace("http://", "").Split('/')[0]);
                if (n == null) return;
                Before(); cfg.User.Favorites.Add(new Shortcut { Name = n, Target = url, Glyph = "\uE774" }); Changed(); RefreshProps();
            });
        }

        void AddPinnedDialog()
        {
            var w = new Window { Title = "Adicionar app aos fixados", Width = 420, Height = 560, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.B(PANEL), Foreground = Ui.B(TEXT) };
            w.SourceInitialized += delegate { Native.DarkTitleBar(new System.Windows.Interop.WindowInteropHelper(w).Handle); };
            w.Resources.Add(typeof(ScrollBar), Ui.ScrollBarStyle("#3AFFFFFF"));
            var g = new Grid { Margin = new Thickness(14) };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            var f = Field(""); g.Children.Add(f);
            var list = new StackPanel();
            var sv = new ScrollViewer { Content = list, Margin = new Thickness(0, 10, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetRow(sv, 1); g.Children.Add(sv);
            Action fill = delegate
            {
                list.Children.Clear();
                string q = Search.Norm(f.Text);
                foreach (var a in AppCatalog.Apps.Where(x => q.Length == 0 || Search.Norm(x.Name).Contains(q)).Take(300))
                {
                    var app = a;
                    bool pinned = cfg.User.Pinned.Contains(a.Id);
                    var row = new Border { Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                    row.Child = Ui.Label(a.Name + (pinned ? "  ✓" : ""), 13.5, Ui.B(pinned ? TEXT2 : TEXT), FontWeights.Normal);
                    row.MouseEnter += delegate { row.Background = Ui.B("#1AFFFFFF"); };
                    row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                    row.MouseLeftButtonUp += delegate { if (!cfg.User.Pinned.Contains(app.Id)) { Before(); cfg.User.Pinned.Add(app.Id); Changed(); } w.Close(); };
                    list.Children.Add(row);
                }
            };
            f.TextChanged += delegate { fill(); };
            fill();
            w.Content = g;
            w.Loaded += delegate { f.Focus(); };
            w.ShowDialog();
            RefreshProps();
        }

        void BuildIcons()
        {
            Section("Ícones");
            Slider("Tamanho do ícone", () => A.IconSize, v => A.IconSize = v, 16, 128, 1, "0");
            Slider("Tamanho na lista", () => A.ListIconSize, v => A.ListIconSize = v, 14, 64, 1, "0");
            Toggle("Fundo atrás do ícone", () => A.Plate, v => A.Plate = v);
            ColorRow("Cor do fundo", () => A.PlateColor, v => A.PlateColor = v);
            Slider("Arredondamento do fundo", () => A.PlateRadius, v => A.PlateRadius = v, 0, 64, 1, "0");
            Section("Pacote de ícones local");
            var gp = RowGrid("Pasta do pacote", 128);
            var lbl = Ui.Label(string.IsNullOrEmpty(A.IconPackPath) ? "Nenhuma" : Paths.Resolve(A.IconPackPath), 12.5, Ui.B(TEXT2), FontWeights.Normal);
            var sp = new StackPanel { Orientation = Orientation.Horizontal }; Grid.SetColumn(sp, 1);
            sp.Children.Add(Btn("\uE8B7", "Escolher", delegate
            {
                using (var d = new WF.FolderBrowserDialog { Description = "Pasta com ícones PNG/ICO nomeados como os apps (ex.: Spotify.png)" })
                    if (d.ShowDialog() == WF.DialogResult.OK) { Before(); A.IconPackPath = d.SelectedPath; Changed(); RefreshProps(); }
            }, false));
            sp.Children.Add(Btn("\uE711", "", delegate { Before(); A.IconPackPath = ""; Changed(); RefreshProps(); }, false));
            gp.Children.Add(sp);
            Add(gp, "Pacote de ícones pasta");
            Add(lbl, "#");
            AddNote("Os ícones são trocados apenas dentro do VTZ Start. Nenhum arquivo dos aplicativos é modificado.");
            Section("Ícones personalizados");
            if (cfg.User.IconOverrides.Count == 0) AddNote("Clique com o botão direito em um app no menu → \"Alterar ícone…\".");
            foreach (var kv in cfg.User.IconOverrides.ToList())
            {
                string id = kv.Key; var a = AppCatalog.Find(id);
                target.Children.Add(ListRow(a != null ? a.Name : id, Path.GetFileName(Paths.Resolve(kv.Value)), "\uE777", (Action)delegate { Before(); cfg.User.IconOverrides.Remove(id); IconService.InvalidateDisk(id); Changed(); RefreshProps(); }));
            }
        }

        void BuildFonts()
        {
            Section("Fonte principal");
            FontRow("Interface", () => L.FontFamily, v => L.FontFamily = v);
            FontRow("Nome do perfil", () => P.NameFont, v => P.NameFont = v);
            FontRow("Subtítulo", () => P.SubtitleFont, v => P.SubtitleFont = v);
            Section("Fontes importadas");
            AddNote("Fontes TTF/OTF importadas ficam só na pasta do VTZ Start (não são instaladas no Windows, sem precisar de administrador).");
            foreach (var n in FontManager.Imported())
            {
                string name = n;
                target.Children.Add(ListRow(name, Path.GetFileName(FontManager.FileFor(name)), "\uE711", (Action)delegate
                {
                    FontManager.Remove(name); RefreshProps(); SchedulePreview();
                }));
            }
            Buttons("Importar fonte (TTF/OTF)…", (Action)delegate { if (ImportFontDialog() != null) RefreshProps(); });
        }

        void BuildAnimations()
        {
            var an = cfg.Theme.Anim;
            Toggle("Animações ativadas", () => an.Enabled, v => an.Enabled = v);
            Section("Abertura");
            Choice("Tipo", new[] { "none", "fade", "slide", "zoom", "scale", "spring" }, new[] { "Nenhuma", "Fade", "Deslizar", "Zoom", "Escala", "Mola (spring)" }, () => an.Open, v => an.Open = v);
            Slider("Duração (ms)", () => an.OpenMs, v => an.OpenMs = v, 0, 800, 10, "0");
            Choice("Curva", new[] { "linear", "cubic", "quint", "back" }, new[] { "Linear", "Suave", "Rápida", "Elástica" }, () => an.Easing, v => an.Easing = v);
            Slider("Intensidade", () => an.Intensity, v => an.Intensity = v, 0, 3, 0.1, "0.0");
            Section("Fechamento");
            Choice("Tipo", new[] { "none", "fade", "slide", "zoom" }, new[] { "Nenhuma", "Fade", "Deslizar", "Zoom" }, () => an.Close, v => an.Close = v);
            Slider("Duração (ms)", () => an.CloseMs, v => an.CloseMs = v, 0, 600, 10, "0");
            Section("Microinterações");
            Toggle("Animar hover", () => an.Hover, v => an.Hover = v);
            Toggle("Animar clique", () => an.Click, v => an.Click = v);
            Buttons("Ver abertura no menu real", (Action)delegate { app.Preview(cfg); });
        }

        void BuildWidgets()
        {
            var W = cfg.Theme.Widgets;
            Toggle("Mostrar área de widgets", () => L.ShowWidgets, v => L.ShowWidgets = v);
            Section("Widgets");
            Toggle("Relógio e data", () => W.Clock, v => W.Clock = v);
            Toggle("Formato 24 horas", () => W.Clock24, v => W.Clock24 = v);
            Toggle("Mostrar segundos", () => W.Seconds, v => W.Seconds = v);
            Toggle("Mídia (música atual)", () => W.Media, v => W.Media = v);
            Toggle("Uso de CPU e RAM", () => W.System, v => W.System = v);
            Toggle("Volume", () => W.Volume, v => W.Volume = v);
            Toggle("Espaço em disco (C:)", () => W.Disk, v => W.Disk = v);
            Slider("Atualização (ms)", () => W.IntervalMs, v => W.IntervalMs = v, 500, 10000, 100, "0");
            AddNote("Widgets desligados não fazem nenhuma consulta, e nada é atualizado com o menu fechado. Para texto, imagem, GIF, relógio ou data em posição livre, use a categoria Elementos.");
            AddNote("Ainda não implementados: uso/temperatura da GPU, calendário e relógio analógico.");
        }

        void BuildElements()
        {
            var els = cfg.Theme.Elements;
            AddNote("Elementos decorativos ficam por cima do menu e podem ser arrastados na pré-visualização. Eles não interferem nos cliques do menu real.");
            Buttons("+ Texto", (Action)delegate { NewElement("text"); }, "+ Imagem/GIF", (Action)delegate { NewElement("image"); }, "+ Relógio", (Action)delegate { NewElement("clock"); },
                    "+ Data", (Action)delegate { NewElement("date"); }, "+ Divisor", (Action)delegate { NewElement("divider"); }, "+ Retângulo", (Action)delegate { NewElement("rect"); });
            Toggle("Encaixar na grade", () => StudioState.Snap, v => StudioState.Snap = v);
            Slider("Tamanho da grade", () => StudioState.Grid, v => StudioState.Grid = v, 2, 40, 1, "0");
            Section("Camadas");
            if (els.Count == 0) AddNote("Nenhum elemento ainda.");
            foreach (var e in els.OrderByDescending(x => x.Z))
            {
                var el = e;
                var row = ListRow((el.Id == selectedElement ? "● " : "") + ElementName(el), el.Visible ? null : "oculto",
                    "\uE7B3", (Action)delegate { Before(); el.Visible = !el.Visible; Changed(); RefreshProps(); },
                    "\uE70F", (Action)delegate { selectedElement = el.Id; RefreshProps(); SchedulePreview(); });
                target.Children.Add(row);
            }
            var sel = els.FirstOrDefault(x => x.Id == selectedElement);
            if (sel == null) return;
            Section("Elemento selecionado");
            if (sel.Type == "text" || sel.Type == "date") TextRow(sel.Type == "date" ? "Formato (ex.: dd/MM)" : "Texto", () => sel.Text, v => sel.Text = v);
            if (sel.Type == "image") FileRow("Imagem ou GIF", () => sel.Path, v => sel.Path = v, null);
            if (sel.Type == "text" || sel.Type == "clock" || sel.Type == "date")
            {
                FontRow("Fonte", () => sel.FontFamily, v => sel.FontFamily = v);
                Slider("Tamanho", () => sel.FontSize, v => sel.FontSize = v, 4, 200, 1, "0");
            }
            ColorRow("Cor", () => sel.Color, v => sel.Color = v);
            ColorRow("Cor 2 (gradiente)", () => string.IsNullOrEmpty(sel.Color2) ? "#00000000" : sel.Color2, v => sel.Color2 = Col.Parse(v).A == 0 ? "" : v);
            Slider("X", () => sel.X, v => sel.X = v, -200, F.Width, 1, "0");
            Slider("Y", () => sel.Y, v => sel.Y = v, -200, F.Height, 1, "0");
            if (sel.Type != "text" && sel.Type != "clock" && sel.Type != "date")
            {
                Slider("Largura", () => sel.W, v => sel.W = v, 1, F.Width, 1, "0");
                Slider("Altura", () => sel.H, v => sel.H = v, 1, F.Height, 1, "0");
                Slider("Arredondamento", () => sel.Radius, v => sel.Radius = v, 0, 200, 1, "0");
            }
            Slider("Opacidade", () => sel.Opacity, v => sel.Opacity = v, 0, 1, 0.01, "0.00");
            Slider("Rotação", () => sel.Rotation, v => sel.Rotation = v, -180, 180, 1, "0");
            Slider("Brilho (glow)", () => sel.Glow, v => sel.Glow = v, 0, 1, 0.01, "0.00");
            Toggle("Visível", () => sel.Visible, v => sel.Visible = v);
            Toggle("Bloquear posição", () => sel.Locked, v => sel.Locked = v);
            Buttons("Duplicar", (Action)delegate { Before(); var c = Json.Clone(sel); c.Id = Guid.NewGuid().ToString("N").Substring(0, 8); c.X += 16; c.Y += 16; c.Z = els.Max(x => x.Z) + 1; els.Add(c); selectedElement = c.Id; Changed(); RefreshProps(); },
                    "Trazer para frente", (Action)delegate { Before(); sel.Z = els.Max(x => x.Z) + 1; Changed(); RefreshProps(); },
                    "Enviar para trás", (Action)delegate { Before(); sel.Z = els.Min(x => x.Z) - 1; Changed(); RefreshProps(); },
                    "Alinhar à esquerda", (Action)delegate { Before(); sel.X = L.Padding; Changed(); RefreshProps(); },
                    "Centralizar", (Action)delegate { Before(); sel.X = (F.Width - ElementWidth(sel)) / 2; Changed(); RefreshProps(); },
                    "Alinhar à direita", (Action)delegate { Before(); sel.X = F.Width - L.Padding - ElementWidth(sel); Changed(); RefreshProps(); },
                    "Restaurar elemento", (Action)delegate { Before(); sel.Opacity = 1; sel.Rotation = 0; sel.Glow = 0; sel.Visible = true; sel.Locked = false; Changed(); RefreshProps(); },
                    "Excluir", (Action)delegate { Before(); els.Remove(sel); selectedElement = null; Changed(); RefreshProps(); });
        }

        static string ElementName(DecorElement e)
        {
            switch (e.Type)
            {
                case "image": return "Imagem " + Path.GetFileName(Paths.Resolve(e.Path) ?? "");
                case "clock": return "Relógio";
                case "date": return "Data";
                case "divider": return "Divisor";
                case "rect": return "Retângulo";
            }
            return "Texto \"" + (e.Text.Length > 24 ? e.Text.Substring(0, 24) + "…" : e.Text) + "\"";
        }

        static double ElementWidth(DecorElement e)
        {
            if (e.Type == "text") return e.Text.Length * e.FontSize * 0.55;
            if (e.Type == "clock" || e.Type == "date") return e.FontSize * 3;
            return e.W;
        }

        void NewElement(string type)
        {
            var e = new DecorElement { Type = type, X = F.Width / 2 - 80, Y = 40, Z = cfg.Theme.Elements.Count == 0 ? 0 : cfg.Theme.Elements.Max(x => x.Z) + 1 };
            if (type == "image")
            {
                var dlg = new OpenFileDialog { Filter = "Imagens e GIFs|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp", Title = "Imagem ou GIF" };
                if (dlg.ShowDialog(this) != true) return;
                try { e.Path = ImageLoader.ImportToLibrary(dlg.FileName); } catch (Exception ex) { MessageBox.Show(this, "Arquivo recusado: " + ex.Message, "VTZ Studio"); return; }
                e.W = 120; e.H = 120;
            }
            else if (type == "clock") { e.FontSize = 28; }
            else if (type == "date") { e.Text = "dddd, d 'de' MMMM"; e.FontSize = 16; }
            else if (type == "divider") { e.W = 240; e.H = 2; e.Color = "#40FFFFFF"; }
            else if (type == "rect") { e.W = 160; e.H = 90; e.Color = "#223B9EFF"; e.Radius = 14; }
            else { e.Text = "Seu texto"; e.FontSize = 22; }
            Before();
            cfg.Theme.Elements.Add(e);
            selectedElement = e.Id;
            Changed(); RefreshProps();
        }

        void BuildThemes()
        {
            Buttons("Salvar aparência atual como tema…", (Action)delegate
            {
                string n = Ask("Nome do novo tema", cfg.Theme.Name + " (meu)");
                if (n == null) return;
                var t = Json.Clone(cfg.Theme); t.Name = ThemeStore.UniqueName(n);
                ThemeStore.Save(t); Before(); cfg.Theme.Name = t.Name; Changed(); RefreshProps();
            }, "Importar .vtztheme…", (Action)ImportTheme, "Exportar tema atual…", (Action)ExportTheme);
            Section("Temas");
            foreach (var e in ThemeStore.All().OrderByDescending(x => cfg.User.FavoriteThemes.Contains(x.Name)))
            {
                var entry = e;
                bool fav = cfg.User.FavoriteThemes.Contains(e.Name), current = e.Name == cfg.Theme.Name;
                var actions = new List<object>
                {
                    "\uE768", (Action)delegate { Before(); cfg.Theme = Controller.Merge(cfg, entry.Data); Changed(); RefreshProps(); status.Text = "Tema aplicado"; },
                    fav ? "\uE735" : "\uE734", (Action)delegate { Before(); if (cfg.User.FavoriteThemes.Contains(entry.Name)) cfg.User.FavoriteThemes.Remove(entry.Name); else cfg.User.FavoriteThemes.Add(entry.Name); Changed(); RefreshProps(); },
                    "\uE8C8", (Action)delegate { var t = Json.Clone(entry.Data); t.Name = ThemeStore.UniqueName(entry.Name + " (cópia)"); ThemeStore.Save(t); RefreshProps(); },
                    "\uEDE1", (Action)delegate { ExportThemeData(entry.Data); },
                };
                if (!entry.BuiltIn)
                {
                    actions.Add("\uE8AC"); actions.Add((Action)delegate { string n = Ask("Novo nome do tema", entry.Name); if (n != null) { ThemeStore.Rename(entry, n); RefreshProps(); } });
                    actions.Add("\uE74D"); actions.Add((Action)delegate
                    {
                        if (MessageBox.Show(this, "Excluir o tema \"" + entry.Name + "\"? (Pode ser recuperado em themes\\versions se ele já foi salvo mais de uma vez.)", "VTZ Studio", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                        { ThemeStore.Delete(entry); RefreshProps(); }
                    });
                }
                var row = ListRow((current ? "● " : "") + e.Name, (e.BuiltIn ? "Padrão" : "Personalizado") + (fav ? "  ★ favorito" : ""), actions.ToArray());
                var swatches = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
                foreach (var c in new[] { e.Data.Background.Color1, e.Data.Layout.AccentColor, e.Data.Layout.CardColor, e.Data.Profile.NameColor })
                    swatches.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 4, 0), Background = Ui.B(Col.Hex(Col.WithAlpha(Col.Parse(c), 1))), BorderBrush = Ui.B("#30FFFFFF"), BorderThickness = new Thickness(1) });
                ((StackPanel)((Grid)((Border)row).Child).Children[0]).Children.Add(swatches);
                target.Children.Add(row);
            }
            AddNote("▶ aplica (depois clique em Salvar)  ★ favorito  ⧉ duplica  ⇪ exporta. Temas padrão não podem ser excluídos; duplique-os para editar.");
        }

        void ImportTheme()
        {
            var dlg = new OpenFileDialog { Filter = "Tema VTZ|*.vtztheme", Title = "Importar tema" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var t = ThemeStore.Import(dlg.FileName);
                Before(); cfg.Theme = Controller.Merge(cfg, t); Changed(); Select("Temas");
                status.Text = "Tema \"" + t.Name + "\" importado";
            }
            catch (Exception ex) { Log.Error("Importar tema", ex); MessageBox.Show(this, "Tema recusado: " + ex.Message, "VTZ Studio", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        void ExportTheme() { ExportThemeData(cfg.Theme); }

        void ExportThemeData(ThemeData t)
        {
            var dlg = new SaveFileDialog { Filter = "Tema VTZ|*.vtztheme", FileName = Paths.SafeName(t.Name) + ".vtztheme", Title = "Exportar tema" };
            if (dlg.ShowDialog(this) != true) return;
            try { ThemeStore.Export(t, dlg.FileName); status.Text = "Tema exportado"; }
            catch (Exception ex) { Log.Error("Exportar tema", ex); MessageBox.Show(this, "Falha ao exportar: " + ex.Message, "VTZ Studio"); }
        }

        void BuildShortcuts()
        {
            Section("Atalhos do VTZ Start");
            Toggle("Tecla Windows (sozinha)", () => G.WinKey, v => G.WinKey = v);
            Toggle("Botão Iniciar da barra de tarefas", () => G.StartButton, v => G.StartButton = v);
            Toggle("Ctrl+Alt+Espaço", () => G.AltHotkey, v => G.AltHotkey = v);
            AddNote("Esc fecha o menu. Setas navegam, Enter abre. Comece a digitar para pesquisar.");
            AddNote("Emergência (sempre ativo): Ctrl+Alt+Shift+F12 encerra o VTZ Start.");
            Toggle("Ctrl+Esc abre o VTZ Start em vez do menu nativo", () => G.BlockCtrlEsc, v => G.BlockCtrlEsc = v);
            Section("Atalhos do Windows preservados");
            AddNote("Win+E, Win+D, Win+R, Win+L, Win+Tab, Win+I, Win+V, Win+Shift+S e todas as outras combinações com a tecla Windows continuam funcionando normalmente: só o toque isolado da tecla Windows (e Ctrl+Esc, se bloqueado em Geral) é interceptado. O menu nativo abre pela bandeja.");
            Section("MyDockFinder e outras ferramentas");
            AddNote("O VTZ Start não altera configurações de outros programas. Se o botão Iniciar do seu dock já abre o menu do Windows, ele abrirá o VTZ Start (o dock envia a tecla Windows). Em caso de conflito, desative \"Botão Iniciar\" acima e use a tecla Windows ou Ctrl+Alt+Espaço.");
        }

        void BuildPerformance()
        {
            Section("Modo");
            Choice("Perfil de desempenho", new[] { "performance", "balanced", "quality" }, new[] { "Performance", "Equilibrado", "Qualidade" }, () => G.PerfMode, v => G.PerfMode = v);
            AddNote("Performance: sem GIFs animados, sem desfoque/Acrylic, sem sombras e sem animações. Equilibrado: efeitos leves, mídia pausada com o menu fechado. Qualidade: todos os efeitos (as otimizações de mídia invisível continuam ativas).");
            Section("Jogos");
            Toggle("Modo jogo: tecla Windows não faz nada em tela cheia", () => G.GamingPassthrough, v => G.GamingPassthrough = v);
            AddNote("Desligado (padrão): a tecla Windows abre o VTZ Start sempre, inclusive sobre jogos (como o menu nativo faria, o jogo pode minimizar). Ligado: em tela cheia a tecla Windows não faz nada, e o menu nativo também não abre. O VTZ Start não injeta código em jogos e não interage com anti-cheat (Vanguard incluso): usa apenas hooks de teclado/mouse de baixo nível do próprio Windows, sem drivers.");
            Section("Mídia");
            Slider("Limite de resolução de GIF (px)", () => G.GifMaxSize, v => G.GifMaxSize = (int)v, 128, 1600, 16, "0");
            AddNote("GIFs são reduzidos a esse tamanho e têm um teto de memória por arquivo, para o menu continuar leve.");
        }

        void BuildBackup()
        {
            Section("Backup");
            AddNote("A configuração é gravada de forma atômica, com cópia .bak e um backup diário automático (últimos 10 dias). Se o arquivo corromper, o VTZ Start se recupera sozinho do último backup válido.");
            Buttons("Criar backup completo agora", (Action)delegate
            {
                try { string f = BackupManager.Create(); status.Text = "Backup criado: " + Path.GetFileName(f); RefreshProps(); }
                catch (Exception ex) { MessageBox.Show(this, "Falha no backup: " + ex.Message, "VTZ Studio"); }
            }, "Abrir pasta de dados", (Action)delegate { Launcher.Open(Paths.Data); });
            Section("Restaurar");
            foreach (var f in BackupManager.List().Take(15))
            {
                string file = f;
                target.Children.Add(ListRow(Path.GetFileNameWithoutExtension(f).Replace("vtz-backup-", "Backup "), (new FileInfo(f).Length / 1024) + " KB", "\uE777", (Action)delegate
                {
                    if (MessageBox.Show(this, "Restaurar este backup? O estado atual será salvo como outro backup antes.", "VTZ Studio", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    try
                    {
                        var restored = BackupManager.Restore(file);
                        FontManager.Reload();
                        cfg = restored; committed = Json.Write(cfg); undo.Clear(); redo.Clear(); dirty = false;
                        app.Apply(cfg); RefreshProps(); SchedulePreview();
                        status.Text = "Backup restaurado";
                    }
                    catch (Exception ex) { MessageBox.Show(this, "Falha ao restaurar: " + ex.Message, "VTZ Studio"); }
                }));
            }
            Buttons("Restaurar de um arquivo…", (Action)delegate
            {
                var d = new OpenFileDialog { Filter = "Backup VTZ|*.zip", Title = "Backup do VTZ Start" };
                if (d.ShowDialog(this) != true) return;
                try { var restored = BackupManager.Restore(d.FileName); FontManager.Reload(); cfg = restored; committed = Json.Write(cfg); dirty = false; app.Apply(cfg); RefreshProps(); SchedulePreview(); }
                catch (Exception ex) { MessageBox.Show(this, "Backup recusado: " + ex.Message, "VTZ Studio"); }
            });
            Section("Padrões");
            Buttons("Restaurar aparência padrão (mantém apps fixados)", (Action)delegate
            {
                Before(); cfg.Theme = Controller.Merge(cfg, BuiltInThemes.Get("VTZ Signature")); Changed(); RefreshProps();
            }, "Restaurar TUDO para o padrão", (Action)delegate
            {
                if (MessageBox.Show(this, "Voltar todas as configurações ao padrão? (Um backup é criado antes.)", "VTZ Studio", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                try { BackupManager.Create(); } catch { }
                Before(); cfg = Sanitizer.Fix(VtzConfig.Defaults()); cfg.User.Pinned = Search.DefaultPins(); cfg.User.PinnedInitialized = true; Changed(); RefreshProps();
            });
        }

        void BuildDiagnostics()
        {
            var proc = Process.GetCurrentProcess();
            proc.Refresh();
            string build = "";
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (k != null) build = k.GetValue("ProductName") + " " + k.GetValue("DisplayVersion") + " (build " + k.GetValue("CurrentBuild") + "." + k.GetValue("UBR") + ")";
            }
            catch { }
            var sb = new StringBuilder();
            sb.AppendLine("VTZ Start " + App.Version + (Paths.Portable ? " (portátil)" : ""));
            sb.AppendLine("Windows: " + build);
            sb.AppendLine(".NET Framework CLR: " + Environment.Version);
            sb.AppendLine("Hooks: " + (app.HooksInstalled ? "ativos" : "inativos") + (app.Safe ? " — modo seguro" : "") + " · menu nativo " + (cfg.General.BlockNative ? "bloqueado na tecla Win" : "liberado"));
            sb.AppendLine("Executando como administrador: " + (Elevation.IsElevated ? "sim" : "não") + " · guardião: " + (Guard.Running ? "ativo" : "inativo"));
            sb.AppendLine("Modo seguro: " + (app.Safe ? "SIM (GIFs e efeitos desligados) — bandeja → Reiniciar em modo normal" : "não") + " · travamentos recentes: " + CrashLog.Recent(10));
            sb.AppendLine("Animação de GIFs: " + (cfg.General.PerfMode == "performance" || app.Safe ? "DESLIGADA" : "ligada") + " (desempenho: " + cfg.General.PerfMode + ")");
            sb.AppendLine("Tela cheia/jogo detectado agora: " + (Fullscreen.Now() ? "sim" : "não"));
            sb.AppendLine("Apps indexados: " + AppCatalog.Apps.Count + "   Ícones em memória: " + IconService.CachedCount);
            sb.AppendLine("Memória (working set): " + (proc.WorkingSet64 / 1048576.0).ToString("0.0") + " MB");
            sb.AppendLine("Memória privada: " + (proc.PrivateMemorySize64 / 1048576.0).ToString("0.0") + " MB");
            sb.AppendLine("Heap gerenciado: " + (GC.GetTotalMemory(false) / 1048576.0).ToString("0.0") + " MB");
            sb.AppendLine("Abertura (até o 1º quadro): última " + Metrics.Last.ToString("0") + " ms · média " + Metrics.Avg.ToString("0") + " ms · p95 " + Metrics.P95.ToString("0") + " ms · amostras " + Metrics.OpenMs.Count);
            sb.AppendLine("Dados: " + Paths.Data);
            AddNote("Os números abaixo são medidos agora, neste PC (o VTZ Studio aberto aumenta a memória; feche-o para medir o menu em repouso).");
            var box = new TextBox { Text = sb.ToString(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Ui.B(FIELD), Foreground = Ui.B(TEXT), BorderBrush = Ui.B(LINE), FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(10), Margin = new Thickness(0, 6, 0, 6) };
            Add(box, "#");
            var result = Note("");
            Buttons("Atualizar", (Action)RefreshProps,
                    "Teste de estresse (100 aberturas)", (Action)delegate { StressTest(result); },
                    "Autoteste (configuração, temas, segurança)", (Action)delegate
                    {
                        try { Process.Start(Process.GetCurrentProcess().MainModule.FileName, "--selftest"); ((TextBlock)result).Text = "Autoteste iniciado: o relatório abre ao terminar (pasta logs)."; } catch (Exception ex) { ((TextBlock)result).Text = ex.Message; }
                    },
                    "Simular travamento (testa o guardião)", (Action)delegate
                    {
                        if (MessageBox.Show(this, "O VTZ Start vai fechar de propósito como se tivesse travado. Com o guardião ligado, ele reabre em cerca de 1 segundo. Continuar?", "VTZ Studio", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                        { Log.Info("Travamento simulado pelo usuário"); Environment.FailFast("Teste do guardião (simulado pelo usuário)"); }
                    },
                    "Copiar relatório", (Action)delegate { try { Clipboard.SetText(sb.ToString()); status.Text = "Relatório copiado"; } catch { } },
                    "Abrir logs", (Action)delegate { Launcher.Open(Paths.Logs); });
            Add(result, "#");
        }

        async void StressTest(FrameworkElement output)
        {
            var tb = (TextBlock)output;
            var menu = app.Menu;
            tb.Text = "Executando… não use o mouse por alguns segundos.";
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            var p = Process.GetCurrentProcess(); p.Refresh();
            long before = p.PrivateMemorySize64;
            int start = Metrics.OpenMs.Count;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 100; i++)
            {
                menu.ShowMenu();
                await Task.Delay(40);
                menu.HideMenu(true);
                await Task.Delay(15);
            }
            sw.Stop();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            await Task.Delay(300);
            p.Refresh();
            long after = p.PrivateMemorySize64;
            List<double> samples;
            lock (Metrics.OpenMs) samples = Metrics.OpenMs.Skip(start).ToList();
            string res = "100 aberturas em " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s. Abertura até o 1º quadro: média " + (samples.Count > 0 ? samples.Average() : 0).ToString("0") +
                         " ms, máx " + (samples.Count > 0 ? samples.Max() : 0).ToString("0") + " ms. Memória privada: " + (before / 1048576.0).ToString("0.0") + " → " + (after / 1048576.0).ToString("0.0") + " MB.";
            tb.Text = res;
            Log.Info("Teste de estresse: " + res);
            Activate();
        }

        void BuildAbout()
        {
            AddNote("VTZ Start " + App.Version + " — substituto do menu Iniciar para Windows 10 (compatível com Windows 11 com limitações). Gratuito, local, sem telemetria e sem serviços online.");
            AddNote("Filosofia: máxima liberdade de personalização, mínimo consumo de recursos, máxima qualidade visual.");
            Section("Créditos e licenças");
            AddNote("Leitura das sessões de mídia do Windows adaptada do Nexo (github.com/VuloB1/nexo), licença MIT. A técnica da tecla Windows (tecla fictícia 0xE8) é a mesma usada pelo AutoHotkey e pelo Nexo.");
            AddNote("Referências de design estudadas (sem código copiado): ValliStart (MPL-2.0), Open-Shell, Fluent-Metro, Windhawk, Seelen UI, StartDX, ReStart. Licenças em LICENSES/.");
            Buttons("Abrir pasta do programa", (Action)delegate { Launcher.Open(Paths.AppDir); }, "Abrir pasta de dados", (Action)delegate { Launcher.Open(Paths.Data); });
        }
    }
}
