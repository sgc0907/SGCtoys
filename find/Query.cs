// FindDeck 검색: 이름을 모든 코어로 훑고, 정렬해서 필요한 줄만 내준다
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SGCfind
{
    enum By { Name, Path, Size, Date, Ext, Rank }

    unsafe class Index
    {
        public readonly ReaderWriterLockSlim Lock = new ReaderWriterLockSlim(); public NamePool Names = new NamePool(); public readonly List<Volume> Vols = new List<Volume>(); // 항목 번호 = 디스크 번호 << 28 | 디스크 안 번호
        public static uint ToSec(long ft) { long s = (ft - 119600064000000000L) / 10000000; return s < 0 ? 0 : s > uint.MaxValue ? uint.MaxValue : (uint)s; } // 1980년부터 센 초
        public static long ToTicks(uint s) { return s * 10000000L + 119600064000000000L; }
        public Volume Add(string root) { var v = new Volume(this, Vols.Count, root); Vols.Add(v); return v; }

        // ---------------- 정렬된 전체 목록 (결과가 아주 많을 때만 쓴다) ----------------
        class Order { public int[] Ids; public HashSet<int> Dirty = new HashSet<int>(); public DateTime Used = DateTime.UtcNow; }
        readonly Dictionary<By, Order> orders = new Dictionary<By, Order>(); const int Big = 200000;
        public void Touch(int vol, int e, bool name) { foreach (var o in orders) if (name || o.Key == By.Size || o.Key == By.Date) o.Value.Dirty.Add(vol << 28 | e); } // 쓰기 잠금 안에서만 불린다
        const int PackAt = 16 << 20;
        public void Tidy()
        {
            bool pack = Names.Wasted > PackAt && Names.Wasted * 5 > Names.Used, drop = false; lock (orders) foreach (var o in orders) if (o.Value.Dirty.Count > 50000 || (o.Key != By.Name && DateTime.UtcNow > o.Value.Used.AddMinutes(2))) drop = true; if (!pack && !drop) return;
            Lock.EnterWriteLock(); try { foreach (var k in new List<By>(orders.Keys)) if (orders[k].Dirty.Count > 50000 || (k != By.Name && DateTime.UtcNow > orders[k].Used.AddMinutes(2))) orders.Remove(k); if (pack) Pack(); } finally { Lock.ExitWriteLock(); } Program.Trim();
        }
        void Pack() { var old = Names; var n = new NamePool(); foreach (var v in Vols) { for (int r = 0; r < v.N; r++) if (v.Name[r] != 0) v.Name[r] = Copy(old, n, v.Name[r]); for (int x = 0; x < v.X; x++) if (v.XName[x] != 0) v.XName[x] = Copy(old, n, v.XName[x]); } Names = n; old.Free(); }
        static uint Copy(NamePool a, NamePool b, uint o) { byte* p = a.P + o; int n = 0; while (p[n] != 0) n++; n++; uint t = b.Take(n); Buffer.MemoryCopy(p, b.P + t, n, n); return t; }

        // ---------------- 항목 ----------------
        Volume V(int id) { return Vols[id >> 28]; } static int E(int id) { return id & 0xFFFFFFF; }
        public bool Alive(int id) { return V(id).NameOf(E(id)) != 0; } public string NameStr(int id) { return Names.Str(V(id).NameOf(E(id))); } public bool IsDir(int id) { var v = V(id); return (v.Flag[v.RecOf(E(id))] & 1) != 0; } public long SizeOf(int id) { var v = V(id); return v.Size(v.RecOf(E(id))); } public uint TimeOf(int id) { var v = V(id); return v.Time[v.RecOf(E(id))]; }
        public string Folder(int id) { var v = V(id); int e = E(id); if (e == 5) return ""; var l = new List<string>(); int p = v.ParentOf(e); for (int i = 0; i < 300; i++) { if (p < 0 || p >= v.N || v.Name[p] == 0) { l.Add("?"); break; } l.Add(Names.Str(v.Name[p])); if (p == 5) break; p = v.Parent[p]; } l.Reverse(); return string.Join("\\", l.ToArray()); }
        public int Total { get { int c = 0; foreach (var v in Vols) c += v.Live; return c; } }

        // ---------------- 폴더 크기 (SizeDeck) ----------------
        // 경로를 따라 내려가 그 폴더 바로 아래 항목을 큰 순서로 max개까지 적는다. 없는 자리면 false
        public bool Children(string path, int max, System.IO.BinaryWriter w)
        {
            var part = path.TrimEnd('\\').Split('\\'); Lock.EnterReadLock(); try
            {
                Volume v = null; foreach (var x in Vols) if (x.Ready && x.Root.Equals(part[0], StringComparison.OrdinalIgnoreCase)) v = x; if (v == null) return false; int at = 5;
                for (int i = 1; i < part.Length; i++) { int next = -1; for (int r = 24; r < v.N; r++) if (v.Parent[r] == at && v.Name[r] != 0 && (v.Flag[r] & 1) != 0 && Names.Str(v.Name[r]).Equals(part[i], StringComparison.OrdinalIgnoreCase)) { next = r; break; } if (next < 0) return false; at = next; }
                w.Write(true); w.Write(v.Size(at)); if (max <= 0) { w.Write(0); w.Write(0); w.Write(0L); return true; } var l = new List<int>(); for (int r = 24; r < v.N; r++) if (v.Parent[r] == at && v.Name[r] != 0) l.Add(r); for (int x = 0; x < v.X; x++) if (v.XPar[x] == at && v.XName[x] != 0) l.Add(Volume.Extra + x);
                l.Sort((a, b) => v.Size(v.RecOf(b)).CompareTo(v.Size(v.RecOf(a)))); int n = Math.Min(max, l.Count); w.Write(n); for (int i = 0; i < n; i++) { int r = v.RecOf(l[i]); w.Write(Names.Str(v.NameOf(l[i]))); w.Write(v.Size(r)); w.Write((v.Flag[r] & 1) != 0); } long rest = 0; for (int i = n; i < l.Count; i++) rest += v.Size(v.RecOf(l[i])); w.Write(l.Count - n); w.Write(rest); return true;
            }
            finally { Lock.ExitReadLock(); }
        }

        // ---------------- 검색어 ----------------
        static readonly byte[] Fold = MakeFold(); static byte[] MakeFold() { var f = new byte[256]; for (int i = 0; i < 256; i++) f[i] = (byte)(i >= 'A' && i <= 'Z' ? i + 32 : i); return f; }
        class Term
        {
            public bool Not; public int Kind; public byte[] K; public string Slow; public Regex Wild; public byte[][] Exts; public long Lo = long.MinValue, Hi = long.MaxValue; // Kind 0: 이름, 1: 무늬(* ?), 2: 경로, 3: 확장자, 4: 크기, 5: 날짜, 6: 파일만, 7: 폴더만
        }
        List<List<Term>> Parse(string q) // 띄어쓰기 = 그리고, | = 또는, ! = 빼고, "" = 띄어쓰기까지 그대로
        {
            var all = new List<List<Term>>(); int i = 0; bool join = false;
            while (i < q.Length)
            {
                if (q[i] == ' ') { i++; continue; } if (q[i] == '|') { join = true; i++; continue; } bool not = false; if (q[i] == '!' && i + 1 < q.Length && q[i + 1] != ' ') { not = true; i++; }
                var b = new StringBuilder(); bool quote = false, quoted = false; for (; i < q.Length; i++) { char c = q[i]; if (c == '"') { quote = !quote; quoted = true; continue; } if (!quote && (c == ' ' || c == '|')) break; b.Append(c); } if (b.Length == 0) continue; string w = b.ToString(); var fm = Regex.Match(w, "^(file|folder):(.+)$", RegexOptions.IgnoreCase); if (fm.Success) { all.Add(new List<Term> { Make(fm.Groups[1].Value + ":", false) }); w = fm.Groups[2].Value; } var t = Make(w, quoted); if (t == null) continue; t.Not = not; if (join && all.Count > 0) all[all.Count - 1].Add(t); else all.Add(new List<Term> { t }); join = false;
            }
            return all;
        }
        static Term Make(string s, bool quoted)
        {
            var t = new Term(); int c = s.IndexOf(':'); string k = c > 0 ? s.Substring(0, c).ToLowerInvariant() : "", v = c > 0 ? s.Substring(c + 1) : "";
            if (k == "ext") { t.Kind = 3; t.Exts = Array.ConvertAll(v.ToLowerInvariant().Replace(".", "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries), x => Encoding.UTF8.GetBytes(x)); return t.Exts.Length == 0 ? null : t; }
            if (k == "size") { t.Kind = 4; return Range(v, t, Bytes) ? t : null; } if (k == "dm" || k == "date") { t.Kind = 5; return Range(v, t, Day) ? t : null; }
            if (k == "file" || k == "folder") { t.Kind = k == "file" ? 6 : 7; return t; }
            s = s.Replace('/', '\\'); if (s.IndexOf('\\') >= 0) { t.Kind = 2; t.Slow = s; t.K = Encoding.UTF8.GetBytes(s.ToLowerInvariant()); return t; }
            if (!quoted && s.IndexOfAny(new[] { '*', '?' }) >= 0) { t.Kind = 1; t.Wild = new Regex("^" + Regex.Escape(s).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline); string longest = ""; foreach (var p in s.Split('*', '?')) if (p.Length > longest.Length) longest = p; if (longest.Length > 0) Key(t, longest); return t; } // 가장 긴 조각으로 먼저 거른다
            Key(t, s); return t;
        }
        static void Key(Term t, string s) { t.K = Encoding.UTF8.GetBytes(s.ToLowerInvariant()); foreach (char ch in s) if (ch > 127 && char.ToUpperInvariant(ch) != char.ToLowerInvariant(ch)) t.Slow = s; }
        static bool Bytes(string s, out long lo, out long hi) { lo = hi = 0; var m = Regex.Match(s.Trim().ToLowerInvariant(), @"^([\d.]+)\s*(b|kb|mb|gb|tb|k|m|g|t)?$"); double d; if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return false; string u = m.Groups[2].Value; lo = hi = (long)(d * (u.StartsWith("k") ? 1024L : u.StartsWith("m") ? 1L << 20 : u.StartsWith("g") ? 1L << 30 : u.StartsWith("t") ? 1L << 40 : 1)); return true; }
        static bool Day(string s, out long lo, out long hi)
        {
            lo = hi = 0; DateTime a, b; s = s.Trim().ToLowerInvariant().Replace('/', '-').Replace('.', '-'); var now = DateTime.Today; if (s == "today" || s == "오늘") { a = now; b = a.AddDays(1); } else if (s == "yesterday" || s == "어제") { a = now.AddDays(-1); b = now; } else { var p = s.Split('-'); int y, m = 1, d = 1; if (!int.TryParse(p[0], out y) || y < 1980 || y > 2100 || (p.Length > 1 && (!int.TryParse(p[1], out m) || m < 1 || m > 12)) || (p.Length > 2 && (!int.TryParse(p[2], out d) || d < 1 || d > DateTime.DaysInMonth(y, m)))) return false; a = new DateTime(y, m, d); b = p.Length == 1 ? a.AddYears(1) : p.Length == 2 ? a.AddMonths(1) : a.AddDays(1); }
            lo = ToSec(a.ToFileTime()); hi = ToSec(b.ToFileTime()) - 1L; return true;
        }
        delegate bool Conv(string s, out long lo, out long hi);
        static bool Range(string v, Term t, Conv f) { long a, b, c, d; int i = v.IndexOf(".."); if (i > 0) { if (!f(v.Substring(0, i), out a, out b) || !f(v.Substring(i + 2), out c, out d)) return false; t.Lo = a; t.Hi = d; return true; } string op = Regex.Match(v, "^[<>=]*").Value; if (!f(v.Substring(op.Length), out a, out b)) return false; if (op == ">") t.Lo = b + 1; else if (op == ">=") t.Lo = a; else if (op == "<") t.Hi = a - 1; else if (op == "<=") t.Hi = b; else { t.Lo = a; t.Hi = b; } return true; }

        // ---------------- 훑기 ----------------
        static bool Has(byte* p, byte* k, int n, byte* f) // 대소문자 구분 없이 들어 있는지
        {
            byte c0 = k[0], u0 = c0 >= 'a' && c0 <= 'z' ? (byte)(c0 - 32) : c0; if (n == 1) { for (; *p != 0; p++) if (*p == c0 || *p == u0) return true; return false; } byte c1 = k[1];
            for (; *p != 0; p++) if ((*p == c0 || *p == u0) && f[p[1]] == c1) { int j = 2; while (j < n && f[p[j]] == k[j]) j++; if (j == n) return true; } return false;
        }
        bool Test(Term t, Volume v, int e, int r, uint name, byte* f, ref byte[] tmp)
        {
            byte* p = Names.P + name;
            switch (t.Kind)
            {
                case 0: if (t.Slow != null) return Names.Str(name).IndexOf(t.Slow, StringComparison.OrdinalIgnoreCase) >= 0; fixed (byte* k = t.K) return Has(p, k, t.K.Length, f);
                case 1: if (t.K != null && t.Slow == null) fixed (byte* k = t.K) if (!Has(p, k, t.K.Length, f)) return false; return t.Wild.IsMatch(Names.Str(name));
                case 2: return InPath(t, v, e, f, ref tmp);
                case 3: { if ((v.Flag[r] & 1) != 0) return false; byte* d = null; for (byte* q = p; *q != 0; q++) if (*q == '.') d = q; if (d == null) return false; d++; foreach (var x in t.Exts) { int n = 0; while (n < x.Length && f[d[n]] == x[n]) n++; if (n == x.Length && d[n] == 0) return true; } return false; }
                case 4: { long s = v.Size(r); return s >= t.Lo && s <= t.Hi; } case 5: { long s = v.Time[r]; return s >= t.Lo && s <= t.Hi; } case 6: return (v.Flag[r] & 1) == 0; default: return (v.Flag[r] & 1) != 0;
            }
        }
        // 전체 경로를 뒤에서부터 만들어 찾는다
        bool InPath(Term t, Volume v, int e, byte* f, ref byte[] tmp)
        {
            if (tmp == null) tmp = new byte[1 << 17]; fixed (byte* b = tmp) fixed (byte* k = t.K)
            {
                int at = tmp.Length - 1; b[at] = 0; uint n = v.NameOf(e); int p = v.ParentOf(e); for (int i = 0; i < 300; i++) { byte* s = Names.P + n; int l = 0; while (s[l] != 0) l++; if (at - l - 1 < 0) break; at -= l; Buffer.MemoryCopy(s, b + at, l, l); if (e == 5 || p < 0 || p >= v.N || v.Name[p] == 0) break; b[--at] = (byte)'\\'; n = v.Name[p]; e = p; p = v.Parent[p]; }
                return Has(b + at, k, t.K.Length, f);
            }
        }

        public int[] Search(string query, By by, bool desc, out int all)
        {
            all = 0;             var terms = Parse(query); foreach (var g in terms) g.Sort((a, b) => Cost(a) - Cost(b)); terms.Sort((a, b) => Cost(a[a.Count - 1]) - Cost(b[b.Count - 1]));
            Lock.EnterReadLock();
            try
            {
                var parts = new List<int[]>(); foreach (var v in Vols) { if (!v.Ready) continue; int step = 1 << 16; for (int i = 0; i < v.N; i += step) parts.Add(new[] { v.Id, i, Math.Min(v.N, i + step) }); for (int i = 0; i < v.X; i += step) parts.Add(new[] { v.Id, Volume.Extra + i, Volume.Extra + Math.Min(v.X, i + step) }); }
                var hits = new int[parts.Count][]; var counts = new int[parts.Count];
                Parallel.For(0, parts.Count, () => new Buf(), (k, st, bf) =>
                {
                    var v = Vols[parts[k][0]]; int a = parts[k][1], z = parts[k][2], c = 0; bool x = a >= Volume.Extra; var o = bf.Out; byte* np = Names.P;
                    fixed (byte* f = Fold)
                    {
                        if (terms.Count == 1 && terms[0].Count == 1 && terms[0][0].Kind == 0 && terms[0][0].Slow == null && !terms[0][0].Not) { var key = terms[0][0].K; fixed (byte* kk = key) for (int e = a; e < z; e++) { uint n = x ? v.XName[e - Volume.Extra] : v.Name[e]; if (n != 0 && Has(np + n, kk, key.Length, f)) o[c++] = e; } }
                        else for (int e = a; e < z; e++) { uint n = x ? v.XName[e - Volume.Extra] : v.Name[e]; if (n == 0) continue; int r = x ? v.XRec[e - Volume.Extra] : e; bool ok = true; foreach (var g in terms) { bool any = false; foreach (var t in g) if (Test(t, v, e, r, n, f, ref bf.Tmp) != t.Not) { any = true; break; } if (!any) { ok = false; break; } } if (ok) o[c++] = e; }
                    }
                    if (c > 0) { var h = new int[c]; int id = v.Id << 28; for (int i = 0; i < c; i++) h[i] = id | o[i]; hits[k] = h; } counts[k] = c; return bf;
                }, bf => { });
                int total = 0; foreach (int c in counts) total += c; int[] res; all = total; if (total > Big && (by == By.Name || by == By.Size || by == By.Date)) res = Walk(hits, total, by); else { res = new int[total]; int at = 0; foreach (var h in hits) if (h != null) { Array.Copy(h, 0, res, at, h.Length); at += h.Length; } if (total <= Big || by == By.Ext) SortIds(res, by); }
                if (total > Big) Program.Heavy = true; if (by == By.Rank) return Best(res, terms);
                if (desc) Array.Reverse(res); return res;
            }
            finally { Lock.ExitReadLock(); }
        }
        // 관련도: 이름이 얼마나 딱 맞는지, 사용자가 쓰는 자리인지, 최근에 고쳤는지로 점수를 매겨 위쪽만 고른다
        const int Top = 1000; static readonly byte[][] Dull = Array.ConvertAll(new[] { "windows", "program files", "program files (x86)", "programdata", "appdata", "node_modules", "$recycle.bin", "site-packages", "__pycache__", "system volume information", "windowsapps", "cache" }, x => Encoding.UTF8.GetBytes(x)); static readonly byte[] UsersName = Encoding.UTF8.GetBytes("users");
        int[] Best(int[] ids, List<List<Term>> terms)
        {
            byte[] key = null; foreach (var g in terms) if (g.Count == 1 && g[0].Kind == 0 && !g[0].Not && (key == null || g[0].K.Length > key.Length)) key = g[0].K; uint now = ToSec(DateTime.UtcNow.ToFileTimeUtc()); var k = new long[ids.Length];
            Parallel.For(0, (ids.Length + 16383) / 16384, p => { fixed (byte* f = Fold) for (int i = p * 16384; i < Math.Min(ids.Length, (p + 1) * 16384); i++) k[i] = (long)-Score(ids[i], key, now, f) << 32 | (uint)ids[i]; });
            if (k.Length > Top * 4) { var c = new int[4001]; foreach (long x in k) c[Math.Max(0, Math.Min(4000, (int)(x >> 32) + 2000))]++; int lim = 0, sum = 0; while (lim < 4000 && sum < Top) sum += c[lim++]; k = Array.FindAll(k, x => (int)(x >> 32) + 2000 < lim); } // 점수가 모자란 것은 정렬하지 않는다
            Array.Sort(k); var r = new int[Math.Min(k.Length, Top)]; for (int i = 0; i < r.Length; i++) r[i] = (int)(uint)k[i]; return r;
        }
        static bool Is(byte* p, byte[] w, byte* f) { int i = 0; while (i < w.Length && f[p[i]] == w[i]) i++; return i == w.Length && p[i] == 0; }
        static bool Word(byte c) { return c > 127 || (c >= '0' && c <= '9') || ((c | 32) >= 'a' && (c | 32) <= 'z'); }
        int Score(int id, byte[] key, uint now, byte* f)
        {
            var v = V(id); int e = E(id), r = v.RecOf(e), s = 0, n = 0; byte* p = Names.P + v.NameOf(e); while (p[n] != 0) n++; bool dir = (v.Flag[r] & 1) != 0;
            if (key != null) { int best = 0; for (int i = 0; i + key.Length <= n; i++) { int j = 0; while (j < key.Length && f[p[i + j]] == key[j]) j++; if (j < key.Length) continue; byte z = p[i + j]; bool end = !Word(z), start = i == 0 || !Word(p[i - 1]) || (p[i] >= 'A' && p[i] <= 'Z' && p[i - 1] >= 'a'); int q = i == 0 && z == 0 ? 120 : i == 0 && z == '.' ? 110 : i == 0 ? (end ? 80 : 65) : start ? (end ? 55 : 45) : 10; if (q > best) best = q; if (i == 0) break; } s += best; }
            s -= Math.Min(n / 6, 12); uint t = v.Time[r]; long age = now > t ? now - t : 0; if (!dir) s += age < 86400 ? 22 : age < 7 * 86400 ? 16 : age < 31 * 86400 ? 10 : age < 366 * 86400 ? 4 : 0; else s += 4;
            int depth = 0, d = v.ParentOf(e), dull = 0; bool user = false; for (; depth < 60 && d > 5 && d < v.N && v.Name[d] != 0; depth++) { byte* q = Names.P + v.Name[d]; byte c = f[*q]; if (c == '.') dull += 30; else if (c == 'w' || c == 'p' || c == 'a' || c == 'n' || c == '$' || c == 's' || c == '_' || c == 'c') { foreach (var x in Dull) if (x[0] == c && Is(q, x, f)) { dull += c == '$' ? 70 : 35; break; } } else if (c == 'u' && v.Parent[d] == 5 && Is(q, UsersName, f)) user = true; d = v.Parent[d]; }
            return s - Math.Min(dull, 90) - Math.Min(depth, 15) * 2 + (user && dull == 0 ? 15 : 0) - (f[*p] == '.' || f[*p] == '$' ? 10 : 0);
        }
        class Buf { public int[] Out = new int[1 << 16]; public byte[] Tmp; }
        static int Cost(Term t) { return t.Kind == 6 || t.Kind == 7 ? 0 : t.Kind == 4 || t.Kind == 5 ? 1 : t.Kind == 3 ? 3 : t.Kind == 2 ? 9 : t.Slow != null ? 8 : t.Kind == 1 ? 5 : 2; }

        int[] Walk(int[][] hits, int total, By by)
        {
            Order o; lock (orders) if (!orders.TryGetValue(by, out o)) { var ids = new List<int>(Total + 1000); foreach (var v in Vols) if (v.Ready) { for (int r = 0; r < v.N; r++) if (v.Name[r] != 0) ids.Add(v.Id << 28 | r); for (int x = 0; x < v.X; x++) if (v.XName[x] != 0) ids.Add(v.Id << 28 | Volume.Extra + x); } o = new Order { Ids = ids.ToArray() }; ids = null; SortIds(o.Ids, by); orders[by] = o; } // 쓰기는 읽기 잠금 때문에 못 들어온다
            o.Used = DateTime.UtcNow; var bits = new ulong[Vols.Count * 2][]; foreach (var v in Vols) { bits[v.Id * 2] = new ulong[v.N / 64 + 1]; bits[v.Id * 2 + 1] = new ulong[v.X / 64 + 1]; }
            Parallel.For(0, hits.Length, k => { var h = hits[k]; if (h == null) return; int e0 = h[0] & 0xFFFFFFF; bool x = e0 >= Volume.Extra; var b = bits[(h[0] >> 28) * 2 + (x ? 1 : 0)]; int sub = x ? Volume.Extra : 0; foreach (int id in h) { int e = (id & 0xFFFFFFF) - sub; b[e >> 6] |= 1UL << (e & 63); } }); // 조각은 65536개 단위라 서로 같은 칸을 건드리지 않는다
            var extra = new List<int>(); foreach (int id in o.Dirty) { int e = id & 0xFFFFFFF; bool x = e >= Volume.Extra; var b = bits[(id >> 28) * 2 + (x ? 1 : 0)]; if (x) e -= Volume.Extra; if (e >> 6 < b.Length && (b[e >> 6] >> (e & 63) & 1) != 0) { b[e >> 6] &= ~(1UL << (e & 63)); extra.Add(id); } }
            var res = new int[total]; int n = 0, rest = total - extra.Count; foreach (int id in o.Ids) { int e = id & 0xFFFFFFF, w = (id >> 28) * 2; if (e >= Volume.Extra) { e -= Volume.Extra; w++; } var b = bits[w]; if (e >> 6 < b.Length && (b[e >> 6] >> (e & 63) & 1) != 0) { res[n++] = id; if (n == rest) break; } }
            if (extra.Count > 0) { var d = extra.ToArray(); SortIds(d, by); int i = n - 1, j = d.Length - 1; for (int w = n + d.Length - 1; j >= 0; w--) res[w] = i >= 0 && Cmp(res[i], d[j], by) > 0 ? res[i--] : d[j--]; } return res;
        }
        void SortIds(int[] ids, By by)
        {
            if (by == By.Path) { var s = new string[ids.Length]; Parallel.For(0, ids.Length, i => s[i] = Folder(ids[i]) + "\\" + NameStr(ids[i])); Array.Sort(s, ids, StringComparer.OrdinalIgnoreCase); return; }
            var k = new ulong[ids.Length]; Parallel.For(0, (ids.Length + 65535) / 65536, p => { fixed (byte* f = Fold) for (int i = p * 65536; i < Math.Min(ids.Length, (p + 1) * 65536); i++) k[i] = Key(ids[i], by, f); }); Array.Sort(k, ids);
            var runs = new List<int>(); for (int i = 0; i < k.Length;) { int j = i + 1; while (j < k.Length && k[j] == k[i]) j++; if (j - i > 1) { runs.Add(i); runs.Add(j - i); } i = j; } var c = Comparer<int>.Create((a, b) => { int x = CmpName(a, b); return x != 0 ? x : a.CompareTo(b); }); if (by == By.Size || by == By.Date) return; Parallel.For(0, runs.Count / 2, i => Array.Sort(ids, runs[i * 2], runs[i * 2 + 1], c)); // 앞 여덟 글자가 같은 것끼리만 끝까지 비교
        }
        ulong Key(int id, By by, byte* f) { var v = V(id); int e = E(id); if (by == By.Size) return (ulong)v.Size(v.RecOf(e)); if (by == By.Date) return v.Time[v.RecOf(e)]; byte* p = Names.P + v.NameOf(e); if (by == By.Ext) { byte* d = null; if ((v.Flag[v.RecOf(e)] & 1) == 0) for (byte* q = p; *q != 0; q++) if (*q == '.') d = q; if (d == null) return 0; p = d + 1; } ulong k = 0; int i = 0; for (; i < 8 && p[i] != 0; i++) k = k << 8 | f[p[i]]; return i == 0 ? 0 : k << (8 - i) * 8; }
        int Cmp(int a, int b, By by) { if (by == By.Size) return SizeOf(a).CompareTo(SizeOf(b)); if (by == By.Date) return TimeOf(a).CompareTo(TimeOf(b)); return CmpName(a, b); }
        int CmpName(int a, int b) { byte* p = Names.P + V(a).NameOf(E(a)), q = Names.P + V(b).NameOf(E(b)); fixed (byte* f = Fold) while (true) { int x = f[*p], y = f[*q]; if (x != y) return x - y; if (x == 0) return 0; p++; q++; } }
    }
}
