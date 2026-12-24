// ViewDeck: 보고 있는 그림 파일 하나를 90도씩 돌려 그 자리에 저장한다.
// JPEG·PNG·GIF·BMP·TIFF는 화소를 그대로 옮기므로 몇 번을 돌려도 화질이 같다. 사진 정보와 글(EXIF, PNG 텍스트 등)도 남긴다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SGCtoys
{
    class RotateError : Exception { public RotateError(string m) : base(m) { } }

    static class ViewRotate
    {
        public static string Kind(byte[] b)
        {
            if (b.Length < 16) return "";
            if (b[0] == 0xFF && b[1] == 0xD8) return "jpg"; if (b[0] == 0x89 && b[1] == 'P') return "png"; if (b[0] == 'G' && b[1] == 'I' && b[2] == 'F') return "gif"; if (b[0] == 'B' && b[1] == 'M') return "bmp";
            if ((b[0] == 'I' && b[1] == 'I' && b[2] == 42) || (b[0] == 'M' && b[1] == 'M' && b[3] == 42)) return "tif"; if (Tag(b, 0) == "RIFF" && Tag(b, 8) == "WEBP") return "webp";
            if (Tag(b, 4) == "ftyp") { string t = Tag(b, 8); return t.StartsWith("avi") ? "avif" : "heic"; } return "";
        }
        static string Tag(byte[] b, int i) { return Encoding.ASCII.GetString(b, i, 4); }

        // turns: 시계 방향 90도 횟수(1~3)
        public static void Save(string path, int turns)
        {
            turns = ((turns % 4) + 4) % 4; if (turns == 0) return;
            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) throw new RotateError("읽기 전용 파일이라 저장하지 못했어요");
            byte[] src = File.ReadAllBytes(path), o; string kind = Kind(src), ext = Path.GetExtension(path).ToLowerInvariant();
            if (kind == "tif" && ext != ".tif" && ext != ".tiff") kind = "raw"; // RAW 사진도 TIFF로 시작한다
            switch (kind)
            {
                case "jpg": o = Jpeg(src, turns); break;
                case "png": o = Png(src, turns); break;
                case "gif": o = GifTurn.Turn(src, turns); break;
                case "bmp": o = Wic(src, turns, new BmpBitmapEncoder()); break;
                case "tif": o = Wic(src, turns, new TiffBitmapEncoder { Compression = TiffCompressOption.Zip }); break;
                case "webp": o = Webp(path, src, turns); break;
                default: throw new RotateError("이 형식은 돌려서 저장할 수 없어요. 화면에서만 돌렸어요");
            }
            // 새 파일을 다 쓰고 크기까지 확인한 뒤에 바꿔치기한다. 중간에 꺼져도 원본이 남는다
            var a = SizeOf(src); var n = SizeOf(o); bool swap = turns != 2; if (n.Width != (swap ? a.Height : a.Width) || n.Height != (swap ? a.Width : a.Height)) throw new RotateError("돌린 결과가 이상해서 원본을 그대로 뒀어요");
            string tmp = Path.Combine(Path.GetDirectoryName(path), "~" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            try
            {
                using (var f = new FileStream(tmp, FileMode.CreateNew)) { f.Write(o, 0, o.Length); f.Flush(true); }
                File.Replace(tmp, path, null, true); // 만든 날짜·권한은 원래 것이 유지된다
            }
            catch (UnauthorizedAccessException) { throw new RotateError("이 폴더에 저장할 권한이 없어요"); }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        // 보이는 크기 (EXIF 방향까지 반영)
        static System.Drawing.Size SizeOf(byte[] b)
        {
            if (Kind(b) == "webp") // WebP 코덱이 없는 Windows도 있어서 머리글에서 바로 읽는다
            {
                string t = Tag(b, 12); if (t == "VP8X") return new System.Drawing.Size(1 + (b[24] | b[25] << 8 | b[26] << 16), 1 + (b[27] | b[28] << 8 | b[29] << 16));
                if (t == "VP8L") { int v = BitConverter.ToInt32(b, 21); return new System.Drawing.Size(1 + (v & 0x3FFF), 1 + (v >> 14 & 0x3FFF)); } return new System.Drawing.Size(BitConverter.ToUInt16(b, 26) & 0x3FFF, BitConverter.ToUInt16(b, 28) & 0x3FFF);
            }
            using (var m = new MemoryStream(b))
            {
                var f = BitmapDecoder.Create(m, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                int o = Kind(b) == "jpg" ? Exif.Get(b) : 1; return o >= 5 ? new System.Drawing.Size(f.PixelHeight, f.PixelWidth) : new System.Drawing.Size(f.PixelWidth, f.PixelHeight);
            }
        }

        // ---------------- JPEG ----------------
        class Seg { public int M, Off, Len; } // Off: FF 자리, Len: 표식까지 포함
        static List<Seg> Segs(byte[] b, out int scan) // scan: 첫 SOS 자리
        {
            var l = new List<Seg>(); int i = 2;
            while (i + 4 <= b.Length)
            {
                if (b[i] != 0xFF) throw new RotateError("JPEG 구조를 읽지 못했어요"); if (b[i + 1] == 0xFF) { i++; continue; }
                int n = (b[i + 2] << 8 | b[i + 3]) + 2; if (b[i + 1] == 0xDA) { scan = i; return l; } if (i + n > b.Length) break; l.Add(new Seg { M = b[i + 1], Off = i, Len = n }); i += n;
            }
            throw new RotateError("JPEG 구조를 읽지 못했어요");
        }
        static bool Starts(byte[] b, Seg s, string t) { if (s.Len < 4 + t.Length) return false; for (int i = 0; i < t.Length; i++) if (b[s.Off + 4 + i] != t[i]) return false; return true; }

        static byte[] Jpeg(byte[] b, int turns)
        {
            int scan; var segs = Segs(b, out scan); int o = Exif.Get(b), w = 0, h = 0, mw = 8, mh = 8, end = b.Length; bool extra = false, again = false; // again: Windows가 화소를 옮기지 않고 다시 압축하는 종류 (프로그레시브·흑백)
            foreach (var s in segs)
            {
                if (s.M >= 0xC0 && s.M <= 0xCF && s.M != 0xC4 && s.M != 0xC8 && s.M != 0xCC) { h = b[s.Off + 5] << 8 | b[s.Off + 6]; w = b[s.Off + 7] << 8 | b[s.Off + 8]; int c = b[s.Off + 9]; if (s.M > 0xC1 || c != 3) again = true; for (int i = 0; i < c && c > 1; i++) { int v = b[s.Off + 11 + i * 3]; mw = Math.Max(mw, (v >> 4) * 8); mh = Math.Max(mh, (v & 15) * 8); } }
                if (Starts(b, s, "MPF\0")) extra = true; // 휴대폰 HDR 정보 등 그림이 더 붙어 있음
            }
            while (end > 2 && b[end - 1] == 0) end--; if (!(b[end - 2] == 0xFF && b[end - 1] == 0xD9)) extra = true; // 끝 뒤에 동영상(모션 포토) 등이 붙어 있음
            int angle = o == 1 ? 0 : o == 6 ? 1 : o == 3 ? 2 : o == 8 ? 3 : -1, total = angle < 0 ? 0 : (angle + turns) % 4;
            // 화소까지 돌리는 건 크기가 압축 단위에 맞아떨어질 때만 손실이 없다. 아니면 방향 표시만 바꾼다 (탐색기·브라우저·휴대폰이 이 표시대로 돌려 보여 준다)
            if (extra || again || angle < 0 || w % mw != 0 || h % mh != 0) return Exif.Set(b, Exif.Turn(o, turns));
            if (total == 0) return Exif.Set(b, 1);
            byte[] r; using (var m = new MemoryStream(b)) using (var im = System.Drawing.Image.FromStream(m, false, false)) using (var ms = new MemoryStream())
            {
                ImageCodecInfo enc = null; foreach (var c in ImageCodecInfo.GetImageEncoders()) if (c.FormatID == ImageFormat.Jpeg.Guid) enc = c;
                var p = new EncoderParameters(1); p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Transformation, (long)(total == 1 ? EncoderValue.TransformRotate90 : total == 2 ? EncoderValue.TransformRotate180 : EncoderValue.TransformRotate270));
                im.Save(ms, enc, p); r = ms.ToArray();
            }
            // 화소 부분만 새것으로 바꾸고 사진 정보(EXIF, 색 정보, XMP…)는 원본 것을 그대로 옮긴다
            int rs; var rseg = Segs(r, out rs); if (Quant(b, segs) != Quant(r, rseg)) return Exif.Set(b, Exif.Turn(o, turns)); /* 압축 표가 달라졌으면 다시 압축된 것 */ var x = new MemoryStream(); x.WriteByte(0xFF); x.WriteByte(0xD8);
            foreach (var s in segs) if ((s.M >= 0xE0 && s.M <= 0xEF) || s.M == 0xFE) x.Write(b, s.Off, s.Len);
            foreach (var s in rseg) if (!((s.M >= 0xE0 && s.M <= 0xEF) || s.M == 0xFE)) x.Write(r, s.Off, s.Len);
            x.Write(r, rs, r.Length - rs); return Exif.DropThumb(o == 1 ? x.ToArray() : Exif.Set(x.ToArray(), 1));
        }

        static string Quant(byte[] b, List<Seg> l) // 돌리면 순서만 바뀌므로 정렬해서 비교
        {
            var o = new SortedDictionary<int, string>(); foreach (var s in l) if (s.M == 0xDB) for (int i = s.Off + 4; i < s.Off + s.Len;) { int n = (b[i] >> 4) == 0 ? 64 : 128; if (i + 1 + n > b.Length) break; var q = new int[64]; for (int k = 0; k < 64; k++) q[k] = n == 64 ? b[i + 1 + k] : b[i + 1 + k * 2] << 8 | b[i + 2 + k * 2]; Array.Sort(q); o[b[i] & 15] = string.Join(",", q); i += n + 1; } return string.Join("|", o.Values);
        }

        // EXIF 방향 값 읽고 쓰기
        public static class Exif
        {
            static int Tiff(byte[] b, out int len) // Exif 구역 안 TIFF 머리 자리, 없으면 -1
            {
                len = 0; int scan; List<Seg> l; try { l = Segs(b, out scan); } catch (RotateError) { return -1; } foreach (var s in l) if (s.M == 0xE1 && Starts(b, s, "Exif\0\0") && s.Len > 18) { len = s.Len - 10; return s.Off + 10; } return -1;
            }
            static int U(byte[] b, int i, int n, bool le) { int v = 0; for (int k = 0; k < n; k++) v |= b[i + k] << 8 * (le ? k : n - 1 - k); return v; }
            static void W(byte[] b, int i, int n, bool le, int v) { for (int k = 0; k < n; k++) b[i + k] = (byte)(v >> 8 * (le ? k : n - 1 - k)); }
            static int Find(byte[] b, int t, int len, out bool le, out int ifd, out int count) // 방향 항목 자리, 없으면 -1
            {
                le = b[t] == 'I'; ifd = U(b, t + 4, 4, le); count = 0; if (ifd < 8 || ifd + 2 > len) { ifd = -1; return -1; } count = U(b, t + ifd, 2, le); if (ifd + 2 + count * 12 + 4 > len) { ifd = -1; return -1; }
                for (int i = 0; i < count; i++) if (U(b, t + ifd + 2 + i * 12, 2, le) == 0x112) return t + ifd + 2 + i * 12; return -1;
            }
            public static int Get(byte[] b) { int len, t = Tiff(b, out len), ifd, n; bool le; if (t < 0) return 1; int e = Find(b, t, len, out le, out ifd, out n); if (e < 0) return 1; int v = U(b, e + 8, 2, le); return v >= 1 && v <= 8 ? v : 1; }
            // 지금 방향에서 시계 방향으로 더 돌렸을 때의 값
            public static int Turn(int o, int turns) { int[] next = { 0, 6, 7, 8, 5, 2, 3, 4, 1 }; for (int i = 0; i < turns; i++) o = next[o]; return o; }
            public static byte[] Set(byte[] b, int v)
            {
                int len, t = Tiff(b, out len), ifd = -1, n = 0; bool le = false; int e = t < 0 ? -1 : Find(b, t, len, out le, out ifd, out n);
                if (e >= 0) { var c = (byte[])b.Clone(); W(c, e + 2, 2, le, 3); W(c, e + 4, 4, le, 1); W(c, e + 8, 4, le, 0); W(c, e + 8, 2, le, v); return c; }
                byte[] add; int at, skip = 0;
                if (t < 0)
                {   // EXIF가 없으면 방향만 든 작은 구역을 만든다. JFIF 표시가 있으면 그 뒤에
                    add = new byte[] { 0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)v, 0, 0, 0, 0, 0, 0 };
                    int scan; var l = Segs(b, out scan); at = l.Count > 0 && l[0].M == 0xE0 ? l[0].Off + l[0].Len : 2;
                }
                else
                {   // EXIF는 있는데 방향 항목이 없으면 항목 표를 뒤에 다시 만들어 붙인다 (다른 값들의 자리는 그대로)
                    if (ifd < 0) throw new RotateError("사진 정보가 깨져 있어 저장하지 못했어요"); int pad = len & 1, size = 2 + (n + 1) * 12 + 4; if (len + pad + size + 8 > 65535) throw new RotateError("사진 정보가 너무 커서 저장하지 못했어요");
                    var x = new byte[len + pad + size]; Buffer.BlockCopy(b, t, x, 0, len); int d = len + pad; W(x, 4, 4, le, d); W(x, d, 2, le, n + 1); int k = 0; bool put = false; d += 2;
                    for (int i = 0; i <= n; i++, d += 12)
                    {
                        if (!put && (k == n || U(b, t + ifd + 2 + k * 12, 2, le) > 0x112)) { W(x, d, 2, le, 0x112); W(x, d + 2, 2, le, 3); W(x, d + 4, 4, le, 1); W(x, d + 8, 2, le, v); put = true; }
                        else { Buffer.BlockCopy(b, t + ifd + 2 + k * 12, x, d, 12); k++; }
                    }
                    Buffer.BlockCopy(b, t + ifd + 2 + n * 12, x, d, 4); at = t - 10; skip = len + 10; add = new byte[x.Length + 10]; add[0] = 0xFF; add[1] = 0xE1; W(add, 2, 2, false, x.Length + 8); Buffer.BlockCopy(b, t - 6, add, 4, 6); Buffer.BlockCopy(x, 0, add, 10, x.Length);
                }
                var r = new byte[b.Length + add.Length - skip]; Buffer.BlockCopy(b, 0, r, 0, at); Buffer.BlockCopy(add, 0, r, at, add.Length); Buffer.BlockCopy(b, at + skip, r, at + add.Length, b.Length - at - skip); return r;
            }
            // 화소를 돌렸으면 안에 든 작은 미리보기는 옛 방향이라 끊어 둔다 (탐색기가 새로 만든다)
            public static byte[] DropThumb(byte[] b) { int len, t = Tiff(b, out len), ifd, n; bool le; if (t < 0) return b; Find(b, t, len, out le, out ifd, out n); if (ifd >= 0) W(b, t + ifd + 2 + n * 12, 4, le, 0); return b; }
        }

        // ---------------- PNG ----------------
        static List<KeyValuePair<string, byte[]>> Chunks(byte[] b)
        {
            var l = new List<KeyValuePair<string, byte[]>>(); int i = 8;
            while (i + 12 <= b.Length) { int n = b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]; if (n < 0 || i + 12L + n > b.Length) break; var c = new byte[n + 12]; Buffer.BlockCopy(b, i, c, 0, c.Length); string t = Tag(b, i + 4); l.Add(new KeyValuePair<string, byte[]>(t, c)); i += n + 12; if (t == "IEND") break; } return l;
        }
        static byte[] Png(byte[] b, int turns)
        {
            var old = Chunks(b); foreach (var c in old) if (c.Key == "acTL") throw new RotateError("움직이는 PNG는 돌려서 저장할 수 없어요. 화면에서만 돌렸어요");
            var now = Chunks(Wic(b, turns, new PngBitmapEncoder())); var m = new MemoryStream(); m.Write(b, 0, 8); bool data = false;
            // 화소는 새것, 색 정보·글(그림 만들 때 쓴 설명 등)은 원본 것
            Action<string> w = k => { foreach (var c in now) if (c.Key == k) m.Write(c.Value, 0, c.Value.Length); }; Func<string, bool> keep = k => k != "IHDR" && k != "PLTE" && k != "tRNS" && k != "IDAT" && k != "IEND" && k != "bKGD" && k != "hIST" && k != "sBIT";
            w("IHDR"); foreach (var c in old) { if (c.Key == "IDAT") break; if (keep(c.Key)) m.Write(c.Value, 0, c.Value.Length); }
            w("PLTE"); w("tRNS"); w("IDAT"); foreach (var c in old) { if (c.Key == "IDAT") data = true; else if (data && keep(c.Key)) m.Write(c.Value, 0, c.Value.Length); } w("IEND"); return m.ToArray();
        }

        // ---------------- BMP·TIFF (PNG의 화소 부분도) ----------------
        static byte[] Wic(byte[] b, int turns, BitmapEncoder enc)
        {
            using (var m = new MemoryStream(b)) using (var o = new MemoryStream())
            {
                var d = BitmapDecoder.Create(m, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None); if (d.Frames.Count > 1) throw new RotateError("여러 장이 든 파일은 돌려서 저장할 수 없어요. 화면에서만 돌렸어요");
                var f = d.Frames[0]; BitmapMetadata meta = null; System.Collections.ObjectModel.ReadOnlyCollection<ColorContext> cc = null;
                if (enc is TiffBitmapEncoder) { try { var x = f.Metadata as BitmapMetadata; if (x != null) meta = x.Clone(); } catch { } try { cc = f.ColorContexts; } catch { } }
                enc.Frames.Add(BitmapFrame.Create(new TransformedBitmap(f, new RotateTransform(90 * turns)), null, meta, cc)); enc.Save(o); return o.ToArray();
            }
        }

        // ---------------- WebP: Windows에 쓰기 기능이 없어 FFmpeg로 ----------------
        static byte[] Webp(string path, byte[] b, int turns)
        {
            bool lossless = false; for (int i = 12; i + 8 <= b.Length;) { string t = Tag(b, i); if (t == "ANIM") throw new RotateError("움직이는 WebP는 돌려서 저장할 수 없어요. 화면에서만 돌렸어요"); if (t == "VP8L") lossless = true; i += 8 + ((BitConverter.ToInt32(b, i + 4) + 1) & ~1); if (i < 0) break; }
            string ff = Recorder.Ffmpeg(); if (ff == null) throw new RotateError("WebP를 저장하려면 FFmpeg가 필요해요. 화면에서만 돌렸어요");
            string o = Path.Combine(Path.GetTempPath(), "sgcview_" + Guid.NewGuid().ToString("N") + ".webp");
            try
            {
                var p = Process.Start(new ProcessStartInfo(ff, "-v error -nostdin -i \"" + path + "\" -vf " + (turns == 1 ? "transpose=1" : turns == 3 ? "transpose=2" : "hflip,vflip") + " -frames:v 1 -c:v libwebp " + (lossless ? "-lossless 1 -pix_fmt bgra" : "-quality 95 -compression_level 4") + " \"" + o + "\"") { UseShellExecute = false, CreateNoWindow = true });
                using (p) { if (!p.WaitForExit(60000)) { p.Kill(); throw new RotateError("WebP 저장이 너무 오래 걸려 그만뒀어요"); } if (p.ExitCode != 0 || !File.Exists(o)) throw new RotateError("WebP로 저장하지 못했어요. 화면에서만 돌렸어요"); }
                return File.ReadAllBytes(o);
            }
            finally { try { File.Delete(o); } catch { } }
        }

        // ---------------- GIF: 장마다 색 번호를 그대로 옮긴다 (움직이는 것도) ----------------
        static class GifTurn
        {
            public static byte[] Turn(byte[] b, int t)
            {
                var o = new MemoryStream(); int W = b[6] | b[7] << 8, H = b[8] | b[9] << 8, i = 13 + ((b[10] & 0x80) != 0 ? 3 << (b[10] & 7) + 1 : 0); o.Write(b, 0, 6); if (t == 2) { U(o, W); U(o, H); } else { U(o, H); U(o, W); } o.Write(b, 10, i - 10);
                while (i < b.Length && b[i] != 0x3B)
                {
                    if (b[i] == 0x21) { int s = i; i += 2; while (b[i] != 0) i += b[i] + 1; i++; o.Write(b, s, i - s); continue; }
                    if (b[i] != 0x2C) throw new RotateError("GIF 구조를 읽지 못했어요");
                    int x = b[i + 1] | b[i + 2] << 8, y = b[i + 3] | b[i + 4] << 8, w = b[i + 5] | b[i + 6] << 8, h = b[i + 7] | b[i + 8] << 8, f = b[i + 9]; i += 10; int pal = i, pn = (f & 0x80) != 0 ? 3 << (f & 7) + 1 : 0; i += pn; int min = b[i++]; var data = new MemoryStream(); while (b[i] != 0) { data.Write(b, i + 1, b[i]); i += b[i] + 1; } i++;
                    var px = Unpack(data.ToArray(), min, w * h); if ((f & 0x40) != 0) { var q = new byte[px.Length]; int r = 0; for (int pass = 0; pass < 4; pass++) for (int yy = pass == 0 ? 0 : pass == 1 ? 4 : pass == 2 ? 2 : 1; yy < h; yy += pass == 0 || pass == 1 ? 8 : pass == 2 ? 4 : 2) Buffer.BlockCopy(px, r++ * w, q, yy * w, w); px = q; }
                    int nw = t == 2 ? w : h, nh = t == 2 ? h : w; var n = new byte[px.Length]; for (int yy = 0; yy < h; yy++) for (int xx = 0; xx < w; xx++) n[t == 1 ? xx * nw + (h - 1 - yy) : t == 2 ? (h - 1 - yy) * w + (w - 1 - xx) : (w - 1 - xx) * nw + yy] = px[yy * w + xx];
                    o.WriteByte(0x2C); U(o, t == 1 ? H - y - h : t == 2 ? W - x - w : y); U(o, t == 1 ? x : t == 2 ? H - y - h : W - x - w); U(o, nw); U(o, nh); o.WriteByte((byte)(f & ~0x40)); o.Write(b, pal, pn); o.WriteByte((byte)min); Pack(o, n, min);
                }
                o.WriteByte(0x3B); return o.ToArray();
            }
            static void U(Stream o, int v) { if (v < 0) throw new RotateError("GIF 구조를 읽지 못했어요"); o.WriteByte((byte)v); o.WriteByte((byte)(v >> 8)); }
            static byte[] Unpack(byte[] d, int min, int total)
            {
                var o = new byte[total]; int clear = 1 << min, bits = min + 1, next = clear + 2, prev = -1, at = 0, acc = 0, have = 0, first = 0; var pre = new int[4096]; var suf = new byte[4096]; var st = new byte[4097]; for (int i = 0; i < clear; i++) suf[i] = (byte)i;
                foreach (byte by in d)
                {
                    acc |= by << have; have += 8;
                    while (have >= bits && at < total)
                    {
                        int c = acc & (1 << bits) - 1; acc >>= bits; have -= bits; if (c == clear) { bits = min + 1; next = clear + 2; prev = -1; continue; } if (c == clear + 1) return o; if (c > next || (prev < 0 && c >= clear)) throw new RotateError("GIF 내용이 깨져 있어 저장하지 못했어요");
                        int sp = 0, k = c; if (c == next) { st[sp++] = (byte)first; k = prev; } while (k >= clear) { st[sp++] = suf[k]; k = pre[k]; } st[sp++] = (byte)(first = suf[k]); while (sp > 0 && at < total) o[at++] = st[--sp];
                        if (prev >= 0 && next < 4096) { pre[next] = prev; suf[next] = (byte)first; next++; if (next == 1 << bits && bits < 12) bits++; } prev = c;
                    }
                }
                return o;
            }
            static void Pack(Stream o, byte[] px, int min)
            {
                var buf = new byte[255]; int bn = 0, acc = 0, have = 0, clear = 1 << min, bits = min + 1, next = clear + 2; var map = new Dictionary<int, int>();
                Action<int> put = c => { acc |= c << have; have += bits; while (have >= 8) { buf[bn++] = (byte)acc; acc >>= 8; have -= 8; if (bn == 255) { o.WriteByte(255); o.Write(buf, 0, 255); bn = 0; } } };
                put(clear); int cur = -1;
                foreach (byte p in px) { if (cur < 0) { cur = p; continue; } int key = cur << 8 | p, c; if (map.TryGetValue(key, out c)) { cur = c; continue; } put(cur); if (next < 4096) { if (next == 1 << bits) bits++; map[key] = next++; } else { put(clear); map.Clear(); bits = min + 1; next = clear + 2; } cur = p; }
                if (cur >= 0) { put(cur); if (next == 1 << bits && bits < 12) bits++; } put(clear + 1); if (have > 0) { buf[bn++] = (byte)acc; } if (bn > 0) { o.WriteByte((byte)bn); o.Write(buf, 0, bn); } o.WriteByte(0);
            }
        }
    }
}
