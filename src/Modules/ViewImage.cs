// ViewDeck의 그림 읽기: Windows 코덱(WIC)으로 읽어 화면용 비트맵을 만든다. 전용 스레드가 앞뒤 그림을 미리 읽어 둔다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SGCtoys
{
    class Pic
    {
        public string Path, Error, Format = ""; public BitmapSource Src; public ViewAnim Anim; public int W, H; public bool Alpha; public long Size; public DateTime Stamp;
        public readonly List<string> Info = new List<string>(); // 찍은 날짜, 카메라 등
        public Bitmap Fit; public Rectangle FitFor; // 창 크기에 맞춰 미리 줄여 둔 것 (FitFor: 그때의 그림 크기)
        public long Bytes { get { return Anim != null ? Anim.Bytes : (long)W * H * 4; } }

        public void Turn(int turns) // 화면에서 돌리기
        {
            Fit = null; if (Anim != null) { Anim.Turns = (Anim.Turns + turns) % 4; W = Anim.Size.Width; H = Anim.Size.Height; return; }
            if (Src == null) return; Src = Hold(new TransformedBitmap(Src, new RotateTransform(90 * turns))); W = Src.PixelWidth; H = Src.PixelHeight;
        }
        public static BitmapSource Hold(BitmapSource s) { var c = new CachedBitmap(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); c.Freeze(); return c; }

        // 그림 전체나 일부(crop)를 w×h로
        public Bitmap Scale(Rectangle crop, int w, int h)
        {
            BitmapSource s = Src; if (crop != new Rectangle(0, 0, W, H)) s = new CroppedBitmap(s, new System.Windows.Int32Rect(crop.X, crop.Y, crop.Width, crop.Height));
            if (w != crop.Width || h != crop.Height) s = new TransformedBitmap(s, new ScaleTransform(w / (double)crop.Width, h / (double)crop.Height));
            var b = new Bitmap(Math.Max(1, s.PixelWidth), Math.Max(1, s.PixelHeight), Alpha ? System.Drawing.Imaging.PixelFormat.Format32bppPArgb : System.Drawing.Imaging.PixelFormat.Format32bppRgb); var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, b.PixelFormat);
            try { s.CopyPixels(System.Windows.Int32Rect.Empty, d.Scan0, d.Stride * d.Height, d.Stride); } finally { b.UnlockBits(d); } return b;
        }

        static BitmapDecoder Decode(byte[] b) { return BitmapDecoder.Create(new MemoryStream(b), BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None); }
        static byte[] ViaFfmpeg(string path)
        {
            string ff = Recorder.Ffmpeg(); if (ff == null) return null; using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ff, "-v quiet -nostdin -i \"" + path + "\" -frames:v 1 -c:v png -compression_level 1 -f image2pipe -") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            { LingoEngine.Bind(p); var m = new MemoryStream(); p.StandardOutput.BaseStream.CopyTo(m); p.WaitForExit(); return p.ExitCode == 0 && m.Length > 0 ? m.ToArray() : null; }
        }

        public static Pic Load(string path)
        {
            var p = new Pic { Path = path };
            try
            {
                byte[] b; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { if (f.Length > 1L << 30) throw new NotSupportedException(); b = new byte[f.Length]; int n = 0, r; while (n < b.Length && (r = f.Read(b, n, b.Length - n)) > 0) n += r; } // 파일을 잡고 있지 않는다
                p.Size = b.Length; p.Stamp = File.GetLastWriteTimeUtc(path); string kind = ViewRotate.Kind(b); p.Format = kind == "" ? System.IO.Path.GetExtension(path).TrimStart('.').ToUpperInvariant() : kind == "jpg" ? "JPEG" : kind.ToUpperInvariant();
                if (kind == "gif" && (p.Anim = ViewAnim.Gif(b)) != null) { p.W = p.Anim.Size.Width; p.H = p.Anim.Size.Height; p.Alpha = true; return p; }
                BitmapDecoder dec; try { dec = Decode(b); }
                catch (Exception) { if (kind != "webp" && kind != "avif" && kind != "heic") throw; b = ViaFfmpeg(path); if (b == null) throw; kind = "png"; dec = Decode(b); } // 이 PC의 Windows에 그 형식의 코덱이 없을 때
                if (kind == "webp" && dec.Frames.Count > 1) { p.Anim = ViewAnim.Webp(b, dec); p.W = p.Anim.Size.Width; p.H = p.Anim.Size.Height; p.Alpha = true; return p; }
                var fr = dec.Frames[0]; if (kind == "") foreach (var x in dec.Frames) if (x.PixelWidth > fr.PixelWidth || (x.PixelWidth == fr.PixelWidth && x.Format.BitsPerPixel > fr.Format.BitsPerPixel)) fr = x; // ico는 가장 큰 것
                BitmapSource s = fr; p.Alpha = HasAlpha(fr); var want = p.Alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32; var icc = Profile(fr);
                if (icc != null) try { s = Hold(new ColorConvertedBitmap(fr, icc, new ColorContext(PixelFormats.Bgra32), want)); } catch (Exception) { s = fr; } // 넓은 색 영역 사진(아이폰 등)을 화면 색으로
                if (s.Format != want) s = new FormatConvertedBitmap(s, want, null, 0);
                int o = 1; try { var m = fr.Metadata as BitmapMetadata; if (m != null) { if (kind != "heic" && kind != "avif" && kind != "png") o = Orientation(m); p.Exif(m); } } catch (Exception) { }
                if (o != 1) { var g = new TransformGroup(); if (o == 2 || o == 5 || o == 7) g.Children.Add(new ScaleTransform(-1, 1)); if (o == 4) g.Children.Add(new ScaleTransform(1, -1)); int a = o == 3 ? 180 : o == 6 || o == 7 ? 90 : o == 8 || o == 5 ? 270 : 0; if (a != 0) g.Children.Add(new RotateTransform(a)); s = new TransformedBitmap(s, g); }
                p.Src = Hold(s); p.W = p.Src.PixelWidth; p.H = p.Src.PixelHeight;
            }
            catch (FileNotFoundException) { p.Error = "파일이 없어졌어요"; } catch (DirectoryNotFoundException) { p.Error = "폴더가 없어졌어요"; } catch (UnauthorizedAccessException) { p.Error = "이 파일을 볼 권한이 없어요"; }
            catch (OutOfMemoryException) { p.Error = "그림이 너무 커서 열지 못했어요"; }
            catch (Exception) { p.Error = p.Size == 0 ? "파일을 읽지 못했어요" : "이 파일은 열 수 없어요. 깨졌거나 모르는 형식이에요"; }
            return p;
        }
        static bool HasAlpha(BitmapFrame f)
        {
            if (f.Format == PixelFormats.Bgra32 || f.Format == PixelFormats.Pbgra32 || f.Format == PixelFormats.Rgba64 || f.Format == PixelFormats.Prgba64 || f.Format == PixelFormats.Rgba128Float || f.Format == PixelFormats.Prgba128Float) return true;
            if (f.Palette != null) foreach (var c in f.Palette.Colors) if (c.A < 255) return true; return false;
        }
        static ColorContext Profile(BitmapFrame f)
        {
            try { var l = f.ColorContexts; if (l == null || l.Count == 0) return null; using (var s = l[0].OpenProfileStream()) { var b = new byte[Math.Min(s.Length, 4096)]; int n = s.Read(b, 0, b.Length); string t = System.Text.Encoding.ASCII.GetString(b, 0, n).Replace("\0", ""); return t.Contains("sRGB") ? null : l[0]; } } catch (Exception) { return null; }
        }
        static int Orientation(BitmapMetadata m) { try { object v = m.GetQuery("System.Photo.Orientation"); int o = v == null ? 1 : Convert.ToInt32(v); return o >= 1 && o <= 8 ? o : 1; } catch (Exception) { return 1; } }
        static object Q(BitmapMetadata m, string q) { try { return m.GetQuery(q); } catch (Exception) { return null; } }
        static object X(BitmapMetadata m, string q, int tag) { object v = Q(m, q) ?? Q(m, "/app1/ifd/exif/{ushort=" + tag + "}") ?? Q(m, "/ifd/exif/{ushort=" + tag + "}"); return v is double || v is float || v is ushort || v is uint ? v : null; } // 이름으로는 비어 나오는 파일이 있다
        void Exif(BitmapMetadata m)
        {
            try { DateTime t; if (!string.IsNullOrEmpty(m.DateTaken) && DateTime.TryParse(m.DateTaken, out t)) Info.Add(t.ToString("yyyy-MM-dd HH:mm")); } catch (Exception) { }
            string cam = ((Q(m, "System.Photo.CameraManufacturer") as string ?? "").Trim() + " " + (Q(m, "System.Photo.CameraModel") as string ?? "").Trim()).Trim(); if (cam.Length > 0) Info.Add(cam);
            var e = new List<string>(); object v; if ((v = X(m, "System.Photo.FNumber", 33437)) != null) e.Add("f/" + Convert.ToDouble(v).ToString("0.#")); if ((v = X(m, "System.Photo.ExposureTime", 33434)) != null) { double x = Convert.ToDouble(v); if (x > 0) e.Add(x < 0.5 ? "1/" + Math.Round(1 / x) + "초" : x.ToString("0.#") + "초"); }
            if ((v = Q(m, "System.Photo.ISOSpeed")) != null) e.Add("ISO " + v); if ((v = X(m, "System.Photo.FocalLength", 37386)) != null) e.Add(Convert.ToDouble(v).ToString("0.#") + "mm"); if (e.Count > 0) Info.Add(string.Join("  ", e.ToArray()));
        }
    }

    // 움직이는 그림. 화면 스레드에서만 쓴다
    class ViewAnim : IDisposable
    {
        Image gif; Bitmap[] frames; int[] delay; Size size; int at; public int Turns; public long Bytes;
        public Size Size { get { return Turns % 2 == 0 ? size : new Size(size.Height, size.Width); } }
        public int Delay { get { return delay[at]; } }
        public void Next() { at = (at + 1) % delay.Length; }
        public void Dispose() { if (gif != null) gif.Dispose(); if (frames != null) foreach (var f in frames) f.Dispose(); }
        public void Draw(Graphics g, Rectangle r)
        {
            Image i = gif; if (frames != null) i = frames[at]; else gif.SelectActiveFrame(FrameDimension.Time, at); var st = g.Save(); g.TranslateTransform(r.X + r.Width / 2f, r.Y + r.Height / 2f); g.RotateTransform(90 * Turns);
            float w = Turns % 2 == 0 ? r.Width : r.Height, h = Turns % 2 == 0 ? r.Height : r.Width; g.DrawImage(i, new RectangleF(-w / 2, -h / 2, w, h), new RectangleF(0, 0, size.Width, size.Height), GraphicsUnit.Pixel); g.Restore(st);
        }
        public static ViewAnim Gif(byte[] b) // 한 장짜리면 null
        {
            var im = Image.FromStream(new MemoryStream(b)); int n = im.GetFrameCount(FrameDimension.Time); if (n < 2) { im.Dispose(); return null; }
            var a = new ViewAnim { gif = im, size = im.Size, delay = new int[n], Bytes = b.Length + im.Width * im.Height * 4L }; byte[] d = null; try { d = im.GetPropertyItem(0x5100).Value; } catch (ArgumentException) { }
            for (int i = 0; i < n; i++) { int t = d != null && d.Length >= i * 4 + 4 ? BitConverter.ToInt32(d, i * 4) * 10 : 100; a.delay[i] = t < 20 ? 100 : t; } return a; // 브라우저처럼 0~10ms는 100ms로
        }
        public static ViewAnim Webp(byte[] b, BitmapDecoder dec)
        {
            // 장마다 자리·시간·겹치는 방식은 파일에서 직접 읽는다 (ANMF)
            int W = 1 + (b[24] | b[25] << 8 | b[26] << 16), H = 1 + (b[27] | b[28] << 8 | b[29] << 16); var a = new ViewAnim { size = new Size(W, H) }; var fs = new List<Bitmap>(); var ds = new List<int>(); var canvas = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); int k = 0;
            using (canvas) using (var g = Graphics.FromImage(canvas))
                for (int i = 12; i + 24 <= b.Length && k < dec.Frames.Count && (long)W * H * 4 * (k + 1) < 1500L << 20;)
                {
                    int n = BitConverter.ToInt32(b, i + 4); if (n < 0) break;
                    if (b[i] == 'A' && b[i + 1] == 'N' && b[i + 2] == 'M' && b[i + 3] == 'F')
                    {
                        int q = i + 8, x = 2 * (b[q] | b[q + 1] << 8 | b[q + 2] << 16), y = 2 * (b[q + 3] | b[q + 4] << 8 | b[q + 5] << 16), w = 1 + (b[q + 6] | b[q + 7] << 8 | b[q + 8] << 16), h = 1 + (b[q + 9] | b[q + 10] << 8 | b[q + 11] << 16), t = b[q + 12] | b[q + 13] << 8 | b[q + 14] << 16, f = b[q + 15];
                        BitmapSource s = new FormatConvertedBitmap(dec.Frames[k++], PixelFormats.Pbgra32, null, 0); bool whole = s.PixelWidth == W && s.PixelHeight == H; using (var o = new Bitmap(s.PixelWidth, s.PixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                        {
                            var d = o.LockBits(new Rectangle(0, 0, o.Width, o.Height), ImageLockMode.WriteOnly, o.PixelFormat); s.CopyPixels(System.Windows.Int32Rect.Empty, d.Scan0, d.Stride * d.Height, d.Stride); o.UnlockBits(d);
                            g.CompositingMode = (f & 2) != 0 ? System.Drawing.Drawing2D.CompositingMode.SourceCopy : System.Drawing.Drawing2D.CompositingMode.SourceOver; g.DrawImage(o, whole ? new Rectangle(0, 0, W, H) : new Rectangle(x, y, w, h));
                        }
                        fs.Add(new Bitmap(canvas)); ds.Add(t < 20 ? 100 : t); if ((f & 1) != 0) { g.SetClip(new Rectangle(x, y, w, h)); g.Clear(System.Drawing.Color.Transparent); g.ResetClip(); }
                    }
                    i += 8 + ((n + 1) & ~1);
                }
            a.frames = fs.ToArray(); a.delay = ds.ToArray(); a.Bytes = (long)W * H * 4 * fs.Count; return a;
        }
    }

    // 지금 그림을 먼저, 그다음 앞뒤 그림을 미리 읽는 스레드 하나
    class ViewLoader
    {
        readonly object gate = new object(); readonly Dictionary<string, Pic> have = new Dictionary<string, Pic>(StringComparer.OrdinalIgnoreCase); List<string> want = new List<string>(); Size view; bool stop; readonly Action<Pic> ready; public Action<string> Before = delegate { }; // 읽기 전에: 돌려서 저장하는 중인 파일이면 끝날 때까지 기다린다
        public ViewLoader(Action<Pic> ready) { this.ready = ready; var t = new Thread(Run) { IsBackground = true, Name = "ViewDeck loader" }; t.SetApartmentState(ApartmentState.MTA); t.Start(); }
        public void Stop() { lock (gate) { stop = true; Monitor.PulseAll(gate); } }
        // 앞에 있을수록 급한 것. 있으면 바로 돌려준다
        public Pic Ask(List<string> paths, Size v) { lock (gate) { want = paths; view = v; Monitor.PulseAll(gate); Pic p; return have.TryGetValue(paths[0], out p) ? p : null; } }
        public void Forget(string path) { lock (gate) have.Remove(path); }
        public static Size FitSize(int w, int h, Size v) { double z = Math.Min(v.Width / (double)w, v.Height / (double)h); return new Size(Math.Max(1, (int)Math.Round(w * z)), Math.Max(1, (int)Math.Round(h * z))); }
        void Run()
        {
            while (true)
            {
                string job = null; Size v;
                lock (gate)
                {
                    while (!stop)
                    {
                        long sum = 0; for (int i = 0; i < want.Count && job == null; i++) { Pic q; if (have.TryGetValue(want[i], out q)) sum += q.Bytes; else if (i == 0 || sum < 180L << 20) job = want[i]; else break; }
                        if (job != null) break; Monitor.Wait(gate);
                    }
                    if (stop) return; v = view;
                    foreach (var k in new List<string>(have.Keys)) if (!want.Contains(k)) have.Remove(k); // 멀어진 그림은 놓아준다 (화면에 떠 있는 것은 창이 들고 있음)
                }
                Before(job); var p = Pic.Load(job); if (p.Src != null && v.Width > 0) try { var z = FitSize(p.W, p.H, v); p.Fit = p.Scale(new Rectangle(0, 0, p.W, p.H), z.Width, z.Height); p.FitFor = new Rectangle(Point.Empty, z); } catch (Exception) { p.Fit = null; }
                lock (gate) { if (stop) return; have[job] = p; } ready(p); if (p.Bytes > 60 << 20) GC.Collect();
            }
        }
    }
}
