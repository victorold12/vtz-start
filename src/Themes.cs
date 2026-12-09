// VTZ Start - built-in themes, user theme library and the .vtztheme package format.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace VTZStart
{
    internal static class BuiltInThemes
    {
        public static readonly string[] Names = { "VTZ Signature", "Midnight Black", "Liquid Glass", "Apple Minimal", "Windows Modern", "Cyberpunk", "OLED", "Classic Premium", "Anime Edition" };

        public static ThemeData Get(string name)
        {
            var t = new ThemeData(); // defaults = VTZ Signature (the mockup)
            t.Name = name; t.Author = "VTZ";
            var p = t.Profile; var b = t.Background; var f = t.Frame; var l = t.Layout; var a = t.Apps; var an = t.Anim; var w = t.Widgets;
            switch (name)
            {
                case "Midnight Black":
                    b.Material = "none"; b.Fill = "solid"; b.Color1 = "#F7060609";
                    p.BannerMode = "gradient"; p.BannerColor1 = "#FF15161C"; p.BannerColor2 = "#00060609"; p.BannerHeight = 160;
                    p.AvatarBorderColor = "#FFFFFFFF"; p.AvatarBorder = 1.5; p.AvatarGlow = 0;
                    l.AccentColor = "#FFF2F2F2"; l.SearchBorder = "#33FFFFFF"; l.SearchBg = "#0DFFFFFF"; l.CardColor = "#0FFFFFFF"; l.CardBorder = "#0FFFFFFF";
                    l.SelectedColor = "#1FFFFFFF"; l.SecondaryText = "#8C9AA0AA";
                    f.BorderColor = "#1FFFFFFF"; a.PlateColor = "#0DFFFFFF";
                    w.System = false; w.Volume = false;
                    break;
                case "Liquid Glass":
                    b.Material = "acrylic"; b.AcrylicTint = "#5A1B2638"; b.Fill = "linear"; b.Color1 = "#5522304A"; b.Color2 = "#33101828"; b.Darken = 0;
                    f.RadiusTL = f.RadiusTR = f.RadiusBR = f.RadiusBL = 26; f.BorderMode = "gradient"; f.BorderColor = "#80FFFFFF"; f.BorderColor2 = "#14FFFFFF"; f.BorderThickness = 1.2;
                    l.CardColor = "#22FFFFFF"; l.CardBorder = "#33FFFFFF"; l.CardRadius = 20; l.SearchBg = "#1FFFFFFF"; l.SearchBorder = "#66FFFFFF";
                    l.AccentColor = "#FFBFE3FF"; l.SelectedColor = "#2AFFFFFF";
                    p.BannerMode = "gradient"; p.BannerColor1 = "#40FFFFFF"; p.BannerColor2 = "#00FFFFFF"; p.AvatarBorderColor = "#CCFFFFFF"; p.AvatarGlowColor = "#FFFFFFFF"; p.AvatarGlow = 0.35;
                    a.PlateColor = "#1AFFFFFF"; a.PlateRadius = 16;
                    break;
                case "Apple Minimal":
                    b.Material = "acrylic"; b.AcrylicTint = "#B01C1C1E"; b.Fill = "solid"; b.Color1 = "#B01C1C1E"; b.Darken = 0;
                    f.Width = 760; f.Height = 660; f.Position = "bottomcenter"; f.RadiusTL = f.RadiusTR = f.RadiusBR = f.RadiusBL = 22; f.BorderColor = "#26FFFFFF";
                    p.BannerMode = "none"; p.HeaderHeight = 96; p.AvatarSize = 52; p.AvatarX = 28; p.AvatarY = 24; p.AvatarBorder = 0; p.AvatarGlow = 0;
                    p.NameX = 94; p.NameY = 26; p.NameSize = 22; p.NameShadow = false; p.SubtitleSize = 14; p.SubtitleLogo = false;
                    l.ShowSidebar = false; l.AccentColor = "#FF0A84FF"; l.SearchBorder = "#26FFFFFF"; l.SearchBg = "#14FFFFFF"; l.SearchHeight = 40; l.SearchRadius = 10;
                    l.CardRadius = 12; l.PowerStyle = "icon"; l.ShowBrand = false; l.Padding = 24;
                    a.Columns = 6; a.Rows = 3; a.Plate = false; a.IconSize = 48; a.Hover = "scale";
                    w.System = false; w.Volume = false; w.Media = false;
                    an.Open = "zoom"; an.Easing = "back";
                    break;
                case "Windows Modern":
                    b.Material = "acrylic"; b.AcrylicTint = "#C8202020"; b.Fill = "solid"; b.Color1 = "#C8202020"; b.Darken = 0;
                    f.Width = 660; f.Height = 720; f.Position = "bottomcenter"; f.RadiusTL = f.RadiusTR = f.RadiusBR = f.RadiusBL = 8; f.BorderColor = "#22FFFFFF"; f.OffsetY = 12;
                    p.ShowHeader = false;
                    l.ShowSidebar = false; l.AccentColor = "#FF60CDFF"; l.SearchBorder = "#3360CDFF"; l.SearchBg = "#0FFFFFFF"; l.SearchRadius = 18; l.SearchHeight = 38;
                    l.CardRadius = 8; l.PowerStyle = "icon"; l.Padding = 28; l.ShowBrand = true; l.PowerButtons = "lock,sleep,restart,shutdown";
                    a.Columns = 6; a.Rows = 5; a.Plate = false; a.IconSize = 36; a.LabelSize = 12;
                    w.Media = false; w.System = false; w.Volume = false; w.Clock = false;
                    l.ShowWidgets = false; an.Open = "slide"; an.Easing = "cubic";
                    break;
                case "Cyberpunk":
                    b.Material = "none"; b.Fill = "linear"; b.Color1 = "#F50A0014"; b.Color2 = "#F51A0030"; b.Angle = 135;
                    f.BorderMode = "rgb"; f.BorderThickness = 2; f.GlowSize = 22; f.GlowColor = "#FFFF2A6D"; f.RadiusTL = 4; f.RadiusBR = 4; f.RadiusTR = 22; f.RadiusBL = 22;
                    p.BannerMode = "gradient"; p.BannerColor1 = "#AAFF2A6D"; p.BannerColor2 = "#0005D9E8";
                    p.NameFont = "Bahnschrift"; p.NameEffect = "rgb"; p.NameGlow = 0.7; p.NameGlowColor = "#FF05D9E8"; p.NameWeight = "Bold";
                    p.AvatarShape = "hexagon"; p.AvatarBorderMode = "rgb"; p.AvatarBorder = 3; p.AvatarGlowColor = "#FFFF2A6D"; p.AvatarGlow = 0.9;
                    p.SubtitleFont = "Consolas"; p.SubtitleColor = "#FF05D9E8"; p.Subtitle = "SYSTEM ONLINE|NEURAL LINK OK|VTZ // NIGHT CITY";
                    l.FontFamily = "Bahnschrift"; l.AccentColor = "#FF05D9E8"; l.SearchBorder = "#FFFF2A6D"; l.SearchBg = "#1AFF2A6D"; l.SelectedColor = "#33FF2A6D";
                    l.CardColor = "#14FF2A6D"; l.CardBorder = "#4405D9E8"; l.CardRadius = 4; l.SearchRadius = 4;
                    a.PlateColor = "#1405D9E8"; a.PlateRadius = 4; a.Hover = "glow";
                    an.Open = "spring";
                    break;
                case "OLED":
                    b.Material = "none"; b.Fill = "solid"; b.Color1 = "#FF000000"; b.Darken = 0;
                    f.BorderColor = "#1AFFFFFF"; f.ShadowSize = 0; f.ShadowOpacity = 0;
                    p.BannerMode = "none"; p.AvatarGlow = 0; p.AvatarBorder = 1; p.AvatarBorderColor = "#40FFFFFF"; p.NameShadow = false;
                    l.CardColor = "#0AFFFFFF"; l.CardBorder = "#12FFFFFF"; l.SearchBg = "#0AFFFFFF"; l.SearchBorder = "#26FFFFFF";
                    l.AccentColor = "#FFFFFFFF"; l.SelectedColor = "#17FFFFFF"; l.HoverColor = "#12FFFFFF";
                    a.PlateColor = "#00000000";
                    an.Open = "fade"; an.OpenMs = 110; an.CloseMs = 80;
                    w.System = false; w.Media = false; w.Volume = false;
                    break;
                case "Classic Premium":
                    b.Material = "acrylic"; b.AcrylicTint = "#D0141821"; b.Fill = "solid"; b.Color1 = "#D0141821";
                    f.Width = 600; f.Height = 680; f.RadiusTL = f.RadiusTR = f.RadiusBR = f.RadiusBL = 10;
                    p.BannerMode = "none"; p.HeaderHeight = 92; p.AvatarSize = 54; p.AvatarX = 24; p.AvatarY = 20; p.AvatarShape = "rounded"; p.AvatarGlow = 0;
                    p.NameX = 92; p.NameY = 22; p.NameSize = 21; p.SubtitleSize = 13; p.SubtitleLogo = false; p.Subtitle = "Menu Iniciar";
                    l.SidebarRight = true; l.SidebarWidth = 200; l.ShowWidgets = false; l.SearchHeight = 38; l.SearchRadius = 8; l.Padding = 20;
                    l.PowerStyle = "icon"; l.ShowBrand = false; l.PowerButtons = "lock,logoff,sleep,restart,shutdown";
                    a.PinnedStyle = "list"; a.Rows = 9; a.Columns = 1; a.ListIconSize = 28;
                    an.Open = "fade";
                    break;
                case "Anime Edition":
                    b.Material = "acrylic"; b.AcrylicTint = "#88200A2E"; b.Fill = "linear"; b.Color1 = "#E61A0B2E"; b.Color2 = "#E63A0F3F"; b.Angle = 150;
                    f.BorderMode = "gradient"; f.BorderColor = "#AAFF6FB5"; f.BorderColor2 = "#448B5CF6"; f.RadiusTL = f.RadiusTR = f.RadiusBR = f.RadiusBL = 24;
                    p.BannerMode = "gradient"; p.BannerColor1 = "#CCFF6FB5"; p.BannerColor2 = "#008B5CF6"; p.BannerHeight = 200;
                    p.AvatarSize = 96; p.AvatarY = 20; p.AvatarBorderMode = "gradient"; p.AvatarBorderColor = "#FFFF6FB5"; p.AvatarBorderColor2 = "#FF8B5CF6";
                    p.AvatarBorder = 3; p.AvatarGlowColor = "#FFFF6FB5"; p.AvatarGlow = 0.8; p.NameX = 150;
                    p.NameEffect = "gradient"; p.NameGrad1 = "#FFFFFFFF"; p.NameGrad2 = "#FFFFB3DA"; p.NameGlow = 0.35; p.NameGlowColor = "#FFFF6FB5";
                    p.Subtitle = "Bem-vindo de volta ✦|Pronto para a próxima missão?|VTZ Start";
                    l.AccentColor = "#FFFF6FB5"; l.SearchBorder = "#CCFF6FB5"; l.SelectedColor = "#33FF6FB5"; l.CardColor = "#1AFFFFFF"; l.CardRadius = 18;
                    a.PlateColor = "#1AFF6FB5"; a.PlateRadius = 16; a.Hover = "scale";
                    an.Open = "spring";
                    break;
                default: // VTZ Signature
                    t.Name = "VTZ Signature";
                    break;
            }
            return Sanitizer.Fix(t);
        }
    }

    internal class ThemeEntry
    {
        public string Name; public bool BuiltIn; public string File; public ThemeData Data;
    }

    internal static class ThemeStore
    {
        public static List<ThemeEntry> All()
        {
            var list = BuiltInThemes.Names.Select(n => new ThemeEntry { Name = n, BuiltIn = true, Data = BuiltInThemes.Get(n) }).ToList();
            try
            {
                foreach (var f in Directory.GetFiles(Paths.Themes, "*.json").OrderBy(x => x))
                {
                    try
                    {
                        var t = Sanitizer.Fix(Json.Read<ThemeData>(File.ReadAllText(f, Encoding.UTF8)));
                        list.Add(new ThemeEntry { Name = t.Name, BuiltIn = false, File = f, Data = t });
                    }
                    catch (Exception ex) { Log.Error("Tema ignorado: " + f, ex); }
                }
            }
            catch (Exception ex) { Log.Error("Falha ao listar temas", ex); }
            return list;
        }

        public static string UniqueName(string wanted)
        {
            var names = new HashSet<string>(All().Select(e => e.Name), StringComparer.OrdinalIgnoreCase);
            if (!names.Contains(wanted)) return wanted;
            for (int i = 2; ; i++) { string n = wanted + " " + i; if (!names.Contains(n)) return n; }
        }

        /// <summary>Saves a user theme. The previous file is kept under themes\versions (last 5).</summary>
        public static string Save(ThemeData t)
        {
            t = Sanitizer.Fix(Json.Clone(t));
            string file = Path.Combine(Paths.Themes, Paths.SafeName(t.Name) + ".json");
            if (File.Exists(file))
            {
                string vdir = Path.Combine(Paths.Themes, "versions");
                Directory.CreateDirectory(vdir);
                File.Copy(file, Path.Combine(vdir, Paths.SafeName(t.Name) + "-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".json"), true);
                foreach (var old in Directory.GetFiles(vdir, Paths.SafeName(t.Name) + "-*.json").OrderByDescending(x => x).Skip(5)) File.Delete(old);
            }
            ConfigStore.WriteAtomic(file, Json.Write(t));
            return file;
        }

        public static void Delete(ThemeEntry e)
        {
            if (e.BuiltIn || string.IsNullOrEmpty(e.File)) return;
            if (File.Exists(e.File)) File.Delete(e.File);
        }

        public static void Rename(ThemeEntry e, string newName)
        {
            if (e.BuiltIn) return;
            var t = Json.Clone(e.Data);
            t.Name = UniqueName(newName.Trim());
            Save(t);
            if (File.Exists(e.File) && !string.Equals(Path.GetFullPath(e.File), Path.Combine(Paths.Themes, Paths.SafeName(t.Name) + ".json"), StringComparison.OrdinalIgnoreCase))
                File.Delete(e.File);
        }

        // ---------------- .vtztheme packages ----------------
        static readonly string[] AllowedExt = { ".json", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ttf", ".otf" };
        const long MaxPackage = 200L * 1024 * 1024, MaxUnpacked = 300L * 1024 * 1024;
        const int MaxEntries = 400;
        const string Pkg = "pkg://";

        public static void Export(ThemeData source, string zipPath)
        {
            var t = Sanitizer.Fix(Json.Clone(source));
            string tmp = zipPath + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            var added = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                Func<string, string> pack = delegate(string p)
                {
                    string real = Paths.Resolve(p);
                    if (string.IsNullOrEmpty(real) || !File.Exists(real)) return p;
                    if (real.StartsWith(Paths.AppDir, StringComparison.OrdinalIgnoreCase)) return p; // bundled asset, present everywhere
                    string entry;
                    if (!added.TryGetValue(real, out entry))
                    {
                        entry = "assets/" + added.Count + "_" + Paths.SafeName(Path.GetFileName(real));
                        zip.CreateEntryFromFile(real, entry);
                        added[real] = entry;
                    }
                    return Pkg + entry;
                };
                t.Profile.AvatarPath = pack(t.Profile.AvatarPath);
                t.Profile.BannerPath = pack(t.Profile.BannerPath);
                t.Background.ImagePath = pack(t.Background.ImagePath);
                foreach (var e in t.Elements) e.Path = pack(e.Path);

                var fonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { t.Profile.NameFont, t.Profile.SubtitleFont, t.Layout.FontFamily, t.Apps.LabelFont };
                foreach (var e in t.Elements) fonts.Add(e.FontFamily);
                foreach (var fam in fonts)
                {
                    string file = FontManager.FileFor(fam);
                    if (file != null && File.Exists(file) && !added.ContainsKey(file))
                    {
                        string entry = "fonts/" + Paths.SafeName(Path.GetFileName(file));
                        zip.CreateEntryFromFile(file, entry);
                        added[file] = entry;
                    }
                }
                var te = zip.CreateEntry("theme.json");
                using (var w = new StreamWriter(te.Open(), new UTF8Encoding(false))) w.Write(Json.Write(t));
                var me = zip.CreateEntry("manifest.json");
                using (var w = new StreamWriter(me.Open(), new UTF8Encoding(false)))
                    w.Write("{\"format\":\"vtztheme\",\"version\":1,\"app\":\"VTZ Start\"}");
            }
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(tmp, zipPath);
        }

        /// <summary>
        /// Imports a .vtztheme: only JSON, images and fonts are accepted, every entry is checked against
        /// path traversal (zip-slip), sizes are capped and nothing in the package is ever executed.
        /// </summary>
        public static ThemeData Import(string zipPath)
        {
            var fi = new FileInfo(zipPath);
            if (!fi.Exists) throw new FileNotFoundException("Arquivo não encontrado.");
            if (fi.Length > MaxPackage) throw new InvalidDataException("Pacote maior que 200 MB.");
            string dest = Path.Combine(Paths.Themes, "pkg_" + DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            string destFull = Path.GetFullPath(dest);
            ThemeData t;
            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("Pacote com arquivos demais.");
                    long total = 0;
                    foreach (var e in zip.Entries) total += e.Length;
                    if (total > MaxUnpacked) throw new InvalidDataException("Conteúdo descompactado grande demais.");
                    var themeEntry = zip.GetEntry("theme.json");
                    if (themeEntry == null) throw new InvalidDataException("theme.json ausente: não é um pacote .vtztheme válido.");
                    if (themeEntry.Length > 4 * 1024 * 1024) throw new InvalidDataException("theme.json grande demais.");

                    Directory.CreateDirectory(dest);
                    foreach (var e in zip.Entries)
                    {
                        string name = e.FullName.Replace('\\', '/');
                        if (name.EndsWith("/")) continue;
                        if (name.Contains("..") || name.StartsWith("/") || name.Contains(":")) throw new InvalidDataException("Caminho inválido no pacote: " + name);
                        string ext = Path.GetExtension(name).ToLowerInvariant();
                        if (!AllowedExt.Contains(ext)) throw new InvalidDataException("Tipo de arquivo não permitido: " + name);
                        string full = Path.GetFullPath(Path.Combine(dest, name.Replace('/', '\\')));
                        if (!full.StartsWith(destFull + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Tentativa de extrair fora da pasta: " + name);
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        e.ExtractToFile(full, true);
                        if (ext == ".ttf" || ext == ".otf")
                        {
                            string err = FontManager.Validate(full);
                            if (err != null) throw new InvalidDataException("Fonte inválida (" + name + "): " + err);
                        }
                        else if (ext != ".json")
                        {
                            string err = ImageLoader.Validate(full);
                            if (err != null) throw new InvalidDataException("Imagem inválida (" + name + "): " + err);
                        }
                    }
                    using (var r = new StreamReader(themeEntry.Open(), Encoding.UTF8)) t = Json.Read<ThemeData>(r.ReadToEnd());
                }
                t = Sanitizer.Fix(t);
                Func<string, string> unpack = delegate(string p)
                {
                    if (string.IsNullOrEmpty(p) || !p.StartsWith(Pkg)) return (p != null && p.StartsWith("{app}")) ? p : "";
                    string full = Path.GetFullPath(Path.Combine(dest, p.Substring(Pkg.Length).Replace('/', '\\')));
                    return Paths.IsInside(full, dest) && File.Exists(full) ? Paths.Tokenize(full) : "";
                };
                t.Profile.AvatarPath = unpack(t.Profile.AvatarPath);
                t.Profile.BannerPath = unpack(t.Profile.BannerPath);
                t.Background.ImagePath = unpack(t.Background.ImagePath);
                foreach (var e in t.Elements) e.Path = unpack(e.Path);
                string fontDir = Path.Combine(dest, "fonts");
                if (Directory.Exists(fontDir))
                    foreach (var ff in Directory.GetFiles(fontDir)) { try { FontManager.Import(ff); } catch (Exception ex) { Log.Error("Fonte do tema", ex); } }
                t.Name = UniqueName(t.Name);
                Save(t);
                return t;
            }
            catch
            {
                try { if (Directory.Exists(dest)) Directory.Delete(dest, true); } catch { }
                throw;
            }
        }
    }

    /// <summary>Full backups (config + themes + media + fonts) as zip files under backups\.</summary>
    internal static class BackupManager
    {
        public static string Create()
        {
            // Milliseconds + counter: a restore creates a safety backup right away, often in the same second.
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"), file = Path.Combine(Paths.Backups, "vtz-backup-" + stamp + ".zip");
            for (int n = 2; File.Exists(file); n++) file = Path.Combine(Paths.Backups, "vtz-backup-" + stamp + "-" + n + ".zip");
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                if (File.Exists(Paths.Config)) zip.CreateEntryFromFile(Paths.Config, "config.json");
                foreach (var dir in new[] { "themes", "media", "fonts" })
                {
                    string root = Path.Combine(Paths.Data, dir);
                    if (!Directory.Exists(root)) continue;
                    foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                        zip.CreateEntryFromFile(f, dir + "/" + f.Substring(root.Length + 1).Replace('\\', '/'));
                }
            }
            foreach (var old in Directory.GetFiles(Paths.Backups, "vtz-backup-*.zip").OrderByDescending(x => x).Skip(15)) { try { File.Delete(old); } catch { } }
            return file;
        }

        public static List<string> List()
        {
            try { return Directory.GetFiles(Paths.Backups, "vtz-backup-*.zip").OrderByDescending(x => x).ToList(); }
            catch { return new List<string>(); }
        }

        /// <summary>Restores a backup after saving the current state as another backup. Returns the restored config.</summary>
        public static VtzConfig Restore(string zipPath)
        {
            Create();
            string dataFull = Path.GetFullPath(Paths.Data);
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var cfgEntry = zip.GetEntry("config.json");
                if (cfgEntry == null) throw new InvalidDataException("Backup sem config.json.");
                VtzConfig cfg;
                using (var r = new StreamReader(cfgEntry.Open(), Encoding.UTF8)) cfg = Sanitizer.Fix(Json.Read<VtzConfig>(r.ReadToEnd()));
                foreach (var e in zip.Entries)
                {
                    string name = e.FullName.Replace('\\', '/');
                    if (name.EndsWith("/") || name == "config.json") continue;
                    if (!(name.StartsWith("themes/") || name.StartsWith("media/") || name.StartsWith("fonts/")) || name.Contains("..") || name.Contains(":"))
                        throw new InvalidDataException("Entrada inválida no backup: " + name);
                    string full = Path.GetFullPath(Path.Combine(Paths.Data, name.Replace('/', '\\')));
                    if (!full.StartsWith(dataFull + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Entrada fora da pasta de dados: " + name);
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    e.ExtractToFile(full, true);
                }
                ConfigStore.Save(cfg);
                return cfg;
            }
        }
    }
}
