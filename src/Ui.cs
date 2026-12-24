// 공용 UI 요소: 색, 글꼴, 토글 스위치, 아이콘
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SGCtoys
{
    static partial class Ui
    {
        static string iconFontName;
        public static string IconFontName
        {
            get
            {
                if (iconFontName == null)
                {
                    iconFontName = "Segoe MDL2 Assets";
                    using (var fc = new InstalledFontCollection())
                        foreach (var f in fc.Families)
                            if (f.Name == "Segoe Fluent Icons") { iconFontName = f.Name; break; }
                }
                return iconFontName;
            }
        }

        // 양 끝이 둥근 막대 (가로·세로 모두)
        public static void FillPill(Graphics g, Brush b, RectangleF r)
        {
            float d = Math.Min(r.Height, r.Width);
            using (var p = new GraphicsPath())
            {
                if (r.Width >= r.Height)
                {
                    p.AddArc(r.X, r.Y, d, d, 90, 180);
                    p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
                }
                else
                {
                    p.AddArc(r.X, r.Y, d, d, 180, 180);
                    p.AddArc(r.X, r.Bottom - d, d, d, 0, 180);
                }
                p.CloseFigure();
                g.FillPath(b, p);
            }
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // 작업 표시줄이 밝은 테마인지 (트레이 아이콘 색을 맞추기 위해)
        public static bool TaskbarIsLight()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        // 트레이 아이콘: Windows 11 기본 트레이 아이콘처럼 흑백 단색 글리프.
        // 2×2 블록, 오른쪽 위 하나만 45° 돌린 모양. 작업 표시줄이 밝으면 검정, 어두우면 흰색.
        // 켜짐: 채운 블록 / 모두 꺼짐: 테두리만.
        // SGCtoys 트레이 아이콘: 강조색 둥근 사각형에 흰 "S" (사용자 요청으로 원래 디자인 복원). 모두 꺼지면 회색
        // 트레이 칸을 Windhawk로 24px까지 키웠으므로 작은 아이콘(16)의 2배로 그려서 확대해도 선명하게
        public static int TrayIconSize { get { return System.Windows.Forms.SystemInformation.SmallIconSize.Width * 2; } }

        public static Icon MakeTrayIcon(bool active, int size)
        {
            const int ss = 4;
            int big = size * ss;
            var bmp = new Bitmap(big, big);
            float inset = big * 0.06f; // 옆 아이콘과 붙어 보이지 않게 약간의 여백
            using (var g = Graphics.FromImage(bmp))
            using (var f = new Font("Segoe UI", big * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(active ? Brand : Color.FromArgb(120, 120, 120)))
            using (var path = RoundRect(new RectangleF(inset, inset, big - inset * 2, big - inset * 2), big / 5f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.FillPath(b, path);
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("S", f, Brushes.White, new RectangleF(0, big * 0.04f, big, big), sf);
            }
            return IconFrom(Downscale(bmp, size));
        }

        public static Icon MakeTrayIcon(bool active, int size, bool light)
        {
            Color fg = light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White;
            return IconFrom(RenderBlocks(size, fg, fg, active));
        }

        // 창/작업 표시줄용 아이콘: 강조색 둥근 사각형 위에 흰 블록
        public static Icon MakeAppIcon(bool active, int size)
        {
            const int ss = 4;
            int big = size * ss;
            var bmp = new Bitmap(big, big);
            using (var g = Graphics.FromImage(bmp))
            using (var bg = new SolidBrush(active ? Brand : Color.FromArgb(120, 120, 120)))
            using (var path = RoundRect(new RectangleF(0, 0, big, big), big * 0.22f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(bg, path);
                using (var inner = RenderBlocks((int)(size * 0.68f) * ss, Color.White, Color.White, active))
                {
                    int o = (big - inner.Width) / 2;
                    g.DrawImage(inner, o, o, inner.Width, inner.Height);
                }
            }
            return IconFrom(Downscale(bmp, size));
        }

        static Bitmap RenderBlocks(int size, Color fg, Color accent, bool active)
        {
            const int ss = 4;               // 4배로 그린 뒤 줄여서 작은 크기에서도 가장자리를 깔끔하게
            float S = size * ss;
            var bmp = new Bitmap((int)S, (int)S);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float pad = S * 0.02f, gap = S * 0.10f;
                float cell = (S - pad * 2 - gap) / 2f, r = cell * 0.24f;
                var cells = new[] {
                    new RectangleF(pad, pad + gap * 0f + cell + gap, cell, cell),            // 왼쪽 아래
                    new RectangleF(pad, pad, cell, cell),                                    // 왼쪽 위
                    new RectangleF(pad + cell + gap, pad + cell + gap, cell, cell),          // 오른쪽 아래
                };
                using (var b = new SolidBrush(fg))
                using (var pen = new Pen(Color.FromArgb(active ? 255 : 200, fg), S * 0.10f))
                    foreach (var c in cells)
                        using (var p = RoundRect(active ? c : Inset(c, pen.Width / 2), r))
                        {
                            if (active) g.FillPath(b, p); else g.DrawPath(pen, p);
                        }

                // 오른쪽 위: 45° 돌린 블록 (살짝 작게)
                float cx = pad + cell + gap + cell / 2f, cy = pad + cell / 2f, d = cell * 0.80f;
                var st = g.Save();
                g.TranslateTransform(cx, cy);
                g.RotateTransform(45);
                var diamond = new RectangleF(-d / 2, -d / 2, d, d);
                using (var b = new SolidBrush(accent))
                using (var pen = new Pen(Color.FromArgb(200, fg), S * 0.10f))
                using (var p = RoundRect(active ? diamond : Inset(diamond, pen.Width / 2), r))
                {
                    if (active) g.FillPath(b, p); else g.DrawPath(pen, p);
                }
                g.Restore(st);
            }
            return Downscale(bmp, size);
        }

        static RectangleF Inset(RectangleF r, float d) { r.Inflate(-d, -d); return r; }

        static Bitmap Downscale(Bitmap src, int size)
        {
            var dst = new Bitmap(size, size);
            using (var g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.DrawImage(src, 0, 0, size, size);
            }
            src.Dispose();
            return dst;
        }

        // 아이콘 글꼴(Segoe Fluent Icons) 글리프 하나로 단색 아이콘
        public static Icon MakeGlyphIcon(string glyph, int size, Color color)
        {
            const int ss = 4;
            var bmp = new Bitmap(size * ss, size * ss);
            using (var g = Graphics.FromImage(bmp))
            using (var f = new Font(IconFontName, size * ss * 1.0f, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(color))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(glyph, f, b, new RectangleF(-bmp.Width * 0.25f, -bmp.Height * 0.25f, bmp.Width * 1.5f, bmp.Height * 1.5f), sf); // 글리프 안 여백을 넘어 트레이 칸을 꽉 채움
            }
            return IconFrom(Downscale(bmp, size));
        }

        // Windows는 숨김/표시 설정을 아이콘 번호로 기억한다. NotifyIcon은 만든 순서대로 번호를 매기므로,
        // 모듈을 늘리거나 껐다 켜도 설정이 다른 아이콘과 섞이지 않게 번호를 고정한다 (1 본체, 2 AppMixer, 3 Brightness, 4 OTPVault, 10 CatMeter)
        public static NotifyIcon NewTray(int id)
        {
            var t = new NotifyIcon(); var f = typeof(NotifyIcon).GetField("id", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (f != null) f.SetValue(t, id); return t;
        }

        public static Icon IconFrom(Bitmap bmp)
        {
            var h = bmp.GetHicon();
            var icon = (Icon)Icon.FromHandle(h).Clone(); // 복제본은 핸들을 따로 가지므로 원본 핸들은 해제
            DestroyIcon(h);
            bmp.Dispose();
            return icon;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }

    // Windows 11 설정 앱 같은 켬/끔 스위치
    class ToggleSwitch : Control
    {
        bool isOn;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(86, 24);
            Cursor = Cursors.Hand;
            Font = Ui.F(9.5f);
            BackColor = Color.Transparent;
            TabStop = true;
        }

        public bool Checked
        {
            get { return isOn; }
            set
            {
                if (isOn == value) return;
                isOn = value; Aim(false);
                Invalidate();
                var h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        // 이벤트 없이 상태만 맞출 때 (설정 동기화용)
        public void SetSilently(bool on) { isOn = on; Aim(!Visible || !IsHandleCreated); }

        // 손잡이는 스프링으로 따라가고, 누르고 있는 동안 살짝 늘어난다. 실행은 뗄 때
        readonly Spring at = new Spring(), push = new Spring(); Motion move; bool ready;
        void Aim(bool jump) { at.T = isOn ? 1 : 0; if (jump || !ready) at.Set(at.T); if (move == null) move = new Motion(this, dt => { at.Step(dt, .22f, .004f); push.Step(dt, push.T > 0 ? .10f : .24f, .01f); Invalidate(); return !(at.Still && push.Still); }); move.Go(); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { push.T = 1; Aim(false); } }
        protected override void OnMouseUp(MouseEventArgs e) { push.T = 0; Aim(false); base.OnMouseUp(e); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button != MouseButtons.Left) return; float t = ClientRectangle.Contains(e.Location) ? 1 : 0; if (t != push.T) { push.T = t; Aim(false); } }
        protected override void OnClick(EventArgs e) { var p = PointToClient(MousePosition); base.OnClick(e); Focus(); if (MouseButtons == MouseButtons.None && ClientRectangle.Contains(p)) Checked = !Checked; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; ready = true; g.SmoothingMode = SmoothingMode.AntiAlias; float h = 20, w = 40, x = Width - w - 1, y = (Height - h) / 2f, t = at.X; var track = new RectangleF(x, y, w, h);
            TextRenderer.DrawText(g, isOn ? "켬" : "끔", Font, new Rectangle(0, 0, (int)x - 8, Height), Ui.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            using (var b = new SolidBrush(Ui.Mix(Ui.Card, Ui.Accent, t))) Ui.FillPill(g, b, track);
            if (t < 1) { var r = track; r.Inflate(-.5f, -.5f); using (var p = Ui.RoundRect(r, r.Height / 2)) using (var pen = new Pen(Ui.Mix(Ui.Mix(Ui.SubText, Ui.Card, .2f), Ui.Accent, t))) g.DrawPath(pen, p); }
            float d = 10 + 2 * t + 1.5f * push.X, wide = d + 4 * push.X, cx = x + 10 + (w - 20) * t + (t < .5f ? 1 : -1) * 2 * push.X; using (var b = new SolidBrush(Ui.Mix(Ui.SubText, Ui.OnAccent, t))) Ui.FillPill(g, b, new RectangleF(cx - wide / 2, y + (h - d) / 2, wide, d));
            if (Focused && ShowFocusCues) using (var p = Ui.RoundRect(new RectangleF(x - 3, y - 3, w + 5, h + 5), h / 2 + 2)) using (var pen = new Pen(Ui.Text, 1.6f)) g.DrawPath(pen, p);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }
}
