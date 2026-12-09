// VTZ Start - offline installer (VTZStart-Setup.exe). Every file of the app is embedded in this executable
// (resource "VTZPayload.zip"): no internet, no repository, no extra runtime. C# 5 / .NET Framework 4.8.
//   VTZStart-Setup.exe                  -> installer with UI
//   VTZStart-Setup.exe /S               -> silent install (defaults)
//   Desinstalar.exe --uninstall [/S]    -> uninstaller (copied into the install folder)
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Instalador do VTZ Start")]
[assembly: AssemblyProduct("VTZ Start")]
[assembly: AssemblyCompany("VTZ")]
[assembly: AssemblyVersion("1.0.5.0")]
[assembly: AssemblyFileVersion("1.0.5.0")]

namespace VTZSetup
{
    internal static class Program
    {
        public const string Version = "1.0.5";

        [STAThread]
        static int Main(string[] args)
        {
            bool uninstall = args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) || a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));
            bool silent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase) || a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
            // A copy named "Desinstalar.exe" always uninstalls, even when started without arguments.
            if (Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName).StartsWith("Desinstalar", StringComparison.OrdinalIgnoreCase)) uninstall = true;
            if (silent)
            {
                try
                {
                    if (uninstall) Engine.Uninstall(false, null);
                    else Engine.Install(Engine.DefaultDir, true, false, false, null);
                    return 0;
                }
                catch (Exception ex) { Engine.WriteLog("ERRO: " + ex); return 1; }
            }
            var app = new Application();
            return app.Run(new SetupWindow(uninstall));
        }
    }

    internal static class Engine
    {
        public static readonly string DefaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VTZ Start");
        const string UninstKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\VTZStart";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly string[] ShortcutNames = { "VTZ Start.lnk", "VTZ Studio.lnk", "VTZ Start - Restaurar menu nativo.lnk" };

        public static void WriteLog(string s)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "VTZStart-Setup.log"), DateTime.Now.ToString("s") + " " + s + "\r\n"); } catch { }
        }

        static void Report(Action<double, string> p, double v, string s) { WriteLog(s); if (p != null) p(v, s); }

        static int Run(string file, string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(file, args) { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden }))
                {
                    p.WaitForExit(20000);
                    return p.HasExited ? p.ExitCode : -1;
                }
            }
            catch { return -1; }
        }

        /// <summary>Closes VTZ Start and its guard (a deliberate kill: the guard does not restart it).</summary>
        public static void StopApp()
        {
            // 1) ask the running VTZ Start to close itself: it saves everything before leaving
            if (Process.GetProcessesByName("VTZStart").Length > 0)
            {
                try { System.Threading.EventWaitHandle.OpenExisting("Local\\VTZStart.GuardStop").Set(); } catch { }
                try { System.Threading.EventWaitHandle.OpenExisting("Local\\VTZStart.Exit").Set(); } catch { }
                for (int i = 0; i < 40 && Process.GetProcessesByName("VTZStart").Length > 0; i++) System.Threading.Thread.Sleep(150);
            }
            // 2) anything still open is closed by force (a deliberate kill: the guard does not restart it)
            if (Process.GetProcessesByName("VTZStart").Length > 0) { WriteLog("VTZ Start não fechou a tempo: encerrando à força"); Run("taskkill.exe", "/F /IM VTZStart.exe"); }
            else WriteLog("VTZ Start fechou sozinho (configurações salvas)");
            for (int i = 0; i < 20 && Process.GetProcessesByName("VTZStart").Length > 0; i++) System.Threading.Thread.Sleep(150);
        }

        /// <summary>True when VTZ Start was installed by the .msi (both would share the same folder).</summary>
        public static bool MsiInstalled()
        {
            try
            {
                using (var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (root == null) return false;
                    foreach (var name in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(name))
                            if (k != null && "VTZ Start".Equals(k.GetValue("DisplayName") as string) && Convert.ToInt32(k.GetValue("WindowsInstaller", 0)) == 1) return true;
                }
            }
            catch { }
            return false;
        }

        public static string InstalledVersion()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(UninstKey))
                {
                    if (k == null) return null;
                    string d = k.GetValue("InstallLocation") as string;
                    if (string.IsNullOrEmpty(d) || !File.Exists(Path.Combine(d, "VTZStart.exe"))) return null;
                    return (k.GetValue("DisplayVersion") as string) ?? "?";
                }
            }
            catch { return null; }
        }

        public static string InstalledDir()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(UninstKey))
                {
                    string d = k == null ? null : k.GetValue("InstallLocation") as string;
                    return string.IsNullOrEmpty(d) ? null : d;
                }
            }
            catch { return null; }
        }

        public static void Install(string dir, bool autostart, bool desktop, bool launch, Action<double, string> progress)
        {
            dir = Path.GetFullPath(dir.Trim().TrimEnd('\\'));
            Report(progress, 0.02, "Fechando o VTZ Start, se estiver aberto…");
            StopApp();
            Directory.CreateDirectory(dir);
            string root = dir + "\\";
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("VTZPayload.zip"))
            {
                if (s == null) throw new InvalidOperationException("Pacote interno ausente: este instalador está corrompido.");
                using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    var entries = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
                    for (int i = 0; i < entries.Count; i++)
                    {
                        var e = entries[i];
                        string target = Path.GetFullPath(Path.Combine(dir, e.FullName.Replace('/', '\\')));
                        if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Caminho inválido no pacote: " + e.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        e.ExtractToFile(target, true);
                        Report(progress, 0.05 + 0.75 * (i + 1) / entries.Count, "Copiando " + e.FullName);
                    }
                }
            }
            string exe = Path.Combine(dir, "VTZStart.exe");
            if (!File.Exists(exe)) throw new FileNotFoundException("VTZStart.exe não foi copiado.");

            string self = Process.GetCurrentProcess().MainModule.FileName, uninst = Path.Combine(dir, "Desinstalar.exe");
            if (!string.Equals(Path.GetFullPath(self), uninst, StringComparison.OrdinalIgnoreCase)) File.Copy(self, uninst, true);

            Report(progress, 0.85, "Criando atalhos…");
            string menu = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
            Shortcut(Path.Combine(menu, ShortcutNames[0]), exe, "", dir, "Menu Iniciar VTZ Start");
            Shortcut(Path.Combine(menu, ShortcutNames[1]), exe, "--studio", dir, "Editor visual do VTZ Start");
            string bat = Path.Combine(dir, "restaurar-menu-nativo.bat");
            if (File.Exists(bat)) Shortcut(Path.Combine(menu, ShortcutNames[2]), bat, "", dir, "Encerra o VTZ Start e volta ao menu nativo");
            string desk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "VTZ Start.lnk");
            if (desktop) Shortcut(desk, exe, "", dir, "Menu Iniciar VTZ Start");
            else if (File.Exists(desk)) File.Delete(desk);

            Report(progress, 0.93, "Registrando no Windows…");
            long kb = 0;
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) kb += new FileInfo(f).Length / 1024;
            using (var k = Registry.LocalMachine.CreateSubKey(UninstKey))
            {
                k.SetValue("DisplayName", "VTZ Start");
                k.SetValue("DisplayVersion", Program.Version);
                k.SetValue("Publisher", "VTZ");
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + uninst + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + uninst + "\" --uninstall /S");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)kb, RegistryValueKind.DWord);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            }
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (autostart) k.SetValue("VTZStart", "\"" + exe + "\" --autostart");
                else k.DeleteValue("VTZStart", false);
            }
            Report(progress, 1, "Instalação concluída.");
            if (launch) Launch(exe);
        }

        /// <summary>The installer runs as administrator; Explorer starts the app as the normal user.</summary>
        public static void Launch(string exe)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + exe + "\"") { UseShellExecute = false }); } catch (Exception ex) { WriteLog("Abrir: " + ex.Message); }
        }

        static void Shortcut(string lnk, string target, string args, string wd, string desc)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(lnk));
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic sc = sh.CreateShortcut(lnk);
                sc.TargetPath = target; sc.Arguments = args; sc.WorkingDirectory = wd; sc.Description = desc;
                if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) sc.IconLocation = target + ",0";
                sc.Save();
                Marshal.FinalReleaseComObject(sc); Marshal.FinalReleaseComObject(sh);
            }
            catch (Exception ex) { WriteLog("Atalho " + lnk + ": " + ex.Message); }
        }

        public static void Uninstall(bool removeData, Action<double, string> progress)
        {
            string dir = InstalledDir() ?? Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
            Report(progress, 0.05, "Fechando o VTZ Start…");
            StopApp();
            Report(progress, 0.2, "Removendo inicialização e modo administrador…");
            Run("schtasks.exe", "/Delete /TN \"VTZ Start\" /F");
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue("VTZStart", false); } catch { }
            foreach (var cls in new[] { "*", "Directory" })
                try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + cls + @"\shell\VTZStartPin", false); } catch { }
            Report(progress, 0.35, "Removendo atalhos…");
            string menu = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
            foreach (var n in ShortcutNames) { try { File.Delete(Path.Combine(menu, n)); } catch { } }
            try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "VTZ Start.lnk")); } catch { }
            Report(progress, 0.55, "Removendo arquivos…");
            string self = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName);
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    if (!string.Equals(Path.GetFullPath(f), self, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(f); } catch (Exception ex) { WriteLog("Apagar " + f + ": " + ex.Message); } }
            try { Registry.LocalMachine.DeleteSubKeyTree(UninstKey, false); } catch { }
            if (removeData)
            {
                Report(progress, 0.8, "Apagando configurações e temas…");
                try { Directory.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VTZStart"), true); } catch { }
            }
            // The uninstaller cannot delete itself while running: a hidden cmd removes the folder a moment later.
            try
            {
                // retries for about a minute: the folder disappears as soon as this window is closed
                string q = "\"" + dir + "\"";
                Process.Start(new ProcessStartInfo("cmd.exe", "/c for /l %i in (1,1,40) do (ping -n 2 127.0.0.1 >nul & rmdir /s /q " + q + " 2>nul & if not exist " + q + " exit /b 0)")
                { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath(), WindowStyle = ProcessWindowStyle.Hidden });
            }
            catch { }
            Report(progress, 1, "VTZ Start removido.");
        }
    }

    internal class SetupWindow : Window
    {
        static readonly Brush BG = B("#FF0B0E14"), PANEL = B("#FF141925"), LINE = B("#FF243044"), TEXT = B("#FFE8EEF8"), TEXT2 = B("#FF8B97AD"), ACCENT = B("#FF3B9EFF");
        readonly bool uninstall;
        readonly Grid page = new Grid();
        TextBox dirBox; bool optAutostart = true, optDesktop = false, optLaunch = true, optRemoveData = false;
        Border barFill; TextBlock barText; bool busy;

        static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        public SetupWindow(bool uninstallMode)
        {
            uninstall = uninstallMode;
            Title = uninstall ? "Desinstalar VTZ Start" : "Instalar VTZ Start " + Program.Version;
            Width = 640; Height = 460; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BG; Foreground = TEXT; FontFamily = new FontFamily("Segoe UI"); UseLayoutRounding = true;
            try { Icon = Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName).Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); } catch { }
            SourceInitialized += delegate { try { int on = 1; IntPtr h = new WindowInteropHelper(this).Handle; if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4); } catch { } };
            Closing += (s, e) => { if (busy) e.Cancel = true; };

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            root.ColumnDefinitions.Add(new ColumnDefinition());
            var side = new Border { Background = new LinearGradientBrush(Color.FromRgb(0x0E, 0x2A, 0x55), Color.FromRgb(0x08, 0x0C, 0x16), 90) };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var logo = new Image { Width = 96, Height = 96, Margin = new Thickness(0, 0, 0, 16) };
            try
            {
                var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png");
                if (st != null) { var bi = new BitmapImage(); bi.BeginInit(); bi.StreamSource = st; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); logo.Source = bi; }
            }
            catch { }
            sp.Children.Add(logo);
            sp.Children.Add(new TextBlock { Text = "VTZ Start", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = TEXT, HorizontalAlignment = HorizontalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = "versão " + Program.Version, FontSize = 12.5, Foreground = TEXT2, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
            side.Child = sp;
            root.Children.Add(side);
            page.Margin = new Thickness(32, 28, 32, 24);
            Grid.SetColumn(page, 1);
            root.Children.Add(page);
            Content = root;
            if (uninstall) ShowUninstallPage(); else ShowOptionsPage();
        }

        // ---------------------------------------------------------------- building blocks
        static TextBlock H(string s) { return new TextBlock { Text = s, FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = TEXT, TextWrapping = TextWrapping.Wrap }; }
        static TextBlock P(string s) { return new TextBlock { Text = s, FontSize = 13, Foreground = TEXT2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), LineHeight = 19 }; }

        Border Button(string text, bool primary, Action click)
        {
            var b = new Border
            {
                Child = new TextBlock { Text = text, FontSize = 13.5, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal, Foreground = primary ? Brushes.White : TEXT, HorizontalAlignment = HorizontalAlignment.Center },
                Padding = new Thickness(22, 9, 22, 10), CornerRadius = new CornerRadius(9), Margin = new Thickness(10, 0, 0, 0), Cursor = Cursors.Hand,
                Background = primary ? ACCENT : PANEL, BorderBrush = primary ? ACCENT : LINE, BorderThickness = new Thickness(1), MinWidth = 110
            };
            b.MouseEnter += delegate { b.Opacity = 0.88; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            b.MouseLeftButtonUp += delegate { click(); };
            return b;
        }

        FrameworkElement Check(string text, bool initial, Action<bool> changed)
        {
            bool on = initial;
            var mark = new TextBlock { Text = "\uE73E", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var box = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.5), Child = mark, VerticalAlignment = VerticalAlignment.Center };
            Action paint = delegate { box.Background = on ? ACCENT : Brushes.Transparent; box.BorderBrush = on ? ACCENT : TEXT2; mark.Visibility = on ? Visibility.Visible : Visibility.Hidden; };
            paint();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            row.Children.Add(box);
            row.Children.Add(new TextBlock { Text = text, FontSize = 13.5, Foreground = TEXT, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            row.MouseLeftButtonUp += delegate { on = !on; paint(); changed(on); };
            return row;
        }

        Grid Layout(UIElement body, params UIElement[] buttons)
        {
            page.Children.Clear();
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(body);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var b in buttons) bar.Children.Add(b);
            Grid.SetRow(bar, 1);
            g.Children.Add(bar);
            page.Children.Add(g);
            return g;
        }

        // ---------------------------------------------------------------- install
        void ShowOptionsPage()
        {
            var sp = new StackPanel();
            string installed = Engine.InstalledVersion();
            bool upgrade = installed != null;
            sp.Children.Add(H(upgrade ? "Atualizar o VTZ Start" : "Instalar o VTZ Start"));
            sp.Children.Add(P(upgrade
                ? "Versão instalada: " + installed + "  →  nova: " + Program.Version + ". Não precisa desinstalar: os arquivos do programa são substituídos e suas configurações, temas, wallpapers, GIFs e fontes são mantidos."
                : "Substitui o menu Iniciar ao pressionar a tecla Windows. O menu nativo continua disponível com Ctrl+Esc. Nada é baixado da internet: tudo já está neste instalador."));
            if (Engine.MsiInstalled())
            {
                sp.Children.Add(new TextBlock { Text = "O VTZ Start já está instalado pelo pacote .msi. Desinstale-o em Configurações → Aplicativos antes de usar este instalador.", Foreground = B("#FFFFB86B"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) });
                Layout(sp, Button("Fechar", false, Close));
                return;
            }
            sp.Children.Add(new TextBlock { Text = "Pasta de instalação", FontSize = 12.5, Foreground = TEXT2, Margin = new Thickness(0, 22, 0, 6) });
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            dirBox = new TextBox { Text = Engine.InstalledDir() ?? Engine.DefaultDir, Background = PANEL, Foreground = TEXT, BorderBrush = LINE, CaretBrush = TEXT, Padding = new Thickness(8, 6, 8, 6), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center };
            row.Children.Add(dirBox);
            var browse = Button("Alterar…", false, delegate
            {
                using (var d = new WF.FolderBrowserDialog { Description = "Pasta onde o VTZ Start será instalado", SelectedPath = dirBox.Text })
                    if (d.ShowDialog() == WF.DialogResult.OK) dirBox.Text = d.SelectedPath.TrimEnd('\\').EndsWith("VTZ Start", StringComparison.OrdinalIgnoreCase) ? d.SelectedPath : Path.Combine(d.SelectedPath, "VTZ Start");
            });
            browse.Padding = new Thickness(14, 7, 14, 8); browse.MinWidth = 0;
            Grid.SetColumn(browse, 1); row.Children.Add(browse);
            sp.Children.Add(row);
            sp.Children.Add(new Border { Height = 8 });
            sp.Children.Add(Check("Iniciar o VTZ Start junto com o Windows", optAutostart, v => optAutostart = v));
            sp.Children.Add(Check("Criar atalho na área de trabalho", optDesktop, v => optDesktop = v));
            sp.Children.Add(Check("Abrir o VTZ Start ao concluir", optLaunch, v => optLaunch = v));
            Layout(sp, Button("Cancelar", false, Close), Button(upgrade ? "Atualizar" : "Instalar", true, StartInstall));
        }

        FrameworkElement ProgressBody(string title)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(H(title));
            var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = PANEL, Margin = new Thickness(0, 26, 0, 0) };
            barFill = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = ACCENT, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            var g = new Grid(); g.Children.Add(track); g.Children.Add(barFill);
            sp.Children.Add(g);
            barText = new TextBlock { FontSize = 12.5, Foreground = TEXT2, Margin = new Thickness(0, 10, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(barText);
            return sp;
        }

        void SetProgress(double v, string s)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                double w = Math.Max(0, page.ActualWidth - 2);
                barFill.Width = w * Math.Max(0, Math.Min(1, v));
                barText.Text = s;
            }));
        }

        void StartInstall()
        {
            string dir = dirBox.Text.Trim();
            try
            {
                if (dir.Length < 4 || !Path.IsPathRooted(dir)) throw new ArgumentException("Escolha uma pasta válida, por exemplo C:\\Program Files\\VTZ Start.");
                Path.GetFullPath(dir);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "VTZ Start"); return; }
            bool autostart = optAutostart, desktop = optDesktop, launch = optLaunch;
            busy = true;
            Layout(ProgressBody("Instalando…"));
            Task.Factory.StartNew(delegate { Engine.Install(dir, autostart, desktop, false, SetProgress); })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(delegate
                {
                    busy = false;
                    if (t.Exception != null) { ShowError(t.Exception.GetBaseException()); return; }
                    ShowDone(Path.Combine(Path.GetFullPath(dir.TrimEnd('\\')), "VTZStart.exe"), launch);
                })));
        }

        void ShowDone(string exe, bool launch)
        {
            var sp = new StackPanel();
            sp.Children.Add(H("Pronto! O VTZ Start está instalado."));
            sp.Children.Add(P("• Pressione a tecla Windows para abrir o VTZ Start.\n• Ctrl+Esc abre o menu Iniciar nativo.\n• Personalize tudo no VTZ Studio (ícone ✎ no menu ou atalho \"VTZ Studio\").\n• Emergência: Ctrl+Alt+Shift+F12 fecha o VTZ Start.\n• Para remover: Configurações → Aplicativos → VTZ Start."));
            Layout(sp, Button("Concluir", true, delegate { if (launch) Engine.Launch(exe); Close(); }));
        }

        void ShowError(Exception ex)
        {
            Engine.WriteLog("ERRO: " + ex);
            var sp = new StackPanel();
            sp.Children.Add(H("Não foi possível concluir"));
            sp.Children.Add(P(ex.Message + "\n\nDetalhes em: " + Path.Combine(Path.GetTempPath(), "VTZStart-Setup.log")));
            Layout(sp, Button("Fechar", true, Close));
        }

        // ---------------------------------------------------------------- uninstall
        void ShowUninstallPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(H("Desinstalar o VTZ Start?"));
            sp.Children.Add(P("O VTZ Start será fechado e removido, junto com os atalhos e a inicialização automática. O menu Iniciar nativo volta a abrir pela tecla Windows."));
            sp.Children.Add(new Border { Height = 10 });
            sp.Children.Add(Check("Apagar também minhas configurações, temas e backups", optRemoveData, v => optRemoveData = v));
            Layout(sp, Button("Cancelar", false, Close), Button("Desinstalar", true, delegate
            {
                bool data = optRemoveData;
                busy = true;
                Layout(ProgressBody("Removendo…"));
                Task.Factory.StartNew(delegate { Engine.Uninstall(data, SetProgress); })
                    .ContinueWith(t => Dispatcher.BeginInvoke(new Action(delegate
                    {
                        busy = false;
                        if (t.Exception != null) { ShowError(t.Exception.GetBaseException()); return; }
                        var done = new StackPanel();
                        done.Children.Add(H("VTZ Start removido."));
                        done.Children.Add(P("O menu Iniciar nativo já está ativo."));
                        Layout(done, Button("Fechar", true, Close));
                    })));
            }));
        }
    }
}
