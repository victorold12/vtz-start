// VTZ Start - entry point, single instance, tray icon, safe mode, autostart and the controller that ties it together.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("VTZ Start")]
[assembly: AssemblyProduct("VTZ Start")]
[assembly: AssemblyCompany("VTZ")]
[assembly: AssemblyDescription("Menu Iniciar personalizável para Windows 10")]
[assembly: AssemblyVersion("1.0.5.0")]
[assembly: AssemblyFileVersion("1.0.5.0")]

namespace VTZStart
{
    internal static class App
    {
        public const string Version = "1.0.5";

        [STAThread]
        static int Main(string[] args)
        {
            Paths.Init();
            bool safe = args.Contains("--safe"), studio = args.Contains("--studio");
            if (args.Contains("--selftest")) return SelfTest.Run();
            if (args.Contains("--restore-taskbar")) { TaskbarHider.Restore(); return 0; }
            if (args.Length >= 2 && args[0] == "--guard") { int gp; return int.TryParse(args[1], out gp) ? Guard.Run(gp) : 0; }
            bool silent = args.Contains("--autostart") || args.Contains("--restarted");
            // "Fixar no VTZ Start" (Explorer right-click): queue the path; the running instance picks it up.
            int pinAt = Array.IndexOf(args, "--pin");
            if (pinAt >= 0)
            {
                if (pinAt + 1 < args.Length) PinQueue.Add(args[pinAt + 1]);
                silent = true;
            }

            bool created;
            Mutex single;
            // an instance running as administrator owns the mutex: a normal process cannot even open it
            try { single = new Mutex(true, "Local\\VTZStart.Singleton", out created); }
            catch (UnauthorizedAccessException) { single = null; created = false; }
            using (var mutex = single)
            {
                if (!created)
                {
                    // Already running: forward the request to the running instance and leave
                    // (a second autostart entry or a guard restart must not pop the menu open).
                    if (silent) return 0;
                    string sig = args.Contains("--exit") ? "Exit" : studio ? "Studio" : "Toggle";
                    try { EventWaitHandle.OpenExisting("Local\\VTZStart." + sig).Set(); } catch { }
                    return 0;
                }
                if (args.Contains("--exit")) return 0;

                // Crash-loop guard: only REAL crashes count (unhandled errors, or a crash seen by the guard).
                // Being closed by the installer, Task Manager or a Windows shutdown is not a crash.
                try { File.Delete(Path.Combine(Paths.Data, "running.flag")); } catch { } // old 1.0.0 mechanism
                int crashes = CrashLog.Recent(10);
                if (crashes >= 2 && !args.Contains("--normal")) { safe = true; Log.Info("Modo seguro automático após " + crashes + " travamentos em 10 minutos"); }

                var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                int errors = 0;
                application.DispatcherUnhandledException += (s, e) =>
                {
                    Log.Error("Erro não tratado na interface", e.Exception);
                    e.Handled = ++errors < 50; // keep running; a flood of errors ends the process (hooks die with it)
                    if (!e.Handled) CrashLog.Record();
                };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => { Log.Error("Erro fatal", e.ExceptionObject as Exception); CrashLog.Record(); };
                Log.Info("VTZ Start " + Version + " iniciado. Windows " + Environment.OSVersion.Version + (safe ? " [modo seguro]" : "") + (Paths.Portable ? " [portátil]" : ""));
                var c = new Controller(application, safe);
                application.Startup += delegate { c.Start(studio); };
                application.Run();
                Log.Info("Encerrado normalmente.");
            }
            return 0;
        }
    }

    /// <summary>Paths waiting to be pinned (Data\pin-queue.txt), written by "--pin" and read by the running instance.</summary>
    internal static class PinQueue
    {
        public static string File_ { get { return Path.Combine(Paths.Data, "pin-queue.txt"); } }

        public static void Add(string path)
        {
            for (int i = 0; i < 20; i++)
            {
                try { File.AppendAllText(File_, path + "\r\n", System.Text.Encoding.UTF8); return; }
                catch (IOException) { Thread.Sleep(50); }
                catch { return; }
            }
        }

        public static List<string> Take()
        {
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    if (!File.Exists(File_)) return new List<string>();
                    var lines = File.ReadAllLines(File_, System.Text.Encoding.UTF8).Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    File.Delete(File_);
                    return lines;
                }
                catch (IOException) { Thread.Sleep(50); }
                catch { break; }
            }
            return new List<string>();
        }
    }

    /// <summary>Timestamps of real crashes (Data\crashes.txt). Cleared after a few stable minutes.</summary>
    internal static class CrashLog
    {
        static string File_ { get { return Path.Combine(Paths.Data, "crashes.txt"); } }

        public static void Record()
        {
            try { File.AppendAllText(File_, DateTime.Now.Ticks + "\r\n"); } catch { }
        }

        public static int Recent(double minutes)
        {
            try
            {
                if (!File.Exists(File_)) return 0;
                long min = DateTime.Now.AddMinutes(-minutes).Ticks; long t;
                return File.ReadAllLines(File_).Count(l => long.TryParse(l.Trim(), out t) && t >= min);
            }
            catch { return 0; }
        }

        public static void Clear() { try { File.Delete(File_); } catch { } }
    }

    internal class Controller
    {
        public VtzConfig Cfg;
        public readonly bool Safe;
        public bool Exiting;
        public readonly MediaCtl Media = new MediaCtl();
        readonly Application application;
        MenuWindow menu;
        StudioWindow studio;
        InputHooks hooks;
        WF.NotifyIcon tray;
        WF.ToolStripMenuItem pauseItem;
        DispatcherTimer saveTimer;
        Dispatcher ui;

        public Controller(Application a, bool safe) { application = a; Safe = safe; }

        public void Start(bool openStudio)
        {
            ui = Dispatcher.CurrentDispatcher;
            Cfg = ConfigStore.Load();
            // Safe mode only turns animations and effects off at runtime (MenuContext.Performance).
            // The user's configuration is never replaced, so everything edited in safe mode is saved too.
            FontManager.Reload();
            IconService.Init(ui);
            AppCatalog.Changed += () => ui.BeginInvoke(new Action(OnAppsChanged));
            AppCatalog.Init();
            Launcher.Launched += id => ui.BeginInvoke(new Action(delegate { TrackLaunch(id); }));

            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            saveTimer.Tick += delegate { saveTimer.Stop(); SaveNow(); };

            menu = new MenuWindow(this);
            menu.Rebuild();
            menu.WarmUp();

            hooks = new InputHooks();
            hooks.OnToggle = () => ui.BeginInvoke(new Action(delegate { menu.Toggle(); }));
            hooks.OnEmergency = () => ui.BeginInvoke(new Action(delegate { Log.Info("Atalho de emergência acionado"); Exit(); }));
            ApplyHookSettings();
            hooks.Start();
            if (Cfg.General.Guard) Guard.Launch();
            TaskbarHider.Apply(Cfg.General.HideTaskbar);

            SystemEvents.PowerModeChanged += (s, e) =>
            {
                if (e.Mode == PowerModes.Resume)
                    ui.BeginInvoke(new Action(delegate { AudioVolume.Reset(); hooks.Start(); }));
            };
            SystemEvents.SessionEnding += delegate { ui.BeginInvoke(new Action(Exit)); };
            // Shutdown / restart / log off: write everything to disk right now (the process may be killed next).
            application.SessionEnding += delegate { FlushAll(); Guard.RequestStop(); };
            application.Exit += delegate { try { if (TaskbarHider.Active) TaskbarHider.Restore(); } catch { } };

            // Installed by the .msi: the installer already created the autostart entry, so keep it on.
            if (!Cfg.General.FirstRunDone && Elevation.RunKeyExists()) Cfg.General.Autostart = true;
            BuildTray();
            ListenForSignals();
            ApplyAutostart();
            ApplyShellMenu();
            WatchPinQueue();

            if (ConfigStore.RecoveredFromCorruption) Notify("Configuração recuperada", "O arquivo de configuração estava danificado e foi restaurado a partir do backup.");
            if (Safe) Notify("VTZ Start em modo seguro", "Aberto em modo seguro após travamentos: GIFs e efeitos pausados (suas configurações continuam salvas). Bandeja → \"Reiniciar em modo normal\" para voltar.");
            else if (!Cfg.General.FirstRunDone)
            {
                Cfg.General.FirstRunDone = true; SaveSoon();
                Notify("VTZ Start ativo", "A tecla Windows agora abre o VTZ Start. O menu nativo continua disponível pela bandeja. Emergência: Ctrl+Alt+Shift+F12.");
            }
            if (openStudio) OpenStudio("Geral");

            // Running fine for 3 minutes: forget older crashes so a single bad day never sticks in safe mode.
            if (!Safe)
            {
                var stable = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
                stable.Tick += delegate { stable.Stop(); CrashLog.Clear(); };
                stable.Start();
            }

            // One-time question: administrator mode closes the last gap (Win over elevated windows).
            if (!Safe && !Cfg.General.Elevated && !Cfg.General.ElevatedAsked && Environment.GetEnvironmentVariable("CI") != "true")
            {
                var ask = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                ask.Tick += delegate { ask.Stop(); AskElevatedOnce(); };
                ask.Start();
            }
        }

        void OnAppsChanged()
        {
            if (!Cfg.User.PinnedInitialized && AppCatalog.Apps.Count > 0)
            {
                Cfg.User.Pinned = Search.DefaultPins();
                Cfg.User.PinnedInitialized = true;
                SaveSoon();
            }
            if (menu != null) menu.ReloadApps();
            if (studio != null) studio.AppsChanged();
        }

        void TrackLaunch(string id)
        {
            int n; Cfg.User.Uses.TryGetValue(id, out n); Cfg.User.Uses[id] = n + 1;
            Cfg.User.Recent.RemoveAll(r => r.Id == id);
            Cfg.User.Recent.Insert(0, new RecentItem { Id = id, Ticks = DateTime.Now.Ticks });
            if (Cfg.User.Recent.Count > 30) Cfg.User.Recent.RemoveRange(30, Cfg.User.Recent.Count - 30);
            if (Cfg.User.Uses.Count > 400) Cfg.User.Uses.Remove(Cfg.User.Uses.OrderBy(kv => kv.Value).First().Key);
            SaveSoon();
        }

        public void SaveSoon() { saveTimer.Stop(); saveTimer.Start(); }

        public void SaveNow()
        {
            try { ConfigStore.Save(Cfg); } catch (Exception ex) { Log.Error("Falha ao salvar configuração", ex); }
        }

        /// <summary>Saves pending menu changes and any unsaved Studio edits immediately.</summary>
        public void FlushAll()
        {
            try { if (studio != null) studio.FlushOnExit(); } catch (Exception ex) { Log.Error("Salvar Studio ao sair", ex); }
            try { if (saveTimer != null) saveTimer.Stop(); SaveNow(); } catch { }
        }

        /// <summary>Studio "Salvar": replaces the live configuration.</summary>
        public void Apply(VtzConfig next)
        {
            Cfg = Sanitizer.Fix(Json.Clone(next));
            ApplyHookSettings();
            ApplyAutostart();
            ApplyShellMenu();
            if (Cfg.General.Guard) Guard.Launch(); else Guard.RequestStop();
            TaskbarHider.Apply(Cfg.General.HideTaskbar);
            menu.Rebuild();
            SaveNow();
        }

        public void ApplyTheme(string name)
        {
            var e = ThemeStore.All().FirstOrDefault(x => x.Name == name);
            if (e == null) return;
            Cfg.Theme = Merge(Cfg, e.Data);
            menu.HideMenu(true);
            menu.Rebuild();
            SaveNow();
        }

        /// <summary>Applying a theme keeps who you are (name, subtitle, photo) unless "Manter identidade" is off.</summary>
        public static ThemeData Merge(VtzConfig cfg, ThemeData theme)
        {
            var t = Json.Clone(theme);
            if (cfg.General.KeepIdentity)
            {
                var me = cfg.Theme.Profile;
                t.Profile.Name = me.Name;
                if (!string.IsNullOrEmpty(me.AvatarPath)) t.Profile.AvatarPath = me.AvatarPath;
                bool builtInSubtitle = BuiltInThemes.Names.Any(n => BuiltInThemes.Get(n).Profile.Subtitle == t.Profile.Subtitle);
                if (builtInSubtitle && !BuiltInThemes.Names.Any(n => BuiltInThemes.Get(n).Profile.Subtitle == me.Subtitle)) t.Profile.Subtitle = me.Subtitle;
            }
            return Sanitizer.Fix(t);
        }

        void ApplyHookSettings()
        {
            if (hooks == null) return;
            var g = Cfg.General;
            hooks.WinKey = g.WinKey; hooks.StartButton = g.StartButton; hooks.AltHotkey = g.AltHotkey; hooks.GamingPassthrough = g.GamingPassthrough;
            hooks.BlockNative = g.BlockNative; hooks.BlockCtrlEsc = g.BlockCtrlEsc;
        }

        public bool HooksInstalled { get { return hooks != null && hooks.Installed && !hooks.Paused; } }

        public void SetPaused(bool paused)
        {
            if (hooks == null) return;
            hooks.Paused = paused;
            if (pauseItem != null) pauseItem.Checked = paused;
            tray.Text = paused ? "VTZ Start (pausado)" : "VTZ Start";
            if (paused) menu.HideMenu(true);
        }

        public void Power(string action)
        {
            menu.HideMenu(true);
            if (Cfg.General.ConfirmPower && (action == "shutdown" || action == "restart" || action == "logoff"))
            {
                if (MessageBox.Show(Launcher.PowerLabel(action) + " agora?", "VTZ Start", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            }
            if (action == "shutdown" || action == "restart" || action == "logoff") SaveNow();
            Launcher.Power(action);
        }

        public void OpenStudio(string category)
        {
            menu.HideMenu(true);
            if (studio == null)
            {
                studio = new StudioWindow(this, category);
                studio.Closed += delegate { studio = null; IconService.ClearMemory(); GC.Collect(); };
                studio.Show();
            }
            else
            {
                if (studio.WindowState == WindowState.Minimized) studio.WindowState = WindowState.Normal;
                studio.Activate();
                studio.Select(category);
            }
        }

        /// <summary>Opens the real menu with an unsaved configuration (studio "Testar").</summary>
        public void Preview(VtzConfig temp)
        {
            var keep = Cfg;
            Cfg = Sanitizer.Fix(Json.Clone(temp));
            menu.Rebuild();
            menu.ShowMenu();
            Cfg = keep;
            // the window keeps the preview until it closes; then the saved look is rebuilt
            menu.IsVisibleChanged -= Restore;
            menu.IsVisibleChanged += Restore;
        }

        void Restore(object s, DependencyPropertyChangedEventArgs e)
        {
            if (menu.IsVisible) return;
            menu.IsVisibleChanged -= Restore;
            menu.Rebuild();
        }

        public void ToggleMenu() { menu.Toggle(); }
        public MenuWindow Menu { get { return menu; } }

        // ----------------------------------------------------------- tray
        void BuildTray()
        {
            tray = new WF.NotifyIcon { Text = Safe ? "VTZ Start (modo seguro)" : "VTZ Start", Visible = Cfg.General.Tray || Safe };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
            var m = new WF.ContextMenuStrip();
            m.Items.Add("Abrir menu", null, delegate { menu.ShowMenu(); });
            m.Items.Add("VTZ Studio", null, delegate { OpenStudio("Geral"); });
            m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add("Abrir menu nativo do Windows", null, delegate { InputHooks.OpenNativeMenu(); });
            pauseItem = new WF.ToolStripMenuItem("Pausar (a tecla Windows não abre nada)", null, delegate { SetPaused(!hooks.Paused); });
            m.Items.Add(pauseItem);
            m.Items.Add(Safe ? "Reiniciar em modo normal" : "Reiniciar em modo seguro", null, delegate { if (Safe) CrashLog.Clear(); Restart(Safe ? "--normal" : "--safe"); });
            m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add("Sair do VTZ Start", null, delegate { Exit(); });
            tray.ContextMenuStrip = m;
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ui.BeginInvoke(new Action(menu.Toggle)); };
            tray.DoubleClick += delegate { OpenStudio("Geral"); };
        }

        public void SetTrayVisible(bool v) { if (tray != null) tray.Visible = v || Safe; }

        void Notify(string title, string text)
        {
            try { if (tray != null && tray.Visible) tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.Info); } catch { }
        }

        void ListenForSignals()
        {
            var toggle = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\VTZStart.Toggle");
            var stud = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\VTZStart.Studio");
            var exit = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\VTZStart.Exit");
            var t = new Thread(delegate()
            {
                var handles = new WaitHandle[] { toggle, stud, exit };
                while (true)
                {
                    int i = WaitHandle.WaitAny(handles);
                    if (i == 0) ui.BeginInvoke(new Action(menu.Toggle));
                    else if (i == 1) ui.BeginInvoke(new Action(delegate { OpenStudio("Geral"); }));
                    else { ui.BeginInvoke(new Action(Exit)); return; }
                }
            });
            t.IsBackground = true; t.Start();
        }

        // ----------------------------------------------------------- "Fixar no VTZ Start" (Explorer right-click)
        static readonly string[] PinClasses = { "*", "Directory" };
        public const string PinVerb = "VTZStartPin";

        void ApplyShellMenu()
        {
            if (Safe) return;
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            foreach (var cls in PinClasses)
            {
                string key = @"Software\Classes\" + cls + @"\shell\" + PinVerb;
                try
                {
                    if (Cfg.General.ExplorerPin)
                    {
                        using (var k = Registry.CurrentUser.CreateSubKey(key))
                        {
                            k.SetValue("", "Fixar no VTZ Start");
                            k.SetValue("Icon", "\"" + exe + "\",0");
                            k.SetValue("MultiSelectModel", "Player");
                        }
                        using (var c = Registry.CurrentUser.CreateSubKey(key + @"\command"))
                            c.SetValue("", "\"" + exe + "\" --pin \"%1\"");
                    }
                    else Registry.CurrentUser.DeleteSubKeyTree(key, false);
                }
                catch (Exception ex) { Log.Error("Menu do botão direito", ex); }
            }
        }

        FileSystemWatcher pinWatcher;
        DispatcherTimer pinTimer;

        void WatchPinQueue()
        {
            pinTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            pinTimer.Tick += delegate { pinTimer.Stop(); ProcessPinQueue(); };
            try
            {
                pinWatcher = new FileSystemWatcher(Paths.Data, "pin-queue.txt") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
                FileSystemEventHandler h = (s, e) => ui.BeginInvoke(new Action(delegate { pinTimer.Stop(); pinTimer.Start(); }));
                pinWatcher.Created += h; pinWatcher.Changed += h;
                pinWatcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log.Error("Fila de fixar", ex); }
            if (File.Exists(PinQueue.File_)) pinTimer.Start();
        }

        void ProcessPinQueue()
        {
            var names = new List<string>();
            foreach (var p in PinQueue.Take())
            {
                string id = AppCatalog.IdForPath(p);
                if (id == null) { Log.Info("Fixar: caminho não encontrado " + p); continue; }
                if (!Cfg.User.Pinned.Any(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase))) Cfg.User.Pinned.Add(id);
                Cfg.User.PinnedInitialized = true;
                var a = AppCatalog.Find(id);
                names.Add(a != null ? a.Name : Path.GetFileName(p));
            }
            if (names.Count == 0) return;
            SaveNow();
            menu.ReloadApps();
            Notify("Fixado no VTZ Start", string.Join(", ", names.Take(5)) + (names.Count > 5 ? " e mais " + (names.Count - 5) : ""));
        }

        // ----------------------------------------------------------- autostart (HKCU only, no admin)
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        void ApplyAutostart()
        {
            if (Safe) return;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    // In administrator mode the elevated logon task starts the app instead of the Run key.
                    if (Cfg.General.Autostart && !Cfg.General.Elevated) k.SetValue("VTZStart", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\" --autostart");
                    else if (k.GetValue("VTZStart") != null) k.DeleteValue("VTZStart", false);
                }
            }
            catch (Exception ex) { Log.Error("Inicialização automática", ex); }
        }

        /// <summary>Turns administrator mode on/off (one UAC prompt) and restarts in the new mode. Returns false if cancelled.</summary>
        public bool SetElevated(bool on)
        {
            if (on)
            {
                if (!Elevation.CreateTask()) return false;
                Cfg.General.Elevated = true; ApplyAutostart(); SaveNow();
                Guard.RequestStop(); // the elevated instance starts its own guard
                Elevation.RelaunchAfterExit(true);
                Exit();
            }
            else
            {
                if (!Elevation.DeleteTask()) return false;
                Cfg.General.Elevated = false; ApplyAutostart(); SaveNow();
                if (Elevation.IsElevated) { Guard.RequestStop(); Elevation.RelaunchAfterExit(false); Exit(); }
            }
            return true;
        }

        void AskElevatedOnce()
        {
            Cfg.General.ElevatedAsked = true;
            SaveNow();
            // invisible topmost owner so the question is never hidden behind other windows
            var owner = new Window { Width = 0, Height = 0, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Topmost = true, AllowsTransparency = true, Opacity = 0, ShowActivated = true, Left = -10000, Top = -10000 };
            owner.Show(); owner.Activate();
            var r = MessageBox.Show(owner,
                "Ativar o modo administrador do VTZ Start?\n\n" +
                "O Windows não entrega as teclas digitadas sobre janelas de administrador (Gerenciador de Tarefas, instaladores, Prompt como administrador) a programas comuns. Nelas, a tecla Windows ainda abriria o menu nativo.\n\n" +
                "Com o modo administrador, o VTZ Start passa a iniciar com privilégios elevados por uma tarefa agendada, e a tecla Windows nunca abre o menu nativo. O Windows pede uma confirmação (UAC) só agora. Os apps abertos pelo menu continuam rodando como usuário normal.\n\n" +
                "Você pode mudar isso depois em VTZ Studio → Geral.",
                "VTZ Start", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
            owner.Close();
            if (r != MessageBoxResult.Yes) { Log.Info("Modo administrador recusado na primeira execução."); return; }
            if (!SetElevated(true))
                Notify("Modo administrador não ativado", "A confirmação do Windows foi cancelada. Ative depois em VTZ Studio → Geral.");
        }

        void Restart(string args)
        {
            try
            {
                Exit();
                Process.Start(Process.GetCurrentProcess().MainModule.FileName, args);
            }
            catch (Exception ex) { Log.Error("Reiniciar", ex); }
        }

        public void Exit()
        {
            if (Exiting) return;
            Exiting = true;
            FlushAll();
            try { if (TaskbarHider.Active) TaskbarHider.Restore(); } catch { }
            try { if (hooks != null) hooks.Stop(); } catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { }
            try { if (studio != null) studio.Close(); } catch { }
            try { if (menu != null) menu.Close(); } catch { }
            application.Shutdown();
        }
    }
}
