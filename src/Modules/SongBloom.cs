// 곡이 바뀌면 독 옆 곡 정보 판이 그대로 커졌다가 제자리로 돌아간다.
// 새 창이 뜨는 것이 아니라 같은 판이 자라는 것처럼 보여야 하므로 왼쪽과 아래쪽 끝, 이전·재생·다음 버튼은 움직이지 않는다.
// CD와 제목은 작은 자리에서 큰 자리로 이어서 옮겨 가고, CD는 도는 각도도 이어받는다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SGCtoys
{
    // CD 한 장: 앨범 그림을 동그랗게 자르고 가운데를 뚫는다. 빛 반사는 따로 두어 판이 돌아도 제자리에 있다
    class SongDisc : IDisposable
    {
        Bitmap disc, sheen; object of; int px;
        public void Make(Bitmap art, int px)
        {
            if (disc != null && of == (object)art && this.px == px) return; Dispose(); of = art; this.px = px; int z = px * 2; float c = z / 2f, R = c - 2, hub = R * .30f, hole = R * .13f;
            disc = new Bitmap(z, z, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(disc)) using (var p = new GraphicsPath())
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; p.AddEllipse(c - R, c - R, R * 2, R * 2); p.AddEllipse(c - hole, c - hole, hole * 2, hole * 2);
                if (art != null) { float k = Math.Max(R * 2 / art.Width, R * 2 / art.Height), aw = art.Width * k, ah = art.Height * k; using (var full = new Bitmap(z, z)) { using (var q = Graphics.FromImage(full)) { q.InterpolationMode = InterpolationMode.HighQualityBicubic; q.PixelOffsetMode = PixelOffsetMode.HighQuality; q.DrawImage(art, c - aw / 2, c - ah / 2, aw, ah); } using (var tb = new TextureBrush(full)) g.FillPath(tb, p); } }
                else using (var b = new LinearGradientBrush(new Rectangle(0, 0, z, z), Color.FromArgb(214, 218, 228), Color.FromArgb(150, 156, 170), 45f)) g.FillPath(b, p);
                float w = 1.5f * px / 48f; using (var ring = new GraphicsPath()) using (var b = new SolidBrush(Color.FromArgb(120, 245, 246, 250))) { ring.AddEllipse(c - hub, c - hub, hub * 2, hub * 2); ring.AddEllipse(c - hole, c - hole, hole * 2, hole * 2); g.FillPath(b, ring); }
                using (var e = new Pen(Color.FromArgb(110, 255, 255, 255), w)) { g.DrawEllipse(e, c - hub, c - hub, hub * 2, hub * 2); g.DrawEllipse(e, c - hole, c - hole, hole * 2, hole * 2); }
            }
            sheen = new Bitmap(px, px, PixelFormat.Format32bppArgb); float m = px / 2f, r1 = m - 1; for (int y = 0; y < px; y++) for (int x = 0; x < px; x++)
                {
                    float dx = x + .5f - m, dy = y + .5f - m, d = (float)Math.Sqrt(dx * dx + dy * dy), cov = Math.Max(0, Math.Min(1, r1 - d + .5f)) * Math.Max(0, Math.Min(1, d - r1 * .13f + .5f)); if (cov <= 0) continue; double t = Math.Atan2(dy, dx) + Math.PI * .27, w = Math.Pow(Math.Abs(Math.Cos(t)), 22), q = Math.Pow(Math.Abs(Math.Cos(t - .30)), 30); float edge = Math.Max(0, 1 - Math.Abs(r1 - .7f - d)) * .38f;
                    double a = Math.Min(1, w * .42 + q * .16 + edge) * cov; int hue = (int)(40 * q); sheen.SetPixel(x, y, Color.FromArgb((int)(a * 255), 255 - hue, 255 - hue / 3, 255)); // 무지갯빛은 아주 조금만
                }
        }
        public void Draw(Graphics g, float cx, float cy, float z, float angle)
        {
            var st = g.Save(); g.TranslateTransform(cx, cy); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.RotateTransform(angle); g.DrawImage(disc, new RectangleF(-z / 2, -z / 2, z, z), new RectangleF(0, 0, disc.Width, disc.Height), GraphicsUnit.Pixel); g.Restore(st); g.DrawImage(sheen, new RectangleF(cx - z / 2, cy - z / 2, z, z), new RectangleF(0, 0, px, px), GraphicsUnit.Pixel);
        }
        public void Dispose() { if (disc != null) disc.Dispose(); if (sheen != null) sheen.Dispose(); disc = sheen = null; }
    }

    class SongBloom : DockPane
    {
        readonly SongUi u; readonly Spring kx = new Spring(), ky = new Spring(), shift = new Spring(), swap = new Spring(); readonly Motion move; readonly SongDisc lo = new SongDisc(), hi = new SongDisc(); readonly Pressing touch;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 200 }, spin = new System.Windows.Forms.Timer { Interval = 15 }, wait = new System.Windows.Forms.Timer { Interval = 150 }; readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        LiveGlass live; bool on, open, waiting, plain, wasIn, seeking; DateTime closeAt; float seekTo; int hot = -1, press = -1; Song n; Bitmap small, big; string smallKey, bigKey; readonly Ticker slide = new Ticker(); float lap;
        Rectangle home, face; float W, H, cd, bx, tx, tw; /*글과 재생 막대의 너비*/ float[] cx = new float[3]; float hx; /*좋아요. 작은 판에 없으면 0*/ float foot; // 큰 판의 크기와 자리. 세로는 모두 판 아래 끝에서 잰다

        public SongBloom(SongUi u)
        {
            this.u = u; Text = "SongBloom"; var h = Handle; move = new Motion(this, Step1); touch = new Pressing(this, () => Redraw()); swap.Set(1);
            wait.Tick += delegate { Begin(); };
            spin.Tick += delegate { if (!on || Moving) return; float dt = Math.Min(.1f, (float)clock.Elapsed.TotalSeconds); clock.Restart(); bool turned = Turn1(dt); if (slide.Step(lap, s, 1.8) || turned) Paint1(); };
            tick.Tick += delegate { if (!open) return; if (u.Stay || Inside()) { if (closeAt < DateTime.UtcNow.AddSeconds(1.5)) closeAt = DateTime.UtcNow.AddSeconds(1.5); } else if (DateTime.UtcNow > closeAt) { Close2(); return; } if (!spin.Enabled || u.Turn.X == 0) Redraw(); };
        }
        public bool On { get { return on || waiting; } } public bool Up { get { return waiting || (on && open); } } bool Moving { get { return !kx.Still || !ky.Still || !shift.Still || !swap.Still; } }
        public bool Has(Point p) { return new RectangleF(home.X, home.Bottom - H, W, H).Contains(p) || home.Contains(p); } // 다 커졌을 때의 자리
        bool Inside() { var p = Now1(); p.Offset(Left, Top); return p.Contains(Cursor.Position); }

        // 작은 판(pane)과 그 안의 곡 정보(at) 자리에서 큰 판을 셈한다. 독 아이콘까지 가릴 만큼 좁으면 false
        public bool Plan(Rectangle pane, SongWidget w, int room)
        {
            if (on) { if (home.X == pane.X && home.Bottom == pane.Bottom) { home = pane; face = w.At; Mini(w); } return true; }
            home = pane; face = w.At; Mini(w); bool less = Settings.Current.SongCompact; cd = (less ? 96 : 144) * s; bx = Math.Max(cx[1], cd + (32 + 97) * s); tx = cd + 32 * s; W = Math.Max(pane.Width, bx + (97 + 20) * s); tw = W - 20 * s - tx; H = Math.Max(cd + 32 * s, (less ? 92 : 144) * s + foot); return W <= room + 40 * s;
        }
        void Mini(SongWidget w) { for (int i = 0; i < 3; i++) { var b = w.Btn(i); cx[i] = face.X - home.X + b.X + b.Width / 2; } var q = w.Btn(-1); hx = w.Like ? face.X - home.X + q.X + q.Width / 2 : 0; foot = home.Bottom - face.Y - face.Height / 2f; }

        public void Open(int ms)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms); if (!Up || end > closeAt) closeAt = end; if (waiting) return; if (on) { if (!open) { open = true; slide.Start(1100); kx.T = ky.T = 1; move.Go(); } return; }
            var sc = Screen.PrimaryScreen.Bounds; int top = home.Bottom - (int)H - S(44); Fit(Rectangle.FromLTRB(Math.Max(sc.Left, home.X - S(36)), top, home.X + (int)W + S(40), Math.Min(sc.Bottom, home.Bottom + S(44)))); waiting = true; hot = press = -1; seeking = false;
            // 우리 창을 뺀 뒤 화면을 먼저 받아야 작은 판이 유리에 비치지 않는다. 받자마자 시작한다
            if (Ui.Clear) { if (live == null) live = new LiveGlass(this, s, (g, r) => { if (!On || r != Bounds) return; Judge(g, waiting); Use(g, r, Dark, true); if (waiting) Begin(); }); if (!live.Broken) { var hide = new List<IntPtr> { Handle }; foreach (var h in DockModule.SongWindows) if (h != Handle) hide.Add(h); if (DockModule.SongPane != IntPtr.Zero) hide.Add(DockModule.SongPane); live.Set(Bounds, new[] { new Rectangle(home.X, home.Bottom - (int)H, (int)W, (int)H) }, hide.ToArray()); wait.Start(); return; } }
            Begin();
        }
        void Begin()
        {
            wait.Stop(); if (!waiting) return; waiting = false; plain = Back == null || Strip != Bounds; if (plain) { var g = new Glass(); try { g.Take(Bounds, s); } catch (Exception) { } Judge(g, true); Use(g, Bounds, Dark, true); }
            on = open = true; slide.Start(1100); n = u.Now ?? n; kx.Set(0); ky.Set(0); swap.Set(1); clock.Restart(); Paint1(); Show(); Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); Wev.DwmFlush(); u.Covered(true); // 새로 뜬 창은 다음 장면에야 보인다. 그 전에 작은 판을 감추면 한 장면이 빈다
            kx.T = ky.T = 1; if (Motion.Calm) { kx.Set(1); ky.Set(1); Paint1(); } hot = Hit(PointToClient(Cursor.Position)); tick.Start(); spin.Start(); move.Go();
        }
        public void Close2() { if (waiting) { Drop(); return; } if (!open) return; wasIn = Inside(); open = false; seeking = false; kx.T = ky.T = 0; move.Go(); }
        void End1() { Drop(); u.Relayout(); }
        // 움직임 없이 바로 작은 판에 넘긴다
        public void Drop()
        {
            wait.Stop(); waiting = false; if (live != null) live.Pause(); if (!on) return; on = open = false; slide.Stop(); tick.Stop(); spin.Stop(); hot = press = -1; Wev.DwmFlush(); u.Covered(false); Hide();
        }
        public void Fresh() { if (u.Now != null) n = u.Now; if (on) Redraw(); }
        public void Next() { if (!on) return; slide.Start(1100); swap.Set(0); swap.T = 1; closeAt = DateTime.UtcNow.AddSeconds(2.2); if (!open) Open(2200); move.Go(); } // 떠 있는 동안 곡이 또 바뀌었다

        void Judge(Glass g, bool first)
        {
            bool dark = u.Theme.Text.R > 128; if (GlassLook.Bare && g.Has) { float l = g.Light(new RectangleF(home.X - Left, home.Bottom - H - Top, W, H)); dark = l < (first ? 135 : Dark ? 155 : 115); } if (dark == Dark && !first) return; Dark = dark; Accent = OsdTheme.AccentFor(!dark); shift.T = dark ? 1 : 0; if (first) shift.Set(shift.T); else move.Go();
        }
        bool Turn1(float dt) { var t = u.Turn; t.T = n != null && n.Playing ? SongUi.Speed : 0; if (Motion.Calm) { t.Set(0); return false; } if (t.X == 0 && t.T == 0) return false; t.Step(dt, t.T > 0 ? .7f : 1.6f, .3f); u.Angle = (u.Angle + t.X * dt) % 360; return true; }
        // 나올 때는 끝에서 살짝 넘치고, 들어갈 때는 넘치지 않고 스며든다. 위로 먼저 자라고 옆이 뒤따른다
        bool Step1(float dt)
        {
            if (!on) return false; clock.Restart(); if (open) { ky.Bounce(dt, .42f, .70f, .0015f); kx.Bounce(dt, .48f, .80f, .0015f); } else { ky.Step(dt, .42f, .0015f); kx.Step(dt, .36f, .0015f); }
            if (!shift.Still) Stale(); shift.Step(dt, .30f, .01f); swap.Step(dt, .28f, .01f); Turn1(Math.Min(dt, .1f)); if (!open && kx.Still && ky.Still) { Paint1(); End1(); return false; } Paint1(); return Moving;
        }

        static float Mix(float a, float b, float t) { return a + (b - a) * t; } static float Ease(float a, float b, float x) { float t = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); } float Much { get { return Math.Max(0, Math.Min(1, ky.X)); } }
        static Color Mix(Color a, Color b, float t) { return Color.FromArgb((int)Mix(a.R, b.R, t), (int)Mix(a.G, b.G, t), (int)Mix(a.B, b.B, t)); }
        float Base { get { return home.Bottom - Top; } }
        RectangleF Now1() { float w = Mix(home.Width, W, kx.X), h = Mix(home.Height, H, ky.X); return new RectangleF(home.X - Left, Base - h, w, h); }
        Color Mine { get { return Mix(Color.FromArgb(0x1D, 0x1D, 0x1F), Color.White, shift.X); } } Color Dock1 { get { int a = DockModule.SongInk; return a == 0 ? Mine : Color.FromArgb(a); } }
        protected override Rectangle Floor() { return Rectangle.Empty; }
        // 작을 때는 독과 똑같은 유리, 커지면서 글자가 잘 읽히는 유리로 바뀐다
        protected override void Plates(List<GlassPane> l)
        {
            float t = Much; var p = Plate(Now1(), DockModule.SongDark); var a = Plate(Now1(), false); var b = Plate(Now1(), true); float d = shift.X; p.Rad = Mix(p.Rad, 28 * s, t); p.Keep = p.Keep > 0 && !plain ? Mix(p.Keep, .24f, t) : 0; p.Rim = Mix(p.Rim, Mix(a.Rim, b.Rim, d), t); p.Shade = Mix(p.Shade, Mix(a.Shade, b.Shade, d) * 1.25f, t); p.Tint = Mix(p.Tint, Mix(a.Tint, b.Tint, d), t); p.Hold = t; l.Add(p);
        }
        // 0 이전, 1 재생, 2 다음, 3 셔플, 4 반복, 9 재생 위치
        PointF At(int i) { float y = Base - foot, t = kx.X, x = i < 3 ? Mix(cx[i], bx + (i - 1) * 35 * s, t) : bx + (i == 3 ? -70 : 70) * s; return new PointF(home.X - Left + x, y); }
        // 좋아요(6)는 작은 판의 버튼 줄에서 큰 판의 제목 옆으로 옮겨 간다
        bool Like { get { return u.CanLike; } }
        RectangleF Btn(int i) { var c = i == 6 ? new PointF(home.X - Left + Mix(hx > 0 ? hx : tx + tw - 12 * s, tx + tw - 12 * s, kx.X), Base - Mix(hx > 0 ? foot : H - 31 * s, H - 31 * s, ky.X)) : At(i); float q = (i == 1 ? 36 : 32) * s; return new RectangleF(c.X - q / 2, c.Y - q / 2, q, q); }
        bool Bar1 { get { return !Settings.Current.SongCompact && n != null && n.Length > TimeSpan.Zero; } } RectangleF Bar { get { return new RectangleF(home.X - Left + tx, Base - H + 102 * s, tw, 4 * s); } }
        bool Can(int i) { return n != null && (i == 0 ? n.CanPrev : i == 2 ? n.CanNext : i == 3 ? n.CanShuffle : i == 4 ? n.CanRepeat : true); }
        static string T(TimeSpan t) { return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }

        protected override void Draw(Graphics g)
        {
            if (n == null) return; float t = Much, x0 = home.X - Left; Color ink = Mix(Dock1, Mine, t); var st = g.Save(); using (var clip = Ui.RoundRect(Now1(), Mix(20, 28, t) * s)) g.SetClip(clip);
            // 글자: 같은 자리를 지나며 작은 글자가 옅어지고 큰 글자가 짙어진다
            int px = Math.Min(face.Height, (int)(48 * s)); float sx = face.X - home.X + px + 12 * s, sy = home.Bottom - face.Y - 4 * s, qx = Mix(sx, tx, kx.X), qy = Base - Mix(sy, H - 16 * s, ky.X); Words(px); float a1 = 1 - Ease(.02f, .42f, t), a2 = Ease(.18f, .66f, t) * swap.X;
            if (a1 > 0) Put(g, small, x0 + qx, qy, 1 + .43f * t, a1); if (a2 > 0) Put(g, big, x0 + qx + 8 * s * (1 - swap.X), qy, Mix(.70f, 1, Math.Min(1, ky.X)), a2);
            // CD
            float z = Mix(px - 2 * s, cd, ky.X), dx = x0 + Mix(face.X - home.X + px / 2f, 16 * s + cd / 2, kx.X), dy = Base - Mix(foot, H / 2, ky.X); var disc = z < 84 * s ? lo : hi; if (disc == lo) lo.Make(u.Art, px); else hi.Make(u.Art, (int)(144 * s)); disc.Draw(g, dx, dy, z, u.Angle);
            // 버튼: 커져도 제자리
            float e = Ease(.55f, .95f, t); for (int i = 0; i < 7; i++)
            {
                if (i == 5 || (i == 6 && !Like)) continue; float a = i < 3 || (i == 6 && hx > 0) ? 1 : e; if (a <= 0) continue; var b = Btn(i); float down = touch.At(i); bool act = i == 3 ? n.Shuffle : i == 4 && n.Repeat > 0, can = Can(i); if ((hot == i || down > 0) && can) using (var br = new SolidBrush(Color.FromArgb((int)(a * (26 + 22 * down)), ink))) g.FillEllipse(br, Pressing.Shrink(b, down, s));
                if (i == 1 && Settings.Current.SongWidgetProgress && n.Length > TimeSpan.Zero && t < 1) { float k = 1 - Ease(0, .4f, t), v = (float)Math.Max(0, Math.Min(1, n.Now.TotalSeconds / n.Length.TotalSeconds)); var q = RectangleF.Inflate(b, -1.5f * s, -1.5f * s); if (k > 0) { using (var pen = new Pen(Color.FromArgb((int)(46 * k), ink), 2 * s)) g.DrawEllipse(pen, q); if (360 * v >= 1) using (var pen = new Pen(Color.FromArgb((int)(230 * k), ink), 2 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, q, -90, 360 * v); } }
                SongUi.Glyph(g, i == 6 ? SongUi.Heart : i == 0 ? SongUi.Prev : i == 1 ? (n.Playing ? SongUi.Pause : SongUi.Play) : i == 2 ? SongUi.Next : i == 3 ? "\uE8B1" : n.Repeat == 1 ? "\uE8ED" : "\uE8EE", b, (i == 1 ? Mix(18, 20, t) : i == 6 ? Mix(15, 17, t) : 14) * s * (1 - .08f * down), Color.FromArgb((int)(a * (can ? 255 : 80)), act ? Accent : ink));
            }
            if (e > 0 && Bar1)
            {
                var bar = Bar; var now = seeking ? TimeSpan.FromTicks((long)(n.Length.Ticks * (double)seekTo)) : n.Now; float v = (float)Math.Max(0, Math.Min(1, now.TotalSeconds / n.Length.TotalSeconds)); if (hot == 9 || seeking) bar.Inflate(0, s);
                using (var b = new SolidBrush(Color.FromArgb((int)(64 * e), ink))) Ui.FillPill(g, b, bar); using (var b = new SolidBrush(Color.FromArgb((int)(255 * e), ink))) Ui.FillPill(g, b, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * v), bar.Height));
                var sub = Color.FromArgb((int)(190 * e), ink); SongUi.Text(g, T(now), new RectangleF(bar.X - 3 * s, Bar.Y + 6 * s, 60 * s, 18 * s), 11.5f * s, FontStyle.Regular, sub, StringAlignment.Near); SongUi.Text(g, T(n.Length), new RectangleF(bar.Right - 57 * s, Bar.Y + 6 * s, 60 * s, 18 * s), 11.5f * s, FontStyle.Regular, sub, StringAlignment.Far);
            }
            g.Restore(st);
        }
        void Words(int px)
        {
            bool two = n.Artist.Length > 0; string head = n.Title + "\n" + n.Artist + "\n"; var c = Dock1; float w = (hx > 0 && Like ? hx : cx[0]) - 16 * s - (face.X - home.X) - px - 18 * s; string k = head + c.ToArgb() + " " + w; if (k != smallKey || small == null) { smallKey = k; Leaf(ref small, w, 44 * s, g => { SongUi.Line(g, n.Title, new RectangleF(0, two ? 0 : -4 * s, w, two ? 21 * s : face.Height), 14 * s, true, c, 0, 18 * s); if (two) SongUi.Line(g, n.Artist, new RectangleF(0, 21 * s, w, 18 * s), 12 * s, false, Color.FromArgb(185, c), 0, 18 * s); }); }
            var m = Mine; float w2 = tw - (Like ? 34 * s : 0); k = head + m.ToArgb() + " " + w2 + " " + slide.Off; if (k != bigKey || big == null) { bigKey = k; Leaf(ref big, w2, 56 * s, g => { lap = SongUi.Lap(SongUi.Line(g, n.Title, new RectangleF(0, 0, w2, 29 * s), 20 * s, true, m, slide.Off, 24 * s), w2, 20 * s); SongUi.Line(g, n.Artist, new RectangleF(0, 30 * s, w2, 22 * s), 14 * s, false, Color.FromArgb(205, m), 0, 24 * s); }); }
        }
        static void Leaf(ref Bitmap b, float w, float h, Action<Graphics> draw) { if (b != null) b.Dispose(); b = new Bitmap(Math.Max(1, (int)Math.Ceiling(w)), (int)Math.Ceiling(h), PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; draw(g); } }
        static void Put(Graphics g, Bitmap b, float x, float y, float k, float a) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; float w = b.Width * k, h = b.Height * k; using (var ia = new ImageAttributes()) { ia.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Min(1, a) }); g.DrawImage(b, new[] { new PointF(x, y), new PointF(x + w, y), new PointF(x, y + h) }, new RectangleF(0, 0, b.Width, b.Height), GraphicsUnit.Pixel, ia); } }

        System.Windows.Forms.Timer flash; int lit; public void Flash(int i) { if (flash == null) { flash = new System.Windows.Forms.Timer { Interval = 130 }; flash.Tick += delegate { flash.Stop(); touch.Up(lit); }; } lit = i; touch.Down(i); flash.Stop(); flash.Start(); if (open && closeAt < DateTime.UtcNow.AddSeconds(1.5)) closeAt = DateTime.UtcNow.AddSeconds(1.5); }
        bool OnDisc(Point p) { float px = Math.Min(face.Height, (int)(48 * s)), z = Mix(px - 2 * s, cd, ky.X), dx = p.X - (home.X - Left + Mix(face.X - home.X + px / 2f, 16 * s + cd / 2, kx.X)), dy = p.Y - (Base - Mix(foot, H / 2, ky.X)); return dx * dx + dy * dy <= z * z / 4; }
        int Hit(Point p) { if (n == null) return -1; if (Settings.Current.SongMouse && OnDisc(p)) return 5; for (int i = 0; i < (ky.X > .6f ? 5 : 3); i++) if (Btn(i).Contains(p)) return i; if (Like && (hx > 0 || ky.X > .6f) && Btn(6).Contains(p)) return 6; if (ky.X < .6f || !Bar1 || !n.CanSeek) return -1; var b = Bar; b.Inflate(4 * s, 9 * s); return b.Contains(p) ? 9 : -1; }
        void SeekAt(int x) { var b = Bar; seekTo = Math.Max(0, Math.Min(1, (x - b.X) / b.Width)); }
        protected override void OnMouseMove(MouseEventArgs e) { bool inside = Now1().Contains(e.Location); if (!inside) wasIn = false; if (on && !open && !wasIn && inside && ky.X > .3f) Open(1500); if (seeking) SeekAt(e.X); int h = Hit(e.Location); touch.Move(h); if (h != hot || seeking) { hot = h; Redraw(); } }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; wasIn = false; touch.Move(-1); Redraw(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; int d = press = Hit(e.Location); if (d < 0) { press = Now1().Contains(e.Location) ? -2 : -1; return; } if (d < 9) touch.Down(d); else { seeking = true; SeekAt(e.X); Redraw(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (n == null || e.Button != MouseButtons.Left) return; int d = press, h = Hit(e.Location); press = -1; if (seeking) { seeking = false; var t = TimeSpan.FromTicks((long)(n.Length.Ticks * (double)seekTo)); n.Position = t; n.At = DateTime.UtcNow; u.Reader.Seek(t); Redraw(); return; }
            if (d == -2 && h < 0 && Now1().Contains(e.Location)) { u.ToggleFlyout(); return; } if (!touch.Up(h) || h < 0 || h == 9 || !Can(h)) return; // 빈 곳을 누르면 들어간다
            if (h == 0) u.Reader.Prev(); else if (h == 1) u.Reader.PlayPause(); else if (h == 2) u.Reader.Next(); else if (h == 5) u.Remote(1); else if (h == 6) SpotifyLike.Toggle(); else if (h == 3) u.Reader.SetShuffle(!n.Shuffle); else u.Reader.SetRepeat(n.Repeat == 0 ? 2 : n.Repeat == 2 ? 1 : 0);
        }
        protected override void Dispose(bool d) { if (d) { if (flash != null) flash.Dispose(); tick.Dispose(); spin.Dispose(); wait.Dispose(); if (live != null) live.End(); lo.Dispose(); hi.Dispose(); if (small != null) small.Dispose(); if (big != null) big.Dispose(); small = big = null; } base.Dispose(d); }
    }
}
