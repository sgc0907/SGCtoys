// 알집 형식(alz, egg) 읽기. Windows의 libarchive가 모르는 형식이라 직접 푼다. (egg의 AZO 방식, 분할·솔리드 egg는 지원 안 함)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace SGCtoys
{
    sealed class EstReader : ZipReader
    {
        class Block { public int Method; public long Off, Comp, Size; public uint Crc; }
        class Ent { public ZipEntry Z; public readonly List<Block> Blocks = new List<Block>(); public byte[] Enc; public int EncMethod = -1; public uint Check; }

        readonly Stream s; readonly long len; readonly List<Ent> ents = new List<Ent>(); readonly string password; readonly Encoding enc;
        int at = -1, bi; Stream cur; Block blk; long left; uint crc; Crypt crypt; bool macChecked; readonly bool alz; Range range;

        public static bool Is(string file)
        {
            try { using (var f = LongFile.OpenRead(file)) { var b = new byte[4]; return f.Read(b, 0, 4) == 4 && ((b[0] == 'A' && b[1] == 'L' && b[2] == 'Z' && b[3] == 1) || (b[0] == 'E' && b[1] == 'G' && b[2] == 'G' && b[3] == 'A')); } }
            catch { return false; }
        }

        public EstReader(string file, string password, string charset)
        {
            this.password = password; enc = ZipNames.Enc(charset) ?? Encoding.GetEncoding(949);
            s = LongFile.OpenRead(file); len = s.Length;
            try { var r = new BinaryReader(s); alz = r.ReadUInt32() == 0x015A4C41; if (alz) Alz(r); else Egg(r); }
            catch (EndOfStreamException) { s.Dispose(); throw new ZipError("파일이 중간에 잘렸어요. 다시 받아 보세요."); }
            catch { s.Dispose(); throw; }
        }
        static ZipError Bad() { return new ZipError("압축 파일이 손상됐어요."); }

        void Alz(BinaryReader r)
        {
            r.ReadUInt32();
            while (true)
            {
                uint m = r.ReadUInt32();
                if (m == 0x015A4C43 || m == 0x025A4C43) return;      // CLZ: 목록 끝
                if (m != 0x015A4C42) throw Bad();                    // BLZ: 파일
                int nl = r.ReadUInt16(); byte attr = r.ReadByte(); uint t = r.ReadUInt32(); int d = r.ReadByte(); r.ReadByte();
                var e = new Ent(); var b = new Block(); int w = d >> 4;
                if (w != 0) { if (w != 1 && w != 2 && w != 4 && w != 8) throw Bad(); b.Method = r.ReadByte(); r.ReadByte(); b.Crc = r.ReadUInt32(); b.Comp = Num(r, w); b.Size = Num(r, w); }
                var name = r.ReadBytes(nl); if (name.Length < nl) throw new EndOfStreamException();
                if ((d & 1) != 0) { e.EncMethod = 0; e.Enc = r.ReadBytes(12); e.Check = b.Crc; }
                b.Off = s.Position; if (b.Comp < 0 || b.Off + b.Comp > len) throw new EndOfStreamException();
                e.Z = Make(enc.GetString(name), (attr & 0x10) != 0, b.Size, Dos(t), e.EncMethod >= 0);
                if (b.Size > 0) e.Blocks.Add(b); ents.Add(e); s.Position = b.Off + b.Comp;
            }
        }
        static long Num(BinaryReader r, int w) { return w == 1 ? r.ReadByte() : w == 2 ? r.ReadUInt16() : w == 4 ? r.ReadUInt32() : r.ReadInt64(); }
        static DateTime? Dos(uint t)
        {
            try { return new DateTime(1980 + (int)(t >> 25), (int)(t >> 21) & 15, (int)(t >> 16) & 31, (int)(t >> 11) & 31, (int)(t >> 5) & 63, Math.Min(59, (int)(t & 31) * 2), DateTimeKind.Local).ToUniversalTime(); } catch { return null; }
        }
        ZipEntry Make(string name, bool dir, long size, DateTime? t, bool pw)
        {
            return new ZipEntry { Index = ents.Count, Path = ZipEngine.Clean(name), IsDir = dir || name.EndsWith("/") || name.EndsWith("\\"), Size = size, Time = t, Encrypted = pw };
        }

        void Egg(BinaryReader r)
        {
            const uint End = 0x08E28222;
            r.ReadBytes(10); Ent e = null;
            for (uint m; (m = r.ReadUInt32()) != End; )
            {
                if (m == 0x24F5A262) throw new ZipError("여러 조각으로 나뉜 egg는 아직 풀 수 없어요.");
                if (m == 0x24E5A060) throw new ZipError("솔리드 방식으로 압축한 egg는 아직 풀 수 없어요.");
                Extra(r);
            }
            while (s.Position + 4 <= len)
            {
                uint m = r.ReadUInt32();
                if (m == End) return;
                if (m == 0x0A8590E3)
                {
                    r.ReadUInt32(); long size = r.ReadInt64(); e = new Ent(); string name = ""; bool dir = false; DateTime? t = null;
                    for (uint x; (x = r.ReadUInt32()) != End; )
                    {
                        byte fl; var b = Extra(r, out fl);
                        if (x == 0x0A8591AC)
                        {
                            int o = 0; Encoding en = Encoding.UTF8;
                            if ((fl & 8) != 0) { int cp = b.Length > 1 ? BitConverter.ToUInt16(b, 0) : 0; o += 2; en = enc; if (cp != 0) try { en = Encoding.GetEncoding(cp); } catch { } }
                            if ((fl & 16) != 0) o += 4;
                            if ((fl & 4) != 0 || o > b.Length) throw new ZipError("이름까지 암호화된 egg는 풀 수 없어요.");
                            name = en.GetString(b, o, b.Length - o);
                        }
                        else if (x == 0x2C86950B && b.Length >= 9) { try { t = DateTime.FromFileTimeUtc(BitConverter.ToInt64(b, 0)); } catch { } dir = (b[8] & 0x80) != 0; }
                        else if (x == 0x1EE922E5 && b.Length >= 20) { dir = (BitConverter.ToUInt32(b, 0) & 0xF000) == 0x4000; t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Math.Max(0, Math.Min(253402300799L, BitConverter.ToInt64(b, 12)))); }
                        else if (x == 0x08D1470F && b.Length > 0)
                        {
                            e.EncMethod = b[0]; e.Enc = new byte[b.Length - 1]; Array.Copy(b, 1, e.Enc, 0, e.Enc.Length);
                            if (e.EncMethod == 0) { if (e.Enc.Length < 16) throw Bad(); e.Check = BitConverter.ToUInt32(e.Enc, 12); Array.Resize(ref e.Enc, 12); }
                            else if (e.EncMethod > 2) throw new ZipError("이 암호 방식의 egg는 아직 풀 수 없어요.");
                            else if (e.Enc.Length < (e.EncMethod == 1 ? 20 : 28)) throw Bad();
                        }
                    }
                    e.Z = Make(name, dir, size, t, e.EncMethod >= 0); ents.Add(e);
                }
                else if (m == 0x02B50C13)
                {
                    var b = new Block { Method = r.ReadByte() }; r.ReadByte(); b.Size = r.ReadUInt32(); b.Comp = r.ReadUInt32(); b.Crc = r.ReadUInt32();
                    if (r.ReadUInt32() != End || e == null) throw Bad();
                    b.Off = s.Position; if (b.Off + b.Comp > len) throw new EndOfStreamException();
                    if (b.Size > 0) e.Blocks.Add(b); s.Position = b.Off + b.Comp;
                }
                else Extra(r); // 설명 등
            }
        }
        static byte[] Extra(BinaryReader r) { byte f; return Extra(r, out f); }
        static byte[] Extra(BinaryReader r, out byte fl)
        {
            fl = r.ReadByte(); uint n = (fl & 1) != 0 ? r.ReadUInt32() : r.ReadUInt16();
            if (n > 16 << 20) throw Bad(); var b = r.ReadBytes((int)n); if (b.Length < n) throw new EndOfStreamException(); return b;
        }

        // ---------------------------------------------------------------
        public override ZipEntry Next(int index) { at = index; bi = 0; cur = null; crypt = null; macChecked = false; return index < ents.Count ? ents[index].Z : null; }
        public override double Fraction { get { return len > 0 ? Math.Min(1.0, s.Position / (double)len) : 0; } }
        public override void Dispose() { s.Dispose(); }

        public override int Read(byte[] buf)
        {
            var e = ents[at];
            while (true)
            {
                if (cur == null)
                {
                    if (bi == 0 && e.EncMethod >= 0 && crypt == null) { crypt = Crypt.Open(e.EncMethod, e.Enc, password, e.Check); if (crypt == null) throw new ZipPasswordNeeded(); }
                    if (bi >= e.Blocks.Count)
                    {
                        if (crypt != null && !macChecked) { macChecked = true; if (!crypt.MacOk()) throw Bad(); }
                        return 0;
                    }
                    blk = e.Blocks[bi++]; left = blk.Size; crc = 0;
                    var raw = new Range(s, blk.Off, blk.Comp, crypt);
                    range = raw; if (blk.Method == 0) cur = raw;
                    if (blk.Method != 0)
                    {
                        int k = alz ? (blk.Method == 1 ? 2 : blk.Method == 2 ? 1 : 9) : blk.Method;
                        if (k == 1) cur = new DeflateStream(raw, CompressionMode.Decompress);
                        else if (k == 2) cur = new Bzip2Stream(raw, alz);
                        else if (k == 4) cur = ZipEngine.Lzma(raw, blk.Size);
                        else throw new ZipError(k == 3 ? "알집 전용 방식(AZO)으로 압축한 egg라 풀 수 없어요. 알집으로 풀어야 해요." : "알 수 없는 압축 방식이에요. (" + blk.Method + ")");
                    }
                }
                if (left > 0)
                {
                    int n;
                    try { n = cur.Read(buf, 0, (int)Math.Min(left, buf.Length)); } catch (InvalidDataException) { throw crypt != null && crypt.Weak ? (Exception)new ZipPasswordNeeded() : Bad(); }
                    if (n <= 0) throw Bad();
                    crc = ZipWriter.Crc32(crc, buf, n); left -= n; return n;
                }
                if (crc != blk.Crc) throw crypt != null && crypt.Weak ? (Exception)new ZipPasswordNeeded() : Bad();
                if (crypt != null) range.Skip(); // 암호 상태가 다음 블록과 이어지도록 남은 바이트도 지나간다
                cur = null;
            }
        }

        // 파일의 한 구간을 (필요하면 암호를 풀며) 읽기
        sealed class Range : ReadOnlyStream
        {
            readonly Stream s; long pos, left; readonly Crypt c;
            public Range(Stream s, long pos, long n, Crypt c) { this.s = s; this.pos = pos; left = n; this.c = c; }
            public override int Read(byte[] b, int o, int n)
            {
                n = (int)Math.Min(n, left); if (n <= 0) return 0;
                s.Position = pos; n = s.Read(b, o, n); pos += n; left -= n; if (c != null) c.Decode(b, o, n); return n;
            }
            public void Skip() { var t = new byte[8192]; while (Read(t, 0, t.Length) > 0) { } }
        }
    }

    abstract class ReadOnlyStream : Stream
    {
        public override bool CanRead { get { return true; } } public override bool CanSeek { get { return false; } } public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } } public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { } public override long Seek(long o, SeekOrigin w) { throw new NotSupportedException(); } public override void SetLength(long v) { throw new NotSupportedException(); } public override void Write(byte[] b, int o, int n) { throw new NotSupportedException(); }
    }

    // zip 2.0(ZipCrypto)과 WinZip AES (egg도 같은 방식)
    abstract class Crypt
    {
        public abstract void Decode(byte[] b, int o, int n);
        public virtual bool MacOk() { return true; }
        public virtual bool Weak { get { return false; } } // 암호가 맞는지 1바이트로만 확인돼 틀린 암호가 통과할 수 있음

        // 암호가 없거나 틀리면 null
        public static Crypt Open(int method, byte[] h, string pw, uint crc)
        {
            if (string.IsNullOrEmpty(pw)) return null;
            foreach (var e in new[] { Encoding.GetEncoding(949), Encoding.UTF8 })
            {
                if (method == 0) { var z = new Zip2(e.GetBytes(pw)); var t = (byte[])h.Clone(); z.Decode(t, 0, 12); if (t[11] == (byte)(crc >> 24)) return z; }
                else { var a = Aes.Try(method, h, e.GetBytes(pw)); if (a != null) return a; }
            }
            return null;
        }

        sealed class Zip2 : Crypt
        {
            uint a = 0x12345678, b = 0x23456789, c = 0x34567890;
            public Zip2(byte[] pw) { foreach (byte x in pw) Up(x); }
            void Up(byte x) { a = ZipWriter.Crc1(a, x); b = (b + (a & 255)) * 134775813 + 1; c = ZipWriter.Crc1(c, (byte)(b >> 24)); }
            public override void Decode(byte[] d, int o, int n) { for (int i = o; i < o + n; i++) { uint t = c | 2; d[i] ^= (byte)((t * (t ^ 1)) >> 8); Up(d[i]); } }
            public override bool Weak { get { return true; } }
        }

        sealed class Aes : Crypt
        {
            ICryptoTransform ecb; HMACSHA1 mac; byte[] want; readonly byte[] ctr = new byte[16], ks = new byte[16]; int used = 16;
            public static Aes Try(int m, byte[] h, byte[] pw)
            {
                int kl = m == 1 ? 16 : 32, sl = kl / 2; var salt = new byte[sl]; Array.Copy(h, salt, sl);
                byte[] k; using (var d = new Rfc2898DeriveBytes(pw, salt, 1000)) k = d.GetBytes(kl * 2 + 2);
                if (k[kl * 2] != h[sl] || k[kl * 2 + 1] != h[sl + 1]) return null;
                var a = new Aes(); var key = new byte[kl]; var mk = new byte[kl]; Array.Copy(k, key, kl); Array.Copy(k, kl, mk, 0, kl);
                a.ecb = new AesManaged { Mode = CipherMode.ECB, Padding = PaddingMode.None, KeySize = kl * 8, Key = key }.CreateEncryptor();
                a.mac = new HMACSHA1(mk); a.want = new byte[10]; Array.Copy(h, sl + 2, a.want, 0, 10); return a;
            }
            public override void Decode(byte[] d, int o, int n)
            {
                mac.TransformBlock(d, o, n, null, 0);
                for (int i = o; i < o + n; i++)
                {
                    if (used == 16) { for (int j = 0; j < 16 && ++ctr[j] == 0; j++) { } ecb.TransformBlock(ctr, 0, 16, ks, 0); used = 0; }
                    d[i] ^= ks[used++];
                }
            }
            public override bool MacOk() { mac.TransformFinalBlock(new byte[0], 0, 0); for (int i = 0; i < 10; i++) if (mac.Hash[i] != want[i]) return false; return true; }
        }
    }

    // bzip2 풀기. alz 변형: 'BZh9'가 없고 블록마다 'DLZ\1', 끝은 'DLZ\2', CRC·무작위 비트 없음
    sealed class Bzip2Stream : ReadOnlyStream
    {
        readonly Stream s; readonly bool alz; readonly byte[] ib = new byte[65536]; int ip, il; uint bb; int bn;
        int max; uint[] tt; bool end, started;
        int count; uint tp; int run, last; bool active; int pend; byte pendB;
        public Bzip2Stream(Stream s, bool alz) { this.s = s; this.alz = alz; }
        static InvalidDataException Bad() { return new InvalidDataException(); }

        int Bits(int n)
        {
            while (bn < n) { if (ip == il) { il = s.Read(ib, 0, ib.Length); ip = 0; if (il <= 0) throw Bad(); } bb = bb << 8 | ib[ip++]; bn += 8; }
            bn -= n; return (int)(bb >> bn & ((1u << n) - 1));
        }

        public override int Read(byte[] b, int off, int n)
        {
            int got = 0;
            while (got < n)
            {
                if (pend > 0) { int k = Math.Min(pend, n - got); for (int i = 0; i < k; i++) b[off + got + i] = pendB; pend -= k; got += k; continue; }
                if (!active) { if (end || !Block()) { end = true; break; } }
                if (count == 0) { active = false; continue; }
                tp = tt[tp]; byte c = (byte)tp; tp >>= 8; count--;
                if (run == 4) { run = 0; last = -1; pend = c; continue; }
                if (c == last) run++; else { run = 1; last = c; }
                pendB = c; b[off + got++] = c;
            }
            return got;
        }

        bool Block()
        {
            if (!started) { started = true; if (alz) max = 9; else { if (Bits(8) != 'B' || Bits(8) != 'Z' || Bits(8) != 'h') throw Bad(); max = Bits(8) - '0'; if (max < 1 || max > 9) throw Bad(); } tt = new uint[max * 100000]; }
            if (alz) { if (Bits(8) != 'D' || Bits(8) != 'L' || Bits(8) != 'Z') throw Bad(); int k = Bits(8); if (k == 2) return false; if (k != 1) throw Bad(); }
            else
            {
                int a = Bits(24), c = Bits(24); Bits(16); Bits(16);
                if (a == 0x177245 && c == 0x385090) return false;
                if (a != 0x314159 || c != 0x265359 || Bits(1) != 0) throw Bad();
            }
            int orig = Bits(24), map = Bits(16), ns = 0; var seq = new byte[256];
            for (int i = 0; i < 16; i++) if ((map >> (15 - i) & 1) != 0) { int m = Bits(16); for (int j = 0; j < 16; j++) if ((m >> (15 - j) & 1) != 0) seq[ns++] = (byte)(i * 16 + j); }
            int nt = Bits(3), nsel = Bits(15); if (ns == 0 || nt < 2 || nt > 6 || nsel == 0) throw Bad();
            var sel = new byte[nsel]; var mtf = new byte[] { 0, 1, 2, 3, 4, 5 };
            for (int i = 0; i < nsel; i++) { int j = 0; while (Bits(1) != 0) if (++j >= nt) throw Bad(); byte v = mtf[j]; for (; j > 0; j--) mtf[j] = mtf[j - 1]; sel[i] = mtf[0] = v; }
            int al = ns + 2; var lim = new int[nt][]; var bas = new int[nt][]; var perm = new int[nt][];
            for (int t = 0; t < nt; t++)
            {
                var L = new int[al]; int l = Bits(5);
                for (int i = 0; i < al; i++) { while (true) { if (l < 1 || l > 20) throw Bad(); if (Bits(1) == 0) break; l += Bits(1) == 0 ? 1 : -1; } L[i] = l; }
                var cnt = new int[22]; foreach (int x in L) cnt[x]++;
                lim[t] = new int[22]; bas[t] = new int[22]; perm[t] = new int[al]; int p = 0; for (int x = 1; x <= 20; x++) for (int i = 0; i < al; i++) if (L[i] == x) perm[t][p++] = i;
                int code = 0, idx = 0; for (int x = 1; x <= 20; x++) { bas[t][x] = idx - code; code += cnt[x]; idx += cnt[x]; lim[t][x] = code - 1; code <<= 1; }
            }
            var m2 = new byte[256]; for (int i = 0; i < ns; i++) m2[i] = seq[i];
            var freq = new int[257]; int nb = 0, g = -1, left = 0, r = 0, rb = 1; int[] li = null, ba = null, pe = null;
            while (true)
            {
                if (left == 0) { if (++g >= nsel) throw Bad(); left = 50; li = lim[sel[g]]; ba = bas[sel[g]]; pe = perm[sel[g]]; }
                left--; int n = 1, v = Bits(1); while (v > li[n]) { if (++n > 20) throw Bad(); v = v << 1 | Bits(1); }
                int q = v + ba[n]; if (q < 0 || q >= al) throw Bad(); int sy = pe[q];
                if (sy <= 1) { if (rb > 1 << 21) throw Bad(); r += rb << sy; rb <<= 1; continue; }
                if (r > 0) { if (nb + r > tt.Length) throw Bad(); byte c = m2[0]; freq[c + 1] += r; while (r > 0) { tt[nb++] = c; r--; } } rb = 1;
                if (sy == al - 1) break;
                int mi = sy - 1; byte cc = m2[mi]; Buffer.BlockCopy(m2, 0, m2, 1, mi); m2[0] = cc; if (nb >= tt.Length) throw Bad(); tt[nb++] = cc; freq[cc + 1]++;
            }
            if (orig >= nb) throw Bad();
            for (int i = 1; i <= 256; i++) freq[i] += freq[i - 1];
            for (int i = 0; i < nb; i++) tt[freq[(byte)tt[i]]++] |= (uint)i << 8;
            tp = tt[orig] >> 8; count = nb; run = 0; last = -1; active = true; return true;
        }
    }
}
