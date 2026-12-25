// 트레이와 독에서 같이 쓰는 아이콘. SF Symbols처럼 채운 모양과 끝이 둥근 선으로, 24칸 눈금에 같은 굵기로 그린다
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace SGCtoys
{
    static class Symbols
    {
        const float Dim = .34f; // 아직 안 켜진 선
        // level: 소리는 켜진 물결 수(0~3, 음소거 -1), 인터넷은 연결되면 1
        public static void Draw(Graphics g, string name, RectangleF r, Color ink, int level = 1)
        {
            var was = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 24, r.Height / 24);
            using (var b = new SolidBrush(ink))
            {
                if (name == "sound")
                {
                    using (var p = new GraphicsPath()) { p.AddPolygon(new[] { new PointF(2.6f, 9.6f), new PointF(5.4f, 9.6f), new PointF(9.6f, 6f), new PointF(9.6f, 18f), new PointF(5.4f, 14.4f), new PointF(2.6f, 14.4f) }); g.FillPath(b, p); using (var e = Line(ink, 1.8f)) g.DrawPath(e, p); }
                    if (level < 0) { using (var e = Line(ink, 1.9f)) { g.DrawLine(e, 14.6f, 9.2f, 20.2f, 14.8f); g.DrawLine(e, 20.2f, 9.2f, 14.6f, 14.8f); } }
                    else for (int i = 0; i < 3; i++) Arc(g, i < level ? ink : Soft(ink), 1.9f, 9.6f, 12, 4.4f + i * 3.7f, 0, 38 + i * 3);
                }
                else if (name == "wifi") { var c = level > 0 ? ink : Soft(ink); using (var d = new SolidBrush(c)) g.FillEllipse(d, 10, 16.4f, 4, 4); for (int i = 0; i < 2; i++) Arc(g, c, 2.2f, 12, 18.4f, 7 + i * 5, -90, 44); if (level <= 0) Slash(g, ink); }
                else if (name == "globe") { var c = level > 0 ? ink : Soft(ink); using (var e = Line(c, 1.7f)) { g.DrawEllipse(e, 3, 3, 18, 18); g.DrawEllipse(e, 8, 3, 8, 18); g.DrawLine(e, 3.6f, 12, 20.4f, 12); } if (level <= 0) Slash(g, ink); }
                else if (name == "lock") { using (var p = Ui.RoundRect(new RectangleF(4.6f, 10.4f, 14.8f, 11), 3.2f)) g.FillPath(b, p); using (var p = new GraphicsPath()) using (var e = Line(ink, 2)) { p.AddLine(8, 11, 8, 7.2f); p.AddArc(8, 3.2f, 8, 8, 180, 180); p.AddLine(16, 7.2f, 16, 11); g.DrawPath(e, p); } }
                else if (name == "sun") { g.FillEllipse(b, 7.4f, 7.4f, 9.2f, 9.2f); using (var e = Line(ink, 2)) for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; float x = (float)Math.Cos(a), y = (float)Math.Sin(a); g.DrawLine(e, 12 + x * 7.9f, 12 + y * 7.9f, 12 + x * 9.7f, 12 + y * 9.7f); } }
                else if (name == "up") using (var e = Line(ink, 2.1f)) g.DrawLines(e, new[] { new PointF(6.4f, 14.4f), new PointF(12, 9.2f), new PointF(17.6f, 14.4f) });
            }
            g.Restore(was);
        }
        public static int Waves(int volume, bool muted) { return muted ? -1 : volume <= 0 ? 0 : volume < 34 ? 1 : volume < 67 ? 2 : 3; }
        public static void Center(Graphics g, string name, RectangleF r, float size, Color ink, int level = 1) { Draw(g, name, new RectangleF(r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2, size, size), ink, level); }
        static Color Soft(Color c) { return Color.FromArgb((int)(c.A * Dim), c); }
        static Pen Line(Color c, float w) { return new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }; }
        static void Arc(Graphics g, Color c, float w, float x, float y, float r, float mid, float half) { using (var e = Line(c, w)) g.DrawArc(e, x - r, y - r, r * 2, r * 2, mid - half, half * 2); }
        static void Slash(Graphics g, Color c) { using (var e = Line(c, 2)) g.DrawLine(e, 4.4f, 4.4f, 19.6f, 19.6f); }

        public static Icon Tray(string name, int size, Color ink, int level = 1)
        {
            var b = new Bitmap(size, size, PixelFormat.Format32bppArgb); using (var g = Graphics.FromImage(b)) Draw(g, name, new RectangleF(0, 0, size, size), ink, level); return Ui.IconFrom(b);
        }

        // Mac 메뉴 막대의 입력기 표시처럼, 채운 둥근 네모에 글자를 도려낸다
        public static Bitmap Badge(string text, int w, int h, Color ink, string face)
        {
            const int k = 4; int W = w * k, H = h * k; var b = new Bitmap(W, H, PixelFormat.Format32bppArgb); using (var hole = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(b)) using (var p = Ui.RoundRect(new RectangleF(0, 0, W, H), H * .27f)) using (var f = new SolidBrush(ink)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillPath(f, p); }
                using (var g = Graphics.FromImage(hole)) using (var p = new GraphicsPath()) using (var f = new Font(face, H * (text.Length > 1 ? .60f : .74f), GraphicsUnit.Pixel))
                {
                    p.AddString(text, f.FontFamily, (int)f.Style, f.Size, PointF.Empty, StringFormat.GenericTypographic); var q = p.GetBounds(); g.TextRenderingHint = TextRenderingHint.AntiAlias; g.DrawString(text, f, Brushes.White, (W - q.Width) / 2 - q.X, (H - q.Height) / 2 - q.Y, StringFormat.GenericTypographic);
                }
                var all = new Rectangle(0, 0, W, H); var a = b.LockBits(all, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb); var c = hole.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); int[] x = new int[W * H], y = new int[W * H]; System.Runtime.InteropServices.Marshal.Copy(a.Scan0, x, 0, x.Length); System.Runtime.InteropServices.Marshal.Copy(c.Scan0, y, 0, y.Length);
                for (int i = 0; i < x.Length; i++) { int v = (x[i] >> 24 & 255) * (255 - (y[i] >> 24 & 255)) / 255; x[i] = v << 24 | (x[i] & 0xFFFFFF); } System.Runtime.InteropServices.Marshal.Copy(x, 0, a.Scan0, x.Length); b.UnlockBits(a); hole.UnlockBits(c);
            }
            var o = new Bitmap(w, h, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(o)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(b, 0, 0, w, h); } b.Dispose(); return o;
        }
    }
}
