// PlayDeck: 동영상 파일을 90도씩 돌려 저장한다. 화면은 다시 압축하지 않고 파일 안의 "이만큼 돌려서 보여라" 값만 바꾼다.
// MP4·MOV는 그 값 36바이트만 고쳐 쓰므로 몇 GB짜리도 바로 끝난다. MKV·WebM은 FFmpeg로 내용을 그대로 옮겨 담는다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SGCtoys
{
    static class PlayRotate
    {
        // turns: 시계 방향 90도 횟수(1~3)
        public static void Save(string path, int turns)
        {
            turns = ((turns % 4) + 4) % 4; if (turns == 0) return; if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) throw new RotateError("읽기 전용 파일이라 저장하지 못했어요");
            var h = new byte[12]; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) f.Read(h, 0, 12); string t = Encoding.ASCII.GetString(h, 4, 4);
            if (t == "ftyp" || t == "moov" || t == "mdat" || t == "wide" || t == "free" || t == "skip") Mp4(path, turns); else if (h[0] == 0x1A && h[1] == 0x45 && h[2] == 0xDF && h[3] == 0xA3) Mkv(path, turns); else throw new RotateError("이 형식은 돌려서 저장할 수 없어요. 화면에서만 돌렸어요");
        }

        class Box { public string T; public long At, Body, End; }
        static uint U(byte[] b, int i) { return (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]); }
        static byte[] Get(FileStream f, long at, int n) { var b = new byte[n]; f.Position = at; int k = 0, r; while (k < n && (r = f.Read(b, k, n - k)) > 0) k += r; if (k < n) throw new RotateError("동영상 구조를 읽지 못했어요"); return b; }
        static List<Box> Kids(FileStream f, long at, long end)
        {
            var l = new List<Box>(); while (at + 8 <= end) { var b = Get(f, at, 8); long n = U(b, 0), body = at + 8; if (n == 1) { var x = Get(f, at + 8, 8); n = (long)U(x, 0) << 32 | U(x, 4); body += 8; } else if (n == 0) n = end - at; if (n < body - at || at + n > end) break; l.Add(new Box { T = Encoding.ASCII.GetString(b, 4, 4), At = at, Body = body, End = at + n }); at += n; } return l;
        }
        static Box Find(List<Box> l, string t) { return l.Find(b => b.T == t); }

        static void Mp4(string path, int turns)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete)) // 재생 중이어도 쓸 수 있다
            {
                var moov = Find(Kids(f, 0, f.Length), "moov"); if (moov == null) throw new RotateError("동영상 구조를 읽지 못했어요"); var todo = new List<KeyValuePair<long, byte[]>>();
                foreach (var tr in Kids(f, moov.Body, moov.End))
                {
                    if (tr.T != "trak") continue; var k = Kids(f, tr.Body, tr.End); Box tk = Find(k, "tkhd"), md = Find(k, "mdia"); if (tk == null || md == null) continue; var hd = Find(Kids(f, md.Body, md.End), "hdlr"); if (hd == null || Encoding.ASCII.GetString(Get(f, hd.Body + 8, 4)) != "vide") continue;
                    var b = Get(f, tk.Body, (int)(tk.End - tk.Body)); int m = b[0] == 1 ? 52 : 40; if (b.Length < m + 44) throw new RotateError("동영상 구조를 읽지 못했어요");
                    var v = new long[9]; for (int i = 0; i < 9; i++) v[i] = (int)U(b, m + i * 4); long w = U(b, m + 36), h = U(b, m + 40);
                    for (int i = 0; i < turns; i++) { long a0 = v[0], b0 = v[1], c0 = v[3], d0 = v[4]; v[0] = -b0; v[1] = a0; v[3] = -d0; v[4] = c0; }
                    // 돌린 뒤 왼쪽 위가 (0,0)이 되게 옮긴다
                    double sx = v[0] / 65536.0, sy = v[1] / 65536.0, tx = v[3] / 65536.0, ty = v[4] / 65536.0; v[6] = (long)-(Math.Min(0, sx * w) + Math.Min(0, tx * h)); v[7] = (long)-(Math.Min(0, sy * w) + Math.Min(0, ty * h));
                    var o = new byte[36]; for (int i = 0; i < 9; i++) for (int j = 0; j < 4; j++) o[i * 4 + j] = (byte)(v[i] >> 24 - j * 8); todo.Add(new KeyValuePair<long, byte[]>(tk.Body + m, o));
                }
                if (todo.Count == 0) throw new RotateError("화면이 없는 파일이에요"); foreach (var x in todo) { f.Position = x.Key; f.Write(x.Value, 0, 36); } f.Flush(true);
            }
        }

        // MKV·WebM: 지금 각도를 알아낸 다음 새 각도를 넣어 옮겨 담고, 확인한 뒤 바꿔치기
        static void Mkv(string path, int turns)
        {
            string ff = Recorder.Ffmpeg(); if (ff == null) throw new RotateError("이 형식을 저장하려면 FFmpeg가 필요해요"); int now = Angle(ff, path);
            if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace < new FileInfo(path).Length + (64L << 20)) throw new RotateError("디스크 공간이 모자라 저장하지 못했어요");
            string tmp = Path.Combine(Path.GetDirectoryName(path), "~" + Guid.NewGuid().ToString("N").Substring(0, 8) + Path.GetExtension(path)); int want = (now + 90 * turns) % 360;
            try
            {
                string err; if (Run(ff, "-v error -nostdin -display_rotation:v:0 " + (360 - want) % 360 + " -i \"" + path + "\" -map 0 -c copy -map_metadata 0 -map_chapters 0 \"" + tmp + "\"", 600000, out err) != 0 || !File.Exists(tmp)) { SgcApp.StartLog("play rotate: " + err); throw new RotateError("저장하지 못했어요. 원본은 그대로예요"); }
                if (Angle(ff, tmp) != want || new FileInfo(tmp).Length < new FileInfo(path).Length * 0.9) throw new RotateError("돌린 결과가 이상해서 원본을 그대로 뒀어요"); File.Replace(tmp, path, null, true);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
        public static int Angle(string ff, string path) // 시계 방향
        {
            string e; Run(ff, "-hide_banner -nostdin -i \"" + path + "\"", 20000, out e); var m = System.Text.RegularExpressions.Regex.Match(e, @"display ?matrix: rotation of (-?[\d.]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (!m.Success) return 0; int a = (int)Math.Round(-double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)); return ((a % 360) + 360) % 360;
        }
        static int Run(string ff, string args, int ms, out string err)
        {
            var b = new StringBuilder(); using (var p = new Process { StartInfo = new ProcessStartInfo(ff, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8 } }) { p.ErrorDataReceived += (s, x) => { if (x.Data != null) lock (b) b.AppendLine(x.Data); }; p.Start(); LingoEngine.Bind(p); p.BeginErrorReadLine(); if (!p.WaitForExit(ms)) { p.Kill(); err = "timeout"; return -1; } p.WaitForExit(); lock (b) err = b.ToString(); return p.ExitCode; }
        }
    }
}
