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
    class GlassPane { public RectangleF R; public float Rad, Band, Bend, Keep, Rim, Shade; public bool Read; public Color Tint; } // Band 휘는 테두리 폭, Bend 휘는 거리, Keep 뒤 화면이 남는 비율, Rim 반짝임, Shade 그림자, Read 작은 글자가 읽히게 밝기를 더 묶기

    class Glass
    {
        int w, h, hw, hh, qw, qh; int[] near, far; public bool Has { get { return near != null; } }
        public void Clear() { near = far = null; }

        public void Take(Rectangle area, float s)
        {
            w = area.Width; h = area.Height; var px = new int[w * h];
            using (var b = new Bitmap(w, h, PixelFormat.Format32bppRgb)) { using (var g = Graphics.FromImage(b)) { g.Clear(Color.Gray); g.CopyFromScreen(area.Location, Point.Empty, area.Size); } var l = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); Marshal.Copy(l.Scan0, px, 0, px.Length); b.UnlockBits(l); }
            Use(px, w, h, s);
        }
        public void Use(int[] px, int w, int h, float s)
        {
            this.w = w; this.h = h; hw = (w + 1) / 2; hh = (h + 1) / 2; near = Half(px, w, h, hw, hh); qw = (hw + 1) / 2; qh = (hh + 1) / 2; far = Half(near, hw, hh, qw, qh); int a = Math.Max(1, (int)Math.Round(1 * s)), b = Math.Max(2, (int)Math.Round(4 * s)); for (int i = 0; i < 2; i++) Box(near, hw, hh, a); for (int i = 0; i < 3; i++) Box(far, qw, qh, b);
        }
        static int[] Half(int[] a, int w, int h, int nw, int nh)
        {
            var o = new int[nw * nh]; Parallel.For(0, nh, y => { int y0 = y * 2 * w, y1 = Math.Min(h - 1, y * 2 + 1) * w; for (int x = 0; x < nw; x++) { int x0 = x * 2, x1 = Math.Min(w - 1, x0 + 1); int p = a[y0 + x0], q = a[y0 + x1], r = a[y1 + x0], t = a[y1 + x1]; int rb = (int)((((uint)(p & 0xFF00FF) + (uint)(q & 0xFF00FF) + (uint)(r & 0xFF00FF) + (uint)(t & 0xFF00FF)) >> 2) & 0xFF00FF), gg = (((p >> 8 & 255) + (q >> 8 & 255) + (r >> 8 & 255) + (t >> 8 & 255)) >> 2) << 8; o[y * nw + x] = rb | gg; } }); return o;
        }
        static void Box(int[] a, int w, int h, int r) { var t = new int[a.Length]; Pass(a, t, h, w, w, 1, r); Pass(t, a, w, h, 1, w, r); }
        static void Pass(int[] a, int[] o, int lines, int len, int nextLine, int step, int r)
        {
            int n = r * 2 + 1; Parallel.For(0, lines, l => { int s0 = l * nextLine, R = 0, G = 0, B = 0; for (int i = -r; i <= r; i++) { int c = a[s0 + Math.Max(0, Math.Min(len - 1, i)) * step]; R += c >> 16 & 255; G += c >> 8 & 255; B += c & 255; } for (int i = 0; i < len; i++) { o[s0 + i * step] = (R / n) << 16 | (G / n) << 8 | B / n; int c = a[s0 + Math.Min(len - 1, i + r + 1) * step], d = a[s0 + Math.Max(0, i - r) * step]; R += (c >> 16 & 255) - (d >> 16 & 255); G += (c >> 8 & 255) - (d >> 8 & 255); B += (c & 255) - (d & 255); } });
        }
        static float Get(int[] a, int w, int h, float x, float y, int sh) // 한 색만, 이웃 네 점을 섞어서
        {
            if (x < 0) x = 0; else if (x > w - 1.001f) x = w - 1.001f; if (y < 0) y = 0; else if (y > h - 1.001f) y = h - 1.001f; int ix = (int)x, iy = (int)y, i = iy * w + ix; float fx = x - ix, fy = y - iy; float p = a[i] >> sh & 255, q = a[i + 1] >> sh & 255, r = a[i + w] >> sh & 255, t = a[i + w + 1] >> sh & 255; p += (q - p) * fx; r += (t - r) * fx; return p + (r - p) * fy;
        }

        static float Dist(GlassPane g, float x, float y, out float nx, out float ny) // 가장자리까지 거리(안쪽이 음수)와 바깥 방향
        {
            float cx = g.R.X + g.R.Width / 2, cy = g.R.Y + g.R.Height / 2, dx = x - cx, dy = y - cy, sx = dx < 0 ? -1 : 1, sy = dy < 0 ? -1 : 1, qx = dx * sx - (g.R.Width / 2 - g.Rad), qy = dy * sy - (g.R.Height / 2 - g.Rad);
            if (qx > 0 && qy > 0) { float l = (float)Math.Sqrt(qx * qx + qy * qy); nx = qx / l * sx; ny = qy / l * sy; return l - g.Rad; } if (qx > qy) { nx = sx; ny = 0; return qx - g.Rad; } nx = 0; ny = sy; return qy - g.Rad;
        }
        // panes를 dst(미리 곱한 알파)에 그린다. (ox, oy)는 dst 왼쪽 위가 창에서 어디인지
        public void Draw(int[] dst, int dw, int dh, int ox, int oy, IList<GlassPane> panes, float s)
        {
            foreach (var g in panes) if (g.Shade > 0)
                {
                    float big = Math.Min(1, g.R.Height / (160 * s)), sig = (8 + 9 * big) * s, drop = (3 + 5 * big) * s; // 큰 판일수록 그림자가 깊다
                    int y0 = Math.Max(0, (int)(g.R.Top - oy - 36 * s)), y1 = Math.Min(dh, (int)(g.R.Bottom - oy + 46 * s)), x0 = Math.Max(0, (int)(g.R.Left - ox - 40 * s)), x1 = Math.Min(dw, (int)(g.R.Right - ox + 40 * s));
                    Parallel.For(y0, y1, y => { for (int x = x0; x < x1; x++) { float nx, ny, d = Dist(g, x + ox + .5f, y + oy + .5f - drop, out nx, out ny); if (d < -sig) continue; float e = d <= 0 ? 0 : d / sig, a = g.Shade * (float)Math.Exp(-e * e * 1.6f), d2 = Dist(g, x + ox + .5f, y + oy + .5f, out nx, out ny); if (d2 > 0 && d2 < 3 * s) a += .10f * (1 - d2 / (3 * s)); int al = (int)(a * 255); if (al <= 0) continue; int i = y * dw + x, o = (int)((uint)dst[i] >> 24); if (al > o) dst[i] = al << 24; } });
                }
            foreach (var g in panes)
            {
                float body = g.Tint.A / 255f, gk = GlassLook.Keep(g.Keep), rim = g.Keep > 0 ? GlassLook.Rim(g.Rim) : g.Rim, pull = GlassLook.Pull, sharp = GlassLook.Sharp; int y0 = Math.Max(0, (int)g.R.Top - oy - 1), y1 = Math.Min(dh, (int)Math.Ceiling(g.R.Bottom) - oy + 1), x0 = Math.Max(0, (int)g.R.Left - ox - 1), x1 = Math.Min(dw, (int)Math.Ceiling(g.R.Right) - ox + 1);
                Parallel.For(y0, y1, y =>
                {
                    for (int x = x0; x < x1; x++)
                    {
                        float px = x + ox + .5f, py = y + oy + .5f, nx, ny, d = Dist(g, px, py, out nx, out ny), cov = .5f - d; if (cov <= 0) continue; if (cov > 1) cov = 1; float R, G, B, t = 1 + d / g.Band; if (t < 0) t = 0; else if (t > 1) t = 1;
                        if (near == null) { R = g.Tint.R; G = g.Tint.G; B = g.Tint.B; }
                        else
                        {
                            float f = 1 - (float)Math.Sqrt(1 - t * t * .98f), m = g.Bend * f, sx = px - nx * m, sy = py - ny * m, e = m * .07f; // 가장자리로 갈수록 급하게 휜다. 빨강과 파랑은 조금 다르게 휘어 무지개 테두리가 살짝 생긴다
                            R = Get(far, qw, qh, sx / 4 - .5f, sy / 4 - .5f, 16); G = Get(far, qw, qh, sx / 4 - .5f, sy / 4 - .5f, 8); B = Get(far, qw, qh, sx / 4 - .5f, sy / 4 - .5f, 0);
                            if (t > 0 || sharp > 0) { float k = Math.Max(sharp, t * .85f); R += (Get(near, hw, hh, (sx - nx * e) / 2 - .5f, (sy - ny * e) / 2 - .5f, 16) - R) * k; G += (Get(near, hw, hh, sx / 2 - .5f, sy / 2 - .5f, 8) - G) * k; B += (Get(near, hw, hh, (sx + nx * e) / 2 - .5f, (sy + ny * e) / 2 - .5f, 0) - B) * k; }
                            float l = R * .3f + G * .59f + B * .11f; R = l + (R - l) * 1.45f; G = l + (G - l) * 1.45f; B = l + (B - l) * 1.45f; float keep = Math.Min(1, gk * (1 + t * .35f)); R = R * keep + g.Tint.R * (1 - keep); G = G * keep + g.Tint.G * (1 - keep); B = B * keep + g.Tint.B * (1 - keep); if (g.Read) { l = R * .3f + G * .59f + B * .11f; float lim = g.Tint.R < 128 ? 66 : 220, over = l - lim; if (g.Tint.R < 128 ? over > 0 : over < 0) { over *= pull; R -= over; G -= over; B -= over; } } // 색은 진하게, 밝기는 글자가 읽히는 범위로
                        }
                        if (rim > 0) { float z = (-nx * .55f - ny * .84f), hi = z > 0 ? z * z : z * z * .55f, edge = 1 + d / (1.6f * s); if (edge < 0) edge = 0; float glow = t * t * t * .10f, v = (edge * (.18f + .82f * hi) + glow * (.4f + hi)) * rim * 255; R += v; G += v; B += v; }
                        R = R < 0 ? 0 : R > 255 ? 255 : R; G = G < 0 ? 0 : G > 255 ? 255 : G; B = B < 0 ? 0 : B > 255 ? 255 : B; float a = cov * body; int i = y * dw + x, old = dst[i]; float inv = 1 - a; int A = (int)(a * 255 + (old >> 24 & 255) * inv + .5f), r1 = (int)(R * a + (old >> 16 & 255) * inv), g1 = (int)(G * a + (old >> 8 & 255) * inv), b1 = (int)(B * a + (old & 255) * inv); if (A > 255) A = 255; dst[i] = A << 24 | Math.Min(r1, A) << 16 | Math.Min(g1, A) << 8 | Math.Min(b1, A);
                    }
                });
            }
        }
    }
}
