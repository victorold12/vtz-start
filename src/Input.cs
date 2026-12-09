// VTZ Start - Windows key / Start button interception.
// No DLL injection: two user-mode low-level hooks on their own thread. Nothing in the system is modified: the native
// Start menu still exists (tray -> "Abrir menu nativo do Windows"), it just never opens from the Windows key while
// VTZ Start is running. The lone-Win trick (replaying the key-up behind the unassigned VK 0xE8) is the same one used
// by AutoHotkey ("MenuMaskKey") and Nexo (MIT).
using System;
using System.Runtime.InteropServices;
using System.Threading;
using WF = System.Windows.Forms;

namespace VTZStart
{
    internal sealed class InputHooks : IDisposable
    {
        // WinKey: Win opens VTZ Start. BlockNative: Win never opens the native menu (in every state: paused, games, safe mode).
        public volatile bool WinKey = true, StartButton = true, AltHotkey = true, GamingPassthrough = false, Paused;
        public volatile bool BlockNative = true, BlockCtrlEsc = false;
        public Action OnToggle;        // raised on a pool thread; the receiver must marshal to the UI thread
        public Action OnEmergency;

        Thread thread; uint threadId;
        IntPtr kbHook, msHook;
        Native.HookProc kbProc, msProc; // kept alive: the GC must not collect delegates the OS calls
        bool winDown, combo, ctrl, alt, shift, eatLeftUp, eatEscUp;
        public volatile bool Installed;
        public int Rehooks;

        public void Start()
        {
            Stop();
            var ready = new ManualResetEvent(false);
            thread = new Thread(delegate()
            {
                threadId = Native.GetCurrentThreadId();
                kbProc = KeyboardProc; msProc = MouseProc;
                IntPtr mod = Native.GetModuleHandle(null);
                kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, mod, 0);
                msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, mod, 0);
                Installed = kbHook != IntPtr.Zero;
                if (kbHook == IntPtr.Zero) Log.Error("SetWindowsHookEx (teclado) falhou: " + Marshal.GetLastWin32Error(), null);
                // Windows silently drops a low-level hook that ever answers too slowly (LowLevelHooksTimeout), and other
                // tools may hook the keyboard after us. Re-installing every 20 s keeps the hook alive and first in line.
                IntPtr timer = Native.SetTimer(IntPtr.Zero, IntPtr.Zero, 20000, IntPtr.Zero);
                ready.Set();
                Native.MSG msg;
                while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
                {
                    if (msg.message == Native.WM_TIMER && msg.hwnd == IntPtr.Zero) { Rehook(mod); continue; }
                    Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg);
                }
                Native.KillTimer(IntPtr.Zero, timer);
                if (kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(kbHook);
                if (msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(msHook);
                kbHook = msHook = IntPtr.Zero; Installed = false;
            });
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.Highest; // hooks must answer fast or Windows drops them
            thread.Name = "VTZ hooks";
            thread.Start();
            ready.WaitOne(2000);
            Log.Info("Hooks instalados: " + Installed);
        }

        void Rehook(IntPtr mod)
        {
            IntPtr nk = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, mod, 0);
            if (nk != IntPtr.Zero) { IntPtr old = kbHook; kbHook = nk; if (old != IntPtr.Zero) Native.UnhookWindowsHookEx(old); Installed = true; }
            IntPtr nm = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, mod, 0);
            if (nm != IntPtr.Zero) { IntPtr old = msHook; msHook = nm; if (old != IntPtr.Zero) Native.UnhookWindowsHookEx(old); }
            Rehooks++;
        }

        public void Stop()
        {
            if (thread == null) return;
            Native.PostThreadMessage(threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            thread.Join(1500);
            thread = null;
        }

        public void Dispose() { Stop(); }

        void Fire(Action a) { if (a != null) ThreadPool.QueueUserWorkItem(delegate { try { a(); } catch { } }); }

        static void Mask(uint vk)
        {
            var inputs = new[] { Native.Key(0xE8, false), Native.Key(0xE8, true), Native.Key((ushort)vk, true) };
            Native.SendInput(3, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        IntPtr KeyboardProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0)
                {
                    var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.KBDLLHOOKSTRUCT));
                    if (k.dwExtraInfo != Native.InputMarker) // keys we inject ourselves pass untouched
                    {
                        int m = w.ToInt32();
                        bool down = m == Native.WM_KEYDOWN || m == Native.WM_SYSKEYDOWN, up = m == Native.WM_KEYUP || m == Native.WM_SYSKEYUP;
                        uint vk = k.vkCode;
                        if (vk == 0xA2 || vk == 0xA3 || vk == 0x11) { if (down) ctrl = true; else if (up) ctrl = false; }
                        if (vk == 0xA4 || vk == 0xA5 || vk == 0x12) { if (down) alt = true; else if (up) alt = false; }
                        if (vk == 0xA0 || vk == 0xA1 || vk == 0x10) { if (down) shift = true; else if (up) shift = false; }

                        // Emergency: Ctrl+Alt+Shift+F12 always works, even when paused.
                        if (down && vk == 0x7B && ctrl && alt && shift) { Fire(OnEmergency); return (IntPtr)1; }

                        if (!Paused && AltHotkey && down && vk == 0x20 && ctrl && alt && !shift) { Fire(OnToggle); return (IntPtr)1; }

                        bool isWin = vk == Native.VK_LWIN || vk == Native.VK_RWIN;
                        if (isWin)
                        {
                            if (down) { if (!winDown) { winDown = true; combo = false; } }
                            else if (up)
                            {
                                bool solo = winDown && !combo;
                                winDown = false;
                                if (solo)
                                {
                                    bool gaming = GamingPassthrough && Fullscreen.Now();
                                    bool openVtz = WinKey && !Paused && !gaming;
                                    if (openVtz || BlockNative)
                                    {
                                        // Swallow the release and replay it behind a dummy key: Windows sees "Win + key" and
                                        // does not open its own menu. Win+E, Win+D, Win+R... are never touched.
                                        Mask(vk);
                                        if (openVtz) Fire(OnToggle);
                                        return (IntPtr)1;
                                    }
                                }
                            }
                        }
                        else if (down && winDown) combo = true;

                        // Ctrl+Esc is the other built-in way to open the native menu.
                        if (vk == 0x1B)
                        {
                            if (down && ctrl && !alt && !shift && !winDown && BlockCtrlEsc)
                            {
                                eatEscUp = true;
                                if (WinKey && !Paused && !(GamingPassthrough && Fullscreen.Now())) Fire(OnToggle);
                                return (IntPtr)1;
                            }
                            if (up && eatEscUp) { eatEscUp = false; return (IntPtr)1; }
                        }
                    }
                }
            }
            catch { }
            return Native.CallNextHookEx(kbHook, code, w, l);
        }

        IntPtr MouseProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0)
                {
                    int m = w.ToInt32();
                    if (m == Native.WM_LBUTTONDOWN || m == Native.WM_LBUTTONUP || m == 0x204 || m == 0x207)
                    {
                        if (winDown) combo = true; // Win + click is a combination, not a lone Win press
                        if (m == Native.WM_LBUTTONUP && eatLeftUp) { eatLeftUp = false; return (IntPtr)1; }
                        if (m == Native.WM_LBUTTONDOWN && StartButton)
                        {
                            var ms = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.MSLLHOOKSTRUCT));
                            if ((ms.flags & 1) == 0 && IsStartButton(ms.pt))
                            {
                                bool openVtz = !Paused && !(GamingPassthrough && Fullscreen.Now());
                                if (openVtz || BlockNative)
                                {
                                    eatLeftUp = true;
                                    if (openVtz) Fire(OnToggle);
                                    return (IntPtr)1;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return Native.CallNextHookEx(msHook, code, w, l);
        }

        /// <summary>Windows 10: the Start button is a real window of class "Start" inside Shell_TrayWnd. No polling needed.</summary>
        static bool IsStartButton(Native.POINT pt)
        {
            IntPtr h = Native.WindowFromPoint(pt);
            if (h == IntPtr.Zero) return false;
            if (Native.ClassOf(h) != "Start") return false;
            string root = Native.ClassOf(Native.GetAncestor(h, 2));
            return root == "Shell_TrayWnd" || root == "Shell_SecondaryTrayWnd";
        }

        /// <summary>Opens the real Windows Start menu on purpose (tray item). The keys carry our marker, so our own hook lets them through.</summary>
        public static void OpenNativeMenu()
        {
            var inputs = new[] { Native.Key(0x11, false), Native.Key(0x1B, false), Native.Key(0x1B, true), Native.Key(0x11, true) };
            Native.SendInput(4, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
        }
    }

    internal static class Fullscreen
    {
        /// <summary>True while a full-screen game/app/presentation is in front (Windows' own "busy" signal plus a geometry check).</summary>
        public static bool Now()
        {
            try
            {
                int state;
                if (Native.SHQueryUserNotificationState(out state) == 0 && (state == 2 || state == 3 || state == 4)) return true;
                IntPtr fg = Native.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                string cls = Native.ClassOf(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
                Native.RECT r;
                if (!Native.GetWindowRect(fg, out r)) return false;
                var scr = WF.Screen.FromHandle(fg).Bounds;
                return r.Left <= scr.Left && r.Top <= scr.Top && r.Right >= scr.Right && r.Bottom >= scr.Bottom;
            }
            catch { return false; }
        }
    }
}
