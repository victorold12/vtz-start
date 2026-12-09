// VTZ Start - the borderless, topmost window that hosts the menu: placement, blur/acrylic, open/close animations.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WF = System.Windows.Forms;

namespace VTZStart
{
    internal static class Metrics
    {
        public static readonly List<double> OpenMs = new List<double>();
        public static double Last;
        public static void Add(double ms) { Last = ms; lock (OpenMs) { OpenMs.Add(ms); if (OpenMs.Count > 500) OpenMs.RemoveAt(0); } }
        public static double Avg { get { lock (OpenMs) return OpenMs.Count == 0 ? 0 : OpenMs.Average(); } }
        public static double P95
        {
            get
            {
                lock (OpenMs)
                {
                    if (OpenMs.Count == 0) return 0;
                    var s = OpenMs.OrderBy(x => x).ToList();
                    return s[Math.Min(s.Count - 1, (int)(s.Count * 0.95))];
                }
            }
        }
    }

    public class MenuWindow : Window
    {
        readonly Controller app;
        MenuView view;
        IntPtr hwnd;
        int hold;
        bool closing;
        bool taskbarTop;
        public bool IsOpen { get { return IsVisible && !closing; } }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        internal MenuWindow(Controller c)
        {
            app = c;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; Title = "VTZ Start";
            ShowActivated = true; Focusable = true;
            SourceInitialized += delegate
            {
                hwnd = new WindowInteropHelper(this).Handle;
                SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x80); // WS_EX_TOOLWINDOW: never in Alt+Tab
            };
            Deactivated += delegate { if (hold == 0 && app.Cfg.General.CloseOnDeactivate && IsOpen) HideMenu(false); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { if (view == null || !view.HandleEscape()) HideMenu(false); e.Handled = true; } };
            PreviewTextInput += (s, e) => { if (view != null && view.RouteText(e.Text)) e.Handled = true; };
            Closing += (s, e) => { if (!app.Exiting) { e.Cancel = true; HideMenu(true); } };
        }

        internal MenuContext MakeContext()
        {
            var cfg = app.Cfg;
            return new MenuContext
            {
                Cfg = cfg,
                Performance = cfg.General.PerfMode == "performance" || app.Safe,
                Launch = a => { HideMenu(false); Launcher.LaunchApp(a); },
                OpenTarget = t => { HideMenu(false); Launcher.Open(t); },
                Power = a => app.Power(a),
                RunTool = (f, a, admin) =>
                {
                    HideMenu(false);
                    if (f == "::desktop") Launcher.ToggleDesktop();
                    else if (f.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) Launcher.Open(f);
                    else Launcher.RunTool(f, a, admin);
                },
                OpenStudio = cat => { HideMenu(true); app.OpenStudio(cat); },
                ApplyTheme = n => app.ApplyTheme(n),
                SaveUser = () => app.SaveSoon(),
                Rebuild = () => Rebuild(),
                Modal = a => { hold++; try { a(); } finally { hold--; if (IsOpen) Activate(); } },
                Media = app.Media,
            };
        }

        public void Rebuild()
        {
            try
            {
                view = new MenuView(MakeContext());
            }
            catch (Exception ex)
            {
                // A broken theme must never leave the user without a menu: fall back to the default theme.
                Log.Error("Tema inválido, usando o padrão", ex);
                app.Cfg.Theme = BuiltInThemes.Get("VTZ Signature");
                view = new MenuView(MakeContext());
            }
            Content = view;
            Width = view.Width; Height = view.Height;
            if (IsVisible) { Position(); ApplyMaterial(); }
        }

        public void ReloadApps() { if (view != null) view.ReloadApps(); }

        public void Toggle()
        {
            if (IsOpen) HideMenu(false); else ShowMenu();
        }

        public void WarmUp()
        {
            // Render once off-screen so the first real open is a warm open.
            bool act = ShowActivated;
            ShowActivated = false; Opacity = 0; Left = -32000; Top = -32000;
            Show(); UpdateLayout(); Hide();
            Opacity = 1; ShowActivated = act;
        }

        public void ShowMenu()
        {
            var sw = Stopwatch.StartNew();
            closing = false;
            AudioVolume.Reset();
            AppCatalog.RefreshIfStale(10);
            if (view == null) Rebuild();
            view.BeginAnimation(OpacityProperty, null);
            view.RenderTransform = null;
            Position();
            Show();
            ApplyMaterial();
            Activate();
            if (Native.GetForegroundWindow() != hwnd)
            {
                // Foreground lock: the process that sent the last input may take the foreground.
                Native.Tap(0xE8);
                Native.SetForegroundWindow(hwnd);
                Activate();
            }
            view.OnOpened();
            PlayOpen();
            EventHandler h = null;
            h = delegate { CompositionTarget.Rendering -= h; Metrics.Add(sw.Elapsed.TotalMilliseconds); };
            CompositionTarget.Rendering += h;
        }

        public void HideMenu(bool instant)
        {
            if (!IsVisible || closing) return;
            var A = app.Cfg.Theme.Anim;
            bool animate = !instant && A.Enabled && A.Close != "none" && A.CloseMs > 0 && app.Cfg.General.PerfMode != "performance" && view != null;
            if (!animate) { Hide(); return; }
            closing = true;
            var dur = TimeSpan.FromMilliseconds(A.CloseMs);
            var fade = new DoubleAnimation(0, dur) { EasingFunction = Ui.Ease("cubic", false) };
            fade.Completed += delegate { if (closing) { closing = false; Hide(); view.BeginAnimation(OpacityProperty, null); view.Opacity = 1; } };
            if (A.Close == "slide" || A.Close == "zoom")
            {
                var tg = Transforms();
                if (A.Close == "slide") ((TranslateTransform)tg.Children[1]).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(taskbarTop ? -16 : 16, dur));
                else
                {
                    ((ScaleTransform)tg.Children[0]).BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, dur));
                    ((ScaleTransform)tg.Children[0]).BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, dur));
                }
            }
            view.BeginAnimation(OpacityProperty, fade);
        }

        TransformGroup Transforms()
        {
            var tg = new TransformGroup();
            tg.Children.Add(new ScaleTransform(1, 1));
            tg.Children.Add(new TranslateTransform(0, 0));
            view.RenderTransform = tg;
            return tg;
        }

        void PlayOpen()
        {
            var A = app.Cfg.Theme.Anim;
            if (!A.Enabled || A.Open == "none" || A.OpenMs <= 0 || app.Cfg.General.PerfMode == "performance") { view.Opacity = 1; return; }
            var dur = TimeSpan.FromMilliseconds(A.OpenMs);
            var ease = A.Open == "spring" ? Ui.Ease("spring", true) : Ui.Ease(A.Easing, true);
            double k = A.Intensity;
            var tg = Transforms();
            var sc = (ScaleTransform)tg.Children[0]; var tr = (TranslateTransform)tg.Children[1];
            var pos = app.Cfg.Theme.Frame.Position;
            view.RenderTransformOrigin = pos == "center" || pos == "bottomcenter" ? new Point(0.5, taskbarTop ? 0 : 1) : new Point(pos == "bottomright" ? 1 : 0, taskbarTop || pos == "topleft" ? 0 : 1);
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Math.Max(60, A.OpenMs * 0.8))));
            switch (A.Open)
            {
                case "slide":
                    tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation((taskbarTop || pos == "topleft" ? -26 : 26) * k, 0, dur) { EasingFunction = ease });
                    break;
                case "zoom":
                    view.RenderTransformOrigin = new Point(0.5, 0.5);
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1 - 0.06 * k, 1, dur) { EasingFunction = ease });
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1 - 0.06 * k, 1, dur) { EasingFunction = ease });
                    break;
                case "scale":
                case "spring":
                    double from = A.Open == "spring" ? 1 - 0.1 * k : 1 - 0.15 * k;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(from, 1, dur) { EasingFunction = ease });
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(from, 1, dur) { EasingFunction = ease });
                    break;
            }
        }

        void Position()
        {
            var cfg = app.Cfg; var f = cfg.Theme.Frame;
            WF.Screen scr = cfg.General.CursorMonitor ? WF.Screen.FromPoint(WF.Cursor.Position) : WF.Screen.PrimaryScreen;
            double sx = 1, sy = 1;
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null) { sx = src.CompositionTarget.TransformToDevice.M11; sy = src.CompositionTarget.TransformToDevice.M22; }
            else
            {
                using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) { sx = g.DpiX / 96.0; sy = g.DpiY / 96.0; }
            }
            var wa = scr.WorkingArea; var b = scr.Bounds;
            double L = wa.Left / sx, Tp = wa.Top / sy, R = wa.Right / sx, Bt = wa.Bottom / sy;
            // Which edge is the menu anchored to? Docks and top bars (MyDockFinder, etc.) reserve screen space too,
            // so the real Windows taskbar is checked instead of guessing from the work area.
            string edge = TaskbarEdge(scr);
            taskbarTop = f.Anchor == "top" || (f.Anchor == "auto" && edge == "top");
            if (!taskbarTop && edge == "hidden")
            {
                // Taskbar hidden (dock tools hide it): keep clear of a dock at the bottom of the screen.
                Bt = Math.Min(Bt, b.Bottom / sy - f.DockGap);
            }
            double W = f.Width, H = f.Height, ox = f.OffsetX, oy = f.OffsetY, x, y;
            double bottomY = taskbarTop ? Tp + oy : Bt - H - oy;
            switch (f.Position)
            {
                case "bottomcenter": x = L + (R - L - W) / 2; y = bottomY; break;
                case "bottomright": x = R - W - ox; y = bottomY; break;
                case "center": x = L + (R - L - W) / 2; y = Tp + (Bt - Tp - H) / 2; break;
                case "topleft": x = L + ox; y = Tp + oy; break;
                default: x = L + ox; y = bottomY; break;
            }
            x = Math.Max(L, Math.Min(x, R - W)); y = Math.Max(Tp, Math.Min(y, Bt - H));
            double pad = view.ShadowPad;
            Left = x - pad; Top = y - pad;
            regionScale = sx;
        }

        double regionScale = 1;

        /// <summary>"bottom", "top", "left", "right" or "hidden" (hidden by a dock tool, auto-hide, or on another monitor).</summary>
        static string TaskbarEdge(WF.Screen scr)
        {
            try
            {
                IntPtr tb = Native.FindWindow("Shell_TrayWnd", null);
                if (tb == IntPtr.Zero || !Native.IsWindowVisible(tb)) return "hidden";
                Native.RECT r;
                if (!Native.GetWindowRect(tb, out r)) return "hidden";
                var b = scr.Bounds;
                // visible part of the taskbar on this monitor
                int vl = Math.Max(r.Left, b.Left), vt = Math.Max(r.Top, b.Top), vr = Math.Min(r.Right, b.Right), vb = Math.Min(r.Bottom, b.Bottom);
                int vw = vr - vl, vh = vb - vt;
                if (vw <= 4 || vh <= 4) return "hidden"; // other monitor or auto-hidden (only a thin strip shows)
                if (vw >= vh) return r.Top <= b.Top + 4 && vb < b.Bottom - 4 ? "top" : "bottom";
                return r.Left <= b.Left + 4 ? "left" : "right";
            }
            catch { return "bottom"; }
        }

        void ApplyMaterial()
        {
            if (hwnd == IntPtr.Zero) return;
            var t = app.Cfg.Theme; var bg = t.Background; var f = t.Frame;
            bool perf = app.Cfg.General.PerfMode == "performance" || app.Safe;
            if (bg.Material == "none" || perf)
            {
                Native.SetAccent(hwnd, 0, 0);
                Native.SetWindowRgn(hwnd, IntPtr.Zero, true);
                return;
            }
            var c = Col.Parse(bg.AcrylicTint);
            uint argb = ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
            Native.SetAccent(hwnd, bg.Material == "acrylic" ? 4 : 3, argb);
            // The system blur fills the whole window rectangle: clip the window to the menu shape.
            double s = regionScale, pad = view.ShadowPad, r = Math.Max(Math.Max(f.RadiusTL, f.RadiusTR), Math.Max(f.RadiusBL, f.RadiusBR));
            int x1 = (int)Math.Round(pad * s), y1 = (int)Math.Round(pad * s);
            int x2 = (int)Math.Round((pad + f.Width) * s) + 1, y2 = (int)Math.Round((pad + f.Height) * s) + 1;
            IntPtr rgn = r > 0.5 ? Native.CreateRoundRectRgn(x1, y1, x2, y2, (int)(r * 2 * s), (int)(r * 2 * s)) : Native.CreateRectRgn(x1, y1, x2, y2);
            Native.SetWindowRgn(hwnd, rgn, true); // the system owns the region from here on
        }
    }
}
