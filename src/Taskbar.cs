// VTZ Start - hides the Windows taskbar for good while VTZ Start runs, and always gives it back.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace VTZStart
{
    /// <summary>
    /// "Ocultar a barra de tarefas": turns on auto-hide (so maximized windows use the whole screen) and keeps
    /// every taskbar window hidden, so it no longer slides up when the mouse touches the bottom edge.
    /// The original auto-hide state is stored in Data\taskbar.txt and restored on exit, by the guard,
    /// by "VTZStart.exe --restore-taskbar" and by restaurar-menu-nativo.bat.
    /// </summary>
    internal static class TaskbarHider
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam; }

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);

        const uint ABM_GETSTATE = 4, ABM_SETSTATE = 10;
        const int ABS_AUTOHIDE = 1, ABS_ALWAYSONTOP = 2;
        const int SW_HIDE = 0, SW_SHOWNA = 8;
        const uint EVENT_OBJECT_SHOW = 0x8002, WINEVENT_OUTOFCONTEXT = 0;

        static bool active;
        static DispatcherTimer timer;
        static IntPtr hook;
        static WinEventProc proc; // kept alive while hooked

        static string StateFile { get { return Path.Combine(Paths.Data, "taskbar.txt"); } }

        public static bool Active { get { return active; } }

        static List<IntPtr> Windows()
        {
            var list = new List<IntPtr>();
            foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            {
                IntPtr h = IntPtr.Zero;
                while ((h = FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero) list.Add(h);
            }
            return list;
        }

        static bool IsTaskbar(IntPtr h)
        {
            var sb = new System.Text.StringBuilder(64);
            GetClassName(h, sb, 64);
            string c = sb.ToString();
            return c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        static int GetState()
        {
            var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)) };
            return (int)SHAppBarMessage(ABM_GETSTATE, ref d);
        }

        static void SetState(int state)
        {
            var list = Windows();
            var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = list.Count > 0 ? list[0] : IntPtr.Zero, lParam = (IntPtr)state };
            SHAppBarMessage(ABM_SETSTATE, ref d);
        }

        /// <summary>Turns hiding on or off to match the setting. Call on the UI thread.</summary>
        public static void Apply(bool hide)
        {
            try { if (hide) Enable(); else Disable(); }
            catch (Exception ex) { Log.Error("Barra de tarefas", ex); }
        }

        static void Enable()
        {
            if (!File.Exists(StateFile))
            {
                // remember how the user had it, once, so it can always be given back exactly
                File.WriteAllText(StateFile, GetState().ToString());
            }
            if ((GetState() & ABS_AUTOHIDE) == 0) SetState(ABS_AUTOHIDE | ABS_ALWAYSONTOP);
            HideAll();
            if (!active)
            {
                proc = OnShow;
                hook = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, proc, 0, 0, WINEVENT_OUTOFCONTEXT);
                timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                // safety net: Explorer restarted, a monitor was plugged in, or something turned auto-hide off
                timer.Tick += delegate { try { if ((GetState() & ABS_AUTOHIDE) == 0) SetState(ABS_AUTOHIDE | ABS_ALWAYSONTOP); HideAll(); } catch { } };
                timer.Start();
                active = true;
                Log.Info("Barra de tarefas oculta");
            }
        }

        static void HideAll()
        {
            foreach (var h in Windows()) if (IsWindowVisible(h)) ShowWindow(h, SW_HIDE);
        }

        static void OnShow(IntPtr hk, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || hwnd == IntPtr.Zero) return;
            try { if (IsTaskbar(hwnd)) ShowWindow(hwnd, SW_HIDE); } catch { }
        }

        static void Disable()
        {
            if (active)
            {
                try { if (timer != null) timer.Stop(); } catch { }
                try { if (hook != IntPtr.Zero) UnhookWinEvent(hook); } catch { }
                timer = null; hook = IntPtr.Zero; active = false;
            }
            if (File.Exists(StateFile)) Restore();
        }

        /// <summary>Gives the taskbar back (original auto-hide state, visible). Safe from any process.</summary>
        public static void Restore()
        {
            try
            {
                if (active)
                {
                    try { if (timer != null) timer.Stop(); } catch { }
                    try { if (hook != IntPtr.Zero) UnhookWinEvent(hook); } catch { }
                    timer = null; hook = IntPtr.Zero; active = false;
                }
                int original = -1;
                try { if (File.Exists(StateFile)) int.TryParse(File.ReadAllText(StateFile).Trim(), out original); } catch { }
                if (original >= 0) SetState(original);
                foreach (var h in Windows()) ShowWindow(h, SW_SHOWNA);
                try { File.Delete(StateFile); } catch { }
                Log.Info("Barra de tarefas restaurada");
            }
            catch (Exception ex) { Log.Error("Restaurar barra de tarefas", ex); }
        }
    }
}
