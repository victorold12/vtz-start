// VTZ Start - image/GIF loading with validation and memory limits, animated image control, local font library.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VTZStart
{
    public class Adjust
    {
        public double Brightness, Contrast, Saturation; // -1..1
        public bool IsIdentity { get { return Math.Abs(Brightness) < 0.001 && Math.Abs(Contrast) < 0.001 && Math.Abs(Saturation) < 0.001; } }
        public string Key { get { return Brightness.ToString("0.00") + "/" + Contrast.ToString("0.00") + "/" + Saturation.ToString("0.00"); } }
    }

    public class GifData
    {
        public List<BitmapSource> Frames = new List<BitmapSource>();
        public List<TimeSpan> Delays = new List<TimeSpan>();
    }

    internal static class ImageLoader
    {
        static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ico" };
        const long MaxFile = 64L * 1024 * 1024;
        const long MaxGifBytes = 96L * 1024 * 1024; // decoded frames budget per GIF
        static readonly Dictionary<string, WeakReference> cache = new Dictionary<string, WeakReference>();

        /// <summary>Returns null when the file is an acceptable image, otherwise a message in Portuguese.</summary>
        public static string Validate(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "arquivo não encontrado";
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (!Exts.Contains(ext)) return "formato não suportado (" + ext + ")";
                var fi = new FileInfo(path);
                if (fi.Length > MaxFile) return "arquivo maior que 64 MB";
                if (fi.Length < 16) return "arquivo vazio ou corrompido";
                var head = new byte[12];
                using (var fs = File.OpenRead(path)) fs.Read(head, 0, 12);
                bool ok = (head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47)            // PNG
                       || (head[0] == 0xFF && head[1] == 0xD8)                                                    // JPEG
                       || (head[0] == 0x47 && head[1] == 0x49 && head[2] == 0x46)                                 // GIF
                       || (head[0] == 0x42 && head[1] == 0x4D)                                                    // BMP
                       || (head[0] == 0x00 && head[1] == 0x00 && head[2] == 0x01 && head[3] == 0x00)              // ICO
                       || (head[0] == 0x52 && head[1] == 0x49 && head[2] == 0x46 && head[3] == 0x46 && head[8] == 0x57 && head[9] == 0x45 && head[10] == 0x42 && head[11] == 0x50); // WEBP
                return ok ? null : "o conteúdo não é uma imagem válida";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static bool IsGif(string path) { return Kind(path) == "gif"; }

        /// <summary>Real format from the file signature (not the extension): gif, webp, png, jpg, bmp, ico or "".</summary>
        public static string Kind(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                var h = new byte[12];
                using (var fs = File.OpenRead(path)) fs.Read(h, 0, 12);
                if (h[0] == 0x47 && h[1] == 0x49 && h[2] == 0x46) return "gif";
                if (h[0] == 0x52 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x46 && h[8] == 0x57 && h[9] == 0x45 && h[10] == 0x42 && h[11] == 0x50) return "webp";
                if (h[0] == 0x89 && h[1] == 0x50) return "png";
                if (h[0] == 0xFF && h[1] == 0xD8) return "jpg";
                if (h[0] == 0x42 && h[1] == 0x4D) return "bmp";
                if (h[0] == 0x00 && h[1] == 0x00 && h[2] == 0x01) return "ico";
            }
            catch { }
            return "";
        }

        /// <summary>Frame count without decoding pixels (1 for still images, 0 if unreadable).</summary>
        public static int FrameCount(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    return BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames.Count;
            }
            catch { return 0; }
        }

        /// <summary>Human description shown in VTZ Studio right after a file is chosen.</summary>
        public static string Describe(string path)
        {
            string kind = Kind(path);
            int frames = FrameCount(path);
            if (kind == "gif" && frames > 1) return "GIF animado · " + frames + " quadros";
            if (kind == "gif") return "GIF de 1 quadro só (sem animação)";
            if (kind == "webp" && frames > 1) return "WebP animado · " + frames + " quadros";
            if (kind == "webp") return "WebP (o Windows só lê o 1º quadro: converta para .gif para animar)";
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".gif" && kind != "gif") return "Atenção: não é um GIF de verdade (é " + kind.ToUpperInvariant() + "), por isso fica parado";
            return "Imagem estática";
        }

        /// <summary>Copies a user-picked file into the data folder so themes keep working if the original is moved.</summary>
        public static string ImportToLibrary(string path)
        {
            string err = Validate(path);
            if (err != null) throw new InvalidDataException(err);
            string name = DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Paths.SafeName(Path.GetFileName(path));
            string dest = Path.Combine(Paths.Media, name);
            File.Copy(path, dest, true);
            return Paths.Tokenize(dest);
        }

        static BitmapSource DecodeFirst(string path, int maxDim)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                BitmapSource f = dec is IconBitmapDecoder && dec.Frames.Count > 1 ? dec.Frames.OrderByDescending(x => x.PixelWidth).First() : dec.Frames[0];
                if (maxDim > 0 && Math.Max(f.PixelWidth, f.PixelHeight) > maxDim)
                {
                    double s = maxDim / (double)Math.Max(f.PixelWidth, f.PixelHeight);
                    f = new TransformedBitmap(f, new ScaleTransform(s, s));
                }
                if (f.CanFreeze) f.Freeze();
                return f;
            }
        }

        /// <summary>Static image (first frame for GIFs), downscaled to maxDim, with optional colour adjustment. Null on failure.</summary>
        public static BitmapSource LoadStatic(string path, int maxDim, Adjust adj)
        {
            if (Validate(path) != null) return null;
            string key = "S|" + path + "|" + maxDim + "|" + (adj == null ? "" : adj.Key) + "|" + File.GetLastWriteTimeUtc(path).Ticks;
            lock (cache)
            {
                WeakReference wr;
                if (cache.TryGetValue(key, out wr) && wr.IsAlive) { var hit = wr.Target as BitmapSource; if (hit != null) return hit; }
            }
            try
            {
                var bmp = DecodeFirst(path, maxDim);
                if (adj != null && !adj.IsIdentity) bmp = Apply(bmp, adj);
                lock (cache) cache[key] = new WeakReference(bmp);
                return bmp;
            }
            catch (Exception ex) { Log.Error("Imagem inválida: " + path, ex); return null; }
        }

        /// <summary>Decodes and composites every GIF frame (offsets + disposal), capped by frame count and memory.</summary>
        public static GifData LoadGif(string path, int maxDim, Adjust adj)
        {
            if (Validate(path) != null) return null;
            string key = "G|" + path + "|" + maxDim + "|" + (adj == null ? "" : adj.Key) + "|" + File.GetLastWriteTimeUtc(path).Ticks;
            lock (cache)
            {
                WeakReference wr;
                if (cache.TryGetValue(key, out wr) && wr.IsAlive) { var hit = wr.Target as GifData; if (hit != null) return hit; }
            }
            try
            {
                var data = new GifData();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    // generic decoder: real GIFs, and animated WebP where the Windows codec exposes its frames
                    var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                    int count = Math.Min(dec.Frames.Count, 400);
                    int W = dec.Frames[0].PixelWidth, H = dec.Frames[0].PixelHeight;
                    try
                    {
                        var md = dec.Metadata as BitmapMetadata;
                        if (md != null)
                        {
                            object w = md.GetQuery("/logscrdesc/Width"), h = md.GetQuery("/logscrdesc/Height");
                            if (w != null && h != null) { W = Convert.ToInt32(w); H = Convert.ToInt32(h); }
                        }
                    }
                    catch { }
                    if (W <= 0 || H <= 0) { W = dec.Frames[0].PixelWidth; H = dec.Frames[0].PixelHeight; }
                    double scale = maxDim > 0 ? Math.Min(1.0, maxDim / (double)Math.Max(W, H)) : 1.0;
                    // keep the decoded frames under the memory budget
                    while ((long)(W * scale) * (long)(H * scale) * 4L * count > MaxGifBytes && scale > 0.1) scale *= 0.85;
                    int cw = Math.Max(1, (int)(W * scale)), ch = Math.Max(1, (int)(H * scale));
                    var full = new Rect(0, 0, cw, ch);
                    BitmapSource canvas = null;
                    for (int i = 0; i < count; i++)
                    {
                        var fr = dec.Frames[i];
                        int left = 0, top = 0, disposal = 0, delay = 10;
                        try
                        {
                            var m = fr.Metadata as BitmapMetadata;
                            if (m != null)
                            {
                                object o;
                                o = m.GetQuery("/imgdesc/Left"); if (o != null) left = Convert.ToInt32(o);
                                o = m.GetQuery("/imgdesc/Top"); if (o != null) top = Convert.ToInt32(o);
                                o = m.GetQuery("/grctlext/Disposal"); if (o != null) disposal = Convert.ToInt32(o);
                                o = m.GetQuery("/grctlext/Delay"); if (o != null) delay = Convert.ToInt32(o);
                            }
                        }
                        catch { }
                        if (delay < 2) delay = 10;
                        var rect = new Rect(left * scale, top * scale, fr.PixelWidth * scale, fr.PixelHeight * scale);
                        var dv = new DrawingVisual();
                        using (var dc = dv.RenderOpen())
                        {
                            if (canvas != null) dc.DrawImage(canvas, full);
                            dc.DrawImage(fr, rect);
                        }
                        var rt = new RenderTargetBitmap(cw, ch, 96, 96, PixelFormats.Pbgra32);
                        rt.Render(dv);
                        rt.Freeze();
                        data.Frames.Add(adj != null && !adj.IsIdentity ? Apply(rt, adj) : (BitmapSource)rt);
                        data.Delays.Add(TimeSpan.FromMilliseconds(delay * 10));
                        if (disposal == 2)
                        {
                            // restore to background: previous canvas with this frame's rectangle cleared
                            var dv2 = new DrawingVisual();
                            using (var dc = dv2.RenderOpen())
                            {
                                if (canvas != null)
                                {
                                    dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(rect)));
                                    dc.DrawImage(canvas, full);
                                    dc.Pop();
                                }
                            }
                            var rt2 = new RenderTargetBitmap(cw, ch, 96, 96, PixelFormats.Pbgra32);
                            rt2.Render(dv2); rt2.Freeze();
                            canvas = rt2;
                        }
                        else if (disposal != 3) canvas = rt; // 3 = restore previous: keep old canvas
                    }
                }
                if (data.Frames.Count == 0) return null;
                Log.Info("GIF carregado: " + Path.GetFileName(path) + " · " + data.Frames.Count + " quadros · " + data.Frames[0].PixelWidth + "x" + data.Frames[0].PixelHeight);
                lock (cache) cache[key] = new WeakReference(data);
                return data;
            }
            catch (Exception ex) { Log.Error("GIF inválido: " + path, ex); return null; }
        }

        /// <summary>Brightness/contrast/saturation baked into the pixels once (no per-frame cost while displayed).</summary>
        public static BitmapSource Apply(BitmapSource src, Adjust a)
        {
            var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            conv.CopyPixels(px, stride, 0);
            double br = a.Brightness * 255 * 0.6, ct = 1 + a.Contrast * (a.Contrast > 0 ? 1.5 : 0.9), sat = 1 + a.Saturation;
            for (int i = 0; i < px.Length; i += 4)
            {
                double b = px[i], g = px[i + 1], r = px[i + 2];
                double l = 0.299 * r + 0.587 * g + 0.114 * b;
                r = l + (r - l) * sat; g = l + (g - l) * sat; b = l + (b - l) * sat;
                r = (r - 128) * ct + 128 + br; g = (g - 128) * ct + 128 + br; b = (b - 128) * ct + 128 + br;
                px[i] = (byte)Math.Max(0, Math.Min(255, b)); px[i + 1] = (byte)Math.Max(0, Math.Min(255, g)); px[i + 2] = (byte)Math.Max(0, Math.Min(255, r));
            }
            var outBmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
            outBmp.Freeze();
            return outBmp;
        }

        /// <summary>Average colour and a 5-colour palette (simple histogram over a 48px thumbnail) — used by "tema a partir de imagem".</summary>
        public static List<Color> Palette(string path, out Color average)
        {
            average = Colors.Black;
            var res = new List<Color>();
            var bmp = LoadStatic(path, 48, null);
            if (bmp == null) return res;
            var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight; var px = new byte[w * h * 4];
            conv.CopyPixels(px, w * 4, 0);
            var buckets = new Dictionary<int, int[]>();
            long sr = 0, sg = 0, sb = 0; int n = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] < 128) continue;
                int b = px[i], g = px[i + 1], r = px[i + 2];
                sr += r; sg += g; sb += b; n++;
                int k = ((r >> 5) << 6) | ((g >> 5) << 3) | (b >> 5);
                int[] acc;
                if (!buckets.TryGetValue(k, out acc)) { acc = new int[4]; buckets[k] = acc; }
                acc[0] += r; acc[1] += g; acc[2] += b; acc[3]++;
            }
            if (n == 0) return res;
            average = Color.FromRgb((byte)(sr / n), (byte)(sg / n), (byte)(sb / n));
            foreach (var kv in buckets.OrderByDescending(x => x.Value[3]).Take(5))
            {
                var v = kv.Value;
                res.Add(Color.FromRgb((byte)(v[0] / v[3]), (byte)(v[1] / v[3]), (byte)(v[2] / v[3])));
            }
            return res;
        }
    }

    /// <summary>
    /// Image that plays GIFs. Plays only while visible and while animations are allowed; when the menu is hidden the
    /// timer stops, so a closed menu costs no CPU.
    /// </summary>
    public class AnimImage : Image
    {
        GifData gif; int index; DispatcherTimer timer; double speed = 1; bool loop = true;
        public static bool AnimationsAllowed = true;

        public AnimImage()
        {
            IsVisibleChanged += delegate { Sync(); };
            Unloaded += delegate { Stop(); };
            Loaded += delegate { Sync(); };
        }

        public void SetSource(string path, int maxDim, Adjust adj, double playSpeed, bool repeat, bool animate)
        {
            Stop();
            gif = null; speed = Math.Max(0.1, playSpeed); loop = repeat;
            if (string.IsNullOrEmpty(path)) { Source = null; return; }
            string kind = ImageLoader.Kind(path);
            if (kind == "gif" || kind == "webp")
            {
                if (!animate) Log.Info("Animação desligada (modo desempenho ou modo seguro): " + Path.GetFileName(path));
                else
                {
                    gif = ImageLoader.LoadGif(path, maxDim, adj);
                    if (gif != null && gif.Frames.Count > 1) { index = 0; Source = gif.Frames[0]; Sync(); return; }
                    gif = null;
                    Log.Info("Imagem sem animação (1 quadro): " + Path.GetFileName(path));
                }
            }
            Source = ImageLoader.LoadStatic(path, maxDim, adj);
        }

        public bool IsAnimated { get { return gif != null; } }

        void Sync()
        {
            if (gif != null && IsVisible && AnimationsAllowed) Start(); else Stop();
        }

        void Start()
        {
            if (timer != null) return;
            timer = new DispatcherTimer(DispatcherPriority.Render);
            timer.Interval = Scale(gif.Delays[index]);
            timer.Tick += Tick;
            timer.Start();
        }

        TimeSpan Scale(TimeSpan t) { return TimeSpan.FromMilliseconds(Math.Max(16, t.TotalMilliseconds / speed)); }

        void Tick(object s, EventArgs e)
        {
            if (gif == null) { Stop(); return; }
            index++;
            if (index >= gif.Frames.Count) { if (!loop) { Stop(); return; } index = 0; }
            Source = gif.Frames[index];
            timer.Interval = Scale(gif.Delays[index]);
        }

        public void Stop()
        {
            if (timer == null) return;
            timer.Stop(); timer.Tick -= Tick; timer = null;
        }
    }

    /// <summary>Fonts imported by the user live in the app's own folder (no system-wide install, no admin).</summary>
    internal static class FontManager
    {
        static Dictionary<string, FontFamily> families;
        static Dictionary<string, string> files;
        static List<string> systemNames;

        public static string Validate(string path)
        {
            try
            {
                if (!File.Exists(path)) return "arquivo não encontrado";
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".ttf" && ext != ".otf") return "use arquivos .ttf ou .otf";
                var fi = new FileInfo(path);
                if (fi.Length > 30L * 1024 * 1024) return "fonte maior que 30 MB";
                var h = new byte[4];
                using (var fs = File.OpenRead(path)) fs.Read(h, 0, 4);
                bool ok = (h[0] == 0 && h[1] == 1 && h[2] == 0 && h[3] == 0) || (h[0] == 'O' && h[1] == 'T' && h[2] == 'T' && h[3] == 'O')
                       || (h[0] == 't' && h[1] == 'r' && h[2] == 'u' && h[3] == 'e') || (h[0] == 't' && h[1] == 't' && h[2] == 'c' && h[3] == 'f');
                return ok ? null : "o conteúdo não é uma fonte TrueType/OpenType";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static void Reload()
        {
            families = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
            files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var f in Directory.GetFiles(Paths.Fonts).Where(x => x.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        foreach (var fam in Fonts.GetFontFamilies(new Uri(f)))
                        {
                            string name = fam.FamilyNames.Values.FirstOrDefault() ?? fam.Source;
                            if (name.Contains("#")) name = name.Substring(name.LastIndexOf('#') + 1);
                            families[name] = fam; files[name] = f;
                        }
                    }
                    catch (Exception ex) { Log.Error("Fonte ignorada: " + f, ex); }
                }
            }
            catch (Exception ex) { Log.Error("Pasta de fontes", ex); }
        }

        /// <summary>Copies a TTF/OTF into the app font folder. Returns the family names it provides.</summary>
        public static List<string> Import(string path)
        {
            string err = Validate(path);
            if (err != null) throw new InvalidDataException(err);
            string dest = Path.Combine(Paths.Fonts, Paths.SafeName(Path.GetFileName(path)));
            if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase)) File.Copy(path, dest, true);
            var before = new HashSet<string>(Imported());
            Reload();
            var names = files.Where(kv => string.Equals(kv.Value, dest, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList();
            if (names.Count == 0) names = Imported().Where(n => !before.Contains(n)).ToList();
            return names;
        }

        public static void Remove(string family)
        {
            string f = FileFor(family);
            if (f == null) return;
            try { File.Delete(f); } catch (Exception ex) { Log.Error("Remover fonte (em uso? reinicie o app)", ex); }
            Reload();
        }

        public static IEnumerable<string> Imported() { if (families == null) Reload(); return families.Keys.OrderBy(x => x).ToList(); }

        public static string FileFor(string family)
        {
            if (families == null) Reload();
            string f;
            return family != null && files.TryGetValue(family, out f) ? f : null;
        }

        public static FontFamily Get(string name)
        {
            if (families == null) Reload();
            if (string.IsNullOrWhiteSpace(name)) return new FontFamily("Segoe UI");
            FontFamily ff;
            if (families.TryGetValue(name, out ff)) return ff;
            return new FontFamily(name + ", Segoe UI"); // fallback chain: a missing font degrades to Segoe UI
        }

        public static List<string> SystemNames()
        {
            if (systemNames == null)
            {
                try { systemNames = Fonts.SystemFontFamilies.Select(f => f.Source).Distinct().OrderBy(x => x).ToList(); }
                catch { systemNames = new List<string> { "Segoe UI" }; }
            }
            return systemNames;
        }

        public static FontWeight Weight(string w)
        {
            switch (w)
            {
                case "Light": return FontWeights.Light;
                case "Medium": return FontWeights.Medium;
                case "SemiBold": return FontWeights.SemiBold;
                case "Bold": return FontWeights.Bold;
                case "Black": return FontWeights.Black;
            }
            return FontWeights.Normal;
        }
    }
}
