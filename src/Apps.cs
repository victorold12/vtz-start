// VTZ Start - installed apps (Win32 + Microsoft Store via shell:AppsFolder), icons, launching, power and search.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VTZStart
{
    public class AppEntry
    {
        public string Id = "";    // shell:AppsFolder parsing name (AUMID for Store apps, path-like for desktop apps)
        public string Name = "";
        public string Path = "";  // resolved .exe/.lnk path for desktop apps, empty for Store apps
        public bool IsStore;
    }

    internal static class AppCatalog
    {
        static List<AppEntry> apps = new List<AppEntry>();
        static readonly object gate = new object();
        static DateTime lastScan = DateTime.MinValue;
        static int scanning;
        static List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        public static event Action Changed;

        static string CacheFile { get { return System.IO.Path.Combine(Paths.Cache, "apps.json"); } }

        public static List<AppEntry> Apps { get { lock (gate) return apps; } }

        // Pinned files, shortcuts and folders that are not in the app list ("Fixar no VTZ Start" / drag and drop)
        public const string FilePrefix = "file:";
        static readonly Dictionary<string, AppEntry> fileEntries = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);

        public static bool IsFile(string id) { return id != null && id.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase); }

        /// <summary>The pin id for a path: the matching app when it is a known app/shortcut, otherwise a file pin.</summary>
        public static string IdForPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string full;
            try { full = System.IO.Path.GetFullPath(path.Trim().Trim('"')); } catch { return null; }
            if (!File.Exists(full) && !Directory.Exists(full)) return null;
            foreach (var a in Apps)
                if (!string.IsNullOrEmpty(a.Path) && string.Equals(a.Path, full, StringComparison.OrdinalIgnoreCase)) return a.Id;
            return FilePrefix + full;
        }

        static AppEntry FileEntry(string id)
        {
            lock (fileEntries)
            {
                AppEntry e;
                if (fileEntries.TryGetValue(id, out e)) return e;
                string path = id.Substring(FilePrefix.Length);
                string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
                string name;
                if (Directory.Exists(path)) name = System.IO.Path.GetFileName(path.TrimEnd('\\')); 
                else if (ext == ".lnk" || ext == ".exe" || ext == ".url" || ext == ".appref-ms" || ext == ".bat" || ext == ".cmd") name = System.IO.Path.GetFileNameWithoutExtension(path);
                else name = System.IO.Path.GetFileName(path);
                if (string.IsNullOrEmpty(name)) name = path;
                if (ext == ".exe")
                {
                    try { var vi = FileVersionInfo.GetVersionInfo(path); if (!string.IsNullOrWhiteSpace(vi.FileDescription)) name = vi.FileDescription.Trim(); } catch { }
                }
                e = new AppEntry { Id = id, Name = name, Path = path, IsStore = false };
                fileEntries[id] = e;
                return e;
            }
        }

        public static AppEntry Find(string id)
        {
            if (id == null) return null;
            if (IsFile(id)) return FileEntry(id);
            var list = Apps;
            for (int i = 0; i < list.Count; i++) if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase)) return list[i];
            return null;
        }

        public static void Init()
        {
            try
            {
                if (File.Exists(CacheFile))
                {
                    var cached = Json.Read<List<AppEntry>>(File.ReadAllText(CacheFile, Encoding.UTF8));
                    if (cached != null) lock (gate) apps = cached;
                }
            }
            catch (Exception ex) { Log.Error("Cache de apps inválido", ex); }
            RefreshAsync();
            foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), Environment.GetFolderPath(Environment.SpecialFolder.StartMenu) })
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    var w = new FileSystemWatcher(dir) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                    w.Created += delegate { Debounced(); }; w.Deleted += delegate { Debounced(); }; w.Renamed += delegate { Debounced(); };
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch (Exception ex) { Log.Error("Watcher do menu Iniciar", ex); }
            }
        }

        static Timer debounce;
        static void Debounced()
        {
            if (debounce != null) debounce.Dispose();
            debounce = new Timer(delegate { RefreshAsync(); }, null, 3000, Timeout.Infinite);
        }

        /// <summary>Re-scans if the list is older than maxAgeMinutes (Store installs do not touch the Start Menu folders).</summary>
        public static void RefreshIfStale(double maxAgeMinutes)
        {
            if ((DateTime.Now - lastScan).TotalMinutes > maxAgeMinutes) RefreshAsync();
        }

        public static void RefreshAsync()
        {
            if (Interlocked.Exchange(ref scanning, 1) == 1) return;
            var t = new Thread(delegate()
            {
                try
                {
                    var list = Scan();
                    if (list.Count > 0)
                    {
                        lock (gate) apps = list;
                        lastScan = DateTime.Now;
                        try { ConfigStore.WriteAtomic(CacheFile, Json.Write(list)); } catch { }
                        var h = Changed; if (h != null) h();
                    }
                }
                catch (Exception ex) { Log.Error("Falha ao listar aplicativos", ex); }
                finally { scanning = 0; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        static List<AppEntry> Scan()
        {
            var sw = Stopwatch.StartNew();
            var result = new List<AppEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Type shellType = Type.GetTypeFromProgID("Shell.Application");
            dynamic shell = Activator.CreateInstance(shellType);
            try
            {
                dynamic folder = shell.NameSpace("shell:AppsFolder");
                foreach (dynamic item in folder.Items())
                {
                    try
                    {
                        string name = item.Name, id = item.Path;
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id)) continue;
                        if (!seen.Add(id)) continue;
                        if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                        string lower = name.ToLowerInvariant();
                        if (lower.StartsWith("uninstall") || lower.StartsWith("desinstalar")) continue;
                        var e = new AppEntry { Id = id, Name = name };
                        e.Path = ResolvePath(id) ?? "";
                        e.IsStore = e.Path.Length == 0 && id.Contains("!");
                        result.Add(e);
                    }
                    catch { }
                }
            }
            finally { try { Marshal.FinalReleaseComObject(shell); } catch { } }
            result.Sort(delegate(AppEntry a, AppEntry b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            Log.Info("Apps indexados: " + result.Count + " em " + sw.ElapsedMilliseconds + " ms");
            return result;
        }

        /// <summary>Turns "{KNOWNFOLDERID}\sub\app.exe" into a real path. Returns null for Store apps.</summary>
        public static string ResolvePath(string id)
        {
            try
            {
                if (id.Length > 38 && id[0] == '{' && id[37] == '}')
                {
                    string root = Native.KnownFolder(new Guid(id.Substring(1, 36)));
                    if (root == null) return null;
                    string p = System.IO.Path.Combine(root, id.Substring(38).TrimStart('\\'));
                    return File.Exists(p) ? p : null;
                }
                if (id.Length > 2 && id[1] == ':' && File.Exists(id)) return id;
            }
            catch { }
            return null;
        }
    }

    /// <summary>Icon cache: memory -> disk png -> shell extraction on a dedicated STA worker. Never blocks the UI thread.</summary>
    internal static class IconService
    {
        static readonly Dictionary<string, ImageSource> mem = new Dictionary<string, ImageSource>();
        static readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();
        static Thread worker;
        static Dispatcher ui;
        static readonly Dictionary<string, List<Action<ImageSource>>> pending = new Dictionary<string, List<Action<ImageSource>>>();

        public static void Init(Dispatcher dispatcher)
        {
            ui = dispatcher;
            worker = new Thread(delegate() { foreach (var a in queue.GetConsumingEnumerable()) { try { a(); } catch (Exception ex) { Log.Error("Ícone", ex); } } });
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Priority = ThreadPriority.BelowNormal;
            worker.Start();
        }

        public static int CachedCount { get { lock (mem) return mem.Count; } }

        public static void ClearMemory() { lock (mem) mem.Clear(); }

        /// <summary>parsing: shell parsing name (an AppsFolder id is prefixed automatically). overridePath: user icon.</summary>
        public static void Request(string parsing, bool isAppId, int px, string overridePath, Action<ImageSource> apply)
        {
            string key = (overridePath ?? "") + "|" + parsing + "|" + px;
            lock (mem)
            {
                ImageSource hit;
                if (mem.TryGetValue(key, out hit)) { apply(hit); return; }
                List<Action<ImageSource>> waiters;
                if (pending.TryGetValue(key, out waiters)) { waiters.Add(apply); return; }
                pending[key] = new List<Action<ImageSource>> { apply };
            }
            queue.Add(delegate()
            {
                ImageSource img = null;
                if (!string.IsNullOrEmpty(overridePath)) img = ImageLoader.LoadStatic(Paths.Resolve(overridePath), px * 2, null);
                if (img == null)
                {
                    string cacheFile = System.IO.Path.Combine(Paths.IconCache, Hash(parsing) + "_" + px + ".png");
                    if (File.Exists(cacheFile)) img = ImageLoader.LoadStatic(cacheFile, 0, null);
                    if (img == null)
                    {
                        var bmp = Extract(isAppId ? "shell:AppsFolder\\" + parsing : parsing, px);
                        if (bmp != null)
                        {
                            img = bmp;
                            try
                            {
                                var enc = new PngBitmapEncoder();
                                enc.Frames.Add(BitmapFrame.Create(bmp));
                                using (var fs = File.Create(cacheFile)) enc.Save(fs);
                            }
                            catch { }
                        }
                    }
                }
                List<Action<ImageSource>> list;
                lock (mem)
                {
                    if (img != null) mem[key] = img;
                    if (!pending.TryGetValue(key, out list)) list = new List<Action<ImageSource>>();
                    pending.Remove(key);
                }
                if (img != null && ui != null)
                    ui.BeginInvoke(new Action(delegate { foreach (var a in list) { try { a(img); } catch { } } }), DispatcherPriority.Background);
            });
        }

        public static void InvalidateDisk(string parsing)
        {
            try { foreach (var f in Directory.GetFiles(Paths.IconCache, Hash(parsing) + "_*.png")) File.Delete(f); } catch { }
            lock (mem) { foreach (var k in mem.Keys.Where(k => k.Contains("|" + parsing + "|")).ToList()) mem.Remove(k); }
        }

        static string Hash(string s)
        {
            using (var md5 = MD5.Create())
            {
                var h = md5.ComputeHash(Encoding.UTF8.GetBytes(s.ToLowerInvariant()));
                var sb = new StringBuilder();
                for (int i = 0; i < 10; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static BitmapSource Extract(string parsingName, int px)
        {
            Guid iid = typeof(Native.IShellItemImageFactory).GUID;
            Native.IShellItemImageFactory f;
            if (Native.SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out f) != 0 || f == null) return null;
            IntPtr hbm = IntPtr.Zero;
            try
            {
                // SIIGBF_ICONONLY(4) | SIIGBF_BIGGERSIZEOK(1)
                if (f.GetImage(new Native.SIZE(px, px), 0x4 | 0x1, out hbm) != 0 || hbm == IntPtr.Zero) return null;
                return FromHBitmap(hbm);
            }
            finally
            {
                if (hbm != IntPtr.Zero) Native.DeleteObject(hbm);
                Marshal.ReleaseComObject(f);
            }
        }

        // CreateBitmapSourceFromHBitmap drops the alpha channel; copy the 32-bit pixels ourselves (top-down).
        static BitmapSource FromHBitmap(IntPtr hbm)
        {
            var bm = new Native.BITMAP();
            if (Native.GetObject(hbm, Marshal.SizeOf(typeof(Native.BITMAP)), ref bm) == 0) return null;
            int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
            if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return null;
            var bmi = new Native.BITMAPINFOHEADER();
            bmi.biSize = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bmi.biWidth = w; bmi.biHeight = -h; bmi.biPlanes = 1; bmi.biBitCount = 32; bmi.biCompression = 0;
            var bits = new byte[w * h * 4];
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            try { if (Native.GetDIBits(dc, hbm, 0, (uint)h, bits, ref bmi, 0) == 0) return null; }
            finally { Native.ReleaseDC(IntPtr.Zero, dc); }
            bool anyAlpha = false;
            for (int i = 3; i < bits.Length; i += 4) if (bits[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < bits.Length; i += 4) bits[i] = 255;
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, bits, w * 4);
            src.Freeze();
            return src;
        }
    }

    internal static class Launcher
    {
        public static event Action<string> Launched; // app id, for "recent" tracking

        public static bool LaunchApp(AppEntry e)
        {
            if (e == null) return false;
            if (AppCatalog.IsFile(e.Id))
            {
                bool ok = Open(e.Path);
                if (ok) { var hf = Launched; if (hf != null) hf(e.Id); }
                return ok;
            }
            try
            {
                if (Elevation.IsElevated) { if (!Elevation.OpenAsUser("shell:AppsFolder\\" + e.Id)) throw new InvalidOperationException("explorer"); }
                else Process.Start(new ProcessStartInfo("shell:AppsFolder\\" + e.Id) { UseShellExecute = true });
                var h = Launched; if (h != null) h(e.Id);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao abrir " + e.Name, ex);
                if (!string.IsNullOrEmpty(e.Path)) return Open(e.Path);
                return false;
            }
        }

        public static bool CanRunAsAdmin(AppEntry e)
        {
            if (e == null || e.IsStore) return false;
            if (!AppCatalog.IsFile(e.Id)) return true;
            string ext = System.IO.Path.GetExtension(e.Path ?? "").ToLowerInvariant();
            return ext == ".exe" || ext == ".lnk" || ext == ".bat" || ext == ".cmd" || ext == ".msc";
        }

        /// <summary>System tools for the logo menu (like Win+X). admin = UAC prompt.</summary>
        public static void RunTool(string file, string args, bool admin)
        {
            try
            {
                string f = Environment.ExpandEnvironmentVariables(file);
                if (admin)
                {
                    Process.Start(new ProcessStartInfo(f, args ?? "") { UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
                    return;
                }
                if (string.IsNullOrEmpty(args)) { Open(f); return; }
                Process.Start(new ProcessStartInfo(f, args) { UseShellExecute = true, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
            }
            catch (Win32Exception) { } // UAC cancelled
            catch (Exception ex) { Log.Error("Ferramenta: " + file, ex); }
        }

        public static void ToggleDesktop()
        {
            try
            {
                var t = Type.GetTypeFromProgID("Shell.Application");
                var o = Activator.CreateInstance(t);
                t.InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, o, null);
                System.Runtime.InteropServices.Marshal.ReleaseComObject(o);
            }
            catch (Exception ex) { Log.Error("Área de trabalho", ex); }
        }

        public static void RunAsAdmin(AppEntry e)
        {
            if (!CanRunAsAdmin(e)) return;
            try
            {
                // UAC prompt through the native "runas" verb; works on the AppsFolder item like Explorer does.
                var psi = new ProcessStartInfo(string.IsNullOrEmpty(e.Path) ? "shell:AppsFolder\\" + e.Id : e.Path) { UseShellExecute = true, Verb = "runas" };
                if (!string.IsNullOrEmpty(e.Path)) { try { psi.WorkingDirectory = System.IO.Path.GetDirectoryName(e.Path); } catch { } }
                Process.Start(psi);
                var h = Launched; if (h != null) h(e.Id);
            }
            catch (Win32Exception) { } // UAC cancelled
            catch (Exception ex) { Log.Error("Executar como admin", ex); }
        }

        public static void OpenLocation(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch (Exception ex) { Log.Error("Abrir local", ex); }
        }

        /// <summary>Files, folders, URLs, ms-settings: and search-ms: targets, through the shell.</summary>
        public static bool Open(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;
            try
            {
                string t = Environment.ExpandEnvironmentVariables(target.Trim());
                if (Elevation.IsElevated) return Elevation.OpenAsUser(t);
                Process.Start(new ProcessStartInfo(t) { UseShellExecute = true });
                return true;
            }
            catch (Exception ex) { Log.Error("Abrir " + target, ex); return false; }
        }

        public static void Power(string action)
        {
            try
            {
                switch (action)
                {
                    case "shutdown": Process.Start(new ProcessStartInfo("shutdown.exe", "/s /hybrid /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
                    case "restart": Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
                    case "sleep": Native.SetSuspendState(false, false, false); break;
                    case "lock": Native.LockWorkStation(); break;
                    case "logoff": Native.ExitWindowsEx(0, 0); break;
                    case "settings": Open("ms-settings:"); break;
                }
            }
            catch (Exception ex) { Log.Error("Energia: " + action, ex); }
        }

        public static string PowerLabel(string a)
        {
            switch (a)
            {
                case "shutdown": return "Desligar";
                case "restart": return "Reiniciar";
                case "sleep": return "Suspender";
                case "lock": return "Bloquear";
                case "logoff": return "Sair";
                case "settings": return "Configurações";
            }
            return a;
        }

        public static string PowerGlyph(string a)
        {
            switch (a)
            {
                case "shutdown": return "\uE7E8";
                case "restart": return "\uE72C";
                case "sleep": return "\uE708";
                case "lock": return "\uE72E";
                case "logoff": return "\uF3B1";
                case "settings": return "\uE713";
            }
            return "\uE7E8";
        }
    }

    public class SearchResult
    {
        public string Kind; // app, setting, folder, file, favorite, action
        public string Title, Subtitle, Target, Glyph;
        public AppEntry App;
        public double Score;
    }

    internal static class Search
    {
        static readonly string[,] Settings = {
            { "Configurações", "ms-settings:" }, { "Wi-Fi", "ms-settings:network-wifi" }, { "Rede e Internet", "ms-settings:network-status" },
            { "Bluetooth e dispositivos", "ms-settings:bluetooth" }, { "Tela / Vídeo / Resolução", "ms-settings:display" }, { "Som", "ms-settings:sound" },
            { "Notificações", "ms-settings:notifications" }, { "Energia e suspensão", "ms-settings:powersleep" }, { "Armazenamento", "ms-settings:storagesense" },
            { "Aplicativos instalados", "ms-settings:appsfeatures" }, { "Aplicativos padrão", "ms-settings:defaultapps" }, { "Inicialização de aplicativos", "ms-settings:startupapps" },
            { "Personalização", "ms-settings:personalization" }, { "Plano de fundo", "ms-settings:personalization-background" }, { "Cores", "ms-settings:colors" },
            { "Barra de tarefas", "ms-settings:taskbar" }, { "Contas", "ms-settings:yourinfo" }, { "Data e hora", "ms-settings:dateandtime" },
            { "Idioma", "ms-settings:regionlanguage" }, { "Windows Update", "ms-settings:windowsupdate" }, { "Privacidade", "ms-settings:privacy" },
            { "Mouse", "ms-settings:mousetouchpad" }, { "Teclado", "ms-settings:typing" }, { "Modo de jogo", "ms-settings:gaming-gamemode" },
            { "Gráficos (GPU por app)", "ms-settings:display-advancedgraphics" }, { "Segurança do Windows", "windowsdefender:" },
            { "Painel de Controle", "control.exe" }, { "Gerenciador de Tarefas", "taskmgr.exe" }, { "Sobre o PC", "ms-settings:about" },
        };

        static List<string> recentFiles; static DateTime recentAt;

        public static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (char c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>Ranks a candidate: prefix 100, word start 80, substring 55, initials 45, subsequence 20. 0 = no match.</summary>
        public static double Score(string candidate, string q)
        {
            string c = Norm(candidate);
            if (q.Length == 0 || c.Length == 0) return 0;
            if (c == q) return 120;
            if (c.StartsWith(q)) return 100;
            if (c.Contains(" " + q) || c.Contains("-" + q) || c.Contains("(" + q)) return 80;
            if (c.Contains(q)) return 55;
            var initials = new StringBuilder();
            foreach (var w in c.Split(new[] { ' ', '-', '_', '.' }, StringSplitOptions.RemoveEmptyEntries)) initials.Append(w[0]);
            if (q.Length >= 2 && initials.ToString().StartsWith(q)) return 45;
            int qi = 0;
            for (int i = 0; i < c.Length && qi < q.Length; i++) if (c[i] == q[qi]) qi++;
            return qi == q.Length && q.Length >= 3 ? 20 : 0;
        }

        public static List<SearchResult> Run(string query, VtzConfig cfg, int max)
        {
            var res = new List<SearchResult>();
            string q = Norm(query.Trim());
            if (q.Length == 0) return res;
            var hidden = new HashSet<string>(cfg.User.Hidden, StringComparer.OrdinalIgnoreCase);
            foreach (var a in AppCatalog.Apps)
            {
                if (hidden.Contains(a.Id)) continue;
                double s = Score(a.Name, q);
                if (s <= 0) continue;
                int uses; if (cfg.User.Uses.TryGetValue(a.Id, out uses)) s += Math.Min(25, uses * 2);
                res.Add(new SearchResult { Kind = "app", Title = a.Name, Subtitle = a.IsStore ? "Aplicativo da Microsoft Store" : "Aplicativo", App = a, Target = a.Id, Score = s + 10 });
            }
            for (int i = 0; i < Settings.GetLength(0); i++)
            {
                double s = Score(Settings[i, 0], q);
                if (s > 0) res.Add(new SearchResult { Kind = "setting", Title = Settings[i, 0], Subtitle = "Configuração do Windows", Target = Settings[i, 1], Glyph = "\uE713", Score = s - 5 });
            }
            foreach (var f in Libraries())
            {
                double s = Score(f.Name, q);
                if (s > 0) res.Add(new SearchResult { Kind = "folder", Title = f.Name, Subtitle = f.Target, Target = f.Target, Glyph = f.Glyph, Score = s });
            }
            foreach (var f in cfg.User.Favorites)
            {
                double s = Score(f.Name, q);
                if (s > 0) res.Add(new SearchResult { Kind = "favorite", Title = f.Name, Subtitle = f.Target, Target = f.Target, Glyph = f.Glyph, Score = s });
            }
            if (q.Length >= 2)
                foreach (var lnk in RecentFiles())
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(lnk);
                    double s = Score(name, q);
                    if (s > 0) res.Add(new SearchResult { Kind = "file", Title = name, Subtitle = "Arquivo recente", Target = lnk, Glyph = "\uE8A5", Score = s - 15 });
                }
            res = res.OrderByDescending(r => r.Score).ThenBy(r => r.Title).Take(max).ToList();

            string raw = query.Trim();
            if (LooksLikeTarget(raw))
                res.Insert(0, new SearchResult { Kind = "action", Title = "Abrir " + raw, Subtitle = "Caminho, URL ou comando", Target = raw, Glyph = "\uE8A7", Score = 999 });
            res.Add(new SearchResult { Kind = "action", Title = "Pesquisar \"" + raw + "\" nos arquivos", Subtitle = "Pesquisa do Windows Explorer (arquivos e pastas)",
                Target = "search-ms:query=" + Uri.EscapeDataString(raw) + "&crumb=location:" + Uri.EscapeDataString(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                Glyph = "\uE721", Score = -1 });
            return res;
        }

        static bool LooksLikeTarget(string s)
        {
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) || s.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.Length >= 3 && s[1] == ':' && (s[2] == '\\' || s[2] == '/')) return true;
            if (s.StartsWith("\\\\") || s.StartsWith("%")) return true;
            return false;
        }

        static List<string> RecentFiles()
        {
            if (recentFiles != null && (DateTime.Now - recentAt).TotalSeconds < 60) return recentFiles;
            try
            {
                string dir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
                recentFiles = new DirectoryInfo(dir).GetFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(400).Select(f => f.FullName).ToList();
            }
            catch { recentFiles = new List<string>(); }
            recentAt = DateTime.Now;
            return recentFiles;
        }

        public static List<Shortcut> Libraries()
        {
            var l = new List<Shortcut>();
            Action<string, string, string> add = delegate(string n, string p, string g) { if (!string.IsNullOrEmpty(p)) l.Add(new Shortcut { Name = n, Target = p, Glyph = g }); };
            add("Documentos", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5");
            add("Downloads", Native.KnownFolder(Native.FOLDER_Downloads), "\uE896");
            add("Imagens", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uEB9F");
            add("Músicas", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "\uEC4F");
            add("Vídeos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "\uE714");
            return l;
        }

        /// <summary>First-run pins: the apps from the mockup that actually exist on this PC.</summary>
        public static List<string> DefaultPins()
        {
            string[][] wanted = {
                new[] { "microsoft edge" }, new[] { "microsoft store" }, new[] { "outlook" }, new[] { "word" }, new[] { "excel" }, new[] { "powerpoint" },
                new[] { "onenote" }, new[] { "explorador de arquivos", "file explorer" }, new[] { "configuracoes", "settings" }, new[] { "fotos", "photos" },
                new[] { "media player", "windows media player", "filmes e tv", "movies & tv" }, new[] { "terminal", "windows powershell", "prompt de comando", "command prompt" },
                new[] { "bloco de notas", "notepad" }, new[] { "calculadora", "calculator" }, new[] { "spotify" }, new[] { "visual studio code" },
            };
            var apps = AppCatalog.Apps; var pins = new List<string>();
            foreach (var group in wanted)
            {
                AppEntry hit = null;
                foreach (var w in group)
                {
                    hit = apps.FirstOrDefault(a => Norm(a.Name) == w) ?? apps.FirstOrDefault(a => Norm(a.Name).StartsWith(w));
                    if (hit != null) break;
                }
                if (hit != null && !pins.Contains(hit.Id)) pins.Add(hit.Id);
                if (pins.Count >= 12) break;
            }
            return pins;
        }
    }
}
