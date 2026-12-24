// RecDeck 녹화 엔진: 설치된 FFmpeg(8.1 이상, gfxcapture)로 화면 영역을 mp4로 저장한다. 워터마크·시간 제한 없음.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    class Recorder
    {
        public string FilePath { get; private set; }
        public string Encoder { get; private set; }
        public Rectangle Area { get; private set; }
        public bool Cursor;                     // 마우스 포인터도 찍을지
        public event Action Started;            // 첫 장면이 잡힘 (작업 스레드에서 호출)
        public event Action<string> Finished;   // 끝남. 오류가 있으면 이유, 없으면 null
        Process ff; AudioFeeder audio; volatile bool stopping, done; string tail = "";
        readonly ManualResetEvent ended = new ManualResetEvent(false);

        // ---- FFmpeg 찾기 ----
        static string found;
        public static string Ffmpeg()
        {
            if (found != null && File.Exists(found)) return found;
            var c = new List<string> { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"ffmpeg\ffmpeg.exe") };
            try
            {
                foreach (var d in Directory.GetDirectories(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Packages"), "Gyan.FFmpeg*"))
                    foreach (var v in Directory.GetDirectories(d, "ffmpeg-*")) c.Add(Path.Combine(v, @"bin\ffmpeg.exe"));
            }
            catch { }
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) try { if (d.Length > 0) c.Add(Path.Combine(d.Trim('"'), "ffmpeg.exe")); } catch { }
            foreach (var f in c) if (File.Exists(f) && Supports(f)) return found = f;
            return null;
        }
        static bool Supports(string exe) // 화면 캡처 필터가 있는 버전인지 (옛 버전도 같이 깔려 있음)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(exe, "-hide_banner -h filter=gfxcapture") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
                { p.ErrorDataReceived += delegate { }; p.BeginErrorReadLine(); string s = p.StandardOutput.ReadToEnd(); p.WaitForExit(3000); return s.Contains("hmonitor"); }
            }
            catch { return false; }
        }

        // 한 모니터 안의 짝수 크기로 맞춘다 (H.264는 짝수만, 그래픽카드 인코더는 너무 작으면 안 됨)
        public static Rectangle Fit(Rectangle r, Rectangle mon)
        {
            r = Rectangle.Intersect(r, mon); int w = Math.Min(mon.Width, Math.Max(160, r.Width)) & ~1, h = Math.Min(mon.Height, Math.Max(96, r.Height)) & ~1;
            return new Rectangle(Math.Max(mon.Left, Math.Min(r.Left, mon.Right - w)), Math.Max(mon.Top, Math.Min(r.Top, mon.Bottom - h)), w, h);
        }

        public static string NewPath(string dir)
        {
            if (string.IsNullOrEmpty(dir)) dir = DefaultDir; Directory.CreateDirectory(dir);
            string b = Path.Combine(dir, "Rec_" + DateTime.Now.ToString("yyyyMMdd_HHmmss")), f = b + ".mp4"; for (int i = 2; File.Exists(f); i++) f = b + "_" + i + ".mp4"; return f;
        }
        public static string DefaultDir { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }

        public void Start(Rectangle r, string path, int fps, bool sound, bool mic)
        {
            var mon = Screen.FromRectangle(r).Bounds; Area = r = Fit(r, mon); FilePath = path;
            new Thread(() =>
            {
                string err = null;
                try
                {
                    string exe = Ffmpeg(); if (exe == null) throw new InvalidOperationException("화면 녹화를 지원하는 FFmpeg(8.1 이상)를 찾지 못했어요.");
                    // 그래픽카드 인코더가 안 되면(드라이버 문제 등) CPU 인코더로 한 번 더
                    if (!Run(exe, r, mon, fps, sound, mic, true) && !stopping && !Run(exe, r, mon, fps, sound, mic, false) && !stopping) throw new InvalidOperationException(tail);
                    if (unexpected) err = "녹화가 도중에 멈췄어요. " + tail;
                }
                catch (Exception e) { err = e.Message; }
                done = true; ended.Set(); var h = Finished; if (h != null) h(err);
            }) { IsBackground = true, Name = "RecDeck" }.Start();
        }
        bool unexpected;
        const long FirstFrameDelay = 450000; // 첫 장면이 화면에 뜬 뒤 필터에 닿기까지 45ms쯤 (번쩍임·시험음으로 측정)

        // 첫 장면을 잡았으면 끝날 때까지 기다렸다 true, 시작도 못 했으면 false
        bool Run(string exe, Rectangle r, Rectangle mon, int fps, bool sound, bool mic, bool gpu)
        {
            Encoder = gpu ? "h264_nvenc" : "libx264"; var ci = CultureInfo.InvariantCulture; bool aud = sound || mic; string name = "SGCtoysRec_" + Guid.NewGuid().ToString("N");
            var hm = MonitorFromPoint(new Point(r.Left + r.Width / 2, r.Top + r.Height / 2), 2);
            string g = string.Format(ci, "gfxcapture=hmonitor={0}:crop_left={1}:crop_top={2}:crop_right={3}:crop_bottom={4}:max_framerate={5}:capture_cursor={6},", hm.ToInt64(), r.Left - mon.Left, r.Top - mon.Top, mon.Right - r.Right, mon.Bottom - r.Bottom, fps, Cursor ? 1 : 0)
                + @"setpts='PTS-STARTPTS+0*if(eq(N\,0)\,print(time(0)\,16)\,0)'," // 첫 장면의 시각을 찍게 해 소리의 0초를 거기에 맞춘다
                + "hwdownload,format=bgra,scale=out_color_matrix=bt709:out_range=tv,format=nv12,setparams=colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv,fps=" + fps + "[v]";
            string args = "-hide_banner -loglevel error -y " + (aud ? "-thread_queue_size 1024 -f f32le -ar 48000 -ac 2 -probesize 32 -analyzeduration 0 -i \\\\.\\pipe\\" + name + " " : "")
                + "-filter_complex \"" + g + "\" -map [v] " + (aud ? "-map 0:a -c:a " + (gpu ? "aac_mf" : "aac") + " -b:a 320k " /* 기본 aac는 320k로 해도 240~270k만 나와서 Windows 인코더 */ : "")
                + (gpu ? "-c:v h264_nvenc -preset p4 -rc vbr -cq 23 -b:v 0 " : "-c:v libx264 -preset veryfast -crf 21 ") + "-g " + fps * 2
                + " -movflags +hybrid_fragmented -frag_duration 1000000 -flush_packets 1 \"" + FilePath + "\""; // 도중에 꺼져도 1초 전까지는 열리는 mp4 (끝나면 일반 mp4가 됨)
            using (var pipe = aud ? new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 1 << 20) : null)
            {
                var p = ff = new Process { StartInfo = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true } };
                var first = new ManualResetEvent(false); long t0 = 0; bool got = false;
                p.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data == null) return; var m = got ? Match.Empty : Regex.Match(e.Data, @"\] (\d{9,}\.\d+)");
                    if (m.Success) { t0 = AudioFeeder.Now - (UnixNow() - (long)(double.Parse(m.Groups[1].Value, ci) * 1e7)) - FirstFrameDelay; got = true; first.Set(); }
                    else if (e.Data.Length > 0) tail = Regex.Replace(e.Data, @"^\[[^\]]*\] ", "");
                };
                IAsyncResult wait = pipe != null ? pipe.BeginWaitForConnection(null, null) : null;
                p.Start(); LingoEngine.Bind(p); p.BeginErrorReadLine();
                var w = Stopwatch.StartNew(); bool connected = pipe == null;
                while (!got)
                {
                    if (!connected && wait.IsCompleted) { pipe.EndWaitForConnection(wait); connected = true; audio = new AudioFeeder(pipe, sound, mic); }
                    if (p.HasExited) { p.WaitForExit(); if (got) break; EndAudio(); return false; }
                    if (w.ElapsedMilliseconds > 12000 || (stopping && w.ElapsedMilliseconds > 3000)) { tail = "화면을 잡지 못했어요."; Kill(p); EndAudio(); return false; }
                    first.WaitOne(20);
                }
                if (audio != null) audio.Begin(t0);
                var h = Started; if (h != null) h();
                while (!p.WaitForExit(100)) if (stopping) { Quit(p); break; }
                unexpected = !stopping; EndAudio(); return true;
            }
        }
        void EndAudio() { var a = audio; audio = null; if (a != null) a.Stop(); }
        static void Kill(Process p) { try { p.Kill(); p.WaitForExit(2000); } catch { } }
        static void Quit(Process p)
        {
            Thread.Sleep(150); // 0.1초 늦게 쓰는 소리까지 담고 끝낸다
            try { p.StandardInput.Write('q'); p.StandardInput.Flush(); } catch { }
            if (!p.WaitForExit(15000)) Kill(p);
        }
        public void Stop() { stopping = true; }
        public bool Done { get { return done; } }
        public bool WaitDone(int ms) { return ended.WaitOne(ms); }

        static long UnixNow() { long t; GetSystemTimePreciseAsFileTime(out t); return t - 116444736000000000L; }
        [DllImport("kernel32.dll")] static extern void GetSystemTimePreciseAsFileTime(out long t);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, int flags);
    }
}
