// VTZ Start - Windows key / Start button interception.
// No DLL injection: two user-mode low-level hooks on their own thread. If VTZ Start exits or crashes, Windows removes
// the hooks automatically and the native Start menu works again — nothing in the system is modified.
// The lone-Win trick (replaying the key-up behind the unassigned VK 0xE8) is the same one used by AutoHotkey and Nexo (MIT).
using System;
using System.Runtime.InteropServices;
using System.Threading;
using WF = System.Windows.Forms;

namespace VTZStart
{
    internal sealed class InputHooks : IDisposable
    {
        public volatile bool WinKey = true, StartButton = true, AltHotkey = true, GamingPassthrough = true, Paused;
        public Action OnToggle;        // called on the hook thread; the receiver must marshal to the UI thread
        public Action OnEmergency;

        Thread thread; uint threadId;
        IntPtr kbHook, msHook;
        Native.HookProc kbProc, msProc; // kept alive: the GC must not collect delegates the OS calls
        bool winDown, combo, ctrl, alt, shift, eatLeftUp;
        public volatile bool Installed;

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
                ready.Set();
                Native.MSG msg;
                while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg); }
                if (kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(kbHook);
                if (msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(msHook);
                kbHook = msHook = IntPtr.Zero; Installed = false;
            });
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.AboveNormal; // hooks must answer fast or Windows drops them
            thread.Name = "VTZ hooks";
            thread.Start();
            ready.WaitOne(2000);
            Log.Info("Hooks instalados: " + Installed);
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

        IntPtr KeyboardProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0)
                {
                    var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.KBDLLHOOKSTRUCT));
                    if (k.dwExtraInfo != Native.InputMarker)
                    {
                        int m = w.ToInt32();
                        bool down = m == Native.WM_KEYDOWN || m == Native.WM_SYSKEYDOWN, up = m == Native.WM_KEYUP || m == Native.WM_SYSKEYUP;
                        uint vk = k.vkCode;
                        if (vk == 0xA2 || vk == 0xA3 || vk == 0x11) { if (down) ctrl = true; else if (up) ctrl = false; }
                        if (vk == 0xA4 || vk == 0xA5 || vk == 0x12) { if (down) alt = true; else if (up) alt = false; }
                        if (vk == 0xA0 || vk == 0xA1 || vk == 0x10) { if (down) shift = true; else if (up) shift = false; }

                        // Emergency: Ctrl+Alt+Shift+F12 always works, even when paused.
                        if (down && vk == 0x7B && ctrl && alt && shift) { Fire(OnEmergency); return (IntPtr)1; }

                        if (!Paused)
                        {
                            if (AltHotkey && down && vk == 0x20 && ctrl && alt && !shift) { Fire(OnToggle); return (IntPtr)1; }

                            bool isWin = vk == Native.VK_LWIN || vk == Native.VK_RWIN;
                            if (WinKey && isWin)
                            {
                                if (down) { if (!winDown) { winDown = true; combo = false; } }
                                else if (up)
                                {
                                    bool solo = winDown && !combo;
                                    winDown = false;
                                    if (solo && !(GamingPassthrough && Fullscreen.Now()))
                                    {
                                        // Swallow the release and replay it behind a dummy key: Windows sees "Win + key"
                                        // and does not open its own menu. Win+E, Win+D, Win+R... are never touched.
                                        var inputs = new[] { Native.Key(0xE8, false), Native.Key(0xE8, true), Native.Key((ushort)vk, true) };
                                        Native.SendInput(3, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
                                        Fire(OnToggle);
                                        return (IntPtr)1;
                                    }
                                }
                            }
                            else if (down && winDown) combo = true;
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
                if (code >= 0 && !Paused)
                {
                    int m = w.ToInt32();
                    if (m == Native.WM_LBUTTONDOWN || m == Native.WM_LBUTTONUP || m == 0x204 || m == 0x207)
                    {
                        if (winDown) combo = true; // Win + click is a combination, not a lone Win press
                        if (m == Native.WM_LBUTTONUP && eatLeftUp) { eatLeftUp = false; return (IntPtr)1; }
                        if (m == Native.WM_LBUTTONDOWN && StartButton)
                        {
                            var ms = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.MSLLHOOKSTRUCT));
                            if ((ms.flags & 1) == 0 && IsStartButton(ms.pt) && !(GamingPassthrough && Fullscreen.Now()))
                            {
                                eatLeftUp = true;
                                Fire(OnToggle);
                                return (IntPtr)1;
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
