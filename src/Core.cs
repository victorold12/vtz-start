// VTZ Start - paths, logging, JSON, configuration model and atomic persistence.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace VTZStart
{
    internal static class Paths
    {
        public static string AppDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
        public static string Data;
        public static bool Portable;

        public static void Init()
        {
            Portable = File.Exists(Path.Combine(AppDir, "portable.flag"));
            Data = Portable ? Path.Combine(AppDir, "data")
                            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VTZStart");
            foreach (var d in new[] { Data, Themes, Fonts, Media, Backups, Logs, Cache, IconCache })
                Directory.CreateDirectory(d);
        }

        public static string Config { get { return Path.Combine(Data, "config.json"); } }
        public static string Themes { get { return Path.Combine(Data, "themes"); } }
        public static string Fonts { get { return Path.Combine(Data, "fonts"); } }
        public static string Media { get { return Path.Combine(Data, "media"); } }
        public static string Backups { get { return Path.Combine(Data, "backups"); } }
        public static string Logs { get { return Path.Combine(Data, "logs"); } }
        public static string Cache { get { return Path.Combine(Data, "cache"); } }
        public static string IconCache { get { return Path.Combine(Data, "cache", "icons"); } }
        public static string Assets { get { return Path.Combine(AppDir, "assets"); } }

        /// <summary>Expands {app} and {data} tokens stored in configs so themes survive moving the folder.</summary>
        public static string Resolve(string p)
        {
            if (string.IsNullOrEmpty(p)) return p;
            return p.Replace("{app}", AppDir).Replace("{data}", Data);
        }

        public static string Tokenize(string p)
        {
            if (string.IsNullOrEmpty(p)) return p;
            if (p.StartsWith(Data, StringComparison.OrdinalIgnoreCase)) return "{data}" + p.Substring(Data.Length);
            if (p.StartsWith(AppDir, StringComparison.OrdinalIgnoreCase)) return "{app}" + p.Substring(AppDir.Length);
            return p;
        }

        public static bool IsInside(string child, string parent)
        {
            string c = Path.GetFullPath(child), pr = Path.GetFullPath(parent).TrimEnd('\\') + "\\";
            return c.StartsWith(pr, StringComparison.OrdinalIgnoreCase);
        }

        public static string SafeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "item";
            var sb = new StringBuilder();
            foreach (char ch in s)
                sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == '.' || ch == ' ' ? ch : '_');
            string r = sb.ToString().Trim().Trim('.');
            if (r.Length > 60) r = r.Substring(0, 60);
            return r.Length == 0 ? "item" : r;
        }
    }

    internal static class Log
    {
        static readonly object gate = new object();
        public static void Info(string msg) { Write("INFO", msg); }
        public static void Error(string msg, Exception ex) { Write("ERRO", msg + (ex != null ? " :: " + ex : "")); }

        static void Write(string level, string msg)
        {
            try
            {
                lock (gate)
                {
                    if (Paths.Logs == null || Paths.Data == null) return;
                    string f = Path.Combine(Paths.Logs, "vtz.log");
                    if (File.Exists(f) && new FileInfo(f).Length > 1024 * 1024)
                    {
                        string old = Path.Combine(Paths.Logs, "vtz.old.log");
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(f, old);
                    }
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + level + "] " + msg + "\r\n");
                }
            }
            catch { }
        }
    }

    internal static class Json
    {
        static JavaScriptSerializer Make() { var s = new JavaScriptSerializer(); s.MaxJsonLength = int.MaxValue; s.RecursionLimit = 64; return s; }
        public static string Write(object o) { return Pretty(Make().Serialize(o)); }
        public static T Read<T>(string s) { return Make().Deserialize<T>(s); }
        public static T Clone<T>(T o) { return Read<T>(Make().Serialize(o)); }

        // Indents compact JSON so the files stay human-readable (the user never has to edit them).
        static string Pretty(string json)
        {
            var sb = new StringBuilder(json.Length + json.Length / 4);
            int indent = 0; bool str = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"')
                {
                    int bs = 0;
                    for (int k = i - 1; k >= 0 && json[k] == '\\'; k--) bs++;
                    if (bs % 2 == 0) str = !str;
                }
                if (str) { sb.Append(c); continue; }
                if (c == '{' || c == '[') { sb.Append(c).Append("\r\n"); indent++; sb.Append(' ', indent * 2); }
                else if (c == '}' || c == ']') { sb.Append("\r\n"); indent--; sb.Append(' ', indent * 2).Append(c); }
                else if (c == ',') { sb.Append(c).Append("\r\n").Append(' ', indent * 2); }
                else if (c == ':') sb.Append(": ");
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }

    internal static class Col
    {
        public static Color Parse(string s, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(s)) return fallback;
            try
            {
                object o = ColorConverter.ConvertFromString(s.Trim());
                return o is Color ? (Color)o : fallback;
            }
            catch { return fallback; }
        }
        public static Color Parse(string s) { return Parse(s, Colors.Transparent); }
        public static string Hex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.A, c.R, c.G, c.B); }
        public static SolidColorBrush Brush(string s) { var b = new SolidColorBrush(Parse(s)); b.Freeze(); return b; }
        public static Color WithAlpha(Color c, double a) { return Color.FromArgb((byte)Math.Max(0, Math.Min(255, a * 255)), c.R, c.G, c.B); }
        public static bool Valid(string s) { if (string.IsNullOrWhiteSpace(s)) return false; try { ColorConverter.ConvertFromString(s.Trim()); return true; } catch { return false; } }

        public static Color FromHsv(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360;
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
        }

        public static double Luminance(Color c)
        {
            Func<double, double> f = delegate(double v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); };
            return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B);
        }

        /// <summary>WCAG contrast ratio, used to keep text readable.</summary>
        public static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }
    }

    // ======================= configuration model =======================
    // Public fields with initializers: JavaScriptSerializer runs the constructor, so fields missing from
    // an older file keep their defaults instead of becoming zero.

    public class ProfileCfg
    {
        public bool ShowHeader = true;
        public double HeaderHeight = 150;
        public bool ShowTopButtons = true;
        // avatar
        public bool ShowAvatar = true;
        public string AvatarPath = "";
        public double AvatarSize = 84, AvatarX = 34, AvatarY = 26, AvatarZoom = 1, AvatarOffsetX = 0, AvatarOffsetY = 0, AvatarRotation = 0, AvatarOpacity = 1;
        public string AvatarShape = "circle"; // circle, rounded, square, hexagon, diamond
        public double AvatarBorder = 2;
        public string AvatarBorderMode = "solid"; // solid, gradient, rgb
        public string AvatarBorderColor = "#FF3B9EFF", AvatarBorderColor2 = "#FF8B5CF6";
        public double AvatarGlow = 0.55;
        public string AvatarGlowColor = "#FF3B9EFF";
        public bool AvatarShadow = true;
        // name
        public string Name = "Victor Hugo";
        public string NameFont = "Segoe UI Semibold";
        public double NameSize = 30, NameX = 140, NameY = 40, NameRotation = 0, NameSpacing = 0, NameOpacity = 1;
        public string NameWeight = "SemiBold";
        public string NameColor = "#FFFFFFFF";
        public string NameEffect = "none"; // none, gradient, rgb
        public string NameGrad1 = "#FFFFFFFF", NameGrad2 = "#FF7CC4FF";
        public bool NameShadow = true;
        public double NameGlow = 0, NameOutline = 0;
        public string NameGlowColor = "#FF3B9EFF", NameOutlineColor = "#FF000000";
        public bool NameBreathing = false, NameTyping = false;
        public double EffectSpeed = 1;
        // subtitle (use | to rotate phrases)
        public string Subtitle = "VTZ Start";
        public bool SubtitleLogo = true;
        public string SubtitleFont = "Segoe UI";
        public double SubtitleSize = 17, PhraseSeconds = 4;
        public string SubtitleColor = "#E6DCE6F5";
        // banner
        public string BannerMode = "image"; // none, color, gradient, image
        public string BannerPath = "{app}\\assets\\banner.png";
        public string BannerColor1 = "#FF0E2A55", BannerColor2 = "#000B1220";
        public double BannerAngle = 90, BannerHeight = 190, BannerOpacity = 1, BannerZoom = 1, BannerOffsetY = 0;
        public bool BannerFade = true;
    }

    public class BackgroundCfg
    {
        public string Material = "acrylic"; // none, blur, acrylic
        public string AcrylicTint = "#99081020";
        public string Fill = "linear"; // solid, linear, radial, image
        public string Color1 = "#E60A1324", Color2 = "#E6081A33";
        public double Angle = 120;
        public string ImagePath = "";
        public string ImageStretch = "UniformToFill"; // Fill, Uniform, UniformToFill, Tile
        public double ImageOpacity = 1, ImageBlur = 0, ImageZoom = 1, Brightness = 0, Contrast = 0, Saturation = 0, Darken = 0.15;
        public string AlignX = "Center", AlignY = "Center";
        public string OverlayColor = "#00000000";
        public double AnimSpeed = 1;
        public bool Loop = true;
    }

    public class FrameCfg
    {
        public double Width = 980, Height = 830;
        public string Position = "bottomleft"; // bottomleft, bottomcenter, bottomright, center, topleft
        public double OffsetX = 12, OffsetY = 12;
        public double RadiusTL = 18, RadiusTR = 18, RadiusBR = 18, RadiusBL = 18;
        public double BorderThickness = 1;
        public string BorderMode = "solid"; // solid, gradient, rgb
        public string BorderColor = "#2EFFFFFF", BorderColor2 = "#0DFFFFFF";
        public double ShadowSize = 32, ShadowOpacity = 0.55;
        public string ShadowColor = "#FF000000";
        public double GlowSize = 0;
        public string GlowColor = "#FF3B9EFF";
        public string Anchor = "auto";   // auto (follows the real Windows taskbar), bottom, top
        public double DockGap = 84;      // space kept above a dock (MyDockFinder etc.) when the Windows taskbar is hidden
    }

    public class LayoutCfg
    {
        public string FontFamily = "Segoe UI";
        public string TextColor = "#FFEAF0FA", SecondaryText = "#A6B4C2D6", AccentColor = "#FF3B9EFF";
        public string CardColor = "#1EFFFFFF", CardBorder = "#14FFFFFF", HoverColor = "#1AFFFFFF", SelectedColor = "#2E3B9EFF";
        public double CardRadius = 14, Padding = 28, Spacing = 16;
        public bool ShowSearch = true;
        public double SearchHeight = 50, SearchRadius = 25;
        public string SearchBg = "#14FFFFFF", SearchBorder = "#CC3B9EFF";
        public string SearchHint = "Pesquisar apps, arquivos e pastas";
        public bool ShowSidebar = true, SidebarRight = false, ShowLibraries = true, ShowFavorites = true;
        public double SidebarWidth = 230;
        public bool ShowPinnedHeader = true, ShowWidgets = true, ShowFooter = true, ShowBrand = true;
        public string PowerButtons = "shutdown,restart,sleep,settings"; // shutdown,restart,sleep,lock,logoff,settings
        public string PowerStyle = "pill"; // pill, icon
    }

    public class AppsCfg
    {
        public string PinnedStyle = "grid"; // grid, list
        public int Columns = 6, Rows = 2;
        public double IconSize = 44, Spacing = 6, PlateRadius = 12, LabelSize = 13.5, ListIconSize = 26;
        public bool Plate = true, ShowLabels = true;
        public string PlateColor = "#12FFFFFF", LabelColor = "#FFEAF0FA", LabelFont = "";
        public string Hover = "highlight"; // none, highlight, scale, glow
        public double HoverScale = 1.06;
        public string IconPackPath = "";
    }

    public class AnimCfg
    {
        public bool Enabled = true;
        public string Open = "slide"; // none, fade, slide, zoom, scale, spring
        public double OpenMs = 190, CloseMs = 110;
        public string Close = "fade"; // none, fade, slide, zoom
        public string Easing = "quint"; // linear, cubic, quint, back
        public bool Hover = true, Click = true;
        public double Intensity = 1;
    }

    public class WidgetsCfg
    {
        public bool Clock = true, Media = true, System = true, Volume = true, Disk = false;
        public bool Seconds = false, Clock24 = true;
        public double IntervalMs = 1500;
    }

    public class DecorElement
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Type = "text"; // text, image, clock, date, divider, rect
        public string Text = "Texto";
        public string Path = "";
        public double X = 40, Y = 40, W = 160, H = 40, FontSize = 18, Opacity = 1, Rotation = 0, Radius = 8, Glow = 0;
        public string FontFamily = "Segoe UI", Color = "#FFFFFFFF", Color2 = "";
        public bool Visible = true, Locked = false;
        public int Z = 0;
    }

    public class ThemeData
    {
        public string Name = "VTZ Signature";
        public string Author = "VTZ";
        public int Format = 1;
        public ProfileCfg Profile = new ProfileCfg();
        public BackgroundCfg Background = new BackgroundCfg();
        public FrameCfg Frame = new FrameCfg();
        public LayoutCfg Layout = new LayoutCfg();
        public AppsCfg Apps = new AppsCfg();
        public AnimCfg Anim = new AnimCfg();
        public WidgetsCfg Widgets = new WidgetsCfg();
        public List<DecorElement> Elements = new List<DecorElement>();
    }

    public class Shortcut
    {
        public string Name = "";
        public string Target = "";
        public string Glyph = "\uE8B7";
    }

    public class RecentItem { public string Id = ""; public long Ticks; }

    public class UserData
    {
        public List<string> Pinned = new List<string>();
        public List<string> Hidden = new List<string>();
        public List<RecentItem> Recent = new List<RecentItem>();
        public Dictionary<string, string> IconOverrides = new Dictionary<string, string>();
        public Dictionary<string, int> Uses = new Dictionary<string, int>();
        public List<Shortcut> Favorites = new List<Shortcut>();
        public List<string> FavoriteThemes = new List<string>();
        public bool PinnedInitialized = false;
    }

    public class GeneralCfg
    {
        public bool WinKey = true, StartButton = true, AltHotkey = true, GamingPassthrough = false; // true: Win does nothing over full-screen games
        public bool CloseOnDeactivate = true, CursorMonitor = true, Autostart = false, Tray = true;
        public bool KeepIdentity = true, ConfirmPower = false;
        public bool BlockNative = true, BlockCtrlEsc = false; // Win never opens the native menu; Ctrl+Esc stays native
        public bool HideTaskbar = false;
        public bool ExplorerPin = true;                      // "Fixar no VTZ Start" in the Windows right-click menu                     // hide the Windows taskbar completely while VTZ Start runs
        public bool Guard = true;                            // restart automatically after a crash
        public bool Elevated = false;                        // run elevated via a scheduled task (also blocks Win over admin windows)
        public bool ElevatedAsked = false;                   // the one-time first-run question was already shown
        public string PerfMode = "balanced"; // performance, balanced, quality
        public int GifMaxSize = 640;
        public bool FirstRunDone = false;
    }

    public class VtzConfig
    {
        public int Version = 1;
        public GeneralCfg General = new GeneralCfg();
        public UserData User = new UserData();
        public ThemeData Theme = new ThemeData();

        public static VtzConfig Defaults()
        {
            var c = new VtzConfig();
            c.User.Favorites.Add(new Shortcut { Name = "Área de trabalho", Target = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Glyph = "\uE8B7" });
            c.User.Favorites.Add(new Shortcut { Name = "Pasta pessoal", Target = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Glyph = "\uE8B7" });
            return c;
        }
    }

    internal static class Sanitizer
    {
        static double Cl(double v, double min, double max, double def) { if (double.IsNaN(v) || double.IsInfinity(v)) return def; return Math.Max(min, Math.Min(max, v)); }
        static string Cs(string s, string def) { return Col.Valid(s) ? s : def; }
        static string Pick(string s, string def, params string[] allowed) { return allowed.Contains(s) ? s : def; }

        public static VtzConfig Fix(VtzConfig c)
        {
            if (c == null) c = VtzConfig.Defaults();
            if (c.General == null) c.General = new GeneralCfg();
            if (c.User == null) c.User = new UserData();
            var u = c.User;
            if (u.Pinned == null) u.Pinned = new List<string>();
            if (u.Hidden == null) u.Hidden = new List<string>();
            if (u.Recent == null) u.Recent = new List<RecentItem>();
            if (u.IconOverrides == null) u.IconOverrides = new Dictionary<string, string>();
            if (u.Uses == null) u.Uses = new Dictionary<string, int>();
            if (u.Favorites == null) u.Favorites = new List<Shortcut>();
            if (u.FavoriteThemes == null) u.FavoriteThemes = new List<string>();
            u.Pinned = u.Pinned.Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(120).ToList();
            u.Favorites = u.Favorites.Where(f => f != null).Take(40).ToList();
            c.General.PerfMode = Pick(c.General.PerfMode, "balanced", "performance", "balanced", "quality");
            c.General.GifMaxSize = (int)Cl(c.General.GifMaxSize, 64, 1600, 640);
            c.Theme = Fix(c.Theme);
            return c;
        }

        public static ThemeData Fix(ThemeData t)
        {
            if (t == null) t = new ThemeData();
            if (string.IsNullOrWhiteSpace(t.Name)) t.Name = "Tema";
            if (t.Profile == null) t.Profile = new ProfileCfg();
            if (t.Background == null) t.Background = new BackgroundCfg();
            if (t.Frame == null) t.Frame = new FrameCfg();
            if (t.Layout == null) t.Layout = new LayoutCfg();
            if (t.Apps == null) t.Apps = new AppsCfg();
            if (t.Anim == null) t.Anim = new AnimCfg();
            if (t.Widgets == null) t.Widgets = new WidgetsCfg();
            if (t.Elements == null) t.Elements = new List<DecorElement>();
            t.Elements = t.Elements.Where(e => e != null).Take(60).ToList();

            var p = t.Profile; var d = new ProfileCfg();
            p.HeaderHeight = Cl(p.HeaderHeight, 40, 500, d.HeaderHeight);
            p.AvatarSize = Cl(p.AvatarSize, 16, 300, d.AvatarSize);
            p.AvatarX = Cl(p.AvatarX, -200, 1600, d.AvatarX); p.AvatarY = Cl(p.AvatarY, -200, 500, d.AvatarY);
            p.AvatarZoom = Cl(p.AvatarZoom, 0.5, 5, 1); p.AvatarOpacity = Cl(p.AvatarOpacity, 0, 1, 1);
            p.AvatarOffsetX = Cl(p.AvatarOffsetX, -1, 1, 0); p.AvatarOffsetY = Cl(p.AvatarOffsetY, -1, 1, 0);
            p.AvatarRotation = Cl(p.AvatarRotation, -180, 180, 0); p.AvatarBorder = Cl(p.AvatarBorder, 0, 20, 2);
            p.AvatarGlow = Cl(p.AvatarGlow, 0, 1, 0);
            p.AvatarShape = Pick(p.AvatarShape, "circle", "circle", "rounded", "square", "hexagon", "diamond");
            p.AvatarBorderMode = Pick(p.AvatarBorderMode, "solid", "solid", "gradient", "rgb");
            p.AvatarBorderColor = Cs(p.AvatarBorderColor, d.AvatarBorderColor); p.AvatarBorderColor2 = Cs(p.AvatarBorderColor2, d.AvatarBorderColor2);
            p.AvatarGlowColor = Cs(p.AvatarGlowColor, d.AvatarGlowColor);
            if (p.Name == null) p.Name = "";
            if (p.Name.Length > 80) p.Name = p.Name.Substring(0, 80);
            p.NameSize = Cl(p.NameSize, 8, 120, d.NameSize);
            p.NameX = Cl(p.NameX, -200, 1600, d.NameX); p.NameY = Cl(p.NameY, -200, 500, d.NameY);
            p.NameRotation = Cl(p.NameRotation, -180, 180, 0); p.NameSpacing = Cl(p.NameSpacing, -10, 40, 0);
            p.NameOpacity = Cl(p.NameOpacity, 0, 1, 1); p.NameGlow = Cl(p.NameGlow, 0, 1, 0); p.NameOutline = Cl(p.NameOutline, 0, 8, 0);
            p.EffectSpeed = Cl(p.EffectSpeed, 0.1, 5, 1);
            p.NameWeight = Pick(p.NameWeight, "SemiBold", "Light", "Normal", "Medium", "SemiBold", "Bold", "Black");
            p.NameEffect = Pick(p.NameEffect, "none", "none", "gradient", "rgb");
            p.NameColor = Cs(p.NameColor, d.NameColor); p.NameGrad1 = Cs(p.NameGrad1, d.NameGrad1); p.NameGrad2 = Cs(p.NameGrad2, d.NameGrad2);
            p.NameGlowColor = Cs(p.NameGlowColor, d.NameGlowColor); p.NameOutlineColor = Cs(p.NameOutlineColor, d.NameOutlineColor);
            if (p.Subtitle == null) p.Subtitle = "";
            if (p.Subtitle.Length > 400) p.Subtitle = p.Subtitle.Substring(0, 400);
            p.SubtitleSize = Cl(p.SubtitleSize, 6, 80, d.SubtitleSize); p.PhraseSeconds = Cl(p.PhraseSeconds, 1, 60, 4);
            p.SubtitleColor = Cs(p.SubtitleColor, d.SubtitleColor);
            p.BannerMode = Pick(p.BannerMode, "none", "none", "color", "gradient", "image");
            p.BannerColor1 = Cs(p.BannerColor1, d.BannerColor1); p.BannerColor2 = Cs(p.BannerColor2, d.BannerColor2);
            p.BannerHeight = Cl(p.BannerHeight, 0, 800, d.BannerHeight); p.BannerOpacity = Cl(p.BannerOpacity, 0, 1, 1);
            p.BannerZoom = Cl(p.BannerZoom, 1, 5, 1); p.BannerOffsetY = Cl(p.BannerOffsetY, -1, 1, 0);
            if (string.IsNullOrWhiteSpace(p.NameFont)) p.NameFont = d.NameFont;
            if (string.IsNullOrWhiteSpace(p.SubtitleFont)) p.SubtitleFont = d.SubtitleFont;

            var b = t.Background; var db = new BackgroundCfg();
            b.Material = Pick(b.Material, "none", "none", "blur", "acrylic");
            b.Fill = Pick(b.Fill, "solid", "solid", "linear", "radial", "image");
            b.ImageStretch = Pick(b.ImageStretch, "UniformToFill", "Fill", "Uniform", "UniformToFill", "Tile");
            b.AlignX = Pick(b.AlignX, "Center", "Left", "Center", "Right"); b.AlignY = Pick(b.AlignY, "Center", "Top", "Center", "Bottom");
            b.Color1 = Cs(b.Color1, db.Color1); b.Color2 = Cs(b.Color2, db.Color2); b.AcrylicTint = Cs(b.AcrylicTint, db.AcrylicTint);
            b.OverlayColor = Cs(b.OverlayColor, db.OverlayColor);
            b.ImageOpacity = Cl(b.ImageOpacity, 0, 1, 1); b.ImageBlur = Cl(b.ImageBlur, 0, 60, 0); b.ImageZoom = Cl(b.ImageZoom, 1, 5, 1);
            b.Brightness = Cl(b.Brightness, -1, 1, 0); b.Contrast = Cl(b.Contrast, -1, 1, 0); b.Saturation = Cl(b.Saturation, -1, 1, 0);
            b.Darken = Cl(b.Darken, 0, 1, 0); b.AnimSpeed = Cl(b.AnimSpeed, 0.1, 4, 1); b.Angle = Cl(b.Angle, 0, 360, 120);

            var f = t.Frame; var df = new FrameCfg();
            f.Width = Cl(f.Width, 320, 2400, df.Width); f.Height = Cl(f.Height, 300, 1600, df.Height);
            f.Position = Pick(f.Position, "bottomleft", "bottomleft", "bottomcenter", "bottomright", "center", "topleft");
            f.OffsetX = Cl(f.OffsetX, -400, 1600, 12); f.OffsetY = Cl(f.OffsetY, -400, 1600, 12);
            f.RadiusTL = Cl(f.RadiusTL, 0, 200, 18); f.RadiusTR = Cl(f.RadiusTR, 0, 200, 18); f.RadiusBR = Cl(f.RadiusBR, 0, 200, 18); f.RadiusBL = Cl(f.RadiusBL, 0, 200, 18);
            f.BorderThickness = Cl(f.BorderThickness, 0, 20, 1);
            f.BorderMode = Pick(f.BorderMode, "solid", "solid", "gradient", "rgb");
            f.BorderColor = Cs(f.BorderColor, df.BorderColor); f.BorderColor2 = Cs(f.BorderColor2, df.BorderColor2);
            f.ShadowSize = Cl(f.ShadowSize, 0, 80, 32); f.ShadowOpacity = Cl(f.ShadowOpacity, 0, 1, 0.5);
            f.Anchor = Pick(f.Anchor, "auto", "auto", "bottom", "top"); f.DockGap = Cl(f.DockGap, 0, 400, 84);
            f.ShadowColor = Cs(f.ShadowColor, df.ShadowColor); f.GlowSize = Cl(f.GlowSize, 0, 80, 0); f.GlowColor = Cs(f.GlowColor, df.GlowColor);

            var l = t.Layout; var dl = new LayoutCfg();
            l.TextColor = Cs(l.TextColor, dl.TextColor); l.SecondaryText = Cs(l.SecondaryText, dl.SecondaryText); l.AccentColor = Cs(l.AccentColor, dl.AccentColor);
            l.CardColor = Cs(l.CardColor, dl.CardColor); l.CardBorder = Cs(l.CardBorder, dl.CardBorder); l.HoverColor = Cs(l.HoverColor, dl.HoverColor);
            l.SelectedColor = Cs(l.SelectedColor, dl.SelectedColor); l.SearchBg = Cs(l.SearchBg, dl.SearchBg); l.SearchBorder = Cs(l.SearchBorder, dl.SearchBorder);
            l.CardRadius = Cl(l.CardRadius, 0, 60, 14); l.Padding = Cl(l.Padding, 0, 120, 28); l.Spacing = Cl(l.Spacing, 0, 80, 16);
            l.SearchHeight = Cl(l.SearchHeight, 28, 120, 50); l.SearchRadius = Cl(l.SearchRadius, 0, 60, 25);
            l.SidebarWidth = Cl(l.SidebarWidth, 120, 600, 230);
            l.PowerStyle = Pick(l.PowerStyle, "pill", "pill", "icon");
            if (string.IsNullOrWhiteSpace(l.FontFamily)) l.FontFamily = dl.FontFamily;
            if (l.PowerButtons == null) l.PowerButtons = dl.PowerButtons;
            if (l.SearchHint == null) l.SearchHint = dl.SearchHint;
            // Structural guard: the menu must always offer a way to reach apps.
            if (!l.ShowSearch && !l.ShowSidebar && !l.ShowPinnedHeader) l.ShowSearch = true;

            var a = t.Apps; var da = new AppsCfg();
            a.Columns = (int)Cl(a.Columns, 1, 14, 6); a.Rows = (int)Cl(a.Rows, 1, 12, 2);
            a.IconSize = Cl(a.IconSize, 16, 128, 44); a.Spacing = Cl(a.Spacing, 0, 40, 6); a.PlateRadius = Cl(a.PlateRadius, 0, 64, 12);
            a.LabelSize = Cl(a.LabelSize, 7, 30, 13.5); a.ListIconSize = Cl(a.ListIconSize, 12, 64, 26); a.HoverScale = Cl(a.HoverScale, 1, 1.4, 1.06);
            a.PinnedStyle = Pick(a.PinnedStyle, "grid", "grid", "list");
            a.Hover = Pick(a.Hover, "highlight", "none", "highlight", "scale", "glow");
            a.PlateColor = Cs(a.PlateColor, da.PlateColor); a.LabelColor = Cs(a.LabelColor, da.LabelColor);

            var an = t.Anim;
            an.Open = Pick(an.Open, "slide", "none", "fade", "slide", "zoom", "scale", "spring");
            an.Close = Pick(an.Close, "fade", "none", "fade", "slide", "zoom");
            an.Easing = Pick(an.Easing, "quint", "linear", "cubic", "quint", "back");
            an.OpenMs = Cl(an.OpenMs, 0, 2000, 190); an.CloseMs = Cl(an.CloseMs, 0, 2000, 110); an.Intensity = Cl(an.Intensity, 0, 3, 1);

            t.Widgets.IntervalMs = Cl(t.Widgets.IntervalMs, 500, 30000, 1500);

            foreach (var e in t.Elements)
            {
                e.Type = Pick(e.Type, "text", "text", "image", "clock", "date", "divider", "rect");
                e.W = Cl(e.W, 1, 3000, 160); e.H = Cl(e.H, 1, 3000, 40); e.X = Cl(e.X, -2000, 4000, 0); e.Y = Cl(e.Y, -2000, 4000, 0);
                e.FontSize = Cl(e.FontSize, 4, 200, 18); e.Opacity = Cl(e.Opacity, 0, 1, 1); e.Rotation = Cl(e.Rotation, -180, 180, 0);
                e.Radius = Cl(e.Radius, 0, 500, 8); e.Glow = Cl(e.Glow, 0, 1, 0);
                e.Color = Cs(e.Color, "#FFFFFFFF");
                if (string.IsNullOrEmpty(e.Id)) e.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
                if (e.Text == null) e.Text = "";
                if (e.Text.Length > 500) e.Text = e.Text.Substring(0, 500);
            }
            return t;
        }
    }

    /// <summary>Loads/saves config.json atomically, with .bak and dated backups for crash/corruption recovery.</summary>
    internal static class ConfigStore
    {
        public static bool RecoveredFromCorruption;

        public static VtzConfig Load()
        {
            foreach (var f in Candidates())
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    string txt = File.ReadAllText(f, Encoding.UTF8);
                    if (txt.Trim().Length == 0) throw new InvalidDataException("arquivo vazio");
                    var c = Sanitizer.Fix(Json.Read<VtzConfig>(txt));
                    if (f != Paths.Config) { RecoveredFromCorruption = true; Log.Info("Configuração recuperada de " + f); }
                    return c;
                }
                catch (Exception ex)
                {
                    Log.Error("Configuração inválida em " + f, ex);
                    RecoveredFromCorruption = true;
                    try { if (File.Exists(f) && f == Paths.Config) File.Copy(f, f + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); } catch { }
                }
            }
            return Sanitizer.Fix(VtzConfig.Defaults());
        }

        static IEnumerable<string> Candidates()
        {
            yield return Paths.Config;
            yield return Paths.Config + ".bak";
            string[] dated = new string[0];
            try { dated = Directory.GetFiles(Paths.Backups, "config-*.json").OrderByDescending(x => x).ToArray(); } catch { }
            foreach (var d in dated) yield return d;
        }

        public static void Save(VtzConfig c)
        {
            WriteAtomic(Paths.Config, Json.Write(c));
            try
            {
                string daily = Path.Combine(Paths.Backups, "config-" + DateTime.Now.ToString("yyyyMMdd") + ".json");
                File.Copy(Paths.Config, daily, true);
                foreach (var old in Directory.GetFiles(Paths.Backups, "config-*.json").OrderByDescending(x => x).Skip(10)) File.Delete(old);
            }
            catch (Exception ex) { Log.Error("Backup diário falhou", ex); }
        }

        public static void WriteAtomic(string path, string content)
        {
            string tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                var bytes = new UTF8Encoding(false).GetBytes(content);
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", true);
            else File.Move(tmp, path);
        }
    }
}
