// FindDeck이 찾는 것들: 파일(SGCfind.exe에 묻는다), 프로그램, 계산·단위 변환, 최근에 연 것
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SGCtoys
{
    enum FindKind { App, File, Folder, Calc, Command, Web }
    class FindItem { public FindKind Kind; public string Title, Sub, Right, Target, Alias = "", Keys, AliasKeys, First; public string Glyph; public Action Run; public double Score; }

    // ---------------- 파일: 관리자 권한 도우미에게 이름만 묻는다 ----------------
    class FindClient
    {
        public static string Installed { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"SGCtoys\SGCfind.exe"); } } static string Ours { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SGCfind.exe"); } }
        public static bool HasEngine { get { return File.Exists(Installed); } }
        public static bool Outdated { get { try { var a = new FileInfo(Installed); var b = new FileInfo(Ours); return a.Exists && b.Exists && (a.Length != b.Length || a.LastWriteTimeUtc != b.LastWriteTimeUtc); } catch (Exception) { return false; } } }
        // 관리자 승인 창이 한 번 뜬다. 돌려주는 글은 잘못됐을 때의 이유
        public static string Install() { try { using (var p = Process.Start(new ProcessStartInfo(Ours, "--install " + WindowsIdentity.GetCurrent().User.Value) { UseShellExecute = true, Verb = "runas" })) { p.WaitForExit(); return p.ExitCode == 0 ? null : "설치하지 못했어요 (" + p.ExitCode + ")"; } } catch (System.ComponentModel.Win32Exception e) { return e.NativeErrorCode == 1223 ? "관리자 승인을 취소했어요." : e.Message; } }
        public static string Remove() { try { using (var p = Process.Start(new ProcessStartInfo(Ours, "--remove") { UseShellExecute = true, Verb = "runas" })) { p.WaitForExit(); return null; } } catch (System.ComponentModel.Win32Exception e) { return e.NativeErrorCode == 1223 ? "관리자 승인을 취소했어요." : e.Message; } }

        readonly object gate = new object(); readonly AutoResetEvent wake = new AutoResetEvent(false); string want; int wantId; bool started; NamedPipeClientStream pipe; BinaryReader r; static DateTime asked;
        public event Action<int, List<FindItem>, int, double> Found; // 번호, 줄, 전체 개수(-1이면 도우미가 없음), 걸린 ms
        public void Ask(int id, string q) { lock (gate) { want = q; wantId = id; if (!started) { started = true; new Thread(Loop) { IsBackground = true, Name = "FindDeck" }.Start(); } } wake.Set(); }
        void Loop()
        {
            while (true)
            {
                wake.WaitOne(); string q; int id; lock (gate) { q = want; id = wantId; want = null; } if (q == null) continue; int n = -1; double ms = 0; var l = new List<FindItem>();
                for (int i = 0; i < 2; i++) try { Connect(); if (q.Length == 0) { Send(w => w.Write((byte)9)); break; } var x = Send(w => { w.Write((byte)1); w.Write(q); w.Write((byte)5); w.Write(false); }); n = x.ReadInt32(); ms = x.ReadDouble(); lock (gate) if (want != null) break; l = Rows(200); break; } catch (Exception) { Drop(); n = -1; } // 끊겼으면 한 번 더 붙어 본다
                var f = Found; lock (gate) if (want != null) continue; if (f != null && q.Length > 0) f(id, l, n, ms);
            }
        }
        List<FindItem> Rows(int max)
        {
            var x = Send(w => { w.Write((byte)2); w.Write(0); w.Write(max); }); int c = x.ReadInt32(); var l = new List<FindItem>(c);
            for (int i = 0; i < c; i++) { string name = x.ReadString(), folder = x.ReadString(); long size = x.ReadInt64(), t = x.ReadInt64(); bool dir = x.ReadBoolean(); if (name.Length == 0) continue; l.Add(new FindItem { Kind = dir ? FindKind.Folder : FindKind.File, Title = name, Sub = folder.Length == 0 ? "디스크" : folder.Length == 2 ? folder + "\\" : folder, Target = folder.Length == 0 ? name + "\\" : folder + "\\" + name, Right = (size > 0 || !dir ? Size(size) : "") + "\t" + When(t) }); } return l;
        }
        public string Status() { try { using (var p = new NamedPipeClientStream(".", "SGCtoys.Find", PipeDirection.InOut)) { p.Connect(300); p.WriteByte(3); var b = new BinaryReader(p, Encoding.UTF8); b.ReadInt32(); string s = b.ReadString(); int n = b.ReadInt32(); b.ReadInt64(); long mem = b.ReadInt64(); return n.ToString("N0") + "개를 색인했어요. 메모리 " + (mem >> 20) + "MB" + (s.Length > 0 ? " (" + s + ")" : ""); } } catch (Exception) { return null; } }
        BinaryReader Send(Action<BinaryWriter> f) { var m = new MemoryStream(); f(new BinaryWriter(m, Encoding.UTF8)); pipe.Write(m.ToArray(), 0, (int)m.Length); int n = r.ReadInt32(); if (n < 0 || n > 1 << 26) throw new IOException(); return new BinaryReader(new MemoryStream(r.ReadBytes(n)), Encoding.UTF8); }
        void Drop() { if (pipe != null) pipe.Dispose(); pipe = null; }
        void Connect()
        {
            if (pipe != null && pipe.IsConnected) return; Drop(); var p = new NamedPipeClientStream(".", "SGCtoys.Find", PipeDirection.InOut); try { p.Connect(150); } catch (Exception) { p.Dispose(); Wake(); throw; } pipe = p; r = new BinaryReader(p, Encoding.UTF8);
        }
        public static void Wake() { if (HasEngine && DateTime.UtcNow > asked.AddSeconds(20)) { asked = DateTime.UtcNow; Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/run /tn SGCtoys_Find") { UseShellExecute = false, CreateNoWindow = true }).Dispose(); } } // 도우미가 꺼져 있으면 켠다
        public static string Size(long n) { return n < 1024 ? n + " B" : n < 1 << 20 ? (n / 1024.0).ToString("0") + " KB" : n < 1 << 30 ? (n / 1048576.0).ToString("0.#") + " MB" : (n / 1073741824.0).ToString("0.##") + " GB"; }
        static string When(long ft) { if (ft <= 0) return ""; var t = DateTime.FromFileTime(ft); var d = DateTime.Today - t.Date; return d.Days == 0 ? "오늘 " + t.ToString("HH:mm") : d.Days == 1 ? "어제" : t.Year == DateTime.Today.Year ? t.ToString("M월 d일") : t.ToString("yyyy. M. d."); }
    }

    // ---------------- 프로그램: 시작 메뉴에 있는 것 전부 (스토어 앱 포함) ----------------
    static class FindApps
    {
        public static volatile FindItem[] All = new FindItem[0]; static DateTime at; static int busy;
        public static void Refresh() { if (DateTime.UtcNow < at.AddMinutes(5) || Interlocked.Exchange(ref busy, 1) == 1) return; var t = new Thread(() => { try { Load(); at = DateTime.UtcNow; } catch (Exception e) { SgcApp.StartLog("find apps: " + e.Message); } finally { busy = 0; } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        static void Load()
        {
            var l = new List<FindItem>(); dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic items = sh.NameSpace("shell:AppsFolder").Items(); int n = items.Count;
            for (int i = 0; i < n; i++) { dynamic it = items.Item(i); string name = it.Name, path = it.Path, exe = null; if (string.IsNullOrEmpty(name) || path.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue; try { exe = it.ExtendedProperty("System.Link.TargetParsingPath") as string; } catch (Exception) { } string low = name.ToLowerInvariant(), ext = ""; try { ext = Path.GetExtension(exe ?? "").ToLowerInvariant(); } catch (ArgumentException) { } double s = low.Contains("uninstall") || low.Contains("제거") || low.Contains("readme") || low.Contains("release notes") || ext == ".chm" || ext == ".url" || ext == ".html" || ext == ".pdf" || ext == ".txt" ? -40 : 0; string alias = Nick(name); try { if (alias.Length == 0 && !low.StartsWith("chrome_proxy")) { alias = Path.GetFileNameWithoutExtension(exe ?? ""); if (alias == "chrome_proxy" || alias == "msedge_proxy") alias = ""; } } catch (ArgumentException) { } l.Add(Make(FindKind.App, name, "프로그램", "shell:AppsFolder\\" + path, alias, s)); }
            All = l.ToArray();
        }
        public static FindItem Make(FindKind k, string name, string sub, string target, string alias, double score) { return new FindItem { Kind = k, Title = name, Sub = sub, Target = target, Alias = alias ?? "", Score = score, Keys = Hangul.Keys(name), AliasKeys = (alias ?? "").ToLowerInvariant(), First = Hangul.First(name) }; }

        // 이름 앞·낱말 앞·머리글자·초성·한영을 잘못 친 것까지 맞춰 본다. 0이면 아님
        public static double Match(FindItem a, string q)
        {
            string low = q.Trim().ToLowerInvariant(), n = a.Title.ToLowerInvariant(); if (low.Length == 0) return 0; double s = Part(n, low); if (low.Length > 1) s = Math.Max(s, Part(a.AliasKeys, low) - 3); s = Math.Max(s, Heads(a.Title, low));
            if (Hangul.OnlyFirst(low)) { int i = a.First.IndexOf(low, StringComparison.Ordinal); if (i >= 0) s = Math.Max(s, i == 0 ? 70 : 40); }
            string k = Hangul.Keys(low); if (k.Length >= 3 || (k != low && k.Length > 1)) s = Math.Max(s, Math.Max(Part(a.Keys, k), k != low ? Part(a.AliasKeys, k) - 3 : 0) - 2); if (s <= 0 && low.IndexOf(' ') > 0) { bool all = true; foreach (var w in low.Split(' ')) if (w.Length > 0 && n.IndexOf(w, StringComparison.Ordinal) < 0) all = false; if (all) s = 40; }
            return s <= 0 ? 0 : s + a.Score - n.Length * 0.1;
        }
        // 한글로 부르는 이름
        static readonly string[] Nicks = "크롬=chrome,엣지=microsoft edge,파이어폭스=firefox,엑셀=excel,워드=word,피피티 파워포인트=powerpoint,아웃룩=outlook,원노트=onenote,팀즈=microsoft teams,카톡=카카오톡,디스코드 디코=discord,스팀=steam,스포티파이=spotify,노션=notion,슬랙=slack,줌=zoom workplace,텔레그램=telegram,피그마=figma,포토샵=adobe photoshop,일러스트레이터 일러=adobe illustrator,프리미어=adobe premiere,vscode 비주얼스튜디오코드=visual studio code,커서=cursor,클로드=claude,옵시디언=obsidian,깃허브=github desktop,블렌더=blender,오비에스=obs studio".Split(',');
        static string Nick(string name) { string n = name.ToLowerInvariant(); foreach (var x in Nicks) { int i = x.IndexOf('='); string v = x.Substring(i + 1); if (n == v || (n.StartsWith(v, StringComparison.Ordinal) && n.Length > v.Length && !char.IsLetter(n[v.Length]) && !n.Substring(v.Length).Contains("원격"))) return x.Substring(0, i); } return ""; }
        static double Part(string n, string q) { int i = n.IndexOf(q, StringComparison.Ordinal); if (i < 0) return 0; if (i == 0) return n.Length == q.Length ? 100 : 80; for (; i >= 0; i = i + 1 < n.Length ? n.IndexOf(q, i + 1, StringComparison.Ordinal) : -1) if (i > 0 && !char.IsLetterOrDigit(n[i - 1])) return 60; return q.Length > 1 ? 30 : 0; }
        static double Heads(string n, string q) { if (q.Length < 2) return 0; var b = new StringBuilder(); for (int i = 0; i < n.Length; i++) if (char.IsLetterOrDigit(n[i]) && (i == 0 || !char.IsLetterOrDigit(n[i - 1]) || (char.IsUpper(n[i]) && char.IsLower(n[i - 1])))) b.Append(char.ToLowerInvariant(n[i])); return b.ToString().StartsWith(q, StringComparison.Ordinal) ? 55 : 0; }
    }

    static class Hangul // 두벌식 자판
    {
        static readonly string[] L = "r R s e E f a q Q t T d w W c z x v g".Split(' '), V = "k o i O j p u P h hk ho hl y n nj np nl b m ml l".Split(' '), T = " r R rt s sw sg e f fr fa fq ft fx fv fg a q qt t T d w c z x v g".Split(' '), J = "r R rt s sw sg e E f fr fa fq ft fx fv fg a q Q qt t T d w W c z x v g k o i O j p u P h hk ho hl y n nj np nl b m ml l".Split(' '); const string F = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ";
        public static string Keys(string s) { var b = new StringBuilder(); foreach (char c in s) if (c >= 0xAC00 && c <= 0xD7A3) { int x = c - 0xAC00; b.Append(L[x / 588]).Append(V[x % 588 / 28]).Append(T[x % 28]); } else if (c >= 0x3131 && c <= 0x3163) b.Append(J[c - 0x3131]); else b.Append(c); return b.ToString().ToLowerInvariant(); }
        public static string First(string s) { var b = new StringBuilder(); foreach (char c in s) if (c >= 0xAC00 && c <= 0xD7A3) b.Append(F[(c - 0xAC00) / 588]); else if (c != ' ') b.Append(char.ToLowerInvariant(c)); return b.ToString(); }
        public static bool OnlyFirst(string s) { foreach (char c in s) if (c < 0x3131 || c > 0x314E) return false; return s.Length > 0; }
    }

    // ---------------- 계산기 ----------------
    class FindCalc
    {
        // "12*3" → 36. 계산할 것이 아니면 null
        public static string Eval(string q, out string shown)
        {
            shown = null; string s = q.Trim().ToLowerInvariant().Replace('×', '*').Replace('÷', '/').Replace("**", "^"); if (s.EndsWith("=")) s = s.TrimEnd('=', ' '); if (s.Length == 0 || s.Length > 200) return null; string u = Units(s, out shown); if (u != null) return u;
            if (Regex.IsMatch(s, @"^\d{2,4}-\d{1,2}(-\d{1,2})?$") || !Regex.IsMatch(s, @"\d|pi|π") || !Regex.IsMatch(s, @"[-+*/^%(!]")) return null; s = Regex.Replace(s, @"(?<=\d),(?=\d{3}(\D|$))", ""); // 1,000
            var c = new FindCalc { s = s }; double v; try { v = c.Sum(); c.Skip(); if (c.i != s.Length || c.ops == 0) return null; } catch (FormatException) { return null; } if (double.IsNaN(v)) return null; shown = q.Trim(); return double.IsInfinity(v) ? "0으로 나눌 수 없어요" : Show(v);
        }
        public static string Show(double v) { double a = Math.Abs(v); if (a != 0 && (a >= 1e15 || a < 1e-9)) return v.ToString("G10", CultureInfo.InvariantCulture); if (a < 1e-12) return "0"; return Math.Round((decimal)double.Parse(v.ToString("G14", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture), 12).ToString("#,##0.############", CultureInfo.InvariantCulture); }
        string s; int i, ops, deep; bool pct; void Skip() { while (i < s.Length && s[i] == ' ') i++; } char Peek() { Skip(); return i < s.Length ? s[i] : '\0'; }
        double Sum() { if (++deep > 60) throw new FormatException(); double a = Mul(); for (; ; ) { char c = Peek(); if (c != '+' && c != '-') { deep--; return a; } i++; ops++; double b = Mul(); if (pct) b *= a; pct = false; a = c == '+' ? a + b : a - b; } } // 200+10% = 220
        double Mul() { double a = Pow(); bool p = pct; for (; ; ) { char c = Peek(); if (c == '*' || c == '/') { i++; ops++; double b = Pow(); a = c == '*' ? a * b : a / b; p = pct = false; } else if (c == '%') { i++; ops++; char d = Peek(); if (char.IsDigit(d) || d == '(') { a = a % Pow(); p = pct = false; } else { a /= 100; p = true; } } else if (c == '(' || char.IsLetter(c)) { a *= Pow(); ops++; p = pct = false; } else { pct = p; return a; } } } // 15% 는 0.15, 17%5 는 나머지
        double Pow() { char c = Peek(); if (c == '-') { i++; return -Pow(); } if (c == '+') { i++; return Pow(); } double a = Atom(); while (Peek() == '!') { i++; ops++; if (a < 0 || a > 170 || a != Math.Floor(a)) throw new FormatException(); double f = 1; for (int k = 2; k <= a; k++) f *= k; a = f; } if (Peek() == '^') { i++; ops++; a = Math.Pow(a, Pow()); } return a; }
        double Atom()
        {
            char c = Peek(); if (c == '(') { i++; double v = Sum(); if (Peek() == ')') i++; else if (i < s.Length) throw new FormatException(); pct = false; return v; } // 닫는 괄호는 아직 안 쳤어도 된다
            int a = i; if (char.IsDigit(c) || c == '.') { while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; if (i + 1 < s.Length && s[i] == 'e' && (char.IsDigit(s[i + 1]) || (s[i + 1] == '-' && i + 2 < s.Length && char.IsDigit(s[i + 2])))) { i += 2; while (i < s.Length && char.IsDigit(s[i])) i++; } double v; if (!double.TryParse(s.Substring(a, i - a), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new FormatException(); return v; }
            while (i < s.Length && char.IsLetter(s[i])) i++; string w = s.Substring(a, i - a); if (w == "pi" || w == "π") { ops++; return Math.PI; } if (w == "e") return Math.E; if (w == "x" || w.Length == 0 || Peek() != '(') throw new FormatException(); ops++; double x = Atom();
            switch (w) { case "sqrt": return Math.Sqrt(x); case "sin": return Math.Sin(x); case "cos": return Math.Cos(x); case "tan": return Math.Tan(x); case "asin": return Math.Asin(x); case "acos": return Math.Acos(x); case "atan": return Math.Atan(x); case "ln": return Math.Log(x); case "log": return Math.Log10(x); case "exp": return Math.Exp(x); case "abs": return Math.Abs(x); case "round": return Math.Round(x, MidpointRounding.AwayFromZero); case "floor": return Math.Floor(x); case "ceil": return Math.Ceiling(x); } throw new FormatException();
        }
        // 단위: 10km → 마일, 10 km in m, 30평
        static readonly Dictionary<string, KeyValuePair<string, double>> U = MakeUnits(); static readonly Dictionary<string, string> Pair = new Dictionary<string, string> { { "km", "mi" }, { "mi", "km" }, { "mile", "km" }, { "m", "ft" }, { "ft", "m" }, { "cm", "in" }, { "in", "cm" }, { "inch", "cm" }, { "인치", "cm" }, { "mm", "in" }, { "yd", "m" }, { "kg", "lb" }, { "lb", "kg" }, { "lbs", "kg" }, { "파운드", "kg" }, { "oz", "g" }, { "g", "oz" }, { "평", "m²" }, { "m2", "평" }, { "m²", "평" }, { "제곱미터", "평" }, { "kmh", "mph" }, { "km/h", "mph" }, { "mph", "km/h" }, { "gb", "gib" }, { "c", "f" }, { "f", "c" }, { "°c", "f" }, { "°f", "c" } };
        static Dictionary<string, KeyValuePair<string, double>> MakeUnits() { var d = new Dictionary<string, KeyValuePair<string, double>>(); foreach (var g in "len:mm=.001,cm=.01,m=1,km=1000,in=.0254,inch=.0254,인치=.0254,ft=.3048,yd=.9144,mi=1609.344,mile=1609.344|mass:mg=.001,g=1,kg=1000,t=1000000,oz=28.349523125,lb=453.59237,lbs=453.59237,파운드=453.59237|area:m2=1,m²=1,제곱미터=1,평=3.305785124,km2=1000000,ha=10000,acre=4046.8564224|speed:km/h=1,kmh=1,mph=1.609344,m/s=3.6,knot=1.852|data:b=1,kb=1000,mb=1000000,gb=1000000000,tb=1000000000000,kib=1024,mib=1048576,gib=1073741824,tib=1099511627776|time:ms=.001,s=1,sec=1,초=1,min=60,분=60,h=3600,hr=3600,시간=3600,day=86400,일=86400|temp:c=1,f=1,k=1,°c=1,°f=1".Split('|')) { int c = g.IndexOf(':'); foreach (var x in g.Substring(c + 1).Split(',')) { var p = x.Split('='); d[p[0]] = new KeyValuePair<string, double>(g.Substring(0, c), double.Parse(p[1], CultureInfo.InvariantCulture)); } } return d; }
        static string Units(string s, out string shown)
        {
            shown = null; var m = Regex.Match(s, @"^(-?[\d.,]+)\s*([a-z가-힣°²/]+2?)(?:\s*(?:to|in|=|→|>|를|을)\s*([a-z가-힣°²/]+2?))?$"); if (!m.Success) return null; double v; string a = m.Groups[2].Value, b = m.Groups[3].Value; if (!double.TryParse(m.Groups[1].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null; if (b.Length == 0 && !Pair.TryGetValue(a, out b)) return null; KeyValuePair<string, double> x, y; if (!U.TryGetValue(a, out x) || !U.TryGetValue(b, out y) || x.Key != y.Key) return null; double r;
            if (x.Key == "temp") { string p = a.TrimStart('°'), q = b.TrimStart('°'); double c = p == "c" ? v : p == "f" ? (v - 32) / 1.8 : v - 273.15; r = q == "c" ? c : q == "f" ? c * 1.8 + 32 : c + 273.15; a = p == "k" ? "K" : "°" + p.ToUpper(); b = q == "k" ? "K" : "°" + q.ToUpper(); } else r = v * x.Value / y.Value; shown = m.Groups[1].Value + " " + a; return Show(double.Parse(r.ToString("G7", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)) + " " + b;
        }
    }

    // ---------------- 자주 연 것 ----------------
    static class FindHistory
    {
        class Use { public int N; public DateTime Last; public string Kind, Target, Title, Sub; } static List<Use> all; static string FileName { get { return Path.Combine(Settings.Dir, "find-history.txt"); } }
        static List<Use> Load() { if (all != null) return all; all = new List<Use>(); try { foreach (var s in File.ReadAllLines(FileName, Encoding.UTF8)) { var p = s.Split('\t'); if (p.Length == 6) all.Add(new Use { N = int.Parse(p[0]), Last = new DateTime(long.Parse(p[1])), Kind = p[2], Target = p[3], Title = p[4], Sub = p[5] }); } } catch (Exception) { } return all; }
        public static void Add(FindItem i) { if (i.Kind == FindKind.Calc || i.Kind == FindKind.Web || i.Target == null) return; var l = Load(); var u = l.Find(x => x.Target == i.Target); if (u == null) l.Add(u = new Use { Target = i.Target }); u.N++; u.Last = DateTime.Now; u.Kind = i.Kind.ToString(); u.Title = i.Title; u.Sub = i.Sub ?? ""; l.Sort((a, b) => Rate(b).CompareTo(Rate(a))); if (l.Count > 200) l.RemoveRange(200, l.Count - 200); Save(); }
        static void Save() { try { File.WriteAllLines(FileName, all.ConvertAll(x => x.N + "\t" + x.Last.Ticks + "\t" + x.Kind + "\t" + x.Target + "\t" + x.Title + "\t" + x.Sub), new UTF8Encoding(false)); } catch (Exception e) { SgcApp.StartLog("find history: " + e.Message); } }
        static double Rate(Use u) { return u.N / (1 + (DateTime.Now - u.Last).TotalDays / 7); }
        public static double Boost(string target) { var u = Load().Find(x => x.Target == target); return u == null ? 0 : Math.Min(30, 8 + 6 * Math.Log(1 + Rate(u), 2)); }
        public static List<FindItem> Best(int n) { var r = new List<FindItem>(); foreach (var u in Load()) { FindKind k; if (r.Count >= n || !Enum.TryParse(u.Kind, out k)) continue; r.Add(new FindItem { Kind = k, Title = u.Title, Sub = u.Sub, Target = u.Target }); } return r; }
        public static void Clear() { all = new List<Use>(); Save(); }
    }

    // ---------------- 아이콘 ----------------
    class FindIcons
    {
        readonly Dictionary<string, Bitmap> got = new Dictionary<string, Bitmap>(); readonly Stack<KeyValuePair<string, string>> todo = new Stack<KeyValuePair<string, string>>(); readonly HashSet<string> asked = new HashSet<string>(); readonly int px; bool started; public event Action Ready;
        public FindIcons(int px) { this.px = px; }
        public Bitmap Get(FindItem i)
        {
            string t = i.Target; if (t == null) return null; string e = ""; try { e = Path.GetExtension(t).ToLowerInvariant(); } catch (ArgumentException) { } string key = i.Kind == FindKind.App ? t : i.Kind == FindKind.Folder ? (t.Length <= 3 ? t : "<dir>") : e == ".exe" || e == ".lnk" || e == ".ico" || e == ".url" ? t : "*" + e;
            lock (todo) { Bitmap b; if (got.TryGetValue(key, out b)) return b; if (asked.Add(key)) { todo.Push(new KeyValuePair<string, string>(key, t)); if (!started) { started = true; var th = new Thread(Loop) { IsBackground = true, Name = "FindDeck icons" }; th.SetApartmentState(ApartmentState.STA); th.Start(); } Monitor.Pulse(todo); } return null; }
        }
        void Loop()
        {
            while (true)
            {
                KeyValuePair<string, string> x; lock (todo) { while (todo.Count == 0) Monitor.Wait(todo); x = todo.Pop(); if (got.Count > 600) { got.Clear(); asked.Clear(); asked.Add(x.Key); } } // 그림은 화면에서 쓰고 있을 수 있어 직접 지우지 않는다
                Bitmap b = null; try { b = Shell(x.Key == "<dir>" ? Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\System32" : x.Value, px); } catch (Exception) { } lock (todo) got[x.Key] = b; var r = Ready; if (r != null) r();
            }
        }
        internal static Bitmap Shell(string path, int px)
        {
            var id = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"); IFactory f; if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out f) != 0) return null; IntPtr h; int hr = f.GetImage(new SZ { x = px, y = px }, 4 /*아이콘만*/, out h); Marshal.ReleaseComObject(f); if (hr != 0) return null;
            try { var d = new DIB(); if (GetObject(h, Marshal.SizeOf(d), ref d) == 0 || d.bits == IntPtr.Zero || d.bpp != 32) using (var s = Image.FromHbitmap(h)) return new Bitmap(s); int w = d.w, n = Math.Abs(d.h); var row = new byte[w * 4]; bool up = d.bh > 0, raw = false; for (int y = 0; y < n && !raw; y++) { Marshal.Copy(d.bits + y * d.stride, row, 0, row.Length); for (int x = 0; x < row.Length; x += 4) if (row[x] > row[x + 3] || row[x + 1] > row[x + 3] || row[x + 2] > row[x + 3]) { raw = true; break; } } var pf = raw ? PixelFormat.Format32bppArgb : PixelFormat.Format32bppPArgb; var b = new Bitmap(w, n, pf); var l = b.LockBits(new Rectangle(0, 0, w, n), ImageLockMode.WriteOnly, pf); // 알파를 미리 곱하지 않은 아이콘도 있다
                for (int y = 0; y < n; y++) { Marshal.Copy(d.bits + (up ? n - 1 - y : y) * d.stride, row, 0, row.Length); Marshal.Copy(row, 0, l.Scan0 + y * l.Stride, row.Length); } b.UnlockBits(l); return b; } finally { DeleteObject(h); }
        }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int x, y; } [StructLayout(LayoutKind.Sequential)] struct DIB { public int type, w, h, stride; public short planes, bpp; public IntPtr bits; public int bs, bw, bh; public short bpl, bc; public int comp, size, xp, yp, used, imp, f0, f1, f2; public IntPtr sec; public int off; }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFactory { [PreserveSig] int GetImage(SZ s, int f, out IntPtr h); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid id, out IFactory f); [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int n, ref DIB d); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    }
}
