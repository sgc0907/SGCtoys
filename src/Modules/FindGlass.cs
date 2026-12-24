// 유리 재질: 창을 열 때 뒤 화면을 한 번 찍어 흐리게 하고, 둥근 가장자리에서 빛이 휘는 것처럼 굴절시킨다 (Apple Liquid Glass 느낌).
// 찍은 화면은 메모리에만 있고 창을 닫으면 버린다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SGCtoys
{
    class GlassPane { public RectangleF R; public float Rad, Band, Bend, Keep, Rim, Shade; public float Hold; public bool Read, Free, Fixed; public Color Tint; } // Band 휘는 테두리 폭, Bend 휘는 거리, Keep 뒤 화면이 남는 비율, Rim 반짝임, Shade 그림자, Read 작은 글자가 읽히게 밝기를 더 묶기, Free 배경에 맞춰 글자색을 바꾸는 판이라 끝까지 맑아도 된다, Hold 맑은 판을 글자가 잘 읽히는 쪽으로 되돌리는 정도(0~1), Fixed 글자색이 테마로 정해진 판이라 많이 맑아지면 안 된다

    class Glass
    {
        int w, h, hw, hh, qw, qh; int[] near, far, raw; public bool Has { get { return near != null; } }
        // 작은 그림을 코어마다 나누면 나누는 값이 더 든다. 큰 판일 때만 몇 조각으로 나눈다
        internal static int Cores = 4; static void Split(int a, int b, Action<int> row) { int n = b - a; if (Cores <= 1 || n < 160) { for (int i = a; i < b; i++) row(i); return; } Parallel.For(a, b, new ParallelOptions { MaxDegreeOfParallelism = Cores }, row); }
        public void Clear() { near = far = raw = null; }

        public void Take(Rectangle area, float s)
        {
            w = area.Width; h = area.Height; var px = new int[w * h];
            using (var b = new Bitmap(w, h, PixelFormat.Format32bppRgb)) { using (var g = Graphics.FromImage(b)) { g.Clear(Color.Gray); g.CopyFromScreen(area.Location, Point.Empty, area.Size); } var l = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); Marshal.Copy(l.Scan0, px, 0, px.Length); b.UnlockBits(l); }
            Use(px, w, h, s);
        }
        public void Use(int[] px, int w, int h, float s)
        {
            this.w = w; this.h = h; hw = (w + 1) / 2; hh = (h + 1) / 2; near = Half(px, w, h, hw, hh, near); qw = (hw + 1) / 2; qh = (hh + 1) / 2; far = Half(near, hw, hh, qw, qh, far); int a = Math.Max(1, (int)Math.Round(1 * s)), b = Math.Max(2, (int)Math.Round(4 * s)); float blur = GlassLook.Blur; if (blur > 1) { b = (int)(b * (1 + (blur - 1) * 4)); a = (int)Math.Ceiling(a * (1 + (blur - 1) * 4)); } if (blur < .5f) { if (raw == null || raw.Length != w * h) raw = new int[w * h]; Array.Copy(px, raw, w * h); } else raw = null; for (int i = 0; i < 2; i++) Box(near, hw, hh, a); for (int i = 0; i < 3; i++) Box(far, qw, qh, b);
        }
        public float Light(RectangleF r) // 그 자리의 평균 밝기 (0~255)
        {
            if (far == null) return 128; int x0 = Math.Max(0, (int)r.X / 4), x1 = Math.Min(qw, (int)r.Right / 4), y0 = Math.Max(0, (int)r.Y / 4), y1 = Math.Min(qh, (int)r.Bottom / 4), n = 0; long t = 0; for (int y = y0; y < y1; y += 2) for (int x = x0; x < x1; x += 2) { int c = far[y * qw + x]; t += (c >> 16 & 255) * 3 + (c >> 8 & 255) * 6 + (c & 255); n += 10; } return n == 0 ? 128 : t / (float)n;
        }
        static int[] Half(int[] a, int w, int h, int nw, int nh, int[] o)
        {
            if (o == null || o.Length != nw * nh) o = new int[nw * nh]; Split(0, nh, y => { int y0 = y * 2 * w, y1 = Math.Min(h - 1, y * 2 + 1) * w; for (int x = 0; x < nw; x++) { int x0 = x * 2, x1 = Math.Min(w - 1, x0 + 1); int p = a[y0 + x0], q = a[y0 + x1], r = a[y1 + x0], t = a[y1 + x1]; int rb = (int)((((uint)(p & 0xFF00FF) + (uint)(q & 0xFF00FF) + (uint)(r & 0xFF00FF) + (uint)(t & 0xFF00FF)) >> 2) & 0xFF00FF), gg = (((p >> 8 & 255) + (q >> 8 & 255) + (r >> 8 & 255) + (t >> 8 & 255)) >> 2) << 8; o[y * nw + x] = rb | gg; } }); return o;
        }
        int[] spare; void Box(int[] a, int w, int h, int r) { if (spare == null || spare.Length < a.Length) spare = new int[a.Length]; var t = spare; Pass(a, t, h, w, w, 1, r); Pass(t, a, w, h, 1, w, r); }
        static void Pass(int[] a, int[] o, int lines, int len, int nextLine, int step, int r)
        {
            int n = r * 2 + 1; Split(0, lines, l => { int s0 = l * nextLine, R = 0, G = 0, B = 0; for (int i = -r; i <= r; i++) { int c = a[s0 + Math.Max(0, Math.Min(len - 1, i)) * step]; R += c >> 16 & 255; G += c >> 8 & 255; B += c & 255; } for (int i = 0; i < len; i++) { o[s0 + i * step] = (R / n) << 16 | (G / n) << 8 | B / n; int c = a[s0 + Math.Min(len - 1, i + r + 1) * step], d = a[s0 + Math.Max(0, i - r) * step]; R += (c >> 16 & 255) - (d >> 16 & 255); G += (c >> 8 & 255) - (d >> 8 & 255); B += (c & 255) - (d & 255); } });
        }
        static float Get(int[] a, int w, int h, float x, float y, int sh) // 한 색만, 이웃 네 점을 섞어서
        {
            if (x < 0) x = 0; else if (x > w - 1.001f) x = w - 1.001f; if (y < 0) y = 0; else if (y > h - 1.001f) y = h - 1.001f; int ix = (int)x, iy = (int)y, i = iy * w + ix; float fx = x - ix, fy = y - iy; float p = a[i] >> sh & 255, q = a[i + 1] >> sh & 255, r = a[i + w] >> sh & 255, t = a[i + w + 1] >> sh & 255; p += (q - p) * fx; r += (t - r) * fx; return p + (r - p) * fy;
        }

        static void Get3(int[] a, int w, int h, float x, float y, out float R, out float G, out float B) // 세 색을 같은 자리에서
        {
            if (x < 0) x = 0; else if (x > w - 1.001f) x = w - 1.001f; if (y < 0) y = 0; else if (y > h - 1.001f) y = h - 1.001f; int ix = (int)x, iy = (int)y, i = iy * w + ix, fx = (int)((x - ix) * 256), fy = (int)((y - iy) * 256), p = a[i], q = a[i + 1], r = a[i + w], t = a[i + w + 1]; int wp = (256 - fx) * (256 - fy), wq = fx * (256 - fy), wr = (256 - fx) * fy, wt = fx * fy; const float K = 1 / 65536f;
            R = ((p >> 16 & 255) * wp + (q >> 16 & 255) * wq + (r >> 16 & 255) * wr + (t >> 16 & 255) * wt) * K; G = ((p >> 8 & 255) * wp + (q >> 8 & 255) * wq + (r >> 8 & 255) * wr + (t >> 8 & 255) * wt) * K; B = ((p & 255) * wp + (q & 255) * wq + (r & 255) * wr + (t & 255) * wt) * K;
        }
        // 색은 진하게, 밝기는 글자가 읽히는 범위로
        static void Tone(ref float R, ref float G, ref float B, GlassPane g, float keep, float rich, float pull)
        {
            float l = R * .3f + G * .59f + B * .11f; R = l + (R - l) * rich; G = l + (G - l) * rich; B = l + (B - l) * rich; if (keep > 1) keep = 1; R = R * keep + g.Tint.R * (1 - keep); G = G * keep + g.Tint.G * (1 - keep); B = B * keep + g.Tint.B * (1 - keep); if (!g.Read || pull <= 0) return; l = R * .3f + G * .59f + B * .11f; float lim = g.Tint.R < 128 ? 66 : 220, over = l - lim; if (g.Tint.R < 128 ? over > 0 : over < 0) { over *= pull; R -= over; G -= over; B -= over; }
        }

        static float Dist(GlassPane g, float x, float y, out float nx, out float ny) // 가장자리까지 거리(안쪽이 음수)와 바깥 방향
        {
            float cx = g.R.X + g.R.Width / 2, cy = g.R.Y + g.R.Height / 2, dx = x - cx, dy = y - cy, sx = dx < 0 ? -1 : 1, sy = dy < 0 ? -1 : 1, qx = dx * sx - (g.R.Width / 2 - g.Rad), qy = dy * sy - (g.R.Height / 2 - g.Rad);
            if (qx > 0 && qy > 0) { float l = (float)Math.Sqrt(qx * qx + qy * qy); nx = qx / l * sx; ny = qy / l * sy; return l - g.Rad; } if (qx > qy) { nx = sx; ny = 0; return qx - g.Rad; } nx = 0; ny = sy; return qy - g.Rad;
        }
        class Shadow { public string Key; public byte[] A; public int X0, X1, Y0, Y1; } readonly List<Shadow> shadows = new List<Shadow>();
        // panes를 dst(미리 곱한 알파)에 그린다. (ox, oy)는 dst 왼쪽 위가 창에서 어디인지
        public void Draw(int[] dst, int dw, int dh, int ox, int oy, IList<GlassPane> panes, float s)
        {
            foreach (var g in panes) if (GlassLook.Shade(g.Shade) > 0)
                {
                    string key = dw + "," + dh + "," + ox + "," + oy + "," + g.R + g.Rad + "," + g.Shade + "," + s + "," + GlassLook.Key; Shadow was = null; foreach (var c in shadows) if (c.Key == key) was = c;
                    if (was == null) { was = new Shadow { Key = key, A = new byte[dw * dh], Y0 = dh }; if (shadows.Count >= 6) shadows.RemoveAt(0); shadows.Add(was); var into = was.A;
                    float shade = GlassLook.Shade(g.Shade);
                    float big = Math.Min(1, g.R.Height / (160 * s)), sig = (8 + 9 * big) * s, drop = (3 + 5 * big) * s; // 큰 판일수록 그림자가 깊다
                    int y0 = Math.Max(0, (int)(g.R.Top - oy - 36 * s)), y1 = Math.Min(dh, (int)(g.R.Bottom - oy + 46 * s)), x0 = Math.Max(0, (int)(g.R.Left - ox - 40 * s)), x1 = Math.Min(dw, (int)(g.R.Right - ox + 40 * s));
                    Split(y0, y1, y => { for (int x = x0; x < x1; x++) { float nx, ny, d = Dist(g, x + ox + .5f, y + oy + .5f - drop, out nx, out ny); if (d < -sig) continue; float e = d <= 0 ? 0 : d / sig, a = shade * (float)Math.Exp(-e * e * 1.6f), d2 = Dist(g, x + ox + .5f, y + oy + .5f, out nx, out ny); if (d2 > 0 && d2 < 3 * s) a += Math.Min(.10f, shade) * (1 - d2 / (3 * s)); int al = (int)(a * 255); if (al <= 0) continue; into[y * dw + x] = (byte)al; } }); was.Y0 = y0; was.Y1 = y1; was.X0 = x0; was.X1 = x1; }
                    for (int y = was.Y0; y < was.Y1; y++) for (int i = y * dw + was.X0, e = y * dw + was.X1; i < e; i++) { int al = was.A[i]; if (al > (int)((uint)dst[i] >> 24)) dst[i] = al << 24; }
                }
            foreach (var g in panes)
            {
                var look = new Look { G = g, Body = g.Tint.A / 255f, Keep = g.Fixed ? Math.Min(GlassLook.Keep(g.Keep), .45f) : GlassLook.Keep(g.Keep) * (1 - (g.Free ? g.Hold : 1) * .30f * GlassLook.Past), Even = Math.Max(0, 1 - 3 * GlassLook.Past), Pull = g.Free ? GlassLook.Pull + (.85f - GlassLook.Pull) * g.Hold : .85f, Rich = GlassLook.Rich }; float rim = g.Keep > 0 ? GlassLook.Rim(g.Rim) : g.Rim, blur = g.Free ? GlassLook.Blur + (Math.Max(1, GlassLook.Blur) - GlassLook.Blur) * g.Hold : Math.Max(1, GlassLook.Blur), bend = GlassLook.Bend(g.Bend); /*글자가 많은 판은 뒤 글씨와 겹쳐 보이지 않게 원래만큼은 흐리게*/ look.Sharp = Math.Max(0, Math.Min(1, (1 - blur) * 2)); look.Bare = raw == null ? 0 : Math.Max(0, 1 - blur * 2);
                int y0 = Math.Max(0, (int)g.R.Top - oy - 1), y1 = Math.Min(dh, (int)Math.Ceiling(g.R.Bottom) - oy + 1), x0 = Math.Max(0, (int)g.R.Left - ox - 1), x1 = Math.Min(dw, (int)Math.Ceiling(g.R.Right) - ox + 1); float inset = Math.Max(g.Band, g.Rad); if (y1 <= y0 || x1 <= x0) continue;
                // 휘지 않는 안쪽. 화면 밖을 읽지 않게 한 점씩 여유를 둔다
                int ix0 = Math.Max(x0, (int)Math.Ceiling(Math.Max(4, g.R.Left + inset)) - ox), ix1 = Math.Min(x1, (int)Math.Min(w - 6, g.R.Right - inset) - ox), iy0 = Math.Max(y0, (int)Math.Ceiling(Math.Max(4, g.R.Top + g.Band)) - oy), iy1 = Math.Min(y1, (int)Math.Min(h - 6, g.R.Bottom - g.Band) - oy); if (near == null || ix1 <= ix0 || iy1 <= iy0) { ix0 = ix1 = x1; iy0 = iy1 = y1; }
                string at = dw + "," + dh + "," + ox + "," + oy + "," + w + "," + h + "," + g.R + g.Rad + "," + g.Band + "," + bend + "," + rim + "," + s; Lens lens = null; foreach (var c in lenses) if (c.Key == at) lens = c;
                if (lens == null)
                {
                    lens = new Lens { Key = at, Rows = new Bent[y1 - y0][] }; if (lenses.Count >= 6) lenses.RemoveAt(0); lenses.Add(lens); var rows = lens.Rows;
                    Split(y0, y1, y =>
                    {
                        var row = new List<Bent>(); for (int x = x0; x < x1; x++)
                        {
                            if (y >= iy0 && y < iy1 && x == ix0) { x = ix1 - 1; continue; }
                            float px = x + ox + .5f, py = y + oy + .5f, nx, ny, d = Dist(g, px, py, out nx, out ny), cov = .5f - d; if (cov <= 0) continue; if (cov > 1) cov = 1; float t = 1 + d / g.Band; if (t < 0) t = 0; else if (t > 1) t = 1;
                            float f = 1 - (float)Math.Sqrt(1 - t * t * .98f), m = bend * f, e = m * .07f; var b = new Bent { X = x, Sx = px - nx * m, Sy = py - ny * m, Ex = nx * e, Ey = ny * e, T = t, Cov = cov }; // 가장자리로 갈수록 급하게 휜다. 빨강과 파랑은 조금 다르게 휘어 무지개 테두리가 살짝 생긴다
                            if (rim > 0) { float z = (-nx * .55f - ny * .84f), hi = z > 0 ? z * z : z * z * .55f, edge = 1 + d / (1.6f * s); if (edge < 0) edge = 0; float glow = t * t * t * .10f; b.V = (edge * (.18f + .82f * hi) + glow * (.4f + hi)) * rim * 255; } row.Add(b);
                        } rows[y - y0] = row.ToArray();
                    });
                }
                var edge1 = lens.Rows; Split(y0, y1, y => { Edge(dst, y * dw, edge1[y - y0], look); if (y >= iy0 && y < iy1) Deep(dst, y * dw, ix0, ix1, ox, y + oy, look); });
            }
        }
        struct Bent { public int X; public float Sx, Sy, Ex, Ey, T, Cov, V; } class Lens { public string Key; public Bent[][] Rows; } readonly List<Lens> lenses = new List<Lens>(); // 가장자리에서 빛이 휘는 자리. 모양이 같으면 다시 셈하지 않는다
        struct Look { public GlassPane G; public float Body, Keep, Pull, Rich, Sharp, Bare, Even; } // Even 가장자리를 안쪽보다 맑게 하는 정도. 맑은 유리에서는 0이라야 안쪽에 막이 한 겹 더 있는 것처럼 보이지 않는다
        static void Put(int[] dst, int i, float R, float G, float B, float a)
        {
            R = R < 0 ? 0 : R > 255 ? 255 : R; G = G < 0 ? 0 : G > 255 ? 255 : G; B = B < 0 ? 0 : B > 255 ? 255 : B; if (a >= 1) { dst[i] = unchecked((int)0xFF000000) | (int)R << 16 | (int)G << 8 | (int)B; return; } int old = dst[i]; float inv = 1 - a; int A = (int)(a * 255 + (old >> 24 & 255) * inv + .5f), r1 = (int)(R * a + (old >> 16 & 255) * inv), g1 = (int)(G * a + (old >> 8 & 255) * inv), b1 = (int)(B * a + (old & 255) * inv); if (A > 255) A = 255; dst[i] = A << 24 | Math.Min(r1, A) << 16 | Math.Min(g1, A) << 8 | Math.Min(b1, A);
        }
        void Edge(int[] dst, int line, Bent[] row, Look k)
        {
            foreach (var b in row)
            {
                float R, G, B; if (near == null) { R = k.G.Tint.R; G = k.G.Tint.G; B = k.G.Tint.B; }
                else
                {
                    Get3(far, qw, qh, b.Sx / 4 - .5f, b.Sy / 4 - .5f, out R, out G, out B); float m = Math.Max(k.Sharp, b.T * b.T * .85f), sx = b.Sx, sy = b.Sy, ex = b.Ex, ey = b.Ey;
                    if (m > 0) { R += (Get(near, hw, hh, (sx - ex) / 2 - .5f, (sy - ey) / 2 - .5f, 16) - R) * m; G += (Get(near, hw, hh, sx / 2 - .5f, sy / 2 - .5f, 8) - G) * m; B += (Get(near, hw, hh, (sx + ex) / 2 - .5f, (sy + ey) / 2 - .5f, 0) - B) * m; }
                    if (k.Bare > 0) { R += (Get(raw, w, h, sx - ex - .5f, sy - ey - .5f, 16) - R) * k.Bare; G += (Get(raw, w, h, sx - .5f, sy - .5f, 8) - G) * k.Bare; B += (Get(raw, w, h, sx + ex - .5f, sy + ey - .5f, 0) - B) * k.Bare; } // 흐림을 끝까지 내리면 원래 화면 그대로
                    Tone(ref R, ref G, ref B, k.G, k.Keep * (1 + b.T * .35f * k.Even), k.Rich, k.Pull);
                }
                Put(dst, line + b.X, R + b.V, G + b.V, B + b.V, b.Cov * k.Body);
            }
        }
        // 안쪽 한 줄. 줄 안에서는 세로 비율이 같고 가로 비율은 네 점마다 되풀이되므로 정수로 빠르게 섞는다
        void Deep(int[] dst, int line, int x0, int x1, int ox, int py, Look k)
        {
            int[] far = this.far, near = this.near, raw = this.raw; var tint = k.G.Tint; float keep = Math.Min(1, k.Keep), tr = tint.R * (1 - keep), tg = tint.G * (1 - keep), tb = tint.B * (1 - keep), sharp = k.Sharp, bare = k.Bare, rich = k.Rich, pull = k.G.Read ? k.Pull : 0, body = k.Body; bool dark = tint.R < 128; float lim = dark ? 66 : 220;
            int qy = py * 2 - 3, fy = (qy & 7) * 32, q0 = (qy >> 3) * qw, q1 = q0 + qw, ny = py * 2 - 1, gy = (ny & 3) * 64, n0 = (ny >> 2) * hw, n1 = n0 + hw, r0 = py * w; bool useFar = bare < 1 && sharp < 1, useNear = bare < 1 && sharp > 0; const float K = 1 / 65536f;
            for (int x = x0; x < x1; x++)
            {
                int px = x + ox; float R = 0, G = 0, B = 0;
                if (useFar) { int qx = px * 2 - 3, fx = (qx & 7) * 32, i = qx >> 3, a = far[q0 + i], b = far[q0 + i + 1], c = far[q1 + i], d = far[q1 + i + 1], wa = (256 - fx) * (256 - fy), wb = fx * (256 - fy), wc = (256 - fx) * fy, wd = fx * fy; R = ((a >> 16 & 255) * wa + (b >> 16 & 255) * wb + (c >> 16 & 255) * wc + (d >> 16 & 255) * wd) * K; G = ((a >> 8 & 255) * wa + (b >> 8 & 255) * wb + (c >> 8 & 255) * wc + (d >> 8 & 255) * wd) * K; B = ((a & 255) * wa + (b & 255) * wb + (c & 255) * wc + (d & 255) * wd) * K; }
                if (useNear) { int nx = px * 2 - 1, fx = (nx & 3) * 64, i = nx >> 2, a = near[n0 + i], b = near[n0 + i + 1], c = near[n1 + i], d = near[n1 + i + 1], wa = (256 - fx) * (256 - gy), wb = fx * (256 - gy), wc = (256 - fx) * gy, wd = fx * gy; float r2 = ((a >> 16 & 255) * wa + (b >> 16 & 255) * wb + (c >> 16 & 255) * wc + (d >> 16 & 255) * wd) * K, g2 = ((a >> 8 & 255) * wa + (b >> 8 & 255) * wb + (c >> 8 & 255) * wc + (d >> 8 & 255) * wd) * K, b2 = ((a & 255) * wa + (b & 255) * wb + (c & 255) * wc + (d & 255) * wd) * K; R += (r2 - R) * sharp; G += (g2 - G) * sharp; B += (b2 - B) * sharp; }
                if (bare > 0) { int c = raw[r0 + px]; R += ((c >> 16 & 255) - R) * bare; G += ((c >> 8 & 255) - G) * bare; B += ((c & 255) - B) * bare; }
                float l = R * .3f + G * .59f + B * .11f; R = (l + (R - l) * rich) * keep + tr; G = (l + (G - l) * rich) * keep + tg; B = (l + (B - l) * rich) * keep + tb;
                if (pull > 0) { float over = R * .3f + G * .59f + B * .11f - lim; if (dark ? over > 0 : over < 0) { over *= pull; R -= over; G -= over; B -= over; } } Put(dst, line + x, R, G, B, body);
            }
        }
    }
}
