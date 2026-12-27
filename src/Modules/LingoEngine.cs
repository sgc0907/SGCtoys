// LingoDeck 번역 엔진: PC 안에서 TranslateGemma(Google)를 llama.cpp 서버로 돌린다. 글은 PC 밖으로 나가지 않는다.
// 켜는 데 몇 초(하드디스크면 30초 넘게) 걸려서 SGCtoys가 켜지면 CPU로 바로 띄워 두고 기다린다(Keep, 그래픽 메모리 0).
// 긴 글은 CPU로 느려서(초당 8토큰) 그래픽카드(메모리 4.3GB)로 바꿔 켜고, 한동안 안 쓰면 내려서 CPU 대기로 돌아간다. Keep을 끄면 쓸 때만 그래픽카드로 켠다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SGCtoys
{
    class LingoCanceled : Exception { }

    // 언어 목록과 자동 감지
    static class Lingo
    {
        // 코드, 보이는 이름, 모델에 주는 영어 이름
        public static readonly string[][] Langs = {
            new[] { "ko", "한국어", "Korean" }, new[] { "en", "영어", "English" }, new[] { "ja", "일본어", "Japanese" }, new[] { "zh", "중국어", "Chinese" },
            new[] { "es", "스페인어", "Spanish" }, new[] { "fr", "프랑스어", "French" }, new[] { "de", "독일어", "German" }, new[] { "it", "이탈리아어", "Italian" },
            new[] { "pt", "포르투갈어", "Portuguese" }, new[] { "ru", "러시아어", "Russian" }, new[] { "vi", "베트남어", "Vietnamese" }, new[] { "th", "태국어", "Thai" } };
        public static int Index(string code) { for (int i = 0; i < Langs.Length; i++) if (Langs[i][0] == code) return i; return -1; }

        static readonly string[][] Words = {
            new[] { "en", " the and of to is are you that with for this it was have be not " }, new[] { "es", " el los las que de una por con para es está como pero más del " },
            new[] { "fr", " le les des est une que pour dans pas vous je avec sur ce du nous " }, new[] { "de", " der die das und ist nicht ein eine ich mit sie zu den auf für wir " },
            new[] { "it", " il che di è per non una sono con del della gli ma questo ho " }, new[] { "pt", " o os que não uma para com você em do da é mas isso por " } };

        public static string Detect(string s)
        {
            int ko = 0, kana = 0, han = 0, cyr = 0, thai = 0, vi = 0, lat = 0;
            foreach (char c in s)
            {
                if ((c >= 0xAC00 && c <= 0xD7A3) || (c >= 0x3131 && c <= 0x318E)) ko++;
                else if (c >= 0x3041 && c <= 0x30FF && c != '・' && c != 'ー') kana++;
                else if (c >= 0x4E00 && c <= 0x9FFF) han++;
                else if (c >= 0x400 && c <= 0x4FF) cyr++;
                else if (c >= 0xE00 && c <= 0xE7F) thai++;
                else if (char.IsLetter(c)) { lat++; if ((c >= 0x1EA0 && c <= 0x1EF9) || "ăđơưĂĐƠƯ".IndexOf(c) >= 0) vi++; }
            }
            // 글자 하나에 담긴 양이 달라 한글·가나·한자는 더 크게 친다 (한국어 문장에 영어 용어가 섞인 경우)
            int cjk = ko + kana + han;
            if (cjk > 0 && cjk * 5 >= lat) return ko >= kana + han ? "ko" : kana > 0 ? "ja" : "zh";
            if (cyr > lat) return "ru"; if (thai > lat) return "th"; if (vi * 25 > lat) return "vi";
            string best = "en"; int top = 0;
            var w = Regex.Split(s.ToLowerInvariant(), @"[^\p{L}]+");
            foreach (var l in Words) { int n = 0; foreach (var x in w) if (x.Length > 0 && l[1].Contains(" " + x + " ")) n++; if (n > top) { top = n; best = l[0]; } }
            return best;
        }

        // 긴 글은 줄·문장 경계에서 나눠 차례로 번역한다. 앞뒤 공백·빈 줄은 그대로 살린다
        public static List<string> Split(string s, int max)
        {
            var r = new List<string>(); var cur = new StringBuilder();
            foreach (Match m in Regex.Matches(s, @"[^\n]*\n+|[^\n]+$"))
            {
                string line = m.Value;
                if (cur.Length > 0 && cur.Length + line.Length > max) { r.Add(cur.ToString()); cur.Length = 0; }
                while (line.Length > max)
                {
                    int cut = -1; for (int i = max - 1; i > max / 3; i--) if (".!?。！？…".IndexOf(line[i]) >= 0) { cut = i + 1; break; }
                    if (cut < 0) { cut = line.LastIndexOf(' ', max - 1); if (cut < max / 3) cut = max; }
                    if (char.IsHighSurrogate(line[cut - 1])) cut--;
                    r.Add(line.Substring(0, cut)); line = line.Substring(cut);
                }
                cur.Append(line);
            }
            if (cur.Length > 0) r.Add(cur.ToString());
            return r;
        }
    }

    static class LingoEngine
    {
        [DataContract] class Req { [DataMember] public string prompt; [DataMember] public double temperature; [DataMember] public int n_predict; [DataMember] public bool stream; [DataMember] public string[] stop; }
        [DataContract] class Res { [DataMember] public string content; [DataMember] public bool stop; }

        static readonly object gate = new object(); // 한 번에 한 번역만
        static Process server; static volatile bool ready; static string tail = ""; static int port; static string key; static DateTime last; static Timer idle; static IntPtr job;
        static volatile HttpWebRequest active; static volatile bool keep, gpu; static int fails; static DateTime retry, born;

        public static string Root { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models"); } }
        public static string Model { get { return First(Path.Combine(Root, "translate"), "*.gguf"); } }
        static string Exe { get { return First(Path.Combine(Root, "llama"), "llama-server.exe"); } }
        static string First(string dir, string pat) { try { var f = Directory.GetFiles(dir, pat, SearchOption.AllDirectories); return f.Length > 0 ? f[0] : null; } catch { return null; } }
        public static bool Ready { get { return Model != null && Exe != null; } }
        public static bool Running { get { var p = server; try { return p != null && !p.HasExited; } catch { return false; } } }

        // progress: 지금까지 번역된 전체 글. status: 준비 상황
        public static string Translate(string text, string from, string to, Func<bool> canceled, Action<string> status, Action<string> progress)
        {
            lock (gate)
            {
                if (canceled()) throw new LingoCanceled();
                bool on = Running && gpu, far = Weight(text) > 50, big = on || ((far || !keep) && Room()); // 50토큰: CPU로 8초쯤
                if (Running && !gpu && big) Kill();
                Start(canceled, status, big); status(far && !big ? "그래픽카드가 바빠서 CPU로 번역하는 중…" : "번역하는 중…");
                var all = new StringBuilder(); bool byLine = false;
                foreach (var part in Lingo.Split(text.Replace("\r\n", "\n").Replace('\r', '\n'), 1200))
                {
                    string body = part.Trim(); int a = part.IndexOf(body, StringComparison.Ordinal);
                    if (body.Length == 0) { all.Append(part); continue; }
                    all.Append(part, 0, a); int mark = all.Length;
                    if (!byLine) Piece(all, body, from, to, canceled, status, progress);
                    // 모델이 줄을 합치거나 나눴으면 줄마다 따로 다시 번역해 원문 모양을 지킨다
                    if (byLine || (body.IndexOf('\n') >= 0 && Lines(all.ToString(mark, all.Length - mark)) != Lines(body)))
                    {
                        byLine = true; // 한 번 어긋난 글은 나머지도 줄마다
                        all.Length = mark; bool first = true;
                        foreach (var line in body.Split('\n')) { if (!first) all.Append('\n'); first = false; if (line.Trim().Length > 0) Piece(all, line.Trim(), from, to, canceled, status, progress); }
                    }
                    all.Append(part, a + body.Length, part.Length - a - body.Length);
                }
                last = DateTime.UtcNow; return all.ToString();
            }
        }
        static int Lines(string s) { return s.Split('\n').Length; }

        static void Piece(StringBuilder all, string body, string from, string to, Func<bool> canceled, Action<string> status, Action<string> progress)
        {
            int mark = all.Length;
            for (int tries = 0; ; tries++)
            {
                try { all.Length = mark; One(Prompt(body, from, to), body.Length, canceled, s => { all.Append(s); progress(all.ToString()); }); break; }
                catch (Exception e)
                {   // 서버가 응답 도중 연결을 가끔 끊는다(12/24 시험: 40번 중 4번) → 그 조각만 다시
                    if (canceled()) throw new LingoCanceled();
                    if (!(e is WebException || e is IOException) || tries >= 4) throw;
                    if (tries == 2) Kill(); // 켜 둔 채 절전에서 깨는 등으로 서버가 살아만 있고 답을 못 하면 새로 켠다
                    if (!Running) Start(canceled, status, gpu);
                }
            }
            while (all.Length > mark && char.IsWhiteSpace(all[all.Length - 1])) all.Length--;
        }
        public static void Abort() { var r = active; if (r != null) try { r.Abort(); } catch { } }

        static string Prompt(string t, string from, string to)
        {
            string f = Lingo.Langs[Lingo.Index(from)][2], g = Lingo.Langs[Lingo.Index(to)][2];
            t = Regex.Replace(t, "<(start|end)_of_turn>|<bos>|<eos>", ""); // 글 속의 모델 제어 표시는 뺀다
            return "<start_of_turn>user\nYou are a professional " + f + " (" + from + ") to " + g + " (" + to + ") translator. Your goal is to accurately convey the meaning and nuances of the original " + f + " text while adhering to " + g + " grammar, vocabulary, and cultural sensitivities.\nProduce only the " + g + " translation, without any additional explanations or commentary. Please translate the following " + f + " text into " + g + ":\n\n\n" + t + "<end_of_turn>\n<start_of_turn>model\n";
        }

        static HttpWebRequest Web(string path, int timeout)
        {
            var q = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + path);
            q.Proxy = null; q.KeepAlive = false; q.Timeout = timeout; q.ReadWriteTimeout = timeout; q.Headers["Authorization"] = "Bearer " + key; q.ServicePoint.Expect100Continue = false; return q;
        }

        static void One(string prompt, int len, Func<bool> canceled, Action<string> add)
        {
            var q = Web("/completion", 60000); q.Method = "POST"; q.ContentType = "application/json"; active = q;
            try
            {
                var ms = new MemoryStream(); new DataContractJsonSerializer(typeof(Req)).WriteObject(ms, new Req { prompt = prompt, temperature = 0, n_predict = Math.Min(2200, 120 + len * 3), stream = true, stop = new[] { "<end_of_turn>" } });
                q.ContentLength = ms.Length; using (var s = q.GetRequestStream()) s.Write(ms.GetBuffer(), 0, (int)ms.Length);
                var js = new DataContractJsonSerializer(typeof(Res)); bool done = false, first = true;
                using (var r = q.GetResponse()) using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    for (string line; !done && (line = sr.ReadLine()) != null; )
                    {
                        if (canceled()) throw new LingoCanceled();
                        if (!line.StartsWith("data: {")) continue;
                        var x = (Res)js.ReadObject(new MemoryStream(Encoding.UTF8.GetBytes(line.Substring(6)))); done = x.stop;
                        string c = x.content ?? ""; if (first) c = c.TrimStart(); if (c.Length > 0) { first = false; add(c); }
                    }
                if (!done) throw new IOException("연결이 끊겼어요.");
            }
            finally { active = null; }
        }

        // 그래픽카드에 모델이 들어갈 자리가 있고 놀고 있나. 게임·다른 작업과 겹치면 서로 느려지고 CPU보다도 늦다 (12/27 잼: 540자에 47초)
        static bool Room()
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo("nvidia-smi.exe", "--query-gpu=memory.free,utilization.gpu --format=csv,noheader,nounits") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    var read = p.StandardOutput.ReadLineAsync(); if (!read.Wait(1500)) { try { p.Kill(); } catch { } return false; }
                    var v = (read.Result ?? "").Split(','); int free, use; if (v.Length < 2 || !int.TryParse(v[0].Trim(), out free) || !int.TryParse(v[1].Trim(), out use)) return true;
                    return free > 4800 && use < 70;
                }
            }
            catch { return true; } // NVIDIA가 아니면 알 수 없으니 써 본다
        }
        // 번역에 나올 대강의 토큰 수
        static double Weight(string s) { double n = 0; foreach (char c in s) n += c < 0x250 ? 0.25 : 0.6; return n; }
        static void Start(Func<bool> canceled, Action<string> status, bool big)
        {
            last = DateTime.UtcNow; if (Running && ready) return;
            status(big && keep ? "긴 글이라 그래픽카드로 번역할게요. 켜는 중…" : "번역기를 켜는 중…"); if (!Running) Launch(big); // 앞 번역이 취소돼 켜지는 중이면 그 서버를 이어서 기다린다 (안 기다리면 503)
            var p = server;
            for (var w = Stopwatch.StartNew(); ; Thread.Sleep(80))
            {
                if (canceled()) { throw new LingoCanceled(); } // 켜지던 서버는 그대로 둔다 (다음 번역이 이어서 기다림)
                if (p.HasExited) { server = null; throw new InvalidOperationException("번역기를 켜지 못했어요. " + tail); }
                if (Healthy()) break;
                if (w.ElapsedMilliseconds > 180000) { Kill(); throw new InvalidOperationException("번역기가 3분 넘게 켜지지 않아요."); }
            }
            ready = true; last = DateTime.UtcNow;
        }
        static void Launch(bool big)
        {
            gpu = big; ready = false; tail = "";
            string exe = Exe, model = Model; if (exe == null || model == null) throw new FileNotFoundException("번역 모델 파일이 없어요. (" + Root + ")");
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            key = Guid.NewGuid().ToString("N"); // 같은 PC의 다른 프로그램·웹페이지가 쓰지 못하게
            // CPU 대기는 파일을 그대로 비춰 봐서(mmap) 메모리가 모자라면 윈도우가 언제든 거둬 갈 수 있다
            // -lm dio: 파일을 바로 읽는다. 기본값(mmap)보다 0.6초 빠르고 PC 메모리를 3GB 덜 쓴다 (12/25 잼)
            var si = new ProcessStartInfo(exe, "-m \"" + model + "\"" + (big ? " -ngl 99 -lm dio" : " -ngl 0 -dev none -t 8 -tb 8") + " -c 4096 -np 1 --host 127.0.0.1 --port " + port) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe), RedirectStandardError = true, RedirectStandardOutput = true };
            si.EnvironmentVariables["LLAMA_API_KEY"] = key;
            var p = new Process { StartInfo = si };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) tail = e.Data; }; p.OutputDataReceived += delegate { };
            p.Start(); Bind(p); if (!big) try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { } // 음악·게임을 방해하지 않게
            p.BeginErrorReadLine(); p.BeginOutputReadLine(); server = p; born = DateTime.UtcNow;
            Arm(1000, 1000);
        }
        static bool Healthy() { try { using (var r = Web("/health", 2000).GetResponse()) return ((HttpWebResponse)r).StatusCode == HttpStatusCode.OK; } catch { return false; } }

        // 늘 켜 두기. 켜짐: 잠시 뒤 띄우고, 도중에 죽으면 다시 띄운다. 꺼짐: 쓰던 서버는 정한 시간이 지나면 내려간다
        public static void Keep(bool on, int wait) { if (keep == on) return; keep = on; fails = 0; retry = DateTime.MinValue; if (on) Arm(wait, 15000); }
        static void Arm(int due, int every) { lock (typeof(LingoEngine)) { if (idle == null) idle = new Timer(delegate { Tick(); }, null, due, every); else idle.Change(due, every); } }

        // 켜고 나서 처음 하는 번역은 느려서 짧은 글로 미리 한 번 돌려 둔다
        static void Prime()
        {
            if (!keep || gpu || !Monitor.TryEnter(gate)) return;
            try { One(Prompt("Hello.", "en", "ko"), 6, () => false, s => { }); } catch { } finally { Monitor.Exit(gate); }
        }
        static void Tick()
        {
            if (Running && !ready && Healthy()) { ready = true; SgcApp.StartLog("lingo: " + (gpu ? "gpu" : "cpu") + " ready in " + (int)(DateTime.UtcNow - born).TotalMilliseconds + "ms"); Prime(); }
            if (ready || !Running) Arm(15000, 15000);
            if (keep && Running && (DateTime.UtcNow - born).TotalMinutes > 2) fails = 0;
            if (Running ? keep && !gpu : !keep || DateTime.UtcNow < retry || !Ready) return;
            if (!Monitor.TryEnter(gate)) { if (!Running) Arm(1000, 15000); return; } // 막 내리는 중이면 곧 다시
            if (!Running)
            {   // 계속 죽는 PC(그래픽 메모리 부족 등)에서는 간격을 늘려 가며 다시 해 본다
                try { retry = DateTime.UtcNow.AddSeconds(Math.Min(1800, 15 << Math.Min(fails++, 7))); Launch(false); if (!keep) Kill(); }
                catch (Exception e) { SgcApp.StartLog("lingo: " + e.Message); } finally { Monitor.Exit(gate); }
                return;
            }
            try { if ((DateTime.UtcNow - last).TotalMinutes >= Math.Max(1, Settings.Current.LingoIdleMinutes)) { Kill(); if (keep) { retry = DateTime.MinValue; Arm(500, 15000); } } } finally { Monitor.Exit(gate); }
        }
        public static void Stop() { keep = false; Kill(); }
        static void Kill() { ready = false; var p = server; server = null; if (p != null) try { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } p.Dispose(); } catch { } }

        // SGCtoys가 어떻게 끝나든(강제 종료 포함) 서버도 같이 끝나게 묶는다
        public static void Bind(Process p)
        {
            lock (typeof(LingoEngine)) if (job == IntPtr.Zero)
            {
                job = CreateJobObject(IntPtr.Zero, null); int n = IntPtr.Size == 8 ? 144 : 112; var m = Marshal.AllocHGlobal(n);
                for (int i = 0; i < n; i++) Marshal.WriteByte(m, i, 0); Marshal.WriteInt32(m, 16, 0x2000 /*KILL_ON_JOB_CLOSE*/); SetInformationJobObject(job, 9, m, n); Marshal.FreeHGlobal(m);
            }
            AssignProcessToJobObject(job, p.Handle);
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string n);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr j, int c, IntPtr i, int n);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    }
}
