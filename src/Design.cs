// 디자인 공통: 테마 색, 글꼴, 스프링, 버튼, 메뉴, 유리 배경. 기준은 docs/design.md
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SGCtoys
{
    static partial class Ui
    {
        public static readonly Color Brand = Color.FromArgb(0x00, 0x5F, 0xB8); // SGCtoys 아이콘 색
        public static readonly Color AccentOnDark = Color.FromArgb(0x4C, 0xC2, 0xFF);
        public static bool Dark { get; private set; }
        public static Color Window, Card, Field, Border, Text, SubText, NavHover, NavSelected, Accent, OnAccent, Danger, Fill;

        static Ui() { LoadTheme(); }

        static int Personal(string name, int d) { try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) if (k != null) return Convert.ToInt32(k.GetValue(name, d)); } catch (Exception) { } return d; }
        public static bool Clear { get { return Personal("EnableTransparency", 1) != 0 && !SystemInformation.HighContrast; } }

        // 앱 테마(밝음/어두움)와 강조색을 읽는다. 바뀌었으면 true
        public static bool LoadTheme()
        {
            bool dark = Personal("AppsUseLightTheme", 1) == 0; Color ac = OsdTheme.AccentFor(!dark); if (dark == Dark && ac == Accent) return false;
            Use(dark, ac); return true;
        }
        public static void Use(bool dark, Color ac)
        {
            Dark = dark; Accent = ac; OnAccent = dark ? Color.FromArgb(0x10, 0x10, 0x10) : Color.White;
            Window = Rgb(dark ? 0x202020 : 0xF3F3F3); Card = Rgb(dark ? 0x2B2B2B : 0xFFFFFF); Field = Rgb(dark ? 0x353535 : 0xFFFFFF); Border = Rgb(dark ? 0x3D3D3D : 0xE5E5E5);
            Text = Rgb(dark ? 0xF3F3F3 : 0x1A1A1A); SubText = Rgb(dark ? 0xB4B4B4 : 0x5C5C5C); NavHover = Rgb(dark ? 0x2A2A2A : 0xEAEAEA); NavSelected = Rgb(dark ? 0x333333 : 0xE2E2E2);
            Danger = Rgb(dark ? 0xFF99A4 : 0xC42B1C); Fill = Rgb(dark ? 0x3A3A3A : 0xF6F6F6);
            try { SetPreferredAppMode(dark ? 2 : 3); FlushMenuThemes(); } catch (Exception) { } // 스크롤 막대와 기본 메뉴도 같은 테마로
        }
        static Color Rgb(int v) { return Color.FromArgb(255, v >> 16 & 255, v >> 8 & 255, v & 255); }
        public static Color Mix(Color a, Color b, float t) { t = Math.Max(0, Math.Min(1, t)); return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }

        // ---------------- 글꼴 ----------------
        static bool? noto; static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public static bool Noto { get { if (noto == null) noto = Has("Noto Sans KR") && Has("Noto Sans KR Medium"); return noto.Value; } } // Windows 11에 들어 있는 본고딕
        static bool Has(string n) { try { using (var f = new FontFamily(n)) return true; } catch (ArgumentException) { return false; } }
        public static string FontName { get { return Noto ? "Noto Sans KR" : Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI"; } }
        // 같은 글꼴은 하나만 만들어 함께 쓴다. 받은 쪽에서 Dispose하지 않는다
        public static Font F(float pt, bool strong = false)
        {
            string k = pt + (strong ? "b" : ""); Font f; lock (fonts) { if (!fonts.TryGetValue(k, out f)) fonts[k] = f = Noto ? new Font(strong ? "Noto Sans KR Medium" : "Noto Sans KR", pt) : new Font(strong ? "Segoe UI Semibold" : FontName, pt); } return f;
        }

        // ---------------- 창 입히기: 제목 표시줄, 입력칸, 목록, 스크롤 막대를 테마에 맞춘다 ----------------
        public static void Dress(Form f)
        {
            Action bar = () => { int d = Dark ? 1 : 0, c = ColorTranslator.ToWin32(f.BackColor); Native.DwmSetWindowAttribute(f.Handle, 20, ref d, 4); Native.DwmSetWindowAttribute(f.Handle, 35, ref c, 4); };
            f.HandleCreated += delegate { bar(); }; if (f.IsHandleCreated) bar(); f.ForeColor = Text; Wear(f);
        }
        static void Wear(Control c)
        {
            var lv = c as ListView; var cb = c as ComboBox; bool field = c is TextBoxBase || cb != null || c is ListBox || c is UpDownBase || lv != null;
            if (field && !(c is TextBoxBase && ((TextBoxBase)c).BorderStyle == BorderStyle.None)) { c.BackColor = lv != null ? (c.Parent is Form ? Window : Card) : Field; c.ForeColor = Text; }
            if (field || c is ScrollableControl) { Action t = () => SetWindowTheme(c.Handle, Dark ? (cb != null || (c is TextBoxBase && !((TextBoxBase)c).Multiline) ? "DarkMode_CFD" : "DarkMode_Explorer") : (lv != null ? "Explorer" : null), null); if (c.IsHandleCreated && Dark) t(); c.HandleCreated += delegate { if (Dark || lv != null) t(); }; }
            if (lv != null)
            {   // 머리글은 Windows가 어두운 테마를 지원하지 않아 직접 그린다
                typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(lv, true, null); // 깜빡임 없이
                bool fitting = false; Action fit = () => { if (fitting || lv.Columns.Count == 0) return; fitting = true; try { int sum = 0; for (int i = 0; i < lv.Columns.Count - 1; i++) sum += lv.Columns[i].Width; int last = lv.ClientSize.Width - sum; if (last >= 60 && lv.Columns[lv.Columns.Count - 1].Width != last) lv.Columns[lv.Columns.Count - 1].Width = last; } finally { fitting = false; } }; lv.ClientSizeChanged += delegate { fit(); }; lv.HandleCreated += delegate { fit(); }; lv.ColumnWidthChanged += delegate { fit(); }; // 마지막 칸이 남는 폭을 채운다
                lv.OwnerDraw = true; lv.DrawItem += (s, e) => e.DrawDefault = true; lv.DrawSubItem += (s, e) => e.DrawDefault = true;
                lv.DrawColumnHeader += (s, e) => { var r = e.Bounds; using (var b = new SolidBrush(lv.BackColor)) e.Graphics.FillRectangle(b, r); using (var p = new Pen(Border)) e.Graphics.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1); r.Inflate(-6, 0); TextRenderer.DrawText(e.Graphics, e.Header.Text, F(9), r, SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left)); };
            }
            foreach (Control k in c.Controls) Wear(k); if (!field) c.ControlAdded += (s, e) => Wear(e.Control);
        }
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();
    }

    // 지금 값과 속도에서 이어서 목표로 가는 스프링. 도중에 목표가 바뀌어도 끊기지 않고, 넘치지 않는다
    class Spring
    {
        public float X, V, T; public void Set(float x) { X = T = x; V = 0; } public bool Still { get { return X == T && V == 0; } }
        public void Step(float dt, float response, float rest) { float w = 6.2832f / response, d = X - T, e = (float)Math.Exp(-w * dt), b = V + w * d; X = T + (d + b * dt) * e; V = (V - w * b * dt) * e; if (Math.Abs(X - T) < rest && Math.Abs(V) < rest * 20) Set(T); }
        // 몰캉한 쪽: damp가 1보다 작을수록 더 넘쳤다가 돌아온다 (.5 말랑, .7 살짝)
        public void Bounce(float dt, float response, float damp, float rest)
        {
            if (Still) return; double w = 6.2832 / response, k = damp * w, q = w * Math.Sqrt(1 - damp * damp), d = X - T, b = (V + k * d) / q, e = Math.Exp(-k * dt), c = Math.Cos(q * dt), n = Math.Sin(q * dt);
            X = T + (float)(e * (d * c + b * n)); V = (float)(e * ((b * q - k * d) * c - (d * q + k * b) * n)); if (Math.Abs(X - T) < rest && Math.Abs(V) < rest * 20) Set(T);
        }
    }

    // 움직이는 동안에만 화면이 새로 그려지는 박자(DwmFlush)에 맞춰 step을 부른다. step이 false를 주면 멈춘다
    class Motion
    {
        readonly Control c; readonly Func<float, bool> step; volatile bool on; readonly Stopwatch clock = new Stopwatch();
        public Motion(Control c, Func<float, bool> step) { this.c = c; this.step = step; }
        public static bool Calm { get { bool v = true; SystemParametersInfo(0x1042, 0, ref v, 0); return !v; } } // Windows "애니메이션 효과" 끔
        public void Go()
        {
            if (on || !c.IsHandleCreated) return; if (Calm || !c.Visible) { step(10); return; } on = true; clock.Restart();
            ThreadPool.QueueUserWorkItem(delegate { while (on) { DwmFlush(); using (var done = new ManualResetEvent(false)) { try { c.BeginInvoke((Action)(() => { try { float dt = Math.Min(.034f, (float)clock.Elapsed.TotalSeconds); clock.Restart(); if (c.IsDisposed || !step(dt)) on = false; } finally { try { done.Set(); } catch (ObjectDisposedException) { } } })); } catch (InvalidOperationException) { on = false; return; } done.WaitOne(200); } } });
        }
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, ref bool v, int f);
    }

    // 누르는 순간 눌리고, 실행은 뗄 때 (벗어나서 떼면 취소). Primary는 창에서 가장 중요한 동작 하나에만
    class PushButton : Button
    {
        public bool Primary, Night; bool over, down; readonly Spring hot = new Spring(), push = new Spring(); readonly Motion move;
        public PushButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
            move = new Motion(this, dt => { hot.Step(dt, .16f, .01f); push.Step(dt, push.T > 0 ? .10f : .24f, .01f); Invalidate(); return !(hot.Still && push.Still); });
        }
        float Sc { get { return DeviceDpi / 96f; } }
        public override Size GetPreferredSize(Size p) { var z = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix); return new Size(Math.Max(MinimumSize.Width, Math.Max((int)(64 * Sc), z.Width + (int)(28 * Sc))), Math.Max(MinimumSize.Height, (int)(32 * Sc))); }
        void Aim() { hot.T = over ? 1 : 0; push.T = down && over ? 1 : 0; move.Go(); }
        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Aim(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Aim(); }
        protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; base.OnMouseDown(e); Aim(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); if (!IsDisposed) Aim(); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bool o = ClientRectangle.Contains(e.Location); if (o != over) { over = o; Aim(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent == null ? Ui.Window : Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; float s = Sc, z = push.X * 1.5f * s; var r = new RectangleF(z + .5f, z * .6f + .5f, Width - 1 - 2 * z, Height - 1 - 1.2f * z);
            bool dark = Night || Ui.Dark, main = Primary && Enabled; Color ink = Night ? Color.White : Ui.Text, face = main ? Ui.Accent : Night ? Color.FromArgb(0x45, 0x45, 0x45) : Ui.Fill, fg = main ? Ui.OnAccent : ink;
            face = main ? Ui.Mix(face, Ui.Window, .10f * hot.X + .10f * push.X) : Ui.Mix(face, ink, .045f * hot.X + .07f * push.X); if (!Enabled) fg = Ui.Mix(ink, face, .6f);
            using (var p = Ui.RoundRect(r, 6 * s)) { using (var b = new SolidBrush(face)) g.FillPath(b, p); if (!main && !Night) using (var pen = new Pen(Ui.Mix(face, ink, dark ? .12f : .14f))) g.DrawPath(pen, p); if (Focused && ShowFocusCues) using (var pen = new Pen(ink, 2 * s)) g.DrawPath(pen, p); }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // 투명도가 있는 그림을 창으로 올린다. 살짝 줄이고 흐리게 할 수 있어서 나타나고 사라지는 움직임에 쓴다
    class Sheet : IDisposable
    {
        IntPtr mem, dib, old, bits; Bitmap face; Size z; int[] from, to;
        public void Push(IntPtr hwnd, Point at, Bitmap src, float scale, PointF pin, float alpha)
        {
            if (face == null || z != src.Size) { Dispose(); z = src.Size; IntPtr dc = GetDC(IntPtr.Zero); var b = new BMI { size = 40, w = z.Width, h = -z.Height, planes = 1, bpp = 32 }; mem = CreateCompatibleDC(dc); dib = CreateDIBSection(dc, ref b, 0, out bits, IntPtr.Zero, 0); old = SelectObject(mem, dib); ReleaseDC(IntPtr.Zero, dc); face = new Bitmap(z.Width, z.Height, z.Width * 4, PixelFormat.Format32bppPArgb, bits); }
            // GDI+로 줄이면 한 장에 20ms가 걸려 끊겨 보인다. 네 점을 섞는 계산을 줄마다 나눠서 한다
            int w = z.Width, h = z.Height; if (from == null || from.Length != w * h) { from = new int[w * h]; to = new int[w * h]; } var l = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb); Marshal.Copy(l.Scan0, from, 0, from.Length); src.UnlockBits(l);
            if (scale > .9995f) Marshal.Copy(from, 0, bits, from.Length);
            else
            {
                int[] p = from, q = to; int inc = (int)(65536 / scale), x0 = (int)((pin.X - (pin.X - .5f) / scale - .5f) * 65536), y0 = (int)((pin.Y - (pin.Y - .5f) / scale - .5f) * 65536);
                System.Threading.Tasks.Parallel.For(0, h, y =>
                {
                    int at0 = y * w; long sy = y0 + (long)y * inc; int iy = (int)(sy >> 16); if (iy < 0 || iy >= h - 1) { Array.Clear(q, at0, w); return; } uint fy = (uint)(sy >> 8 & 255); int r = iy * w, sx = x0;
                    for (int x = 0; x < w; x++, sx += inc)
                    {
                        int ix = sx >> 16; if (ix < 0 || ix >= w - 1) { q[at0 + x] = 0; continue; } int i = r + ix; uint c0 = (uint)p[i], c1 = (uint)p[i + 1], c2 = (uint)p[i + w], c3 = (uint)p[i + w + 1]; if ((c0 | c1 | c2 | c3) == 0) { q[at0 + x] = 0; continue; }
                        uint fx = (uint)(sx >> 8 & 255), d = fx * fy >> 8, c = fy - d, b = fx - d, a = 256 - b - c - d; const uint M = 0xFF00FF;
                        q[at0 + x] = (int)(((c0 & M) * a + (c1 & M) * b + (c2 & M) * c + (c3 & M) * d >> 8 & M) | ((c0 >> 8 & M) * a + (c1 >> 8 & M) * b + (c2 >> 8 & M) * c + (c3 >> 8 & M) * d & 0xFF00FF00));
                    }
                }); Marshal.Copy(to, 0, bits, to.Length);
            }
            var o = Point.Empty; var f = new BLEND { alpha = (byte)Math.Max(0, Math.Min(255, alpha * 255)), fmt = 1 }; UpdateLayeredWindow(hwnd, IntPtr.Zero, ref at, ref z, mem, ref o, 0, ref f, 2);
        }
        public void Dispose() { if (face == null) return; face.Dispose(); face = null; SelectObject(mem, old); DeleteObject(dib); DeleteDC(mem); }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, fmt; } [StructLayout(LayoutKind.Sequential)] struct BMI { public int size, w, h; public short planes, bpp; public int comp, img, xp, yp, used, imp, pal; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point p, ref Size z, IntPtr src, ref Point o, int key, ref BLEND b, int fl); [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h); [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr h, ref BMI b, uint u, out IntPtr bits, IntPtr s, uint o); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
    }

    // 닫힌 창의 마지막 모습. 창은 바로 닫히고(다음 조작을 막지 않게) 이 그림만 잠깐 작아지며 사라진다. 클릭은 뒤로 지나간다
    class Ghost : Form
    {
        [ThreadStatic] static Ghost last; readonly Bitmap src; readonly Point at; readonly PointF pin; readonly float drop; readonly Sheet sheet = new Sheet(); readonly Spring x = new Spring(); readonly Motion move;
        Ghost(Bitmap b, Point at, PointF pin, float drop) { src = b; this.at = at; this.pin = pin; this.drop = drop; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Bounds = new Rectangle(at, b.Size); x.Set(1); move = new Motion(this, dt => { x.Step(dt, .17f, .02f); if (x.Still) { Close(); return false; } Draw(); return true; }); }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x080800A8; return c; } } protected override bool ShowWithoutActivation { get { return true; } }
        void Draw() { sheet.Push(Handle, new Point(at.X, at.Y + (int)Math.Round(drop * (1 - x.X))), src, drop != 0 ? 1 : .96f + .04f * x.X, pin, x.X); }
        protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); if (last == this) last = null; sheet.Dispose(); src.Dispose(); }
        public static bool Kill() { if (last == null) return false; last.Close(); return true; }
        public static void Fade(Bitmap b, Point at, PointF pin, float drop) { Kill(); if (Motion.Calm) { b.Dispose(); return; } var g = last = new Ghost(b, at, pin, drop); var h = g.Handle; g.Draw(); g.Show(); g.x.T = 0; g.move.Go(); }

        // 떠 있는 창: Show 바로 앞에서 부른다. from만큼 떨어진 곳에서 떠오르며 나타나고, 닫으면 그쪽으로 사라진다
        public static void Rise(Form f, float from, bool still = false) // still: 옆 앱으로 갈아탈 때처럼 바로 나타난다
        {
            Kill(); f.FormClosing += delegate { if (!f.Visible || f.Opacity < .2 || f.Width < 1) return; var b = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppPArgb); using (var t = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(t, new Rectangle(Point.Empty, f.Size)); using (var g = Graphics.FromImage(b)) using (var p = Ui.RoundRect(new RectangleF(0, 0, f.Width, f.Height), 8 * f.Width / 360f > 12 ? 12 : 8)) using (var br = new TextureBrush(t)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillPath(br, p); } } Fade(b, f.Location, PointF.Empty, from * .6f); };
            if (still || Motion.Calm) return; f.Opacity = 0; EventHandler go = null; go = delegate { if (!f.Visible) return; f.VisibleChanged -= go; Come(f, from); }; f.VisibleChanged += go;
        }
        internal static void Come(Form f, float from)
        {
            var v = new Spring { T = 1 }; int off = (int)Math.Round(from), y = f.Top + off; f.Top = y;
            new Motion(f, dt => { v.Bounce(dt, .34f, .62f, .004f); int n = (int)Math.Round(from * (1 - v.X)); if (n != off) { if (f.Top == y) f.Top = y = y - off + n; else y = f.Top; off = n; } f.Opacity = v.Still ? 1 : Math.Min(1, v.X * 1.5f); return !v.Still; }).Go(); // 도중에 다른 까닭으로 자리가 바뀌면 그 자리를 따른다
        }
    }

    // 직접 그리는 단추 줄용: 누르는 순간 눌리고 뗄 때 실행, 벗어나면 취소
    class Pressing
    {
        readonly Spring v = new Spring(); readonly Motion move; int which = -1; bool held;
        public Pressing(Control c, Action redraw) { move = new Motion(c, dt => { v.Step(dt, v.T > 0 ? .10f : .24f, .01f); redraw(); return !v.Still; }); }
        public float At(int i) { return i == which ? v.X : 0; } public bool Held { get { return held; } }
        public void Down(int i) { which = i; held = true; v.T = 1; move.Go(); }
        public void Move(int i) { if (!held) return; float t = i == which ? 1 : 0; if (t != v.T) { v.T = t; move.Go(); } }
        public bool Up(int i) { if (!held) return false; held = false; v.T = 0; move.Go(); return i == which; }
        public static RectangleF Shrink(RectangleF r, float x, float s) { r.Inflate(-1.5f * s * x, -1.5f * s * x); return r; }
    }

    // 우클릭 메뉴와 트레이 메뉴
    class SoftMenu : ContextMenuStrip
    {
        public SoftMenu() { Style(this); }
        static void Style(ToolStripDropDownMenu m)
        {
            m.Renderer = new Look(); m.Font = Ui.F(9.75f); m.ShowImageMargin = false; m.ShowCheckMargin = true; m.Padding = new Padding(4, 6, 4, 6);
            m.HandleCreated += delegate { int r = 2, c = ColorTranslator.ToWin32(Ui.Border); Native.DwmSetWindowAttribute(m.Handle, 33, ref r, 4); Native.DwmSetWindowAttribute(m.Handle, 34, ref c, 4); };
            m.ItemAdded += (s, e) => { var i = e.Item as ToolStripMenuItem; if (i != null) i.Padding = new Padding(0, 4, 0, 4); };
            m.Opening += delegate { m.BackColor = Ui.Card; foreach (ToolStripItem x in m.Items) { x.ForeColor = Ui.Text; if (x.Font.Bold) x.Font = Ui.F(9.75f, true); var i = x as ToolStripMenuItem; if (i == null || !i.HasDropDownItems) continue; var d = (ToolStripDropDownMenu)i.DropDown; if (d.Renderer is Look) continue; Style(d); foreach (ToolStripItem k in d.Items) if (k is ToolStripMenuItem) k.Padding = new Padding(0, 4, 0, 4); } };
        }
        class Look : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Ui.Card); }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return; var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = Ui.RoundRect(new RectangleF(3, 1, e.Item.Width - 7, e.Item.Height - 2), 5)) using (var b = new SolidBrush(Ui.Mix(Ui.Card, Ui.Text, e.Item.Pressed ? .12f : .07f))) g.FillPath(b, p);
            }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using (var p = new Pen(Ui.Border)) e.Graphics.DrawLine(p, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2); }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { bool key = e.Item is ToolStripMenuItem && e.Text != e.Item.Text; e.TextColor = !e.Item.Enabled ? Ui.Mix(Ui.Text, Ui.Card, .55f) : key ? Ui.SubText : Ui.Text; base.OnRenderItemText(e); }
            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Ui.SubText; base.OnRenderArrow(e); }
            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { using (var f = new Font(Ui.IconFontName, 9)) TextRenderer.DrawText(e.Graphics, "\uE73E", f, new Rectangle(e.ImageRectangle.X - 4, 0, e.ImageRectangle.Width + 8, e.Item.Height), Ui.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }
        }
    }

    // 떠 있는 창의 유리 배경. 창을 띄우기 직전에 뒤 화면을 한 번 찍고, 닫으면 버린다. 투명 효과를 끈 사람에게는 단색
    class Backdrop : IDisposable
    {
        readonly Glass glass = new Glass(); Rectangle area, made; Bitmap face; Color tint; float s; internal static Bitmap Stand; // 시험할 때 화면 대신 쓸 그림
        public void Take(Rectangle r, float scale) { Dispose(); s = scale; area = r; if (!Ui.Clear) return; try { if (Stand == null) glass.Take(r, s); else { int[] p = new int[r.Width * r.Height]; for (int y = 0; y < r.Height; y++) for (int x = 0; x < r.Width; x++) p[y * r.Width + x] = Stand.GetPixel(x % Stand.Width, y % Stand.Height).ToArgb(); glass.Use(p, r.Width, r.Height, s); } } catch (Exception) { glass.Clear(); } }
        public void Paint(Graphics g, Rectangle bounds, OsdTheme t)
        {
            if (!glass.Has || !area.Contains(bounds)) { g.Clear(t.Background); return; }
            if (face == null || made != bounds || tint != t.Background)
            {
                if (face != null) face.Dispose(); int w = bounds.Width, h = bounds.Height; var px = new int[w * h]; int ox = bounds.X - area.X, oy = bounds.Y - area.Y; bool dark = t.Background.GetBrightness() < .5f;
                glass.Draw(px, w, h, ox, oy, new[] { new GlassPane { R = new RectangleF(ox, oy, w, h), Rad = 8 * s, Band = 12 * s, Bend = 12 * s, Keep = dark ? .34f : .30f, Rim = dark ? .22f : .40f, Tint = t.Background, Read = true, Fixed = true } }, s); for (int i = 0; i < px.Length; i++) if ((px[i] >> 24 & 255) < 250) px[i] = t.Background.ToArgb();
                face = new Bitmap(w, h, PixelFormat.Format32bppRgb); var l = face.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb); Marshal.Copy(px, 0, l.Scan0, px.Length); face.UnlockBits(l); made = bounds; tint = t.Background;
            }
            var m = g.InterpolationMode; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.DrawImage(face, 0, 0, bounds.Width, bounds.Height); g.InterpolationMode = m;
        }
        public void Dispose() { glass.Clear(); if (face != null) { face.Dispose(); face = null; } }
    }
}
