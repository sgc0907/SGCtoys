// FindDeck 색인: NTFS 파일 목록표(MFT)를 통째로 읽어 메모리에 두고, 변경 기록(USN)을 따라가며 고친다. 읽기만 하고 디스크에는 아무것도 쓰지 않는다.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SGCfind
{
    // 자리만 크게 잡아 두고 쓰는 만큼만 메모리를 받는 배열
    unsafe class Mem
    {
        public readonly byte* P; readonly long max; long have; readonly object gate = new object();
        public Mem(long max) { this.max = max; P = VirtualAlloc(null, (IntPtr)max, 0x2000, 1); if (P == null) throw new OutOfMemoryException(); }
        public void Need(long bytes) { if (bytes <= have) return; lock (gate) { if (bytes <= have) return; if (bytes > max) throw new OutOfMemoryException(); long to = Math.Min(max, (bytes + 0xFFFFF) & ~0xFFFFFL); if (VirtualAlloc(P, (IntPtr)to, 0x1000, 4) == null) throw new OutOfMemoryException(); have = to; } }
        public void Free() { VirtualFree(P, IntPtr.Zero, 0x8000); }
        [DllImport("kernel32.dll")] static extern byte* VirtualAlloc(byte* a, IntPtr n, int type, int prot);
        [DllImport("kernel32.dll")] static extern bool VirtualFree(byte* a, IntPtr n, int type);
    }

    // MFT 기록 하나에서 뽑은 것
    unsafe class Rec
    {
        public bool Ok, InUse, Dir; public long Base, Size; public int Seq; public uint Time; public int Count; public int[] Parent = new int[16], Off = new int[16]; public byte[] Text = new byte[4096]; public int Used; public byte[] List; public long[] ListRuns; public long ListLen;
        public void Clear() { Ok = InUse = Dir = false; Base = 0; Size = -1; Time = 0; Count = Used = 0; List = null; ListRuns = null; }

        public void Parse(byte* r, int len, bool fix) // fix: 디스크에서 바로 읽은 것은 512바이트마다 끝 두 글자를 되돌려야 한다
        {
            if (*(uint*)r != 0x454C4946) return; if (fix) { int uo = *(ushort*)(r + 4), uc = *(ushort*)(r + 6); if (uo + uc * 2 > len) return; ushort v = *(ushort*)(r + uo); for (int i = 1; i < uc && i * 512 <= len; i++) { ushort* e = (ushort*)(r + i * 512 - 2); if (*e != v) return; *e = *(ushort*)(r + uo + i * 2); } }
            int fl = *(ushort*)(r + 0x16); Ok = true; Seq = *(ushort*)(r + 0x10); InUse = (fl & 1) != 0; if (!InUse) return; Dir = (fl & 2) != 0; Base = *(long*)(r + 0x20) & 0xFFFFFFFFFFFF; int p = *(ushort*)(r + 0x14), end = Math.Min(len, *(int*)(r + 0x18));
            while (p + 16 <= end)
            {
                uint t = *(uint*)(r + p); if (t == 0xFFFFFFFF) break; int n = *(int*)(r + p + 4); if (n < 16 || p + n > end) break; byte* a = r + p; bool non = a[8] != 0; int nameLen = a[9]; byte* c = a + *(ushort*)(a + 0x14); int cl = non ? 0 : *(int*)(a + 0x10); if (!non && *(ushort*)(a + 0x14) + (long)cl > n) break;
                if (t == 0x10 && !non && cl >= 16) Time = Index.ToSec(*(long*)(c + 8));
                else if (t == 0x20) { if (!non) { List = new byte[cl]; Marshal.Copy((IntPtr)c, List, 0, cl); } else if (*(long*)(a + 0x10) == 0) { ListLen = *(long*)(a + 0x30); ListRuns = Runs(a, n); } }
                else if (t == 0x30 && !non && cl >= 0x42 && c[0x41] != 2) Add((int)(*(long*)c & 0xFFFFFFFFFFFF), (char*)(c + 0x42), Math.Min(c[0x40], (cl - 0x42) / 2));
                else if (t == 0x80 && nameLen == 0) { if (!non) Size = cl; else if (*(long*)(a + 0x10) == 0) Size = *(long*)(a + 0x30); }
                p += n;
            }
        }
        public void Add(int parent, char* s, int n)
        {
            if (Count == Parent.Length) { Array.Resize(ref Parent, Count * 2); Array.Resize(ref Off, Count * 2); } if (Used + n * 3 + 1 > Text.Length) Array.Resize(ref Text, Text.Length * 2); Parent[Count] = parent; Off[Count++] = Used; int u = Used; var o = Text;
            for (int i = 0; i < n; i++)
            {
                int c = s[i]; if (c < 0x80) { o[u++] = (byte)c; continue; } if (c < 0x800) { o[u++] = (byte)(0xC0 | c >> 6); o[u++] = (byte)(0x80 | c & 63); continue; }
                if (c >= 0xD800 && c < 0xDC00 && i + 1 < n && s[i + 1] >= 0xDC00 && s[i + 1] < 0xE000) { c = 0x10000 + ((c - 0xD800) << 10) + (s[++i] - 0xDC00); o[u++] = (byte)(0xF0 | c >> 18); o[u++] = (byte)(0x80 | c >> 12 & 63); } else o[u++] = (byte)(0xE0 | c >> 12); o[u++] = (byte)(0x80 | c >> 6 & 63); o[u++] = (byte)(0x80 | c & 63);
            }
            o[u++] = 0; Used = u;
        }
        public void Take(Rec t, int k) { if (Count == Parent.Length) { Array.Resize(ref Parent, Count * 2); Array.Resize(ref Off, Count * 2); } int a = t.Off[k], n = 0; while (t.Text[a + n] != 0) n++; n++; if (Used + n > Text.Length) Array.Resize(ref Text, Text.Length * 2); Buffer.BlockCopy(t.Text, a, Text, Used, n); Parent[Count] = t.Parent[k]; Off[Count++] = Used; Used += n; }
        // 조각 목록: (시작 클러스터 또는 -1, 길이) 쌍
        public static long[] Runs(byte* a, int n)
        {
            var l = new List<long>(); int p = *(ushort*)(a + 0x20); long lcn = 0; while (p < n && a[p] != 0) { int nl = a[p] & 15, no = a[p] >> 4; p++; long len = 0, off = 0; for (int i = 0; i < nl; i++) len |= (long)a[p + i] << i * 8; p += nl; for (int i = 0; i < no; i++) off |= (long)a[p + i] << i * 8; if (no > 0 && no < 8 && (a[p + no - 1] & 0x80) != 0) off |= -1L << no * 8; p += no; lcn += off; l.Add(no == 0 ? -1 : lcn); l.Add(len); } return l.ToArray();
        }
    }

    unsafe class Volume
    {
        public const int Extra = 1 << 27; const int Max = 1 << 27; // 기록 번호가 곧 항목 번호. 이름이 둘 이상인 파일(하드 링크)의 나머지 이름은 Extra부터
        public readonly string Root; public int N, X, Live, Dirs; public string Error; public long ScanMs; public long Usn; public ulong Journal; public long Changes; public volatile bool Ready;
        readonly Mem mName = new Mem(4L * Max), mPar = new Mem(4L * Max), mLo = new Mem(4L * Max), mHi = new Mem(2L * Max), mTime = new Mem(4L * Max), mFlag = new Mem(Max), mxRec = new Mem(4L << 26), mxName = new Mem(4L << 26), mxPar = new Mem(4L << 26), mxNext = new Mem(4L << 26);
        public uint* Name, XName, Lo, Time; public int* Parent, XRec, XPar, XNext; public ushort* Hi; public byte* Flag; // Flag 1: 폴더, 2: 이름이 더 있음
        readonly Dictionary<int, int> heads = new Dictionary<int, int>(); int freeX = -1; IntPtr h, hj; int recSize; long cluster; readonly Index ix; public readonly int Id;

        public Volume(Index ix, int id, string root) { this.ix = ix; Id = id; Root = root; Name = (uint*)mName.P; Parent = (int*)mPar.P; Lo = (uint*)mLo.P; Hi = (ushort*)mHi.P; Time = (uint*)mTime.P; Flag = mFlag.P; XRec = (int*)mxRec.P; XName = (uint*)mxName.P; XPar = (int*)mxPar.P; XNext = (int*)mxNext.P; }
        void Room(int n) { long c = n + 1L; mName.Need(c * 4); mPar.Need(c * 4); mLo.Need(c * 4); mHi.Need(c * 2); mTime.Need(c * 4); mFlag.Need(c); }
        public long Size(int r) { return Lo[r] | (long)Hi[r] << 32; } void Size(int r, long v) { if (v < 0) v = 0; if (v > 0xFFFFFFFFFFFF) v = 0xFFFFFFFFFFFF; Lo[r] = (uint)v; Hi[r] = (ushort)(v >> 32); }
        public int RecOf(int e) { return e < Extra ? e : XRec[e - Extra]; } public uint NameOf(int e) { return e < Extra ? Name[e] : XName[e - Extra]; } public int ParentOf(int e) { return e < Extra ? Parent[e] : XPar[e - Extra]; }

        // ---------------- 처음 읽기 ----------------
        public void Open()
        {
            h = CreateFileW(@"\\.\" + Root, 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) throw new Win32Exception(); hj = CreateFileW(@"\\.\" + Root, 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero); if (hj == new IntPtr(-1)) throw new Win32Exception();
        }
        public void Scan()
        {
            var sw = Stopwatch.StartNew(); int got; var vd = stackalloc byte[128]; if (!DeviceIoControl(h, 0x90064, null, 0, vd, 128, out got, IntPtr.Zero)) throw new Win32Exception(); cluster = *(uint*)(vd + 44); recSize = *(int*)(vd + 48); long valid = *(long*)(vd + 56), lcn = *(long*)(vd + 64);
            Mark(); // 읽는 동안 바뀐 것은 나중에 변경 기록으로 따라잡는다
            var runs = MftRuns(lcn); long total = valid / recSize; Room((int)total); N = (int)total; long next = 0; var extNames = new List<int[]>(); var extSizes = new List<KeyValuePair<int, long>>(); var chunks = new List<long[]>(); const int CH = 4 << 20; long done = 0;
            for (int i = 0; i < runs.Length && done < valid; i += 2) { long at = runs[i] * cluster, len = Math.Min(runs[i + 1] * cluster, valid - done); for (long o = 0; o < len; o += CH) chunks.Add(new[] { at + o, Math.Min(CH, len - o), (done + o) / recSize }); done += len; }
            int bad = 0; Exception err = null; var ths = new Thread[Math.Min(8, Math.Max(2, Environment.ProcessorCount / 2))];
            for (int t = 0; t < ths.Length; t++) (ths[t] = new Thread(() =>
            {
                var f = CreateFileW(@"\\.\" + Root, 0x80000000, 7, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero); var raw = Marshal.AllocHGlobal(CH + 4096); byte* buf = (byte*)(((long)raw + 4095) & ~4095L); var rec = new Rec(); var text = new byte[1 << 20]; int used; var ex = new List<int[]>(); var es = new List<KeyValuePair<int, long>>(); var exText = new List<int>();
                try
                {
                    while (true)
                    {
                        long k = Interlocked.Increment(ref next) - 1; if (k >= chunks.Count || err != null) break; var c = chunks[(int)k]; int len = (int)c[1], n; long pos; if (!SetFilePointerEx(f, c[0], out pos, 0) || !ReadFile(f, buf, (len + 4095) & ~4095, out n, IntPtr.Zero) || n < len) throw new Win32Exception();
                        used = 0; int cnt = len / recSize, r0 = (int)c[2], e0 = ex.Count; int lastRec = -1;
                        for (int i = 0; i < cnt; i++)
                        {
                            rec.Clear(); rec.Parse(buf + (long)i * recSize, recSize, true); if (!rec.Ok) { if (*(uint*)(buf + (long)i * recSize) == 0x44414142) Interlocked.Increment(ref bad); continue; } if (!rec.InUse) continue; int r = r0 + i, to = rec.Base != 0 ? (int)rec.Base : r;
                            if (used + rec.Used > text.Length) Array.Resize(ref text, text.Length * 2); Buffer.BlockCopy(rec.Text, 0, text, used, rec.Used);
                            for (int q = 0; q < rec.Count; q++) if (q == 0 && rec.Base == 0) { Name[r] = (uint)(used + rec.Off[0] + 1); Parent[r] = rec.Parent[0]; } else ex.Add(new[] { to, rec.Parent[q], used + rec.Off[q] }); // 자리는 아래에서 옮긴다
                            used += rec.Used; if (rec.Base == 0) { Time[r] = rec.Time; Flag[r] = (byte)(rec.Dir ? 1 : 0); if (rec.Size > 0) Size(r, rec.Size); } else if (rec.Size > 0) es.Add(new KeyValuePair<int, long>(to, rec.Size)); lastRec = i;
                        }
                        uint b = ix.Names.Take(used); Marshal.Copy(text, 0, (IntPtr)(ix.Names.P + b), used); for (int i = 0; i <= lastRec; i++) if (Name[r0 + i] != 0) Name[r0 + i] += b - 1; for (int i = e0; i < ex.Count; i++) ex[i][2] = (int)((uint)ex[i][2] + b);
                    }
                }
                catch (Exception e) { err = e; }
                finally { Marshal.FreeHGlobal(raw); CloseHandle(f); lock (extNames) { extNames.AddRange(ex); extSizes.AddRange(es); } }
            }) { IsBackground = true }).Start();
            foreach (var t in ths) t.Join(); if (err != null) throw err;
            foreach (var x in extSizes) if (Size(x.Key) == 0) Size(x.Key, x.Value); foreach (var x in extNames) if (Name[x[0]] == 0) { Name[x[0]] = (uint)x[2]; Parent[x[0]] = x[1]; } else AddExtra(x[0], x[1], (uint)x[2]);
            for (int r = 0; r < 24 && r < N; r++) if (r != 5) Name[r] = 0; Name[5] = ix.Names.Put(Encoding.UTF8.GetBytes(Root + "\0")); Parent[5] = 5; Size(5, 0); // 0~23은 파일 시스템 자신의 것
            Hide(); Sums(); for (int r = 0; r < N; r++) if (Name[r] != 0) { Live++; if ((Flag[r] & 1) != 0) Dirs++; } Live += heads.Count == 0 ? 0 : XLive(); ScanMs = sw.ElapsedMilliseconds; if (bad > 0) Error = "BAAD " + bad; Ready = true;
        }
        int XLive() { int c = 0; for (int i = 0; i < X; i++) if (XName[i] != 0) c++; return c; }
        long[] MftRuns(long lcn)
        {
            var b = ReadAt(lcn * cluster, (int)Math.Max(recSize, cluster)); long[] runs = null; byte[] list = null; fixed (byte* p = b)
            {
                var rec = new Rec(); rec.Clear(); rec.Parse(p, recSize, true); if (!rec.Ok) throw new Exception("MFT를 읽지 못했어요"); runs = DataRuns(p); list = rec.List; if (rec.ListRuns != null) list = ReadRuns(rec.ListRuns, rec.ListLen);
            }
            if (list == null) return runs; var all = new List<long>(runs); // MFT 자신이 여러 조각이면 나머지 조각은 다른 기록에 있다
            for (int i = 0; i + 26 <= list.Length;) { int t = BitConverter.ToInt32(list, i), n = BitConverter.ToUInt16(list, i + 4); if (n < 26) break; long r = BitConverter.ToInt64(list, i + 16) & 0xFFFFFFFFFFFF; if (t == 0x80 && list[i + 6] == 0 && r != 0) { var e = ReadAt(Where(all, r * recSize), recSize); fixed (byte* p = e) { var rec = new Rec(); rec.Clear(); rec.Parse(p, recSize, true); all.AddRange(DataRuns(p)); } } i += n; } return all.ToArray();
        }
        long Where(List<long> runs, long off) { for (int i = 0; i < runs.Count; i += 2) { long len = runs[i + 1] * cluster; if (off < len) return runs[i] * cluster + off; off -= len; } throw new Exception("MFT 조각을 찾지 못했어요"); }
        static long[] DataRuns(byte* r) { int p = *(ushort*)(r + 0x14); while (*(uint*)(r + p) != 0xFFFFFFFF) { int n = *(int*)(r + p + 4); if (n < 16) break; if (*(uint*)(r + p) == 0x80 && r[p + 8] != 0 && r[p + 9] == 0) return Rec.Runs(r + p, n); p += n; } return new long[0]; }
        byte[] ReadAt(long pos, int n) { int pad = (n + 4095) & ~4095; var b = new byte[pad]; long q; int got; fixed (byte* p = b) lock (this) if (!SetFilePointerEx(h, pos, out q, 0) || !ReadFile(h, p, pad, out got, IntPtr.Zero)) throw new Win32Exception(); return b; }
        byte[] ReadRuns(long[] runs, long len) { if (len > 16 << 20) return null; var o = new byte[len]; long at = 0; for (int i = 0; i < runs.Length && at < len; i += 2) { long n = Math.Min(len - at, runs[i + 1] * cluster); if (runs[i] >= 0) Buffer.BlockCopy(ReadAt(runs[i] * cluster, (int)n), 0, o, (int)at, (int)n); at += n; } return o; }

        // 폴더 크기 = 안에 든 것 모두
        void Sums()
        {
            var direct = new Dictionary<int, long>(); for (int r = 24; r < N; r++) if (Name[r] != 0 && (Flag[r] & 1) == 0) { long s = Size(r); if (s == 0) continue; Direct(direct, Parent[r], s); if ((Flag[r] & 2) != 0) for (int x = heads[r]; x >= 0; x = XNext[x]) Direct(direct, XPar[x], s); } foreach (var d in direct) Climb(d.Key, d.Value);
        }
        static void Direct(Dictionary<int, long> d, int p, long s) { long v; d.TryGetValue(p, out v); d[p] = v + s; }
        void Climb(int dir, long delta) { for (int i = 0; i < 300; i++) { if (dir < 0 || dir >= N || Name[dir] == 0 || (Flag[dir] & 1) == 0) return; Size(dir, Size(dir) + delta); ix.Touch(Id, dir, false); if (dir == 5) return; dir = Parent[dir]; } }

        void AddExtra(int r, int parent, uint name)
        {
            int i; if (freeX >= 0) { i = freeX; freeX = XNext[i]; } else { i = X; long c = X + 1L; mxRec.Need(c * 4); mxName.Need(c * 4); mxPar.Need(c * 4); mxNext.Need(c * 4); X++; } int head; XNext[i] = heads.TryGetValue(r, out head) ? head : -1; heads[r] = i; XRec[i] = r; XPar[i] = parent; XName[i] = name; Flag[r] |= 2;
        }
        void DropExtras(int r) { int x; if ((Flag[r] & 2) == 0 || !heads.TryGetValue(r, out x)) return; heads.Remove(r); Flag[r] &= 0xFD; while (x >= 0) { int n = XNext[x]; ix.Names.Waste(XName[x]); XName[x] = 0; ix.Touch(Id, Extra + x, true); XNext[x] = freeX; freeX = x; x = n; Live--; } }

        // ---------------- 바뀐 것 따라가기 ----------------
        void Mark() { var o = stackalloc byte[80]; int got; if (!DeviceIoControl(h, 0x900f4, null, 0, o, 80, out got, IntPtr.Zero)) throw new Win32Exception(); Journal = *(ulong*)o; Usn = *(long*)(o + 16); }
        public void Follow()
        {
            var q = stackalloc byte[40]; var buf = (byte*)Marshal.AllocHGlobal(1 << 18); var set = new HashSet<int>(); var rec = new Rec(); var one = new Rec();
            while (true)
            {
                *(long*)q = Usn; *(uint*)(q + 8) = 0xFFFFFFFF; *(uint*)(q + 12) = 0; *(long*)(q + 16) = 0; *(long*)(q + 24) = 1; *(ulong*)(q + 32) = Journal; int got;
                if (!DeviceIoControl(hj, 0x900bb, q, 40, buf, 1 << 18, out got, IntPtr.Zero)) throw new Win32Exception(); // 새 기록이 생길 때까지 기다린다
                Usn = *(long*)buf; set.Clear(); for (int p = 8; p + 60 <= got;) { int n = *(int*)(buf + p); if (n < 60) break; if (*(ushort*)(buf + p + 4) == 2) set.Add((int)(*(long*)(buf + p + 8) & 0xFFFFFFFFFFFF)); p += n; }
                foreach (int r in set) { if (r < 24) continue; Fetch(r, rec, one); ix.Lock.EnterWriteLock(); try { Apply(r, rec); Changes++; } finally { ix.Lock.ExitWriteLock(); } } ix.Tidy();
                if (got < 60000) Thread.Sleep(150); // 몰아서 처리
            }
        }
        bool Raw(long r, Rec o) { var b = stackalloc byte[16 + recSize]; int got; if (!DeviceIoControl(h, 0x90068, (byte*)&r, 8, b, 12 + recSize, out got, IntPtr.Zero)) return false; if ((*(long*)b & 0xFFFFFFFFFFFF) != (r & 0xFFFFFFFFFFFF)) return false; o.Clear(); o.Parse(b + 12, recSize, false); return o.Ok && o.InUse; } // 없는 번호를 물으면 앞의 다른 기록을 준다
        void Fetch(int r, Rec o, Rec t)
        {
            o.Clear(); if (!Raw(r, o) || o.Base != 0) { o.Clear(); return; } var list = o.List; if (o.ListRuns != null) { ByPath(r, o); return; } if (list == null) return; var seen = new HashSet<long> { r }; // 기록이 여러 개로 나뉜 파일
            for (int i = 0; i + 26 <= list.Length;) { int n = BitConverter.ToUInt16(list, i + 4); if (n < 26) break; long q = BitConverter.ToInt64(list, i + 16) & 0xFFFFFFFFFFFF; if (seen.Add(q) && Raw(q, t) && t.Base == r) { if (t.Size >= 0 && o.Size < 0) o.Size = t.Size; for (int k = 0; k < t.Count; k++) o.Take(t, k); } i += n; }
        }
        // 기록이 아주 많이 나뉜 파일은 나뉜 목록이 아직 디스크에 안 적혔을 수 있어 Windows에 직접 묻는다
        void ByPath(int r, Rec o)
        {
            var id = stackalloc long[3]; id[0] = 24; id[1] = (long)o.Seq << 48 | (uint)r; id[2] = 0; var f = OpenFileById(h, id, 0, 7, IntPtr.Zero, 0x02200000); if (f == new IntPtr(-1)) return; var info = stackalloc uint[13]; var b = new StringBuilder(33000);
            try { if (GetFileInformationByHandle(f, info) && !o.Dir) o.Size = (long)info[8] << 32 | info[9]; int n = GetFinalPathNameByHandleW(f, b, b.Capacity, 0); if (n == 0 || n >= b.Capacity) return; } finally { CloseHandle(f); } if (o.Dir) return;
            string path = b.ToString(); var names = new List<string>(); int len = b.Capacity; var s = FindFirstFileNameW(path, 0, ref len, b); if (s == new IntPtr(-1)) return; do { names.Add(b.ToString()); len = b.Capacity; } while (FindNextFileNameW(s, ref len, b)); FindClose(s); var dirs = new Dictionary<string, int>(); var all = new List<KeyValuePair<int, string>>();
            foreach (var x in names) { int i = x.LastIndexOf('\\'); string d = x.Substring(0, i + 1); int p; if (!dirs.TryGetValue(d, out p)) { p = -1; var q = CreateFileW(@"\\?\" + Root + d, 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero); if (q != new IntPtr(-1)) { if (GetFileInformationByHandle(q, info)) p = (int)(((long)info[11] << 32 | info[12]) & 0xFFFFFFFFFFFF); CloseHandle(q); } dirs[d] = p; } if (p >= 0) all.Add(new KeyValuePair<int, string>(p, x.Substring(i + 1))); }
            if (all.Count == 0) return; o.Count = o.Used = 0; foreach (var x in all) fixed (char* c = x.Value) o.Add(x.Key, c, x.Value.Length);
        }
        readonly HashSet<int> hidden = new HashSet<int>(); // $Extend 아래(파일 시스템 자신의 것)
        void Hide() { while (true) { int c = 0; for (int r = 24; r < N; r++) if (Name[r] != 0 && ((Parent[r] < 24 && Parent[r] != 5) || hidden.Contains(Parent[r]))) { if ((Flag[r] & 1) != 0) hidden.Add(r); Name[r] = 0; c++; } if (c == 0) return; } }
        void Apply(int r, Rec o)
        {
            if (r >= N) { if (!o.InUse) return; Room(r); N = r + 1; } if (o.Count > 0 && ((o.Parent[0] < 24 && o.Parent[0] != 5) || hidden.Contains(o.Parent[0]))) { if (o.Dir) hidden.Add(r); o.InUse = false; } else if (hidden.Count > 0) hidden.Remove(r); bool had = Name[r] != 0, dir = had && (Flag[r] & 1) != 0, now = o.InUse && o.Count > 0; long old = had ? Size(r) : 0;
            if (had && now && o.Dir == dir && Same(r, o)) { Time[r] = o.Time; if (!dir) { long s = Math.Max(0, o.Size); if (s != old) { Size(r, s); Up(r, s - old); } } ix.Touch(Id, r, false); return; }
            if (had) { Up(r, -old); DropExtras(r); ix.Names.Waste(Name[r]); Name[r] = 0; Live--; if (dir) Dirs--; } ix.Touch(Id, r, true); if (!now) { Flag[r] = 0; Size(r, 0); return; }
            Flag[r] = (byte)(o.Dir ? 1 : 0); Time[r] = o.Time; long v = o.Dir ? (dir ? old : 0) : Math.Max(0, o.Size); Size(r, v); if (o.Dir) Dirs++; for (int i = 0; i < o.Count; i++) { uint n = ix.Names.Put(o.Text, o.Off[i]); if (i == 0) { Name[r] = n; Parent[r] = o.Parent[0]; } else { AddExtra(r, o.Parent[i], n); ix.Touch(Id, Extra + heads[r], true); } Live++; } Up(r, v);
        }
        void Up(int r, long d) { if (d == 0) return; Climb(Parent[r], d); if ((Flag[r] & 2) != 0) for (int x = heads[r]; x >= 0; x = XNext[x]) Climb(XPar[x], d); }
        bool Same(int r, Rec o)
        {
            int c = 1; if ((Flag[r] & 2) != 0) for (int x = heads[r]; x >= 0; x = XNext[x]) c++; if (c != o.Count) return false; for (int i = 0; i < o.Count; i++) { bool ok = Parent[r] == o.Parent[i] && ix.Names.Eq(Name[r], o.Text, o.Off[i]); if (!ok && c > 1) for (int x = heads[r]; x >= 0 && !ok; x = XNext[x]) ok = XPar[x] == o.Parent[i] && ix.Names.Eq(XName[x], o.Text, o.Off[i]); if (!ok) return false; } return true;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string n, uint acc, int share, IntPtr sa, int disp, int fl, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(IntPtr h, byte* b, int n, out int got, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFilePointerEx(IntPtr h, long at, out long now, int how);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, int code, byte* i, int ni, byte* o, int no, out int got, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h); [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(IntPtr h, uint* i);
        [DllImport("kernel32.dll")] static extern IntPtr OpenFileById(IntPtr vol, long* id, uint acc, int share, IntPtr sa, uint fl); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetFinalPathNameByHandleW(IntPtr h, StringBuilder b, int n, int fl);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindFirstFileNameW(string f, int fl, ref int n, StringBuilder b); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool FindNextFileNameW(IntPtr h, ref int n, StringBuilder b);
    }

    // 모든 이름을 UTF-8로 이어 붙여 둔 곳
    unsafe class NamePool
    {
        readonly Mem m = new Mem(1L << 32); long used = 1; public long Used { get { return used; } } public long Wasted; public byte* P { get { return m.P; } }
        public uint Take(int n) { long e = Interlocked.Add(ref used, n); m.Need(e); return (uint)(e - n); }
        public uint Put(byte[] b) { uint o = Take(b.Length); Marshal.Copy(b, 0, (IntPtr)(P + o), b.Length); return o; }
        public uint Put(byte[] b, int at) { int n = 0; while (b[at + n] != 0) n++; n++; uint o = Take(n); Marshal.Copy(b, at, (IntPtr)(P + o), n); return o; }
        public bool Eq(uint o, byte[] b, int at) { byte* p = P + o; int i = 0; while (true) { if (p[i] != b[at + i]) return false; if (p[i] == 0) return true; i++; } }
        public void Waste(uint o) { byte* p = P + o; int n = 1; while (*p++ != 0) n++; Wasted += n; }
        public string Str(uint o) { byte* p = P + o; int n = 0; while (p[n] != 0) n++; return n == 0 ? "" : new string((sbyte*)p, 0, n, Encoding.UTF8); }
        public void Free() { m.Free(); }
    }
}
