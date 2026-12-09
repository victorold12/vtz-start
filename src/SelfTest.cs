// VTZ Start - built-in self test (VTZStart.exe --selftest). Runs on the real machine, with the real .NET/WPF,
// in an isolated temporary data folder, and writes a report to the logs folder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VTZStart
{
    internal static class SelfTest
    {
        static readonly List<string> lines = new List<string>();
        static int pass, fail;

        static void Check(string name, Func<bool> test)
        {
            try
            {
                bool ok = test();
                if (ok) pass++; else fail++;
                lines.Add((ok ? "[OK]    " : "[FALHA] ") + name);
            }
            catch (Exception ex) { fail++; lines.Add("[FALHA] " + name + " — " + ex.GetType().Name + ": " + ex.Message); }
        }

        static bool Throws<T>(Action a) where T : Exception
        {
            try { a(); return false; } catch (T) { return true; }
        }

        static void Png(string path, int w, int h, Color c)
        {
            var px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; px[i + 3] = 255; }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(path)) enc.Save(fs);
        }

        [STAThread]
        public static int Run()
        {
            string realData = Paths.Data, realLogs = Paths.Logs;
            string tmp = Path.Combine(Path.GetTempPath(), "vtz-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var sw = Stopwatch.StartNew();
            try
            {
                Paths.Data = tmp;
                foreach (var d in new[] { Paths.Data, Paths.Themes, Paths.Fonts, Paths.Media, Paths.Backups, Paths.Logs, Paths.Cache, Paths.IconCache }) Directory.CreateDirectory(d);

                Check("Configuração padrão: ida e volta em JSON sem perdas", () =>
                {
                    var a = Sanitizer.Fix(VtzConfig.Defaults());
                    string j1 = Json.Write(a), j2 = Json.Write(Sanitizer.Fix(Json.Read<VtzConfig>(j1)));
                    return j1 == j2;
                });
                Check("Campos ausentes no arquivo mantêm o padrão", () =>
                {
                    var c = Json.Read<VtzConfig>("{\"Version\":1,\"Theme\":{\"Name\":\"X\"}}");
                    return c.Theme.Frame.Width == 980 && c.General.WinKey && c.Theme.Name == "X";
                });
                Check("Sanitização limita valores absurdos e cores inválidas", () =>
                {
                    var c = VtzConfig.Defaults();
                    c.Theme.Frame.Width = 99999; c.Theme.Frame.Height = -5; c.Theme.Layout.AccentColor = "not-a-color"; c.Theme.Anim.Open = "explode";
                    c.Theme.Layout.ShowSearch = false; c.Theme.Layout.ShowSidebar = false; c.Theme.Layout.ShowPinnedHeader = false;
                    c = Sanitizer.Fix(c);
                    return c.Theme.Frame.Width == 2400 && c.Theme.Frame.Height == 300 && Col.Valid(c.Theme.Layout.AccentColor) && c.Theme.Anim.Open == "slide" && c.Theme.Layout.ShowSearch;
                });
                Check("Gravação atômica cria .bak", () =>
                {
                    var c = Sanitizer.Fix(VtzConfig.Defaults());
                    ConfigStore.Save(c); c.Theme.Profile.Name = "Segunda"; ConfigStore.Save(c);
                    return File.Exists(Paths.Config + ".bak") && Json.Read<VtzConfig>(File.ReadAllText(Paths.Config)).Theme.Profile.Name == "Segunda";
                });
                Check("Configuração corrompida é recuperada do backup", () =>
                {
                    File.WriteAllText(Paths.Config, "{ isto não é json ]]]");
                    ConfigStore.RecoveredFromCorruption = false;
                    var c = ConfigStore.Load();
                    return ConfigStore.RecoveredFromCorruption && c != null && c.Theme != null;
                });
                Check("Configuração vazia não derruba o app", () =>
                {
                    File.WriteAllText(Paths.Config, ""); File.WriteAllText(Paths.Config + ".bak", "");
                    foreach (var f in Directory.GetFiles(Paths.Backups)) File.Delete(f);
                    var c = ConfigStore.Load();
                    return c != null && c.Theme.Frame.Width > 0;
                });
                Check("Os 9 temas padrão são válidos e têm nomes únicos", () =>
                {
                    var names = BuiltInThemes.Names.Select(n => BuiltInThemes.Get(n).Name).ToList();
                    return names.Count == 9 && names.Distinct().Count() == 9;
                });

                string png = Path.Combine(tmp, "ok.png"); Png(png, 64, 48, Colors.SteelBlue);
                string fake = Path.Combine(tmp, "fake.png"); File.WriteAllText(fake, "isto não é uma imagem, apenas texto com extensão png");
                Check("Imagem PNG válida é aceita", () => ImageLoader.Validate(png) == null && ImageLoader.LoadStatic(png, 0, null) != null);
                Check("Arquivo falso com extensão .png é recusado", () => ImageLoader.Validate(fake) != null && ImageLoader.LoadStatic(fake, 0, null) == null);
                Check("Imagem inexistente é recusada sem exceção", () => ImageLoader.LoadStatic(Path.Combine(tmp, "nao-existe.png"), 0, null) == null);
                Check("Imagem grande é reduzida ao limite", () =>
                {
                    string big = Path.Combine(tmp, "big.png"); Png(big, 3000, 2000, Colors.DarkRed);
                    var b = ImageLoader.LoadStatic(big, 512, null);
                    return b != null && Math.Max(b.PixelWidth, b.PixelHeight) <= 512;
                });
                Check("Ajuste de brilho/contraste/saturação", () =>
                {
                    var b = ImageLoader.LoadStatic(png, 0, new Adjust { Saturation = -1 });
                    var px = new byte[4]; new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0).CopyPixels(new System.Windows.Int32Rect(0, 0, 1, 1), px, 4, 0);
                    return Math.Abs(px[0] - px[1]) <= 2 && Math.Abs(px[1] - px[2]) <= 2; // grayscale
                });
                Check("GIF animado: todos os quadros decodificados", () =>
                {
                    string gif = Path.Combine(tmp, "anim.gif");
                    var enc = new GifBitmapEncoder();
                    foreach (var c in new[] { Colors.Red, Colors.Lime, Colors.Blue })
                    {
                        var px = new byte[32 * 32 * 4];
                        for (int i = 0; i < px.Length; i += 4) { px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; px[i + 3] = 255; }
                        enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32, 32, 96, 96, PixelFormats.Bgra32, null, px, 128)));
                    }
                    using (var fs = File.Create(gif)) enc.Save(fs);
                    var data = ImageLoader.LoadGif(gif, 256, null);
                    return data != null && data.Frames.Count == 3 && ImageLoader.IsGif(gif);
                });
                Check("Fonte falsa é recusada", () =>
                {
                    string f = Path.Combine(tmp, "fake.ttf"); File.WriteAllText(f, "not a font file at all");
                    return FontManager.Validate(f) != null && Throws<InvalidDataException>(() => FontManager.Import(f));
                });
                Check("Fonte inexistente cai para Segoe UI sem erro", () => FontManager.Get("Fonte Que Nao Existe 123") != null);

                Check("Tema exporta e importa com imagem (.vtztheme)", () =>
                {
                    var t = BuiltInThemes.Get("Anime Edition");
                    t.Profile.AvatarPath = ImageLoader.ImportToLibrary(png);
                    string pkg = Path.Combine(tmp, "teste.vtztheme");
                    ThemeStore.Export(t, pkg);
                    var back = ThemeStore.Import(pkg);
                    string av = Paths.Resolve(back.Profile.AvatarPath);
                    return back.Name.StartsWith("Anime Edition") && File.Exists(av) && Paths.IsInside(av, Paths.Themes);
                });
                Check("Pacote com caminho ../ (zip-slip) é bloqueado", () =>
                {
                    string pkg = Path.Combine(tmp, "evil.vtztheme");
                    using (var z = ZipFile.Open(pkg, ZipArchiveMode.Create))
                    {
                        using (var w = new StreamWriter(z.CreateEntry("theme.json").Open())) w.Write("{\"Name\":\"Evil\"}");
                        z.CreateEntryFromFile(png, "../../escaped.png");
                    }
                    bool blocked = Throws<InvalidDataException>(() => ThemeStore.Import(pkg));
                    return blocked && !File.Exists(Path.Combine(Paths.Data, "escaped.png")) && !File.Exists(Path.Combine(tmp, "escaped.png"));
                });
                Check("Pacote com executável é bloqueado", () =>
                {
                    string pkg = Path.Combine(tmp, "exe.vtztheme");
                    using (var z = ZipFile.Open(pkg, ZipArchiveMode.Create))
                    {
                        using (var w = new StreamWriter(z.CreateEntry("theme.json").Open())) w.Write("{\"Name\":\"Exe\"}");
                        using (var w = new StreamWriter(z.CreateEntry("assets/run.exe").Open())) w.Write("MZ");
                    }
                    return Throws<InvalidDataException>(() => ThemeStore.Import(pkg));
                });
                Check("Pacote sem theme.json é recusado", () =>
                {
                    string pkg = Path.Combine(tmp, "empty.vtztheme");
                    using (var z = ZipFile.Open(pkg, ZipArchiveMode.Create)) z.CreateEntryFromFile(png, "assets/a.png");
                    return Throws<InvalidDataException>(() => ThemeStore.Import(pkg));
                });
                Check("Arquivo que não é zip é recusado", () =>
                {
                    string pkg = Path.Combine(tmp, "notzip.vtztheme"); File.WriteAllText(pkg, "hello");
                    try { ThemeStore.Import(pkg); return false; } catch { return true; }
                });
                Check("Temas: salvar, renomear e excluir", () =>
                {
                    var t = BuiltInThemes.Get("OLED"); t.Name = "Meu OLED";
                    ThemeStore.Save(t);
                    var e = ThemeStore.All().First(x => x.Name == "Meu OLED");
                    ThemeStore.Rename(e, "OLED Renomeado");
                    var r = ThemeStore.All().FirstOrDefault(x => x.Name == "OLED Renomeado");
                    if (r == null || ThemeStore.All().Any(x => x.Name == "Meu OLED")) return false;
                    ThemeStore.Delete(r);
                    return !ThemeStore.All().Any(x => x.Name == "OLED Renomeado");
                });
                Check("Backup completo e restauração", () =>
                {
                    var c = Sanitizer.Fix(VtzConfig.Defaults()); c.Theme.Profile.Name = "Backup A"; ConfigStore.Save(c);
                    string b = BackupManager.Create();
                    c.Theme.Profile.Name = "Depois"; ConfigStore.Save(c);
                    var r = BackupManager.Restore(b);
                    return r.Theme.Profile.Name == "Backup A";
                });

                Check("Pesquisa: normalização de acentos", () => Search.Norm("Configurações") == "configuracoes");
                Check("Pesquisa: prefixo vale mais que trecho", () => Search.Score("Excel", "ex") > Search.Score("Index", "ex"));
                Check("Pesquisa: início de palavra (\"edge\" em Microsoft Edge)", () => Search.Score("Microsoft Edge", "edge") == 80);
                Check("Pesquisa: iniciais (\"vsc\" = Visual Studio Code)", () => Search.Score("Visual Studio Code", "vsc") == 45);
                Check("Pesquisa: sem correspondência = 0", () => Search.Score("Calculadora", "xyz") == 0);
                Check("Contraste WCAG: branco sobre preto = 21:1", () => Math.Abs(Col.Contrast(Colors.White, Colors.Black) - 21) < 0.1);

                Check("Fixar arquivo/atalho: vira item fixado com nome e pode abrir como admin", () =>
                {
                    string f = Path.Combine(tmp, "Meu Script.bat");
                    File.WriteAllText(f, "@echo off");
                    string id = AppCatalog.IdForPath(f);
                    var a = AppCatalog.Find(id);
                    return id != null && AppCatalog.IsFile(id) && a != null && a.Name == "Meu Script" && Launcher.CanRunAsAdmin(a)
                        && AppCatalog.IdForPath(Path.Combine(tmp, "nao-existe.exe")) == null;
                });
                Check("Fila do \"Fixar no VTZ Start\": entrega cada caminho uma vez e se apaga", () =>
                {
                    PinQueue.Add(@"C:\a.lnk"); PinQueue.Add(@"C:\b.exe"); PinQueue.Add(@"C:\a.lnk");
                    var got = PinQueue.Take();
                    return got.Count == 2 && !File.Exists(PinQueue.File_) && PinQueue.Take().Count == 0;
                });
                Check("Menu é construído com cada tema padrão (sem exceções)", () =>
                {
                    foreach (var n in BuiltInThemes.Names)
                    {
                        var c = Sanitizer.Fix(VtzConfig.Defaults()); c.Theme = BuiltInThemes.Get(n);
                        var v = new MenuView(new MenuContext { Cfg = c, Edit = true });
                        v.Measure(new System.Windows.Size(3000, 3000)); v.Arrange(new System.Windows.Rect(v.DesiredSize));
                    }
                    return true;
                });
                Check("Menu real (fora do Studio) é construído com cada tema, logo clicável e fixados de arquivo", () =>
                {
                    string f = Path.Combine(tmp, "Fixado.bat");
                    File.WriteAllText(f, "@echo off");
                    foreach (var n in BuiltInThemes.Names)
                    {
                        var c = Sanitizer.Fix(VtzConfig.Defaults()); c.Theme = BuiltInThemes.Get(n);
                        c.User.Pinned = new List<string> { AppCatalog.IdForPath(f) }; c.User.PinnedInitialized = true;
                        var v = new MenuView(new MenuContext { Cfg = c, Edit = false, SaveUser = delegate { }, Rebuild = delegate { }, Modal = a => a() });
                        v.Measure(new System.Windows.Size(3000, 3000)); v.Arrange(new System.Windows.Rect(v.DesiredSize));
                    }
                    return true;
                });
                Check("Menu com configuração extrema (tamanhos mínimos/máximos) é construído", () =>
                {
                    var c = Sanitizer.Fix(VtzConfig.Defaults());
                    c.Theme.Frame.Width = 320; c.Theme.Frame.Height = 300; c.Theme.Apps.Columns = 14; c.Theme.Apps.IconSize = 128; c.Theme.Profile.NameSize = 120;
                    c.Theme.Profile.NameSpacing = 40; c.Theme.Profile.NameOutline = 8; c.Theme.Elements.Add(new DecorElement { Type = "image", Path = "C:\\nao\\existe.gif" });
                    c = Sanitizer.Fix(c);
                    var v = new MenuView(new MenuContext { Cfg = c, Edit = true });
                    v.Measure(new System.Windows.Size(3000, 3000));
                    return true;
                });
            }
            catch (Exception ex) { fail++; lines.Add("[FALHA] erro geral: " + ex); }
            finally
            {
                Paths.Data = realData;
                try { Directory.Delete(tmp, true); } catch { }
            }
            sw.Stop();
            var sb = new StringBuilder();
            sb.AppendLine("VTZ Start " + App.Version + " — autoteste " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Windows " + Environment.OSVersion.Version + " · CLR " + Environment.Version);
            sb.AppendLine(pass + " aprovados, " + fail + " com falha, em " + sw.ElapsedMilliseconds + " ms");
            sb.AppendLine();
            foreach (var l in lines) sb.AppendLine(l);
            string report = Path.Combine(realLogs, "autoteste-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
            try { File.WriteAllText(report, sb.ToString(), Encoding.UTF8); if (Environment.GetEnvironmentVariable("CI") != "true") Process.Start(new ProcessStartInfo(report) { UseShellExecute = true }); } catch { }
            Console.WriteLine(sb.ToString());
            return fail == 0 ? 0 : 1;
        }
    }
}
