// ZipDeck 엔진: Windows에 들어 있는 libarchive(System32\archiveint.dll)를 직접 부른다. 따로 설치하는 것 없음.
// 읽기: zip, 7z, rar, tar(.gz .bz2 .xz .zst), cab, lzh, iso, 단독 gz/bz2/xz/zst   쓰기: zip(AES-256 암호), 7z, tar.gz
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SGCtoys
{
    class ZipError : Exception { public ZipError(string m) : base(m) { } }
    class ZipCanceled : Exception { }
    class ZipPasswordNeeded : Exception { }

    class ZipEntry
    {
        public int Index;
        public string Path;      // 정리된 상대 경로 ('\' 구분). 쓸 수 없는 이름이면 ""
        public bool IsDir, IsLink, Encrypted;
        public string HardLink;
        public long Size = -1;
        public DateTime? Time;   // UTC
    }

    // 형식별 읽기: Next로 항목을 넘기고 Read로 그 내용을 읽는다 (0이면 끝)
    abstract class ZipReader : IDisposable
    {
        public abstract ZipEntry Next(int index);
        public abstract int Read(byte[] buf);
        public abstract double Fraction { get; }
        public abstract void Dispose();
    }

    enum ZipConflict { Overwrite, KeepBoth, Skip }

    // 작업 하나의 상태와 화면으로 물어볼 것들
    class ZipJob
    {
        public volatile bool Cancel;
        public string Password;
        public string Charset;   // 파일 이름 언어를 직접 고른 경우 ("CP932" 등), null = 자동
        public Action<string, double> Progress = delegate { };         // 지금 파일, 0~1
        public Func<string, bool, string> AskPassword = delegate { return null; };  // 압축 파일, 틀렸는지 → 암호 (null = 취소)
        public Func<string, ZipConflict> AskConflict = delegate { return ZipConflict.KeepBoth; };
        public readonly List<string> Problems = new List<string>();
        public int Files;
        public void Check() { if (Cancel) throw new ZipCanceled(); }
    }

    static class ZipEngine
    {
        public static readonly string[] Extensions = { "zip", "zipx", "7z", "rar", "alz", "egg", "tar", "gz", "tgz", "bz2", "bz", "tbz", "tbz2", "xz", "txz", "zst", "tzst", "lzma", "tlz", "lz", "z", "cab", "lzh", "lha", "001", "iso", "cbz", "cpio", "rpm", "deb", "xar" };
        static readonly string[] RawExt = { ".gz", ".bz2", ".xz", ".zst", ".lzma", ".z", ".lz", ".bz" };

        // ---------------------------------------------------------------
        // 읽기
        // ---------------------------------------------------------------
        sealed class Reader : ZipReader
        {
            public IntPtr A; public bool Raw; readonly bool zip; string temp; readonly string file; public readonly long Length;
            readonly Encoding pick;
            public Reader(string file, string password, string charset, bool raw)
            {
                this.file = file; Raw = raw; pick = ZipNames.Enc(charset);
                var vol = ZipVolumes.All(file); foreach (var v in vol) Length += LongFile.Length(v);
                if (vol.Count > 1 && file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) vol[vol.Count - 1] = temp = ZipSpan.Fix(vol);
                A = archive_read_new();
                archive_read_support_filter_all(A);
                if (raw) archive_read_support_format_raw(A); else archive_read_support_format_all(A);
                zip = temp != null || ZipNames.IsZip(file);
                string cs = charset ?? ZipNames.Charset(file);
                if (cs != null) archive_read_set_options(A, "zip:hdrcharset=" + cs);
                if (!string.IsNullOrEmpty(password))
                    foreach (var enc in new[] { Encoding.UTF8, Encoding.GetEncoding(949) }) archive_read_add_passphrase(A, Z(enc.GetBytes(password)));
                var ptr = new IntPtr[vol.Count + 1]; int rc;
                try { for (int i = 0; i < vol.Count; i++) ptr[i] = Marshal.StringToHGlobalUni(LongFile.P(vol[i])); rc = archive_read_open_filenames_w(A, ptr, (IntPtr)(1 << 18)); }
                finally { foreach (var x in ptr) if (x != IntPtr.Zero) Marshal.FreeHGlobal(x); }
                if (rc < -20) { string m = Err(A); Dispose(); throw new ZipError(Korean(m)); }
            }
            static byte[] Z(byte[] b) { Array.Resize(ref b, b.Length + 1); return b; }

            // tar 등은 이름의 인코딩 표시가 없어서(반디집 tar는 CP949) 원래 바이트를 보고 정한다. zip은 ZipNames가 미리 정함
            string Name(IntPtr wide, IntPtr bytes)
            {
                string w = Marshal.PtrToStringUni(wide);
                if (zip || bytes == IntPtr.Zero) return w;
                if (w != null) { bool odd = false; foreach (char c in w) { if (c > 255) return w; if (c > 127) odd = true; } if (!odd) return w; }
                int n = 0; while (Marshal.ReadByte(bytes, n) != 0) n++;
                var b = new byte[n]; Marshal.Copy(bytes, b, 0, n);
                if (pick != null) return pick.GetString(b);
                try { return new UTF8Encoding(false, true).GetString(b); } catch { }
                try { return Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(b); } catch { }
                return w ?? Encoding.Default.GetString(b);
            }

            // 끝이면 null
            public override ZipEntry Next(int index)
            {
                IntPtr e; int rc = archive_read_next_header(A, out e);
                if (rc == 1) return null;
                if (rc <= -25) throw Fail(A);
                var z = new ZipEntry { Index = index };
                string p = Name(archive_entry_pathname_w(e), archive_entry_pathname(e)) ?? "";
                int type = archive_entry_filetype(e);
                z.IsDir = type == 0x4000 || p.EndsWith("/") || p.EndsWith("\\");
                z.HardLink = Name(archive_entry_hardlink_w(e), archive_entry_hardlink(e));
                if (z.HardLink != null) z.HardLink = Clean(z.HardLink);
                z.IsLink = type == 0xA000;
                z.Path = Raw ? Clean(RawName(file)) : Clean(p);
                if (archive_entry_size_is_set(e) != 0) z.Size = archive_entry_size(e);
                z.Encrypted = archive_entry_is_encrypted(e) != 0;
                long t = archive_entry_mtime(e);
                if (t > 0 && t < 253402300799L) z.Time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t);
                return z;
            }
            public override int Read(byte[] buf)
            {
                while (true) { long n = (long)archive_read_data(A, buf, (IntPtr)buf.Length); if (n == -10) continue; if (n < 0) throw Fail(A); return (int)n; }
            }
            public override double Fraction { get { return Length > 0 ? Math.Min(1.0, archive_filter_bytes(A, -1) / (double)Length) : 0; } }
            public override void Dispose() { if (A != IntPtr.Zero) { archive_read_free(A); A = IntPtr.Zero; } if (temp != null) { try { File.Delete(temp); } catch { } temp = null; } }
        }

        // 압축 형식을 못 알아보면 단독 gz/xz 등으로 다시 시도
        static string RawName(string f)
        {
            string n = System.IO.Path.GetFileName(f), x = System.IO.Path.GetExtension(n).ToLowerInvariant();
            if (n.Length > 4 && char.IsDigit(n[n.Length - 1]) && x.Length == 4) n = n.Substring(0, n.Length - 4); // .001
            return System.IO.Path.GetFileNameWithoutExtension(n);
        }

        static ZipReader Open(string file, ZipJob job, out ZipEntry first)
        {
            string password = job.Password; file = ZipVolumes.First(file);
            if (EstReader.Is(file)) { var x = new EstReader(file, password, job.Charset); first = x.Next(0); return x; }
            Reader r = null;
            try { r = new Reader(file, password, job.Charset, false); first = r.Next(0); return r; }
            catch (ZipError)
            {
                if (r != null) r.Dispose();
                if (Array.IndexOf(RawExt, System.IO.Path.GetExtension(ZipVolumes.Base(file)).ToLowerInvariant()) < 0) throw;
            }
            catch { if (r != null) r.Dispose(); throw; }
            r = new Reader(file, password, job.Charset, true);
            try { first = r.Next(0); return r; } catch { r.Dispose(); throw; }
        }

        public static List<ZipEntry> List(string file, ZipJob job)
        {
            var l = new List<ZipEntry>(); ZipEntry e;
            using (var r = Open(file, job, out e))
                for (; e != null; e = r.Next(e.Index + 1)) { job.Check(); l.Add(e); }
            Empty(l.Count > 0, file);
            return l;
        }

        // libarchive는 UDF로 만든 iso를 빈 것으로 읽는다 → 성공한 척하지 않고 알린다
        static void Empty(bool any, string file)
        {
            if (!any) throw new ZipError(file.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) ? "이 iso는 ZipDeck이 읽지 못해요. 우클릭 → 탑재로 열어 주세요." : "압축 파일 안에 파일이 없어요.");
        }

        // map: 항목 → 저장할 전체 경로 (null = 건너뜀)
        public static void Extract(string file, Func<ZipEntry, string> map, ZipJob job)
        {
            byte[] zone = LongFile.ReadZone(file); // 인터넷에서 받은 표시를 푼 파일에도 그대로
            var done = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var dirTimes = new List<KeyValuePair<string, DateTime>>();
            int resume = 0; bool wrong = false;
            while (true)
            {
                try { ExtractFrom(file, map, job, zone, done, dirTimes, ref resume); break; }
                catch (ZipPasswordNeeded)
                {
                    wrong = !string.IsNullOrEmpty(job.Password);
                    job.Password = job.AskPassword(file, wrong);
                    if (string.IsNullOrEmpty(job.Password)) throw new ZipCanceled();
                }
            }
            for (int i = dirTimes.Count - 1; i >= 0; i--) LongFile.SetDirTime(dirTimes[i].Key, dirTimes[i].Value);
        }

        static void ExtractFrom(string file, Func<ZipEntry, string> map, ZipJob job, byte[] zone, Dictionary<string, string> done, List<KeyValuePair<string, DateTime>> dirTimes, ref int resume)
        {
            var buf = new byte[1 << 18]; ZipEntry e; string lastDir = null;
            using (var closing = new Closer())
            using (var r = Open(file, job, out e))
            {
                Empty(e != null, file);
                for (; e != null; e = r.Next(e.Index + 1))
                {
                    job.Check();
                    if (e.Index < resume) continue;
                    string dst = e.Path.Length == 0 ? null : map(e);
                    if (dst == null) { resume = e.Index + 1; continue; }
                    job.Progress(e.Path, r.Fraction);
                    if (e.IsDir) { LongFile.CreateDirs(dst); if (e.Time != null) dirTimes.Add(new KeyValuePair<string, DateTime>(dst, e.Time.Value)); resume = e.Index + 1; continue; }
                    if (e.IsLink) { job.Problems.Add(e.Path + ": 바로 가기 링크라 건너뜀"); resume = e.Index + 1; continue; }

                    string dir = LongFile.Parent(dst);
                    if (dir != lastDir) { LongFile.CreateDirs(dir); lastDir = dir; }
                    // 새 파일은 바로 쓰고, 같은 이름이 있을 때만 옆에 다 쓴 뒤 바꾼다 (파일마다 여닫는 횟수를 줄여 작은 파일이 많을 때 빠르게)
                    bool fresh = e.HardLink == null; FileStream fs0 = null;
                    if (fresh) { fs0 = LongFile.CreateNew(dst); fresh = fs0 != null; }
                    string part = fresh ? dst : dst + ".sgcpart";
                    try
                    {
                        if (e.HardLink != null)
                        {
                            string src;
                            closing.Wait(0); if (!done.TryGetValue(e.HardLink, out src)) { job.Problems.Add(e.Path + ": 원본이 없는 링크라 건너뜀"); resume = e.Index + 1; continue; }
                            LongFile.Copy(src, part);
                        }
                        else
                        {
                            var fs = fs0 ?? LongFile.Create(part);
                            try {
                            while (true)
                            {
                                job.Check();
                                int n = r.Read(buf); if (n == 0) break;
                                fs.Write(buf, 0, n);
                                job.Progress(e.Path, r.Fraction);
                            }
                            fs.Flush(); if (e.Time != null) LongFile.SetTime(fs.SafeFileHandle, e.Time.Value);
                            }
                            catch { fs.Dispose(); throw; }
                            // 파일을 닫을 때 백신이 검사하느라 기다리므로 새 파일은 작업 스레드에서 닫는다
                            if (fresh) closing.Add(fs, zone, dst); else fs.Dispose();
                        }
                        if (!fresh && LongFile.Exists(dst))
                        {
                            var c = LongFile.IsDir(dst) ? ZipConflict.KeepBoth : job.AskConflict(dst);
                            job.Check();
                            if (c == ZipConflict.Skip) { LongFile.Delete(part); resume = e.Index + 1; continue; }
                            if (c == ZipConflict.KeepBoth) dst = LongFile.Unique(dst);
                        }
                        if (!fresh) LongFile.Move(part, dst, true);
                        if (zone != null && !fresh) LongFile.WriteZone(dst, zone);
                    }
                    catch { LongFile.Delete(part); throw; }
                    done[e.Path] = dst; job.Files++;
                    resume = e.Index + 1;
                }
                closing.Wait(0);
            }
        }

        sealed class Closer : IDisposable
        {
            readonly Queue<System.Threading.Tasks.Task> q = new Queue<System.Threading.Tasks.Task>();
            public void Add(FileStream fs, byte[] zone, string dst)
            {
                q.Enqueue(System.Threading.Tasks.Task.Factory.StartNew(() => { fs.Dispose(); if (zone != null) LongFile.WriteZone(dst, zone); }));
                Wait(64);
            }
            public void Wait(int keep) { while (q.Count > keep) try { q.Dequeue().Wait(); } catch (AggregateException a) { throw new ZipError(a.InnerException.Message); } }
            public void Dispose() { foreach (var t in q) try { t.Wait(); } catch { } }
        }

        // 내용이 모두 멀쩡한지 (저장하지 않고 끝까지 읽기)
        public static void Test(string file, ZipJob job)
        {
            var buf = new byte[1 << 18]; ZipEntry e;
            using (var r = Open(file, job, out e))
                for (; e != null; e = r.Next(e.Index + 1))
                {
                    if (e.IsDir || e.IsLink || e.HardLink != null) continue;
                    while (r.Read(buf) != 0) job.Check();
                    job.Files++;
                }
        }

        // egg의 LZMA 블록: 앞 4바이트(버전·속성 길이)와 속성 5바이트를 .lzma 머리로 바꿔 libarchive로 푼다
        public static Stream Lzma(Stream raw, long size)
        {
            var m = new MemoryStream(); raw.CopyTo(m); var c = m.ToArray();
            if (c.Length < 9 || size > 1 << 30) throw new InvalidDataException();
            var b = new byte[c.Length + 4]; Array.Copy(c, 4, b, 0, 5); BitConverter.GetBytes(size).CopyTo(b, 5); Array.Copy(c, 9, b, 13, c.Length - 9);
            var h = GCHandle.Alloc(b, GCHandleType.Pinned); IntPtr a = archive_read_new();
            try
            {
                archive_read_support_filter_all(a); archive_read_support_format_raw(a); IntPtr e; var o = new byte[size]; var t = new byte[1 << 18]; int n = 0;
                if (archive_read_open_memory(a, h.AddrOfPinnedObject(), (IntPtr)b.Length) != 0 || archive_read_next_header(a, out e) < -20) throw new InvalidDataException();
                while (n < o.Length) { long k = (long)archive_read_data(a, t, (IntPtr)Math.Min(t.Length, o.Length - n)); if (k <= 0) throw new InvalidDataException(); Array.Copy(t, 0, o, n, (int)k); n += (int)k; }
                return new MemoryStream(o);
            }
            finally { archive_read_free(a); h.Free(); }
        }

        static Exception Fail(IntPtr a)
        {
            string m = Err(a);
            if (m.IndexOf("passphrase", StringComparison.OrdinalIgnoreCase) >= 0) return new ZipPasswordNeeded();
            return new ZipError(Korean(m));
        }
        static string Err(IntPtr a) { return Marshal.PtrToStringAnsi(archive_error_string(a)) ?? "알 수 없는 오류"; }
        static string Korean(string m)
        {
            if (m.IndexOf("ncrypt", StringComparison.Ordinal) >= 0) return "암호가 걸린 이 형식(7z·rar)은 아직 풀 수 없어요. zip 암호만 지원해요.";
            if (m.IndexOf("Unrecognized", StringComparison.OrdinalIgnoreCase) >= 0) return "압축 파일이 아니거나 지원하지 않는 형식이에요.";
            if (m.IndexOf("runcated", StringComparison.Ordinal) >= 0) return "파일이 중간에 잘렸어요. 다시 받아 보세요.";
            if (m.IndexOf("CRC", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("checksum", StringComparison.OrdinalIgnoreCase) >= 0) return "압축 파일이 손상됐어요. (" + m + ")";
            return "압축 파일을 읽지 못했어요. (" + m + ")";
        }

        // 압축 파일 안의 이름을 안전한 상대 경로로: 상위 폴더(..)·드라이브·쓸 수 없는 글자·예약 이름 처리
        public static string Clean(string p)
        {
            var parts = new List<string>();
            foreach (var raw in p.Split('/', '\\'))
            {
                var sb = new StringBuilder();
                foreach (char c in raw) sb.Append(c < 32 || "<>:\"|?*".IndexOf(c) >= 0 ? '_' : c);
                string s = sb.ToString().TrimEnd(' ', '.');
                if (s.Length == 0) { if (raw.Trim('.', ' ').Length == 0) continue; s = "_"; }
                string stem = s.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
                if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9')) s = "_" + s;
                parts.Add(s);
            }
            return string.Join("\\", parts.ToArray());
        }

        // ---------------------------------------------------------------
        // 압축하기
        // ---------------------------------------------------------------
        class Src { public string Full, Name; public bool Dir; public long Size; public DateTime Time; }

        // items: 압축할 파일·폴더의 전체 경로. format: "zip", "7z", "tar.gz". 다 만든 뒤 이름을 바꿔서 놓으므로 중간에 끊겨도 반쪽 파일이 남지 않는다
        public static void Create(string output, IList<string> items, string format, int level, ZipJob job)
        {
            string part = output + ".sgcpart";
            var list = new List<Src>(); long total = 0, doneBytes = 0;
            foreach (var it in items) Collect(it.TrimEnd('\\'), System.IO.Path.GetFileName(it.TrimEnd('\\')), list, job, part);
            foreach (var s in list) total += s.Size;

            if (format == "zip" && string.IsNullOrEmpty(job.Password) && ZipWriter.Available) { CreateFast(part, list, total, level, job); LongFile.Move(part, output, true); return; }

            IntPtr a = archive_write_new(), e = archive_entry_new();
            bool ok = false;
            try
            {
                if (format == "7z") archive_write_set_format_7zip(a);
                else if (format == "tar.gz") { archive_write_set_format_pax_restricted(a); archive_write_add_filter_gzip(a); }
                else
                {
                    archive_write_set_format_zip(a);
                    Must(a, archive_write_set_options(a, "zip:hdrcharset=UTF-8"));
                    if (!string.IsNullOrEmpty(job.Password))
                    {
                        Must(a, archive_write_set_options(a, "zip:encryption=aes256"));
                        var b = Encoding.UTF8.GetBytes(job.Password); Array.Resize(ref b, b.Length + 1);
                        Must(a, archive_write_set_passphrase(a, b));
                    }
                }
                if (!string.IsNullOrEmpty(job.Password) && format != "zip") throw new ZipError("암호는 zip으로 압축할 때만 걸 수 있어요.");
                Must(a, archive_write_set_options(a, "compression-level=" + level));
                Must(a, archive_write_open_filename_w(a, LongFile.P(part)));

                var buf = new byte[1 << 18];
                foreach (var s in list)
                {
                    job.Check();
                    FileStream fs = null;
                    if (!s.Dir)
                    {
                        try { fs = LongFile.OpenRead(s.Full); s.Size = fs.Length; }
                        catch (Exception x) { job.Problems.Add(s.Name + ": " + x.Message); continue; }
                    }
                    using (fs)
                    {
                        archive_entry_clear(e);
                        archive_entry_copy_pathname_w(e, s.Name.Replace('\\', '/') + (s.Dir ? "/" : ""));
                        archive_entry_set_filetype(e, s.Dir ? 0x4000u : 0x8000u);
                        archive_entry_set_perm(e, (ushort)(s.Dir ? 0x1ED : 0x1A4)); // 0755 / 0644
                        archive_entry_set_size(e, s.Dir ? 0 : s.Size);
                        archive_entry_set_mtime(e, (long)Math.Max(0, (s.Time - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds), 0);
                        Must(a, archive_write_header(a, e));
                        if (fs != null)
                        {
                            long left = s.Size;
                            while (left > 0)
                            {
                                job.Check();
                                int n = fs.Read(buf, 0, (int)Math.Min(left, buf.Length));
                                if (n <= 0) throw new ZipError(s.Name + ": 압축하는 동안 파일이 바뀌었어요.");
                                if ((long)archive_write_data(a, buf, (IntPtr)n) < 0) throw new ZipError(Err(a));
                                left -= n; doneBytes += n;
                                job.Progress(s.Name, total > 0 ? Math.Min(1.0, doneBytes / (double)total) : 0);
                            }
                            job.Files++;
                        }
                        Must(a, archive_write_finish_entry(a));
                    }
                }
                Must(a, archive_write_close(a));
                ok = true;
            }
            finally
            {
                archive_entry_free(e); archive_write_free(a);
                if (!ok) LongFile.Delete(part);
            }
            LongFile.Move(part, output, true);
        }
        static void CreateFast(string part, List<Src> list, long total, int level, ZipJob job)
        {
            bool ok = false; long done = 0;
            try
            {
                using (var o = LongFile.Create(part))
                {
                    var w = new ZipWriter(o, level);
                    try
                    {
                        foreach (var s in list)
                        {
                            job.Check(); FileStream fs = null; var s1 = s;
                            if (!s.Dir && s.Size <= ZipWriter.Small)
                            {
                                w.AddSmall(s.Name.Replace('\\', '/'), () => LongFile.OpenRead(s1.Full), s.Time, why => { job.Files--; job.Problems.Add(s1.Name + ": " + why); });
                                job.Files++; done += s.Size; job.Progress(s.Name, total > 0 ? Math.Min(1.0, done / (double)total) : 0);
                                continue;
                            }
                            if (!s.Dir)
                            {
                                try { fs = LongFile.OpenRead(s.Full); s.Size = fs.Length; }
                                catch (Exception x) { job.Problems.Add(s.Name + ": " + x.Message); continue; }
                            }
                            using (fs) w.Add(s.Name.Replace('\\', '/'), fs, s.Size, s.Time, n => { job.Check(); done += n; job.Progress(s.Name, total > 0 ? Math.Min(1.0, done / (double)total) : 0); });
                            if (!s.Dir) job.Files++;
                        }
                        w.Finish();
                    }
                    finally { w.Drain(); }
                }
                ok = true;
            }
            finally { if (!ok) LongFile.Delete(part); }
        }
        static void Must(IntPtr a, int rc) { if (rc <= -25) throw new ZipError(Err(a)); }

        static void Collect(string full, string name, List<Src> l, ZipJob job, string skip)
        {
            job.Check();
            if (string.Equals(full, skip, StringComparison.OrdinalIgnoreCase)) return;
            LongFile.Info i;
            if (!LongFile.Stat(full, out i)) { job.Problems.Add(name + ": 파일을 찾을 수 없음"); return; }
            l.Add(new Src { Full = full, Name = name, Dir = i.Dir, Size = i.Dir ? 0 : i.Size, Time = i.Time });
            if (!i.Dir) return;
            if (i.Link) { job.Problems.Add(name + ": 다른 폴더로 연결된 링크라 안의 내용은 건너뜀"); return; }
            foreach (var c in LongFile.Children(full)) Collect(full + "\\" + c, name + "\\" + c, l, job, skip);
        }

        // ---------------------------------------------------------------
        const string D = "archiveint.dll";
        const CallingConvention C = CallingConvention.Cdecl;
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_read_new();
        [DllImport(D, CallingConvention = C)] static extern int archive_read_free(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern int archive_read_support_filter_all(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern int archive_read_support_format_all(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern int archive_read_support_format_raw(IntPtr a);
        [DllImport(D, CallingConvention = C, CharSet = CharSet.Ansi)] static extern int archive_read_set_options(IntPtr a, string o);
        [DllImport(D, CallingConvention = C)] static extern int archive_read_add_passphrase(IntPtr a, byte[] p);
        [DllImport(D, CallingConvention = C)] static extern int archive_read_open_filenames_w(IntPtr a, IntPtr[] f, IntPtr block);
        [DllImport(D, CallingConvention = C)] static extern int archive_read_open_memory(IntPtr a, IntPtr b, IntPtr n);
        [DllImport(D, CallingConvention = C)] static extern int archive_read_next_header(IntPtr a, out IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_read_data(IntPtr a, byte[] b, IntPtr n);
        [DllImport(D, CallingConvention = C)] static extern long archive_filter_bytes(IntPtr a, int i);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_error_string(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_entry_pathname_w(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_entry_pathname(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_entry_hardlink(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_entry_hardlink_w(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern ushort archive_entry_filetype(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern long archive_entry_size(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern int archive_entry_size_is_set(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern long archive_entry_mtime(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern int archive_entry_is_encrypted(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_write_new();
        [DllImport(D, CallingConvention = C)] static extern int archive_write_free(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern int archive_write_close(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern int archive_write_set_format_zip(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern int archive_write_set_format_7zip(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern int archive_write_set_format_pax_restricted(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern int archive_write_add_filter_gzip(IntPtr a);
        [DllImport(D, CallingConvention = C, CharSet = CharSet.Ansi)] static extern int archive_write_set_options(IntPtr a, string o);
        [DllImport(D, CallingConvention = C)] static extern int archive_write_set_passphrase(IntPtr a, byte[] p);
        [DllImport(D, CallingConvention = C, CharSet = CharSet.Unicode)] static extern int archive_write_open_filename_w(IntPtr a, string f);
        [DllImport(D, CallingConvention = C)] static extern int archive_write_header(IntPtr a, IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_write_data(IntPtr a, byte[] b, IntPtr n);
        [DllImport(D, CallingConvention = C)] static extern int archive_write_finish_entry(IntPtr a);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_entry_new();
        [DllImport(D, CallingConvention = C)] static extern void archive_entry_free(IntPtr e);
        [DllImport(D, CallingConvention = C)] static extern IntPtr archive_entry_clear(IntPtr e);
        [DllImport(D, CallingConvention = C, CharSet = CharSet.Unicode)] static extern void archive_entry_copy_pathname_w(IntPtr e, string p);
        [DllImport(D, CallingConvention = C)] static extern void archive_entry_set_filetype(IntPtr e, uint t);
        [DllImport(D, CallingConvention = C)] static extern void archive_entry_set_perm(IntPtr e, ushort m);
        [DllImport(D, CallingConvention = C)] static extern void archive_entry_set_size(IntPtr e, long s);
        [DllImport(D, CallingConvention = C)] static extern void archive_entry_set_mtime(IntPtr e, long t, int ns);
    }

    // 분할 압축: 이름.zip.001/.002…, 이름.part1.rar/.part2.rar…, 이름.rar/.r00/.r01…  어느 조각을 눌러도 첫 조각부터 이어서 읽는다
    static class ZipVolumes
    {
        static readonly System.Text.RegularExpressions.Regex Num = new System.Text.RegularExpressions.Regex(@"^(.*\.)(\d{3})$"), Part = new System.Text.RegularExpressions.Regex(@"^(.*\.part)(\d+)(\.rar)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // 조각 번호를 뗀 이름
        public static string Base(string f)
        {
            var m = Num.Match(f); if (m.Success) return m.Groups[1].Value.TrimEnd('.');
            m = Part.Match(f); return m.Success ? m.Groups[1].Value.Substring(0, m.Groups[1].Length - 5) + ".rar" : f;
        }
        public static string First(string f)
        {
            var m = Num.Match(f); string c = null;
            if (System.Text.RegularExpressions.Regex.IsMatch(f, @"\.z\d\d$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {   // 이름.z01 … 이름.zip: 목록은 마지막 .zip에 있다
                c = Path.ChangeExtension(f, ".zip"); if (!LongFile.Exists(c)) throw new ZipError("마지막 조각이 없어요: " + Path.GetFileName(c)); return c;
            }
            if (m.Success) c = m.Groups[1].Value + "001";
            else if ((m = Part.Match(f)).Success) c = m.Groups[1].Value + "1".PadLeft(m.Groups[2].Length, '0') + m.Groups[3].Value;
            if (c == null) return f;
            if (!LongFile.Exists(c)) throw new ZipError("첫 번째 조각이 없어요: " + Path.GetFileName(c));
            return c;
        }
        public static List<string> All(string f)
        {
            var l = new List<string> { f }; var m = Num.Match(f); var p = Part.Match(f);
            if (f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 1; i < 100; i++) { string z = f.Substring(0, f.Length - 2) + i.ToString("00"); if (!LongFile.Exists(z)) break; l.Insert(i - 1, z); }
                return l;
            }
            for (int i = 2; ; i++)
            {
                string n = m.Success ? m.Groups[1].Value + i.ToString("000") : p.Success ? p.Groups[1].Value + i.ToString().PadLeft(p.Groups[2].Length, '0') + p.Groups[3].Value
                    : f.EndsWith(".rar", StringComparison.OrdinalIgnoreCase) && i < 102 ? f.Substring(0, f.Length - 2) + (i - 2).ToString("00") : null;
                if (n == null || !LongFile.Exists(n)) return l; l.Add(n);
            }
        }
    }

    // .z01+.zip: 목록의 위치가 "몇 번째 조각의 몇 번째 바이트"라서, 이어 붙인 위치로 고친 마지막 조각을 임시로 만든다
    static class ZipSpan
    {
        public static string Fix(List<string> v)
        {
            var start = new long[v.Count]; for (int i = 1; i < v.Count; i++) start[i] = start[i - 1] + LongFile.Length(v[i - 1]);
            byte[] b; using (var fs = LongFile.OpenRead(v[v.Count - 1])) { if (fs.Length > 1 << 30) throw new ZipError("마지막 조각이 너무 커서 풀 수 없어요."); b = new byte[fs.Length]; int o = 0, n; while (o < b.Length && (n = fs.Read(b, o, b.Length - o)) > 0) o += n; }
            int e = b.Length - 22; while (e >= 0 && BitConverter.ToUInt32(b, e) != 0x06054b50) e--;
            if (e < 0) throw new ZipError("압축 파일이 손상됐어요.");
            int disk = BitConverter.ToUInt16(b, e + 4), cdDisk = BitConverter.ToUInt16(b, e + 6); long cd = BitConverter.ToUInt32(b, e + 16);
            if (disk != v.Count - 1) throw new ZipError("조각이 모자라요. " + (disk + 1) + "개 중 " + v.Count + "개만 있어요.");
            long total = start[v.Count - 1] + b.Length;
            if (cdDisk != disk || cd == 0xFFFFFFFF || total >= 0xFFFFFFFFL) throw new ZipError("이 분할 zip은 아직 풀 수 없어요.");
            for (int i = (int)cd; i + 46 <= e && BitConverter.ToUInt32(b, i) == 0x02014b50; i += 46 + BitConverter.ToUInt16(b, i + 28) + BitConverter.ToUInt16(b, i + 30) + BitConverter.ToUInt16(b, i + 32))
            {
                int d = BitConverter.ToUInt16(b, i + 34); if (d >= start.Length) throw new ZipError("압축 파일이 손상됐어요.");
                BitConverter.GetBytes((uint)(start[d] + BitConverter.ToUInt32(b, i + 42))).CopyTo(b, i + 42); b[i + 34] = b[i + 35] = 0;
            }
            b[e + 4] = b[e + 5] = b[e + 6] = b[e + 7] = 0; b[e + 8] = b[e + 10]; b[e + 9] = b[e + 11];
            BitConverter.GetBytes((uint)(start[v.Count - 1] + cd)).CopyTo(b, e + 16);
            string t = Path.GetTempFileName(); File.WriteAllBytes(t, b); return t;
        }
    }

    // 조각들을 하나의 파일처럼 읽기
    sealed class VolumeStream : ReadOnlyStream
    {
        readonly List<FileStream> f = new List<FileStream>(); readonly long len; long pos;
        public VolumeStream(List<string> v) { try { foreach (var p in v) { f.Add(LongFile.OpenRead(p)); len += f[f.Count - 1].Length; } } catch { Dispose(true); throw; } }
        public override bool CanSeek { get { return true; } } public override long Length { get { return len; } } public override long Position { get { return pos; } set { pos = value; } }
        public override int Read(byte[] b, int o, int n)
        {
            long p = pos; foreach (var x in f) { if (p < x.Length) { x.Position = p; n = x.Read(b, o, n); pos += n; return n; } p -= x.Length; } return 0;
        }
        protected override void Dispose(bool d) { foreach (var x in f) x.Dispose(); base.Dispose(d); }
    }

    // zip 파일 이름의 글자 인코딩 판별. UTF-8 표시가 없는 이름은 만든 프로그램마다 달라서(한국 윈도우 CP949, 맥 UTF-8, 일본 CP932) 직접 살펴본다
    static class ZipNames
    {
        public static readonly string[][] Languages = {
            new[] { "CP949", "한국어" }, new[] { "CP932", "일본어 (日本語)" }, new[] { "CP936", "중국어 간체 (简体)" }, new[] { "CP950", "중국어 번체 (繁體)" },
            new[] { "CP1252", "서유럽어 (영어·프랑스어·독일어)" }, new[] { "CP1251", "러시아어 (Русский)" }, new[] { "CP874", "태국어 (ไทย)" }, new[] { "CP1258", "베트남어 (Tiếng Việt)" }, new[] { "UTF-8", "유니코드 (UTF-8)" } };
        public static Encoding Enc(string cs) { return cs == null ? null : cs == "UTF-8" ? Encoding.UTF8 : Encoding.GetEncoding(int.Parse(cs.Substring(2))); }

        public static bool IsZip(string file)
        {
            try { using (var fs = LongFile.OpenRead(file)) return fs.ReadByte() == 'P' && fs.ReadByte() == 'K'; } catch { return false; }
        }

        public static string Charset(string file)
        {
            try
            {
                using (var fs = new VolumeStream(ZipVolumes.All(file)))
                {
                    var h = new byte[4]; if (fs.Read(h, 0, 4) < 4 || h[0] != 'P' || h[1] != 'K') return null;
                    int tail = (int)Math.Min(fs.Length, 65557 + 20); var t = new byte[tail];
                    fs.Position = fs.Length - tail; Fill(fs, t, tail);
                    int p = tail - 22; while (p >= 0 && BitConverter.ToUInt32(t, p) != 0x06054b50) p--;
                    if (p < 0) return null;
                    long size = BitConverter.ToUInt32(t, p + 12), off = BitConverter.ToUInt32(t, p + 16);
                    if (off == 0xFFFFFFFF || size == 0xFFFFFFFF)
                    {   // zip64
                        if (p < 20 || BitConverter.ToUInt32(t, p - 20) != 0x07064b50) return null;
                        var z = new byte[56]; fs.Position = BitConverter.ToInt64(t, p - 12); Fill(fs, z, 56);
                        size = BitConverter.ToInt64(z, 40); off = BitConverter.ToInt64(z, 48);
                    }
                    else off = Math.Max(0, fs.Length - tail + p - size); // 앞에 다른 내용이 붙은 zip도
                    if (size > 256 << 20) return null;
                    var cd = new byte[size]; fs.Position = off; Fill(fs, cd, (int)size);
                    bool any = false, utf8 = true, k949 = true, j932 = true;
                    var u = new UTF8Encoding(false, true);
                    var k = Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                    var j = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                    for (int i = 0; i + 46 <= cd.Length && BitConverter.ToUInt32(cd, i) == 0x02014b50; )
                    {
                        int n = BitConverter.ToUInt16(cd, i + 28), x = BitConverter.ToUInt16(cd, i + 30), c = BitConverter.ToUInt16(cd, i + 32);
                        bool ascii = true; for (int q = i + 46; q < i + 46 + n; q++) if (cd[q] >= 128) { ascii = false; break; }
                        if (!ascii && (BitConverter.ToUInt16(cd, i + 8) & 0x800) == 0)
                        {
                            any = true;
                            utf8 = utf8 && Valid(u, cd, i + 46, n); k949 = k949 && Valid(k, cd, i + 46, n); j932 = j932 && Valid(j, cd, i + 46, n);
                        }
                        i += 46 + n + x + c;
                    }
                    if (!any) return null;
                    return utf8 ? "UTF-8" : k949 ? "CP949" : j932 ? "CP932" : "CP949";
                }
            }
            catch { return null; }
        }
        static bool Valid(Encoding e, byte[] b, int o, int n) { try { e.GetCharCount(b, o, n); return true; } catch { return false; } }
        static void Fill(Stream s, byte[] b, int n) { int o = 0, r; while (o < n && (r = s.Read(b, o, n - o)) > 0) o += r; }
    }

    // 260자가 넘는 경로도 되는 파일 함수 (\\?\ 사용)
    static class LongFile
    {
        public struct Info { public bool Dir, Link; public long Size; public DateTime Time; }
        public static string P(string p)
        {
            if (p.StartsWith(@"\\?\")) return p;
            return p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;
        }
        // Path.GetDirectoryName은 260자에서 오류가 나서 직접
        public static string Parent(string p) { p = p.TrimEnd('\\'); int i = p.LastIndexOf('\\'); return i < 0 ? null : i == 2 && p[1] == ':' ? p.Substring(0, 3) : p.Substring(0, i); }
        static Exception Win(string path) { return Win(path, Marshal.GetLastWin32Error()); }
        static Exception Win(string path, int c)
        {
            if (c == 5) return new ZipError("이 위치에 쓸 권한이 없어요: " + path);
            if (c == 112) return new ZipError("디스크 공간이 부족해요.");
            return new ZipError(new System.ComponentModel.Win32Exception(c).Message + ": " + path);
        }
        public static bool Stat(string p, out Info i)
        {
            i = new Info(); FILE_ATTR d;
            if (!GetFileAttributesExW(P(p), 0, out d)) return false;
            i.Dir = (d.attr & 16) != 0; i.Link = (d.attr & 0x400) != 0 && i.Dir;
            i.Size = ((long)d.sizeHigh << 32) | d.sizeLow;
            i.Time = DateTime.FromFileTimeUtc(d.write); return true;
        }
        public static bool Exists(string p) { Info i; return Stat(p, out i); }
        public static bool IsDir(string p) { Info i; return Stat(p, out i) && i.Dir; }
        public static long Length(string p) { Info i; if (!Stat(p, out i)) throw new ZipError("파일을 찾을 수 없어요: " + p); return i.Size; }
        public static FileStream OpenRead(string p)
        {
            var h = CreateFileW(P(p), 0x80000000, 7, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero);
            if (h.IsInvalid) throw Win(p);
            return new FileStream(h, FileAccess.Read, 1 << 16);
        }
        public static FileStream Create(string p)
        {
            var h = CreateFileW(P(p), 0x40000000, 0, IntPtr.Zero, 2, 0x80, IntPtr.Zero);
            if (h.IsInvalid) throw Win(p);
            return new FileStream(h, FileAccess.Write, 1 << 16);
        }
        // 이미 있으면 null
        public static FileStream CreateNew(string p)
        {
            var h = CreateFileW(P(p), 0x40000000, 0, IntPtr.Zero, 1, 0x80, IntPtr.Zero);
            if (!h.IsInvalid) return new FileStream(h, FileAccess.Write, 1 << 16);
            int c = Marshal.GetLastWin32Error();
            if (c == 80 || c == 183 || (c == 5 && Exists(p))) return null; // 5: 같은 이름의 폴더
            throw Win(p, c);
        }
        public static void CreateDirs(string p)
        {
            if (string.IsNullOrEmpty(p) || IsDir(p)) return;
            CreateDirs(Parent(p));
            if (!CreateDirectoryW(P(p), IntPtr.Zero) && !IsDir(p)) throw Win(p);
        }
        public static void Move(string a, string b, bool over) { if (!MoveFileExW(P(a), P(b), over ? 3 : 2)) throw Win(b); }
        public static void Copy(string a, string b) { if (!CopyFileW(P(a), P(b), false)) throw Win(b); }
        public static void Delete(string p) { DeleteFileW(P(p)); }
        public static string Unique(string p)
        {
            if (!Exists(p)) return p;
            string dir = Parent(p), n = Path.GetFileName(p), ext = "";
            if (!IsDir(p)) { ext = n.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ? ".tar.gz" : Path.GetExtension(n); n = n.Substring(0, n.Length - ext.Length); }
            for (int i = 2; ; i++) { string c = Path.Combine(dir, n + " (" + i + ")" + ext); if (!Exists(c)) return c; }
        }
        public static List<string> Children(string dir)
        {
            var l = new List<string>(); FIND f; var h = FindFirstFileW(P(dir) + "\\*", out f);
            if (h == new IntPtr(-1)) return l;
            do { if (f.name != "." && f.name != "..") l.Add(f.name); } while (FindNextFileW(h, out f));
            FindClose(h); l.Sort(StringComparer.OrdinalIgnoreCase); return l;
        }
        public static void SetFileTime(string p, DateTime utc) { SetTime(p, utc, 0x80); }
        public static void SetDirTime(string p, DateTime utc) { SetTime(p, utc, 0x02000000); }
        static void SetTime(string p, DateTime utc, uint flags)
        {
            using (var h = CreateFileW(P(p), 0x100, 7, IntPtr.Zero, 3, flags, IntPtr.Zero))
                if (!h.IsInvalid) SetTime(h, utc);
        }
        public static void SetTime(SafeFileHandle h, DateTime utc) { long t; try { t = utc.ToFileTimeUtc(); } catch { return; } SetFileTimeNative(h, IntPtr.Zero, IntPtr.Zero, ref t); }
        public static byte[] ReadZone(string p)
        {
            try { using (var fs = OpenRead(p + ":Zone.Identifier")) { var b = new byte[Math.Min(fs.Length, 4096)]; int n = fs.Read(b, 0, b.Length); Array.Resize(ref b, n); return n > 0 ? b : null; } }
            catch { return null; }
        }
        public static void WriteZone(string p, byte[] z)
        {
            Info i; bool ok = Stat(p, out i);
            try { using (var fs = Create(p + ":Zone.Identifier")) fs.Write(z, 0, z.Length); if (ok) SetFileTime(p, i.Time); } catch { } // FAT 등은 지원 안 함
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct FILE_ATTR { public uint attr; public long create, access, write; public uint sizeHigh, sizeLow; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        struct FIND { public uint attr; public long create, access, write; public uint sizeHigh, sizeLow, r0, r1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string alt; }
        const string K = "kernel32.dll";
        [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetFileAttributesExW(string p, int level, out FILE_ATTR d);
        [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string p, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
        [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateDirectoryW(string p, IntPtr s);
        [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileExW(string a, string b, int f);
        [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CopyFileW(string a, string b, bool fail);
        [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFileW(string p);
        [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileW(string p, out FIND f);
        [DllImport(K, CharSet = CharSet.Unicode, SetLastError = true)] static extern bool FindNextFileW(IntPtr h, out FIND f);
        [DllImport(K)] static extern bool FindClose(IntPtr h);
        [DllImport(K, EntryPoint = "SetFileTime")] static extern bool SetFileTimeNative(SafeFileHandle h, IntPtr c, IntPtr a, ref long w);
    }
}
