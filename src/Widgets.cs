// VTZ Start - data sources for widgets. Nothing here polls on its own: the menu asks only while it is open
// and only for widgets that are enabled.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VTZStart
{
    internal static class SystemStats
    {
        static long lastIdle, lastTotal;

        /// <summary>CPU % since the previous call (GetSystemTimes; no performance counters, no WMI).</summary>
        public static double Cpu()
        {
            long idle, kernel, user;
            if (!Native.GetSystemTimes(out idle, out kernel, out user)) return 0;
            long total = kernel + user; // kernel time includes idle
            long dIdle = idle - lastIdle, dTotal = total - lastTotal;
            lastIdle = idle; lastTotal = total;
            if (dTotal <= 0) return 0;
            return Math.Max(0, Math.Min(100, 100.0 * (dTotal - dIdle) / dTotal));
        }

        public static double Ram()
        {
            var m = new Native.MEMORYSTATUSEX();
            return Native.GlobalMemoryStatusEx(m) ? m.dwMemoryLoad : 0;
        }

        public static string RamText()
        {
            var m = new Native.MEMORYSTATUSEX();
            if (!Native.GlobalMemoryStatusEx(m)) return "";
            double used = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0, tot = m.ullTotalPhys / 1073741824.0;
            return used.ToString("0.0") + " / " + tot.ToString("0") + " GB";
        }

        public static double Disk(string drive, out string text)
        {
            text = "";
            try
            {
                var d = new DriveInfo(drive);
                if (!d.IsReady) return 0;
                double used = d.TotalSize - d.TotalFreeSpace;
                text = (d.TotalFreeSpace / 1073741824.0).ToString("0") + " GB livres de " + (d.TotalSize / 1073741824.0).ToString("0") + " GB";
                return 100.0 * used / d.TotalSize;
            }
            catch { return 0; }
        }
    }

    internal static class AudioVolume
    {
        static Native.IAudioEndpointVolume ep;
        static Guid ctx = Guid.Empty;

        static Native.IAudioEndpointVolume Ep()
        {
            if (ep != null) return ep;
            var en = (Native.IMMDeviceEnumerator)new Native.MMDeviceEnumeratorCom();
            Native.IMMDevice dev;
            en.GetDefaultAudioEndpoint(0 /*render*/, 1 /*multimedia*/, out dev);
            Guid iid = typeof(Native.IAudioEndpointVolume).GUID;
            object o;
            dev.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out o);
            ep = (Native.IAudioEndpointVolume)o;
            return ep;
        }

        public static bool Available { get { try { return Ep() != null; } catch { ep = null; return false; } } }

        public static double Get()
        {
            try { float v; Ep().GetMasterVolumeLevelScalar(out v); return v * 100; }
            catch { ep = null; return -1; }
        }

        public static void Set(double percent)
        {
            try { Ep().SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, percent / 100)), ref ctx); } catch { ep = null; }
        }

        public static bool Muted()
        {
            try { bool m; Ep().GetMute(out m); return m; } catch { ep = null; return false; }
        }

        public static void ToggleMute()
        {
            try { bool m; Ep().GetMute(out m); Ep().SetMute(!m, ref ctx); } catch { ep = null; }
        }

        /// <summary>The default device can change (headset plugged in): drop the cached endpoint when the menu reopens.</summary>
        public static void Reset() { ep = null; }
    }

    // Adapted from Nexo (https://github.com/VuloB1/nexo), MIT License, Copyright (c) 2026 Nexo contributors.
    // Reads Windows' media sessions (Spotify, browsers, players) through WinRT reflection, so it builds with the
    // .NET Framework compiler and needs no extra packages.
    public class MediaCtl
    {
        public class State { public bool Has, Playing; public string Title = "", Artist = "", App = ""; public byte[] Thumb; }
        class Cand { public object S, Props; public string Key, Title, Artist, App; public bool Playing; }

        const string Ns = "Windows.Media.Control.GlobalSystemMediaTransportControlsSession";
        static Type T(string n, string asm) { return Type.GetType(n + ", " + asm + ", ContentType=WindowsRuntime"); }
        static readonly Type tMgr = T(Ns + "Manager", "Windows.Media"), tProps = T(Ns + "MediaProperties", "Windows.Media");
        static readonly Type tRef = T("Windows.Storage.Streams.IRandomAccessStreamReference", "Windows.Storage");
        static readonly Type tRas = T("Windows.Storage.Streams.IRandomAccessStreamWithContentType", "Windows.Storage");
        static readonly Type tIn = T("Windows.Storage.Streams.IInputStream", "Windows.Storage");

        object mgr, selected; string selectedKey, lastKey; byte[] lastThumb; int thumbTries;
        readonly Dictionary<string, DateTime> since = new Dictionary<string, DateTime>();

        static object Call(object o, string name) { return o.GetType().GetMethod(name).Invoke(o, null); }
        static object Get(object o, string prop) { return o.GetType().GetProperty(prop).GetValue(o, null); }
        static object Await(object op, Type result)
        {
            var m = typeof(System.WindowsRuntimeSystemExtensions).GetMethods().First(x => x.Name == "AsTask" && x.IsGenericMethodDefinition
                        && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");
            var task = m.MakeGenericMethod(result).Invoke(null, new object[] { op });
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        /// <summary>Blocks on WinRT calls: call it from a worker thread.</summary>
        public State Poll()
        {
            var st = new State();
            if (tMgr == null) return st;
            try
            {
                if (mgr == null) mgr = Await(tMgr.GetMethod("RequestAsync").Invoke(null, null), tMgr);
                var cands = new List<Cand>();
                var sessions = ((System.Collections.IEnumerable)Call(mgr, "GetSessions")).Cast<object>().ToList();
                var ops = sessions.Select(s => { try { return Call(s, "TryGetMediaPropertiesAsync"); } catch { return null; } }).ToList();
                for (int i = 0; i < sessions.Count; i++)
                    try
                    {
                        var s = sessions[i];
                        var p = Await(ops[i], tProps);
                        var c = new Cand { S = s, Props = p, Title = (string)Get(p, "Title") ?? "", Artist = (string)Get(p, "Artist") ?? "" };
                        c.Playing = Get(Call(s, "GetPlaybackInfo"), "PlaybackStatus").ToString() == "Playing";
                        c.App = (Get(s, "SourceAppUserModelId") ?? "").ToString();
                        c.Key = c.App + "|" + c.Title + "|" + c.Artist;
                        cands.Add(c);
                    }
                    catch { }

                var now = DateTime.UtcNow;
                foreach (var c in cands) if (c.Playing && !since.ContainsKey(c.Key)) since[c.Key] = now;
                foreach (var k in since.Keys.ToList()) if (!cands.Any(c => c.Playing && c.Key == k)) since.Remove(k);

                var pick = cands.Where(c => c.Playing).OrderByDescending(c => since[c.Key]).FirstOrDefault()
                        ?? cands.FirstOrDefault(c => c.Key == selectedKey) ?? cands.FirstOrDefault();
                if (pick == null) { selected = null; selectedKey = lastKey = null; return st; }

                selected = pick.S; selectedKey = pick.Key;
                st.Has = true; st.Title = pick.Title; st.Artist = pick.Artist; st.Playing = pick.Playing; st.App = pick.App;
                if (pick.Key != lastKey) { lastKey = pick.Key; lastThumb = null; thumbTries = 0; }
                if (thumbTries++ < 12 || (lastThumb == null && thumbTries < 40))
                {
                    var t = ReadThumb(Get(pick.Props, "Thumbnail"));
                    if (t != null && (lastThumb == null || !t.SequenceEqual(lastThumb))) lastThumb = t;
                }
                st.Thumb = lastThumb;
            }
            catch { mgr = null; }
            return st;
        }

        static byte[] ReadThumb(object thumb)
        {
            if (thumb == null || tRef == null) return null;
            try
            {
                var ras = Await(tRef.GetMethod("OpenReadAsync").Invoke(thumb, null), tRas);
                var read = typeof(System.IO.WindowsRuntimeStreamExtensions).GetMethod("AsStreamForRead", new[] { tIn });
                using (var s = (Stream)read.Invoke(null, new[] { ras }))
                using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.Length > 0 ? ms.ToArray() : null; }
            }
            catch { return null; }
        }

        /// <summary>TryTogglePlayPauseAsync, TrySkipNextAsync, TrySkipPreviousAsync. Falls back to media keys.</summary>
        public void Send(string method)
        {
            try
            {
                var s = selected;
                if (s != null) { Call(s, method); return; }
            }
            catch { mgr = null; }
            ushort vk = method == "TrySkipNextAsync" ? (ushort)0xB0 : method == "TrySkipPreviousAsync" ? (ushort)0xB1 : (ushort)0xB3;
            Native.Tap(vk);
        }
    }
}
