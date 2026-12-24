// 여러 코어로 동시에 압축하는 zip 쓰기. 1MB 조각마다 따로 deflate(zlib, .NET에 든 clrcompression.dll)한 뒤 순서대로 이어 붙인다 (pigz와 같은 방식).
// libarchive는 한 코어만 써서 200MB에 6.6초 걸렸음. 암호 zip은 libarchive로 만든다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SGCtoys
{
    sealed class ZipWriter
    {
        const int Chunk = 1 << 20;
        class Part { public byte[] Data; public int Len, InLen; public uint Crc; public string Error; }
        class Ent { public byte[] Name; public bool Dir; public uint Crc; public long Size, Comp, Off; public DateTime Time; public ushort Method; }

        readonly FileStream o; readonly List<Ent> ents = new List<Ent>(); readonly int level, max;
        readonly Stack<byte[]> pool = new Stack<byte[]>();
        // 앞 파일들의 조각이 압축되는 동안 다음 파일도 읽어서 넘긴다 (작은 파일이 많을 때도 빠르게)
        class Pending { public Ent E; public Task<Part> P; public bool First, Last; public Action<string> Failed; }
        readonly Queue<Pending> q = new Queue<Pending>();

        static bool? ok;
        public static bool Available
        {
            get
            {
                if (ok == null)
                    try
                    {
                        LoadLibraryW(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "clrcompression.dll"));
                        var p = Deflate(new byte[] { 1, 2, 3 }, 3, true, 6); ok = p.Len > 0 && p.Crc == 0x55BC801D;
                    }
                    catch { ok = false; }
                return ok.Value;
            }
        }

        public ZipWriter(FileStream o, int level)
        {
            this.o = o; this.level = level; max = Environment.ProcessorCount * 2;
            int w, io; ThreadPool.GetMinThreads(out w, out io); ThreadPool.SetMinThreads(Math.Max(w, Environment.ProcessorCount), io);
        }

        // name은 '/' 구분. fs가 null이면 폴더
        public void Add(string name, FileStream fs, long size, DateTime utc, Action<int> read)
        {
            var e = new Ent { Name = Encoding.UTF8.GetBytes(fs == null ? name + "/" : name), Dir = fs == null, Size = size, Time = utc, Method = (ushort)(size > 0 ? 8 : 0) };
            if (e.Name.Length > 65535) throw new ZipError("이름이 너무 길어요: " + name);
            if (size == 0) { Push(new Pending { E = e, First = true, Last = true }); return; }
            long left = size;
            while (left > 0)
            {
                byte[] b = null; lock (pool) if (pool.Count > 0) b = pool.Pop();
                if (b == null) b = new byte[Chunk];
                int want = (int)Math.Min(left, Chunk), n = 0, r;
                while (n < want && (r = fs.Read(b, n, want - n)) > 0) n += r;
                if (n < want) throw new ZipError(name + ": 압축하는 동안 파일이 바뀌었어요.");
                bool first = left == size; left -= n; bool last = left == 0;
                Push(new Pending { E = e, First = first, Last = last, P = Task.Factory.StartNew(() => { var p = Deflate(b, n, last, level); lock (pool) pool.Push(b); return p; }) });
                read(n);
            }
        }

        // 작은 파일: 열기·읽기까지 작업 스레드에서 (파일을 열 때마다 백신이 검사해 한 줄로 하면 느림). 못 열면 failed(이유)
        public void AddSmall(string name, Func<FileStream> open, DateTime utc, Action<string> failed)
        {
            var e = new Ent { Name = Encoding.UTF8.GetBytes(name), Time = utc };
            if (e.Name.Length > 65535) throw new ZipError("이름이 너무 길어요: " + name);
            Push(new Pending { E = e, First = true, Last = true, Failed = failed, P = Task.Factory.StartNew(() =>
            {
                byte[] b;
                try
                {
                    using (var fs = open())
                    {
                        if (fs.Length > Chunk * 4) return new Part { Error = "압축하는 동안 파일이 커졌어요." };
                        b = new byte[fs.Length]; int n = 0, r; while (n < b.Length && (r = fs.Read(b, n, b.Length - n)) > 0) n += r;
                        if (n < b.Length) Array.Resize(ref b, n);
                    }
                }
                catch (Exception x) { return new Part { Error = x.Message }; }
                return b.Length == 0 ? new Part { Data = b } : Deflate(b, b.Length, true, level);
            }) });
        }
        public const int Small = Chunk;

        void Push(Pending p) { q.Enqueue(p); while (q.Count > max) Write(q.Dequeue()); }

        void Write(Pending x)
        {
            var e = x.E; Part p = null;
            if (x.P != null) try { p = x.P.Result; } catch (AggregateException a) { throw a.InnerException; }
            if (p != null && p.Error != null) { x.Failed(p.Error); return; }
            if (x.Failed != null) { e.Size = p.InLen; e.Method = (ushort)(p.InLen > 0 ? 8 : 0); }
            if (x.First)
            {
                e.Off = o.Position; ents.Add(e);
                if (x.Last && p != null) { e.Crc = p.Crc; e.Comp = p.Len; } // 한 조각짜리는 되돌아가 고칠 필요 없음
                Local(e);
                if (x.Last) { if (p != null) o.Write(p.Data, 0, p.Len); return; }
            }
            e.Crc = x.First ? p.Crc : Combine(e.Crc, p.Crc, p.InLen);
            e.Comp += p.Len; o.Write(p.Data, 0, p.Len);
            if (x.Last) { long end = o.Position; o.Position = e.Off; Local(e); o.Position = end; }
        }

        static bool Big(Ent e) { return e.Size >= 0xF0000000L; }

        void Local(Ent e)
        {
            var w = new BinaryWriter(o); bool z = Big(e);
            w.Write(0x04034b50u); Common(w, e, z);
            w.Write((ushort)e.Name.Length); w.Write((ushort)((z ? 20 : 0) + 9)); w.Write(e.Name);
            if (z) { w.Write((ushort)1); w.Write((ushort)16); w.Write(e.Size); w.Write(e.Comp); }
            Stamp(w, e); w.Flush();
        }
        static void Common(BinaryWriter w, Ent e, bool z)
        {
            var t = e.Time.ToLocalTime(); if (t.Year < 1980) t = new DateTime(1980, 1, 1); if (t.Year > 2107) t = new DateTime(2107, 12, 31);
            w.Write((ushort)(z ? 45 : 20)); w.Write((ushort)0x800); w.Write(e.Method);
            w.Write((ushort)(t.Hour << 11 | t.Minute << 5 | t.Second / 2)); w.Write((ushort)((t.Year - 1980) << 9 | t.Month << 5 | t.Day));
            w.Write(e.Crc); w.Write(z ? 0xFFFFFFFFu : (uint)e.Comp); w.Write(z ? 0xFFFFFFFFu : (uint)e.Size);
        }
        static void Stamp(BinaryWriter w, Ent e)
        {   // UTC 수정 시각 (초 단위까지 정확)
            double s = (e.Time - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            w.Write((ushort)0x5455); w.Write((ushort)5); w.Write((byte)1); w.Write((int)Math.Max(0, Math.Min(int.MaxValue, s)));
        }

        public void Finish()
        {
            while (q.Count > 0) Write(q.Dequeue());
            long cd = o.Position; var w = new BinaryWriter(o);
            foreach (var e in ents)
            {
                bool z = Big(e), zo = e.Off >= 0xFFFFFFFFL; int zl = (z ? 16 : 0) + (zo ? 8 : 0);
                w.Write(0x02014b50u); w.Write((ushort)45); Common(w, e, z);
                w.Write((ushort)e.Name.Length); w.Write((ushort)((zl > 0 ? zl + 4 : 0) + 9)); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
                w.Write(e.Dir ? 0x10u : 0x20u); w.Write(zo ? 0xFFFFFFFFu : (uint)e.Off); w.Write(e.Name);
                if (zl > 0) { w.Write((ushort)1); w.Write((ushort)zl); if (z) { w.Write(e.Size); w.Write(e.Comp); } if (zo) w.Write(e.Off); }
                Stamp(w, e);
            }
            w.Flush(); long end = o.Position, len = end - cd;
            bool big = ents.Count >= 0xFFFF || cd >= 0xFFFFFFFFL || len >= 0xFFFFFFFFL;
            if (big)
            {
                w.Write(0x06064b50u); w.Write(44L); w.Write((ushort)45); w.Write((ushort)45); w.Write(0u); w.Write(0u);
                w.Write((long)ents.Count); w.Write((long)ents.Count); w.Write(len); w.Write(cd);
                w.Write(0x07064b50u); w.Write(0u); w.Write(end); w.Write(1u);
            }
            ushort c = big ? (ushort)0xFFFF : (ushort)ents.Count;
            w.Write(0x06054b50u); w.Write(0u); w.Write(c); w.Write(c); w.Write(big ? 0xFFFFFFFFu : (uint)len); w.Write(big ? 0xFFFFFFFFu : (uint)cd); w.Write((ushort)0); w.Flush();
        }

        // 취소·오류 때 돌고 있는 조각이 끝나길 기다림
        public void Drain() { foreach (var p in q) if (p.P != null) try { p.P.Wait(); } catch { } q.Clear(); }

        static Part Deflate(byte[] src, int n, bool last, int level)
        {
            var z = new ZStream(); var dst = new byte[n + n / 1000 + 256];
            int rc = deflateInit2_(ref z, level, 8, -15, 8, 0, "1.2.3", Marshal.SizeOf(typeof(ZStream)));
            if (rc != 0) throw new ZipError("압축 엔진 오류 " + rc);
            var a = GCHandle.Alloc(src, GCHandleType.Pinned); var b = GCHandle.Alloc(dst, GCHandleType.Pinned);
            try
            {
                z.next_in = a.AddrOfPinnedObject(); z.avail_in = (uint)n; z.next_out = b.AddrOfPinnedObject(); z.avail_out = (uint)dst.Length;
                rc = deflate(ref z, last ? 4 /*Z_FINISH*/ : 2 /*Z_SYNC_FLUSH: 바이트 경계에서 끝나 이어 붙일 수 있음*/);
                if (last ? rc != 1 : rc != 0 || z.avail_in != 0 || z.avail_out == 0) throw new ZipError("압축 엔진 오류 " + rc);
                return new Part { Data = dst, Len = dst.Length - (int)z.avail_out, InLen = n, Crc = Crc32(src, n) };
            }
            finally { deflateEnd(ref z); a.Free(); b.Free(); }
        }

        // ---- CRC32 (8바이트씩) ----
        static readonly uint[][] T = Tables();
        static uint[][] Tables()
        {
            var t = new uint[8][]; for (int k = 0; k < 8; k++) t[k] = new uint[256];
            for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; t[0][i] = c; }
            for (int i = 0; i < 256; i++) for (int k = 1; k < 8; k++) t[k][i] = t[0][t[k - 1][i] & 255] ^ (t[k - 1][i] >> 8);
            return t;
        }
        static uint Crc32(byte[] b, int n) { return Crc32(0, b, n); }
        public static uint Crc1(uint c, byte b) { return T[0][(c ^ b) & 255] ^ (c >> 8); }
        public static uint Crc32(uint seed, byte[] b, int n)
        {
            uint c = ~seed; int i = 0;
            uint[] t0 = T[0], t1 = T[1], t2 = T[2], t3 = T[3], t4 = T[4], t5 = T[5], t6 = T[6], t7 = T[7];
            for (; i + 8 <= n; i += 8)
            {
                c ^= (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24);
                c = t7[c & 255] ^ t6[(c >> 8) & 255] ^ t5[(c >> 16) & 255] ^ t4[c >> 24] ^ t3[b[i + 4]] ^ t2[b[i + 5]] ^ t1[b[i + 6]] ^ t0[b[i + 7]];
            }
            for (; i < n; i++) c = t0[(c ^ b[i]) & 255] ^ (c >> 8);
            return ~c;
        }
        // 앞 조각과 뒤 조각의 CRC를 합침 (zlib crc32_combine)
        static uint Combine(uint a, uint b, long len)
        {
            var even = new uint[32]; var odd = new uint[32];
            odd[0] = 0xEDB88320; for (int i = 1; i < 32; i++) odd[i] = 1u << (i - 1);
            Square(even, odd); Square(odd, even);
            do
            {
                Square(even, odd); if ((len & 1) != 0) a = Times(even, a); len >>= 1; if (len == 0) break;
                Square(odd, even); if ((len & 1) != 0) a = Times(odd, a); len >>= 1;
            } while (len != 0);
            return a ^ b;
        }
        static uint Times(uint[] m, uint v) { uint s = 0; for (int i = 0; v != 0; v >>= 1, i++) if ((v & 1) != 0) s ^= m[i]; return s; }
        static void Square(uint[] d, uint[] m) { for (int i = 0; i < 32; i++) d[i] = Times(m, m[i]); }

        [StructLayout(LayoutKind.Sequential)]
        struct ZStream { public IntPtr next_in; public uint avail_in, total_in; public IntPtr next_out; public uint avail_out, total_out; public IntPtr msg, state, zalloc, zfree, opaque; public int data_type; public uint adler, reserved; }
        [DllImport("clrcompression.dll", CharSet = CharSet.Ansi)] static extern int deflateInit2_(ref ZStream z, int level, int method, int bits, int mem, int strategy, string ver, int size);
        [DllImport("clrcompression.dll")] static extern int deflate(ref ZStream z, int flush);
        [DllImport("clrcompression.dll")] static extern int deflateEnd(ref ZStream z);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string p);
    }
}
