// VTZ Start - administrator mode (scheduled task) and the crash guard.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace VTZStart
{
    /// <summary>
    /// Windows does not deliver keys pressed over an elevated (administrator) window to the hooks of a normal process
    /// (UIPI). With "modo administrador" VTZ Start runs elevated through a logon scheduled task — one UAC prompt to turn
    /// it on, none afterwards — so the Windows key is blocked over admin windows too. Apps are still launched as the
    /// normal user (handed off to Explorer).
    /// </summary>
    internal static class Elevation
    {
        public const string TaskName = "VTZ Start";
        static bool? elevated;

        public static bool IsElevated
        {
            get
            {
                if (!elevated.HasValue)
                {
                    try { elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
                    catch { elevated = false; }
                }
                return elevated.Value;
            }
        }

        static string Exe { get { return Process.GetCurrentProcess().MainModule.FileName; } }

        static int RunAdmin(string file, string args)
        {
            var psi = new ProcessStartInfo(file, args) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
            if (!IsElevated) psi.Verb = "runas";
            using (var p = Process.Start(psi)) { p.WaitForExit(30000); return p.HasExited ? p.ExitCode : -1; }
        }

        /// <summary>Creates the elevated logon task. Shows one UAC prompt. False if cancelled or failed.</summary>
        public static bool CreateTask()
        {
            string user = WindowsIdentity.GetCurrent().Name;
            string exe = Exe;
            string xml =
"<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
"  <RegistrationInfo><Description>VTZ Start - menu Iniciar (modo administrador)</Description></RegistrationInfo>\r\n" +
"  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + SecurityElement.Escape(user) + "</UserId></LogonTrigger></Triggers>\r\n" +
"  <Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
"  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
"<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>false</StartWhenAvailable>" +
"<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>" +
"<AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden><RunOnlyIfIdle>false</RunOnlyIfIdle>" +
"<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>\r\n" +
"  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>--autostart</Arguments>" +
"<WorkingDirectory>" + SecurityElement.Escape(Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions>\r\n" +
"</Task>\r\n";
            string file = Path.Combine(Path.GetTempPath(), "vtz-task-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".xml");
            try
            {
                File.WriteAllText(file, xml, Encoding.Unicode);
                int code = RunAdmin("schtasks.exe", "/Create /TN \"" + TaskName + "\" /XML \"" + file + "\" /F");
                Log.Info("Tarefa de administrador criada: código " + code);
                return code == 0;
            }
            catch (System.ComponentModel.Win32Exception) { return false; } // UAC cancelled
            catch (Exception ex) { Log.Error("Criar tarefa de administrador", ex); return false; }
            finally { try { File.Delete(file); } catch { } }
        }

        public static bool DeleteTask()
        {
            try { return RunAdmin("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F") == 0; }
            catch (System.ComponentModel.Win32Exception) { return false; }
            catch (Exception ex) { Log.Error("Remover tarefa de administrador", ex); return false; }
        }

        /// <summary>Starts a new instance a moment after this one exits (elevated through the task, or as the normal user via Explorer).</summary>
        public static void RelaunchAfterExit(bool viaTask)
        {
            string then = viaTask ? "schtasks.exe /Run /TN \"" + TaskName + "\"" : "explorer.exe \"" + Exe + "\"";
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & " + then) { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        }

        /// <summary>
        /// When VTZ Start runs elevated, anything it starts would inherit administrator rights. Handing the target to
        /// Explorer makes the (non-elevated) shell open it instead.
        /// </summary>
        public static bool OpenAsUser(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = false });
                return true;
            }
            catch (Exception ex) { Log.Error("Abrir como usuário: " + target, ex); return false; }
        }

        public static bool RunKeyExists()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                    return k != null && k.GetValue("VTZStart") != null;
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// Crash guard ("VTZStart.exe --guard &lt;pid&gt;"): a tiny companion process without UI. If VTZ Start dies unexpectedly
    /// it is restarted in about a second, so the Windows key keeps being blocked. A normal exit (code 0) or a deliberate
    /// kill from Task Manager / taskkill (code 1) is respected: the guard then exits too.
    /// </summary>
    internal static class Guard
    {
        public const string MutexName = "Local\\VTZStart.Guard", StopEvent = "Local\\VTZStart.GuardStop";

        public static bool Running
        {
            get { try { using (Mutex.OpenExisting(MutexName)) return true; } catch { return false; } }
        }

        public static void Launch()
        {
            try
            {
                if (Running) return;
                Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false, CreateNoWindow = true });
            }
            catch (Exception ex) { Log.Error("Iniciar guardião", ex); }
        }

        public static void RequestStop()
        {
            try { EventWaitHandle.OpenExisting(StopEvent).Set(); } catch { }
        }

        public static int Run(int pid)
        {
            bool created;
            using (var m = new Mutex(true, MutexName, out created))
            using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopEvent))
            {
                if (!created) return 0;
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                var crashes = new System.Collections.Generic.List<DateTime>();
                Log.Info("Guardião ativo para o processo " + pid);
                while (true)
                {
                    Process p = null;
                    try { p = Process.GetProcessById(pid); } catch { }
                    int code = 0;
                    if (p != null)
                    {
                        while (!p.WaitForExit(1000)) if (stop.WaitOne(0)) { Log.Info("Guardião desligado."); return 0; }
                        try { code = p.ExitCode; } catch { code = 0; }
                    }
                    if (stop.WaitOne(0)) return 0;
                    if (code == 0 || code == 1 || !File.Exists(exe))
                    {
                        // Deliberate exit. If it was a restart, follow the new instance; otherwise leave.
                        Process other = null;
                        for (int i = 0; i < 12 && other == null; i++)
                        {
                            Thread.Sleep(500);
                            if (stop.WaitOne(0)) return 0;
                            other = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))
                                           .FirstOrDefault(x => x.Id != Process.GetCurrentProcess().Id && x.Id != pid);
                        }
                        if (other == null) return 0;
                        pid = other.Id;
                        continue;
                    }
                    // Windows shutting down / logging off kills every process: that is not a crash.
                    if (Native.GetSystemMetrics(0x2000) != 0) { Log.Info("Windows encerrando: guardião desligado."); return 0; }
                    Thread.Sleep(1500);
                    if (Native.GetSystemMetrics(0x2000) != 0 || stop.WaitOne(0)) return 0;
                    crashes.Add(DateTime.Now);
                    CrashLog.Record();
                    crashes.RemoveAll(t => (DateTime.Now - t).TotalSeconds > 300);
                    Log.Error("VTZ Start encerrou inesperadamente (código " + code + "). Reiniciando.", null);
                    if (crashes.Count >= 8) { Log.Error("Falhas demais: o guardião desistiu. O menu nativo está ativo.", null); TaskbarHider.Restore(); return 2; }
                    Thread.Sleep(800);
                    try
                    {
                        string args = "--restarted" + (crashes.Count >= 3 ? " --safe" : "");
                        pid = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false }).Id;
                    }
                    catch (Exception ex) { Log.Error("Guardião: reinício falhou", ex); return 3; }
                }
            }
        }
    }
}
