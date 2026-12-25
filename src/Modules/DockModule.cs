// DockBar: Windows 작업 표시줄 대신 쓰는 Mac 스타일 독. 가운데 아래에 앱, 오른쪽 아래에 트레이와 시계.
// 탐색기 안에는 들어가지 않는다. 원래 작업 표시줄은 숨겨만 두고, 독을 끄거나 SGCtoys가 죽으면 되돌린다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SGCtoys
{
    // 원래 작업 표시줄 숨기기와 되돌리기
    static class NativeBar
    {
        [StructLayout(LayoutKind.Sequential)] public struct AB { public int n; public IntPtr h; public uint cb, edge; public int l, t, r, b; public IntPtr lp; } [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint m, ref AB d); [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        const string Key = @"Software\SGCtoys", Name = "DockHidTaskbar";
        public static AB New(IntPtr h) { return new AB { n = Marshal.SizeOf(typeof(AB)), h = h }; }
        public static void Hide(IntPtr bar)
        {
            if (bar == IntPtr.Zero) return; var a = New(bar); int was = (int)SHAppBarMessage(4, ref a); using (var k = Registry.CurrentUser.CreateSubKey(Key)) if (k.GetValue(Name) == null) k.SetValue(Name, was); if ((was & 1) == 0) { a = New(bar); a.lp = (IntPtr)(was | 1); SHAppBarMessage(10, ref a); } ShowWindow(bar, 0); // 자동 숨김으로 바꿔야 자리를 비운다
        }
        public static void Again(IntPtr bar) { if (bar != IntPtr.Zero) ShowWindow(bar, 0); }
        public static void Restore() { try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) { var v = k.GetValue(Name); if (v == null) return; var bar = DockTray.FindReal(IntPtr.Zero); if (bar == IntPtr.Zero) return; var a = New(bar); a.lp = (IntPtr)Convert.ToInt32(v); SHAppBarMessage(10, ref a); ShowWindow(bar, 5); k.DeleteValue(Name, false); } } catch (Exception e) { SgcApp.StartLog("dock restore: " + e.Message); } }
        // 지킴이: SGCtoys가 갑자기 죽고 다시 켜지지 않으면 작업 표시줄을 되돌린다
        public static void Guard(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(); } catch (Exception) { } for (int i = 0; i < 10; i++) { Thread.Sleep(1000); Mutex m; if (Mutex.TryOpenExisting(@"Local\SGCtoys_SingleInstance", out m)) { m.Dispose(); return; } } Restore();
        }
    }

    class DockModule
    {
        public bool Enabled { get; private set; } Thread thread; Control ui; DockBar bar; Process guard;
        public void SetEnabled(bool on)
        {
            if (on == Enabled) return; Enabled = on; if (!on) { var u = ui; if (u != null) { try { u.Invoke((Action)(() => { bar.End(); Application.ExitThread(); })); } catch (Exception e) { SgcApp.StartLog("dock end: " + e.Message); } thread.Join(3000); ui = null; } NativeBar.Restore(); if (guard != null) { try { guard.Kill(); } catch (Exception) { } guard = null; } return; }
            try { guard = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--dock-guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); } catch (Exception e) { SgcApp.StartLog("dock guard: " + e.Message); }
            var ready = new ManualResetEvent(false); thread = new Thread(() => { try { var c = new Control(); var h = c.Handle; bar = new DockBar(); ui = c; ready.Set(); bar.Begin(); Application.Run(); } catch (Exception e) { SgcApp.StartLog("dock: " + e); NativeBar.Restore(); ready.Set(); } }) { IsBackground = true, Name = "SGCtoys dock" }; thread.SetApartmentState(ApartmentState.STA); thread.Start(); ready.WaitOne(5000);
        }
        public void Recheck() { if (!Enabled) try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\SGCtoys")) if (k != null && k.GetValue("DockHidTaskbar") != null) NativeBar.Restore(); } catch (Exception) { } }
        public void Restyle() { var u = ui; if (u != null) try { u.BeginInvoke((Action)(() => bar.Restyle())); } catch (InvalidOperationException) { } } // 시계와 유리 모양이 바뀌었다
        // SongDeck이 독 왼쪽에 앉을 자리 (화면 좌표). 독이 비켜 있으면 비어 있다
        public Rectangle SongArea() { var b = bar; return Enabled && ui != null && b != null ? b.Beside : Rectangle.Empty; }
        // rise면 아래에서 튀어 올라오고 다 올라오면 up을 부른다. 빈 자리를 주면 아래로 내려간다
        public void Song(Rectangle r, bool rise, Action up) { var u = ui; if (u != null) try { u.Invoke((Action)(() => bar.Song(r, rise, up))); } catch (InvalidOperationException) { } }
        // 움직이는 동안 유리판이 대신 그릴 곡 정보 그림 (화면 좌표). null이면 진짜 창이 이어받았다
        public void SongSeen() { var u = ui; if (u != null) try { u.BeginInvoke((Action)(() => bar.SongSeen())); } catch (InvalidOperationException) { } }
        public void SongFaces(List<KeyValuePair<Rectangle, Bitmap>> l) { var u = ui; if (u != null) try { u.BeginInvoke((Action)(() => bar.SongFaces(l))); } catch (InvalidOperationException) { } }
        public static volatile int SongInk; public static volatile bool SongDark; /*독 옆 유리의 바탕이 어두운 쪽인지*/ public static IntPtr SongPane; public static volatile Action SongInked; // 독 옆 유리가 고른 글자색
        // 큰 판이 대신 보이는 동안 작은 판을 비워 둔다
        public void SongVeil(bool on) { var u = ui; if (u != null) try { u.Invoke((Action)(() => bar.SongVeil(on))); } catch (InvalidOperationException) { } }
        public static volatile IntPtr[] SongWindows = new IntPtr[0]; public static IntPtr VolumeWindow; // 볼륨 창은 독 유리에서 튀어나오므로 독 유리에 비치지 않게 뺀다
        public bool Over(IntPtr root) { var b = bar; return Enabled && b != null && b.Owns(root); }
    }

    // 투명한 창 하나: 유리판을 깔고 그 위에 그린다
    abstract class DockPane : Form
    {
        protected readonly float s; protected Glass Back; protected Rectangle Strip; protected bool Dark; protected byte Whole = 255; /*창 전체의 진하기*/ Bitmap face; int[] plate; int[] shown, from; string shownKey; bool swapped; readonly Spring fade = new Spring(); readonly Motion mix; IntPtr mem, dib, old, bits; int fw, fh; bool dirty, sized; protected Color Accent;
        protected DockPane() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; fade.Set(1); mix = new Motion(this, dt => { fade.Step(dt, .45f, .01f); Paint1(); return !fade.Still; }); }
        protected int S(float v) { return (int)Math.Round(v * s); }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08080088; return c; } } protected override bool ShowWithoutActivation { get { return true; } }
        public void Use(Glass g, Rectangle strip, bool dark, bool live = false) { if (live) { if (from != null) { from = null; fade.Set(1); } shown = null; Back = g; Strip = strip; Redraw(); return; } Back = g; Strip = strip; Dark = dark; Accent = OsdTheme.AccentFor(!dark); swapped = true; Redraw(); }
        protected abstract Rectangle Floor(); // 투명해 보여도 눌려야 하는 곳. 화면 맨 아래 줄까지
        static bool Differs(int[] a, int[] b) { long d = 0; int n = 0; for (int i = 0; i < a.Length; i += 37) { if (((a[i] >> 24) & 255) < 200) continue; d += Math.Abs((a[i] >> 8 & 255) - (b[i] >> 8 & 255)); n++; } return n > 0 && d > n; }
        protected void Fit(Rectangle r) { if (Bounds != r) { sized = r.Size != Size || sized; Bounds = r; } }
        public void Redraw() { if (dirty || !IsHandleCreated) return; dirty = true; BeginInvoke((Action)(() => { dirty = false; if (Visible) Paint1(); })); }
        protected abstract void Plates(List<GlassPane> l); protected abstract void Draw(Graphics g);
        bool? pale; protected Color Ink { get { return pale ?? Dark ? Color.White : Color.FromArgb(0x1D, 0x1D, 0x1F); } } // 유리를 맑게 하면 뒤가 어두운지 밝은지 보고 글자색을 고른다
        int inkWas; protected virtual void Inked(int argb) { }
        void Pale(GlassPane p) { if (!GlassLook.Bare || p == null) { pale = null; return; } int x0 = Math.Max(0, (int)(p.R.X - (Left - Strip.X)) + S(12)), x1 = Math.Min(fw, x0 + (int)p.R.Width - S(24)), y0 = Math.Max(0, (int)(p.R.Y - (Top - Strip.Y)) + S(8)), y1 = Math.Min(fh, y0 + (int)p.R.Height - S(16)); long t = 0; int n = 0; for (int y = y0; y < y1; y += 4) for (int x = x0; x < x1; x += 7) { int c = plate[y * fw + x]; t += (c >> 16 & 255) * 3 + (c >> 8 & 255) * 6 + (c & 255); n += 10; } if (n == 0) return; float l = t / (float)n; bool was = pale ?? Dark; pale = l < 118 || (l < 142 && was); }
        // 위아래 간격은 DockBar 설정에서 고른다: DockPad는 아이콘과 판 사이, DockEdge는 독 아래 빈칸, DockTop은 독과 다른 창 사이 빈칸
        protected int PlateH { get { return S(48 + 2 * Settings.Current.DockPad); } } protected int Edge { get { return S(Settings.Current.DockEdge); } } protected int Above { get { return S(Settings.Current.DockTop); } }
        protected void Stale() { shown = null; } protected GlassPane Plate(RectangleF r) { return Plate(r, Dark); } protected GlassPane Plate(RectangleF r, bool Dark) { bool clear = Ui.Clear; return new GlassPane { R = new RectangleF(r.X + Left - Strip.X, r.Y + Top - Strip.Y, r.Width, r.Height), Rad = (12 + Math.Min(12, Settings.Current.DockPad)) * s, Band = 12 * s, Bend = 16 * s, Keep = clear ? (Dark ? .40f : .44f) : 0, Rim = clear ? (Dark ? .34f : .60f) : .12f, Shade = Dark ? .28f : .16f, Tint = Dark ? Color.FromArgb(26, 26, 30) : Color.FromArgb(246, 246, 250), Read = true, Free = true }; }
        internal static int Frames; internal static double Total, Worst;
        internal void Paint1()
        {
            var sw = Stopwatch.StartNew();             if (Back == null || !Back.Has) return; if (face == null || fw != Width || fh != Height) Make(); var l = new List<GlassPane>(); Plates(l);  string key = l.Count == 0 ? "" : l[0].R + "" + Dark + Left + Ui.Clear + GlassLook.Key; if (!swapped && from == null && shown != null && shown.Length == plate.Length && key == shownKey) Array.Copy(shown, plate, plate.Length); else { Array.Clear(plate, 0, plate.Length); if (l.Count > 0) Back.Draw(plate, fw, fh, Left - Strip.X, Top - Strip.Y, l, s); }
            if (swapped) { swapped = false; if (shown != null && shown.Length == plate.Length && key == shownKey && Visible && !Motion.Calm && Differs(plate, shown)) { from = (int[])shown.Clone(); fade.Set(0); fade.T = 1; mix.Go(); } }
            if (from != null) { if (fade.Still || key != shownKey || from.Length != plate.Length) from = null; else { uint f = (uint)(fade.X * 256), q = 256 - f; for (int i = 0; i < plate.Length; i++) { uint a = (uint)plate[i], b0 = (uint)from[i]; if (a == b0) continue; plate[i] = (int)((((a >> 8 & 0xFF00FF) * f + (b0 >> 8 & 0xFF00FF) * q) & 0xFF00FF00) | (((a & 0xFF00FF) * f + (b0 & 0xFF00FF) * q) >> 8 & 0xFF00FF)); } } }
            if (shown == null || shown.Length != plate.Length) shown = new int[plate.Length]; Array.Copy(plate, shown, plate.Length); shownKey = key; Pale(l.Count > 0 ? l[0] : null); int ink1 = Ink.ToArgb(); if (ink1 != inkWas) { inkWas = ink1; Inked(ink1); }
            var fl = Rectangle.Intersect(Floor(), new Rectangle(0, 0, fw, fh)); for (int y = fl.Top; y < fl.Bottom; y++) for (int i = y * fw + fl.Left, e = i + fl.Width; i < e; i++) if (plate[i] == 0) plate[i] = 0x01000000;
            Marshal.Copy(plate, 0, bits, plate.Length);
            using (var g = Graphics.FromImage(face)) { g.TextRenderingHint = TextRenderingHint.AntiAlias; g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; Draw(g); } var p = Location; var z = new Size(fw, fh); var o = Point.Empty; var b = new BLEND { alpha = Whole, fmt = 1 }; UpdateLayeredWindow(Handle, IntPtr.Zero, ref p, ref z, mem, ref o, 0, ref b, 2); double ms = sw.Elapsed.TotalMilliseconds; Frames++; Total += ms; if (Frames > 6 && ms > Worst) Worst = ms;
        }
        void Make() { Free(); fw = Width; fh = Height; IntPtr dc = GetDC(IntPtr.Zero); var b = new BMI { size = 40, w = fw, h = -fh, planes = 1, bpp = 32 }; mem = CreateCompatibleDC(dc); dib = CreateDIBSection(dc, ref b, 0, out bits, IntPtr.Zero, 0); old = SelectObject(mem, dib); ReleaseDC(IntPtr.Zero, dc); face = new Bitmap(fw, fh, fw * 4, PixelFormat.Format32bppPArgb, bits); plate = new int[fw * fh]; }
        void Free() { if (face == null) return; face.Dispose(); face = null; SelectObject(mem, old); DeleteObject(dib); DeleteDC(mem); }
        protected override void OnHandleDestroyed(EventArgs e) { Free(); base.OnHandleDestroyed(e); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } base.WndProc(ref m); } // 눌러도 앞 창을 빼앗지 않는다
        // 아이콘 위에 뜨는 이름표
        protected void Bubble(Graphics g, string t, float cx, float bottom)
        {
            if (string.IsNullOrEmpty(t)) return; if (t.Length > 60) t = t.Substring(0, 60) + "…"; var f = Ui.F(9.75f); var z = g.MeasureString(t, f, 2000, StringFormat.GenericTypographic); float w = z.Width + 24 * s, h = z.Height + 10 * s, x = Math.Max(2 * s, Math.Min(Width - w - 2 * s, cx - w / 2)), y = bottom - h; using (var p = Ui.RoundRect(new RectangleF(x, y, w, h), 8 * s)) using (var b = new SolidBrush(Color.FromArgb(244, Dark ? Color.FromArgb(44, 44, 48) : Color.FromArgb(252, 252, 253)))) using (var e = new Pen(Color.FromArgb(Dark ? 60 : 34, Dark ? Color.White : Color.Black), 1)) { g.FillPath(b, p); g.DrawPath(e, p); } using (var b = new SolidBrush(Dark ? Color.White : Color.FromArgb(0x1D, 0x1D, 0x1F))) g.DrawString(t, f, b, x + 12 * s, y + 5 * s, StringFormat.GenericTypographic);
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, fmt; } [StructLayout(LayoutKind.Sequential)] struct BMI { public int size, w, h; public short planes, bpp; public int comp, img, xp, yp, used, imp, pal; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point p, ref Size z, IntPtr src, ref Point o, int key, ref BLEND b, int fl); [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h); [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr h, ref BMI b, uint u, out IntPtr bits, IntPtr s, uint o); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
    }

    // 곡 정보 밑에 까는 유리판. 띠용 하고 올라왔다가 슉 내려간다. 움직이는 동안에는 곡 정보도 여기서 같이 그려 한 덩어리로 보인다
    class DockSong : DockPane
    {
        readonly Spring y = new Spring(); readonly Motion move; Rectangle at; public Rectangle At1 { get { return at; } } Action up; public Action Rested; List<KeyValuePair<Rectangle, Bitmap>> faces;
        public DockSong() { Text = "DockSong"; y.Set(1); move = new Motion(this, Tick); }
        float Down { get { return PlateH + Edge + S(8); } } // 화면 아래로 다 숨는 거리
        protected override void Inked(int argb) { DockModule.SongInk = argb; var a = DockModule.SongInked; if (a != null) a(); }
        public bool Moving { get { return Visible && !y.Still; } }
        public void At(Rectangle r) { at = r; Fit(new Rectangle(r.X - S(8), r.Y - S(18), r.Width + S(20), r.Height + S(26))); }
        public void Rise(bool jump, Action up) { this.up = up; if (jump) y.Set(0); else { if (!Visible) y.Set(1); y.T = 0; } if (!Visible) { Paint1(); Show(); } Paint1(); if (jump) End1(); else move.Go(); }
        public void Sink() { if (!Visible) return; up = null; if (y.T == 0) y.V = Math.Min(y.V, -Hop1); y.T = 2; Paint1(); move.Go(); } const float Hop1 = 2.9f, Fall = 32; // 살짝 튕겨 올랐다가 점점 빨라지며 떨어진다. 던진 공처럼 처음 속도와 중력으로만 움직인다
        public void Gone() { up = null; y.Set(1); Faces(null); if (Visible) Hide(); }
        public void Faces(List<KeyValuePair<Rectangle, Bitmap>> l) { if (faces != null) foreach (var f in faces) f.Value.Dispose(); faces = l; if (Visible && !Moving) Paint1(); }
        void End1() { var u = up; up = null; if (u != null) u(); if (Rested != null) Rested(); }
        bool Tick(float dt)
        {
            if (y.T > 0) { y.X += y.V * dt + Fall / 2 * dt * dt; y.V += Fall * dt; if (y.X >= 1) { Gone(); if (Rested != null) Rested(); return false; } } else y.Bounce(dt, .44f, .50f, .004f);
            Paint1(); if (!y.Still) return true; End1(); return false;
        }
        // 빠르게 움직이는 만큼 세로로 늘고, 되돌아올 때 납작해진다. 바닥 쪽을 기준으로 늘어난다
        RectangleF Now1() { float q = y.Still ? 0 : Math.Max(-.08f, Math.Min(.10f, -y.V * .012f)); if (y.T > 0) q = Math.Max(-.05f, Math.Min(.10f, y.V * .014f)); float w = at.Width * (1 - .4f * q), h = at.Height * (1 + q); return new RectangleF(at.X - Left + (at.Width - w) / 2, at.Bottom - Top - h + y.X * Down, w, h); }
        public void Veil(bool on) { Whole = (byte)(on ? 0 : 255); if (Visible) Paint1(); }
        protected override void Plates(List<GlassPane> l) { DockModule.SongDark = Dark; l.Add(Plate(Now1())); }
        protected override Rectangle Floor() { return Rectangle.Empty; }
        protected override void Draw(Graphics g)
        {
            if (faces == null) return; var p = Now1(); float kx = p.Width / at.Width, ky = p.Height / at.Height; g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            foreach (var f in faces) g.DrawImage(f.Value, new RectangleF(p.X + (f.Key.X - at.X) * kx, p.Y + (f.Key.Y - at.Y) * ky, f.Key.Width * kx, f.Key.Height * ky), new RectangleF(0, 0, f.Value.Width, f.Value.Height), GraphicsUnit.Pixel);
        }
        protected override void OnHandleDestroyed(EventArgs e) { Faces(null); base.OnHandleDestroyed(e); }
    }

    class DockBar : DockPane
    {
        [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s); [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a); [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int c); [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        const float Grow = 1.45f; readonly List<DockApp> apps = new List<DockApp>(); readonly DockTray tray = new DockTray(); DockStatus status; readonly Glass glass = new Glass(); LiveGlass live; readonly Spring amp = new Spring(); readonly Motion move; readonly System.Windows.Forms.Timer slow = new System.Windows.Forms.Timer { Interval = 3000 }, soon = new System.Windows.Forms.Timer { Interval = 60 }, fresh = new System.Windows.Forms.Timer { Interval = 5000 }; readonly uint shell, created; Wev.Proc ev; IntPtr showHook, moveHook; bool ended, full; IntPtr front; float mx; int over = -1, down = -1; float[] X = new float[0], W = new float[0], Z = new float[0]; readonly Dictionary<DockApp, Bitmap> small = new Dictionary<DockApp, Bitmap>(); int smallPx; DockPeek peek; bool menu; DockApp held, pressed; float grab, lastX, speed; int lastAt; bool landed; readonly Spring press = new Spring(); Rectangle screen; float k = 1; readonly List<IntPtr> order = new List<IntPtr>(); const int PX = 96;
        float Px { get { return 48 * s * k; } } float Step1 { get { return 58 * s * k; } } int Room { get { return S(64); } } float Foot { get { return Room + (PlateH + Px) / 2; } } // 아이콘이 서는 자리: 판의 위아래 한가운데
        public DockBar() { Text = "DockBar"; AllowDrop = true; shell = RegisterWindowMessage("SHELLHOOK"); created = RegisterWindowMessage("TaskbarCreated"); move = new Motion(this, Tick); slow.Tick += delegate { if (++beats % 5 == 1) ThreadPool.QueueUserWorkItem(delegate { Trash1(); }); Native1(); Full1(); Room1(); tray.Sweep(); Apps1(); if (!watch.Enabled && !tray.First) { lost = true; WatchTray(); } }; soon.Tick += delegate { soon.Stop(); Full1(); Apps1(); }; fresh.Tick += delegate { Snap(); }; hover.Tick += delegate { Hover1(); }; settle.Tick += delegate { settle.Stop(); if (!ended) { Reserve(); Room1(); Snap(); } }; watch.Tick += delegate { Watch1(); }; ev = Event; }

        // 알림은 탐색기가 꺼질 때 잘못 오기도 해서, 앞 창이 정말 화면을 다 덮는지 직접 본다
        void Full1()
        {
            if (ended) return; var f = Native.GetForegroundWindow(); bool on = Covers(f); if (on) filler = f; else if (full && Covers(filler) && f != filler) { Wev.R r; on = f == IntPtr.Zero || (Wev.GetWindowRect(f, out r) && !new Rectangle(r.L, r.T, r.W, r.H).IntersectsWith(screen)); } // 다른 모니터에서 일하는 동안에는 전체 화면 영상을 가리지 않는다
            if (on == full) return; full = on; if (on) { if (live != null) live.Pause(); if (peek != null) peek.Close(); Hide(); status.Hide(); if (song != null) song.Gone(); } else { Show(); status.Show(); TopMost = false; TopMost = true; Snap(); tray.Front(); }
        }
        // 자리가 실제로 비었는지 보고, 아니면 다시 잡는다. 그래도 안 되면 작업 영역을 직접 줄인다
        int tries; void Room1()
        {
            if (ended || full) return; var w = new RECT4(); SystemParametersInfo(0x30, 0, ref w, 0); int want = screen.Bottom - PlateH - Edge - Above; if (w.b <= want + 1) { tries = 0; return; } tries++; if (tries <= 2) { tray.Straight(() => { var a = NativeBar.New(Handle); NativeBar.SHAppBarMessage(1, ref a); }); Reserve(); } else if (tries < 8) { w.b = want; SystemParametersInfo(0x2F, 0, ref w, 2); }
            var now = new RECT4(); SystemParametersInfo(0x30, 0, ref now, 0); if (tries < 8) SgcApp.StartLog("dock room try " + tries + ": work bottom " + now.b + ", want " + want);
        }
        [StructLayout(LayoutKind.Sequential)] struct RECT4 { public int l, t, r, b; } [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, ref RECT4 r, int f); [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        IntPtr filler; bool Covers(IntPtr f)
        {
            if (f == IntPtr.Zero || Owns(f) || (IsZoomed(f) && ((long)Wev.GetWindowLongPtr(f, -16) & 0xC00000) == 0xC00000) || !Wev.IsWindowVisible(f) || Wev.IsIconic(f) || Wev.Cloaked(f)) return false; string c = Win.ClassName(f); Wev.R r; if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || !Wev.GetWindowRect(f, out r)) return false; return r.L <= screen.Left && r.T <= screen.Top && r.Rt >= screen.Right && r.B >= screen.Bottom && !Shell1(f);
        }
        static bool Shell1(IntPtr f) { string p = Win.ProcessName(f).ToLowerInvariant(); return p == "searchhost.exe" || p == "startmenuexperiencehost.exe" || p == "shellexperiencehost.exe" || p == "shellhost.exe"; } // 시작 메뉴, 알림 센터의 투명한 창
        // 탐색기가 다시 켜지면 새 작업 표시줄도 숨기고 자리를 다시 잡는다
        // 숨긴 작업 표시줄이 다시 맨 앞으로 오면 앱들의 아이콘이 그쪽으로 간다. 밀려난 적이 있으면 자리를 되찾고 한 번 더 부른다
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 100 }; bool lost; int calm, watched;
        void Watch1() { if (ended) { watch.Stop(); return; } watched++; if (!tray.First) { tray.Front(); lost = true; calm = 0; return; } calm++; if (lost && calm >= 10) { lost = false; tray.Call(); SgcApp.StartLog("dock tray: asked again, had " + tray.Icons.Count); } if (!lost && watched > 60) watch.Stop(); }
        void WatchTray() { watched = calm = 0; watch.Start(); }
        IntPtr hid; void Native1() { if (ended) return; tray.Refind(); var r = tray.Real; if (r == IntPtr.Zero) return; if (r == hid) { if (Wev.IsWindowVisible(r)) NativeBar.Again(r); return; } bool first = hid == IntPtr.Zero; hid = r; tray.Straight(() => NativeBar.Hide(r)); Reserve(); if (showHook != IntPtr.Zero) Wev.UnhookWinEvent(showHook); uint pid; Wev.GetWindowThreadProcessId(r, out pid); showHook = Wev.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, ev, pid, 0, 0); if (first) return; tray.Call(); WatchTray(); TopMost = false; TopMost = true; SgcApp.StartLog("dock: explorer came back"); }
        public void Begin()
        {
            var h = Handle; screen = Screen.PrimaryScreen.Bounds; status = new DockStatus(tray, this); var sh = status.Handle; tray.Start(); Native1(); Room1(); tray.Call(); Load1(); RegisterShellHookWindow(h); moveHook = Wev.SetWinEventHook(0x000A, 0x000B, IntPtr.Zero, ev, 0, 0, 0);
            Apps1(); foreach (var a in apps) a.Size.Set(1); Layout1(); Snap(); Place(); status.Place(); Show(); status.Show(); Paint1(); status.Paint1(); slow.Start(); fresh.Start(); WatchTray(); SystemEvents.DisplaySettingsChanged += Moved; SgcApp.StartLog("dock on, " + apps.Count + " apps, " + tray.Icons.Count + " tray icons");
        }
        public void End()
        {
            if (ended) return; ended = true; SgcApp.StartLog("dock off, " + Frames + " frames, " + (Total / Math.Max(1, Frames)).ToString("0.0") + "ms, worst " + Worst.ToString("0.0") + "ms"); SystemEvents.DisplaySettingsChanged -= Moved; slow.Stop(); hover.Stop(); fresh.Stop(); soon.Stop(); settle.Stop(); Wev.UnhookWinEvent(showHook); Wev.UnhookWinEvent(moveHook); if (live != null) live.End(); if (peek != null) peek.Close(); tray.Straight(() => { var a = NativeBar.New(Handle); NativeBar.SHAppBarMessage(1, ref a); }); tray.Dispose(); NativeBar.Restore(); if (song != null) song.Close(); status.Close(); Close();
        }
        DockSong song; int rest; public Rectangle Beside { get { if (full || ended || rest == 0) return Rectangle.Empty; int l = screen.Left + S(8), r = rest - S(48); return r - l < S(120) ? Rectangle.Empty : new Rectangle(l, screen.Bottom - Edge - PlateH, r - l, PlateH); } }
        public void Song(Rectangle r, bool rise, Action up)
        {
            if (ended) return; if (full) { if (song != null) song.Gone(); return; } if (r.IsEmpty) { if (song != null) song.Sink(); return; }
            if (song == null) { song = new DockSong { Rested = () => { if (owed) BeginInvoke((Action)Snap); } }; DockModule.SongPane = song.Handle; } bool same = song.Visible && song.At1 == r; if (same && !rise) return;
            if (!same) song.At(r); if (Back != null && !song.Visible) song.Use(Back, Strip, Dark); if (rise || !song.Visible) song.Rise(!rise, up); else song.Redraw(); if (live != null) Follow1();
        }
        public void SongVeil(bool on) { if (!ended && song != null) song.Veil(on); }
        public void SongSeen() { if (!ended && live != null && Ui.Clear) Follow1(); } // 곡 창이 새로 생겼으니 유리에 비치지 않게 바로 뺀다
        public void SongFaces(List<KeyValuePair<Rectangle, Bitmap>> l) { if (!ended && song != null) song.Faces(l); else if (l != null) foreach (var f in l) f.Value.Dispose(); }
        public void Restyle() { if (ended || status == null) return; status.Restyle(); Layout1(); Place(); Redraw(); status.Redraw(); if (song != null) song.Redraw(); if (live != null) Follow1(); int room = PlateH + Edge + Above; if (room == kept) return; kept = room; tries = 0; settle.Stop(); settle.Start(); }
        int kept; readonly System.Windows.Forms.Timer settle = new System.Windows.Forms.Timer { Interval = 350 }; // 막대를 끄는 동안 다른 창 크기가 계속 바뀌지 않게, 멈춘 뒤에 자리를 다시 잡는다
        public bool Owns(IntPtr h) { return h == Handle || (song != null && h == song.Handle) || Array.IndexOf(DockModule.SongWindows, h) >= 0 || (status != null && h == status.Handle); }
        void Moved(object o, EventArgs e) { try { BeginInvoke((Action)(() => { screen = Screen.PrimaryScreen.Bounds; Reserve(); Layout1(); Snap(); Place(); status.Place(); Redraw(); status.Redraw(); })); } catch (InvalidOperationException) { } }
        void Reserve() { kept = PlateH + Edge + Above; tray.Straight(Reserve1); } void Reserve1() { var a = NativeBar.New(Handle); a.cb = 0x8123; NativeBar.SHAppBarMessage(0, ref a); a.edge = 3; a.l = screen.Left; a.r = screen.Right; a.b = screen.Bottom; a.t = a.b - PlateH - Edge - Above; NativeBar.SHAppBarMessage(2, ref a); a.t = a.b - PlateH - Edge - Above; NativeBar.SHAppBarMessage(3, ref a); var w = new RECT4(); SystemParametersInfo(0x30, 0, ref w, 0); SgcApp.StartLog("dock room: asked " + a.t + "-" + a.b + ", work bottom " + w.b); }

        Rectangle StripNow { get { return new Rectangle(screen.Left, screen.Bottom - PlateH - Edge - S(18), screen.Width, PlateH + Edge + S(18)); } }
        // 독 뒤를 계속 따라가게 한다. 볼 곳은 유리판이 있는 자리뿐
        void Follow1()
        {
            if (live == null) live = new LiveGlass(this, s, (g, r) => { if (full || ended) return; Use(g, r, Dark, true); status.Use(g, r, Dark, true); if (song != null) song.Use(g, r, Dark, true); }); if (live.Broken) return; var hs = new List<IntPtr> { Handle, status.Handle }; if (song != null) hs.Add(song.Handle); hs.AddRange(DockModule.SongWindows); if (DockModule.VolumeWindow != IntPtr.Zero) hs.Add(DockModule.VolumeWindow); int y = screen.Bottom - Edge - PlateH, m = S(12);
            var look = new List<Rectangle> { new Rectangle(status.PlateLeft - m, y - m, screen.Right - status.PlateLeft + m, PlateH + m * 2) }; if (X.Length > 0) look.Add(Rectangle.FromLTRB((int)X[0] - S(4) - m, y - m, (int)(X[X.Length - 1] + W[W.Length - 1]) + S(4) + m, screen.Bottom)); if (song != null && song.Visible) look.Add(new Rectangle(song.At1.X - m, y - m, song.At1.Width + m * 2, PlateH + m * 2)); live.Set(StripNow, look.ToArray(), hs.ToArray());
        }

        // 뒤를 따라갈 수 없는 PC에서 쓰는 방법: 독 뒤의 화면을 가끔 다시 찍는다. 찍는 동안만 독을 캡처에서 뺀다 (평소에는 화면 캡처에 독도 나온다)
        // 찍는 동안 0.1초쯤 멈추므로 움직일 때는 미뤘다가 멈춘 뒤에 찍는다. 녹화 중에는 독이 영상에서 깜빡이지 않게 쉬어 간다
        bool owed; bool Busy() { if (amp.T > 0 || !amp.Still || held != null || !press.Still || (song != null && song.Moving)) return true; foreach (var a in apps) if (a.HopLeft > 0 || !a.Size.Still || !a.Slide.Still) return true; var r = SgcApp.Instance == null ? null : SgcApp.Instance.Record; return r != null && r.Recording; }
        void Snap()
        {
            if (full || ended) return; bool fine = live != null && live.Works && !live.Broken && Back != null; if (fine) { if (Ui.Clear) Follow1(); else { live.Pause(); fine = false; } } if (!fine && glass.Has && Busy()) { owed = true; return; } owed = false; var strip = StripNow; if (!fine) { var hs = new List<IntPtr> { Handle, status.Handle }; if (song != null) hs.Add(song.Handle); hs.AddRange(DockModule.SongWindows); if (DockModule.VolumeWindow != IntPtr.Zero) hs.Add(DockModule.VolumeWindow); try { if (Visible) { foreach (var h in hs) SetWindowDisplayAffinity(h, 0x11); Wev.DwmFlush(); } glass.Take(strip, s); } catch (Exception) { } finally { foreach (var h in hs) SetWindowDisplayAffinity(h, 0); } if (Ui.Clear) Follow1(); }
            bool dark = true; try { using (var q = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) if (q != null) dark = Convert.ToInt32(q.GetValue("SystemUsesLightTheme", 0)) == 0; } catch (Exception) { } var home = StartApp; if (dark != Dark && home != null) { Bitmap b; if (small.TryGetValue(home, out b)) { b.Dispose(); small.Remove(home); } home.Icon.Dispose(); home.Icon = Pad(dark); } if (fine) { if (dark == Dark) return; Use(Back, Strip, dark); status.Use(Back, Strip, dark); if (song != null) song.Use(Back, Strip, dark); return; } Use(glass, strip, dark); status.Use(glass, strip, dark); if (song != null) song.Use(glass, strip, dark);
        }
        void Event(IntPtr hook, uint e, IntPtr w, int obj, int child, uint thread, uint time) { if (ended || obj != 0) return; if (e == 0x8002) { if (w == tray.Real) NativeBar.Again(w); } else { if (live != null) live.Hurry(e == 0x000A); if (e == 0x000A) return; fresh.Stop(); fresh.Start(); BeginInvoke((Action)Snap); } }

        void Load1()
        {
            apps.Add(new DockApp { Special = 1, Key = "start", Name = "시작", Icon = Pad(Dark) }); var pins = Settings.Current.DockPins; if (pins == null) pins = DockApps.WindowsPins(); foreach (var p in pins) if (p.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || File.Exists(p)) apps.Add(DockApps.FromPin(p, PX)); apps.Add(new DockApp { Special = 2, Key = "trash", Name = "휴지통", Icon = DockApps.Picture("shell:RecycleBinFolder", PX) }); int at = Settings.Current.DockStart; tail = at < 0; var st = apps[0]; apps.RemoveAt(0); int most = 0; while (most < apps.Count && apps[most].Pinned) most++; apps.Insert(tail ? most : Math.Min(at, most), st); foreach (var a in apps) a.Size.T = 1;
        }
        int beats; bool tail; int End1 { get { return apps.Count - (tail ? 2 : 1); } } // 시작 단추가 휴지통 바로 앞에 있는지, 고정하지 않은 앱이 들어갈 자리
        DockApp StartApp { get { foreach (var a in apps) if (a.Special == 1) return a; return null; } }
        static Bitmap Pad(bool dark) // 시작: 앱 모음 모양. 색은 앱 아이콘에 양보한다
        {
            var b = new Bitmap(PX, PX, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = Ui.RoundRect(new RectangleF(6, 6, 84, 84), 20)) using (var f = new LinearGradientBrush(new Rectangle(0, 0, PX, PX), dark ? Color.FromArgb(78, 80, 88) : Color.FromArgb(252, 252, 253), dark ? Color.FromArgb(52, 53, 60) : Color.FromArgb(226, 228, 233), 90f)) g.FillPath(f, p); using (var f = new SolidBrush(dark ? Color.FromArgb(226, 228, 234) : Color.FromArgb(70, 72, 80))) for (int i = 0; i < 9; i++) g.FillEllipse(f, 24 + i % 3 * 18, 24 + i / 3 * 18, 12, 12); } return b;
        }

        // 열린 창을 다시 세고, 바뀐 것만 움직이게 한다
        void Apps1()
        {
            if (ended) return; var wins = DockApps.Open(); order.RemoveAll(w => !wins.Contains(w)); foreach (var w in wins) if (!order.Contains(w)) order.Add(w); string was = State(); foreach (var a in apps) a.Windows.Clear(); int trash = apps.Count - 1;
            foreach (var w in order) { DockApp a; try { a = DockApps.Match(apps, w, PX); } catch (Exception e) { SgcApp.StartLog("dock app: " + e.Message); continue; } if (!apps.Contains(a)) { apps.Insert(End1, a); a.Size.T = 1; } a.Windows.Add(w); if (a.LaunchedAt != 0) { a.LaunchedAt = 0; a.HopLeft = Math.Min(a.HopLeft, 1); } }
            foreach (var a in apps) if (!a.Pinned && a.Special == 0) { bool gone = a.Windows.Count == 0; a.Gone = gone; a.Size.T = gone ? 0 : 1; } var f = Native.GetForegroundWindow(); if (!Owns(f)) front = f; foreach (var a in apps) if (a.Windows.Contains(front)) a.Alert = false; if (State() != was) move.Go(); Redraw(); if (testOut != null) Report();
        }
        string State() { var b = new System.Text.StringBuilder(); foreach (var a in apps) b.Append(a.Key).Append(a.Windows.Count).Append(a.Size.T).Append('|'); return b.ToString(); }

        bool Tick(float dt)
        {
            if (ended) return false; amp.Step(dt, amp.T > 0 ? .20f : .28f, .003f); bool on = !amp.Still; for (int i = apps.Count - 1; i >= 0; i--) { var a = apps[i]; if (!a.Size.Still) { if (a.Gone) a.Size.Step(dt, .26f, .004f); else a.Size.Bounce(dt, .40f, .55f, .004f); on = true; } if (a.Gone && a.Size.Still && a.Size.X == 0) { Bitmap b; if (small.TryGetValue(a, out b)) { b.Dispose(); small.Remove(a); } if (a.Icon != null) a.Icon.Dispose(); apps.RemoveAt(i); on = true; continue; } if (a.HopLeft > 0) { a.Hop += dt / .62f; on = true; if (a.Hop >= 1) { a.Hop -= 1; a.HopLeft--; if (a.HopLeft == 0) { a.Hop = 0; a.LaunchedAt = 0; if (down < 0) { pressed = a; landed = true; press.Set(1); press.T = 0; } } } } }
            foreach (var a in apps) if (a != held && !a.Slide.Still) { a.Slide.Step(dt, .30f, .3f); on = true; } if (!press.Still) { if (press.T > 0) press.Step(dt, .10f, .01f); else press.Bounce(dt, .34f, .42f, .01f); on = true; }
            Layout1(); if (held != null) Drag1(); Place(); Paint1(); if (!on && owed) { fresh.Stop(); BeginInvoke((Action)(() => { Snap(); fresh.Start(); })); } return on;
        }

        // 마우스 가까운 아이콘일수록 크게. 가리키는 곳은 제자리에 있고 양옆이 밀려난다
        void Layout1()
        {
            int n = apps.Count; X = new float[n]; W = new float[n]; Z = new float[n]; var r = new float[n]; float sum = 0, sep = 16 * s; int right = status == null ? screen.Right : status.PlateLeft; float room = right - screen.Left - 40 * s; k = 1; for (int t = 0; t < 2; t++) { sum = 0; for (int i = 0; i < n; i++) { r[i] = sum + Sep(i, sep); sum = r[i] + Step1 * apps[i].Size.X; } if (sum <= room) break; k = Math.Max(.55f, room / sum); }
            float x0 = screen.Left + (screen.Width - sum) / 2; x0 = Math.Max(screen.Left + 18 * s, Math.Min(x0, right - 22 * s - sum)); rest = (int)(x0 - 4 * s); float reach = 2.7f * Step1, anchor = 0, ex = 0; for (int i = 0; i < n; i++) { float w = Step1 * apps[i].Size.X, c = x0 + r[i] + w / 2, d = Math.Min(1, Math.Abs(mx - c) / reach), cs = (float)Math.Cos(d * Math.PI / 2); Z[i] = 1 + (Grow - 1) * amp.X * cs * cs; /* 훑을 때는 출렁이지 않고 마우스를 그대로 따라간다 */ W[i] = w + Px * (Z[i] - 1) * apps[i].Size.X; anchor += (W[i] - w) * (w < 1 ? 0 : Math.Max(0, Math.Min(1, (mx - (c - w / 2)) / w))); }
            for (int i = 0; i < n; i++) { X[i] = x0 + r[i] + ex - anchor; ex += W[i] - Step1 * apps[i].Size.X; }
        }
        float Sep(int i, float sep) { int pins = 0; for (int j = 0; j < apps.Count; j++) if (apps[j].Pinned || (apps[j].Special == 1 && !tail)) pins = j + 1; return i > 0 && (i == End1 || i == pins) ? sep : 0; } // 묶음이 바뀌는 자리에만 빈칸과 구분선
        void Place() { if (X.Length == 0) return; int m = S(110); float a = X[0], b = X[X.Length - 1] + W[W.Length - 1]; int l = Math.Max(screen.Left, (int)(a - m)), w = Math.Min(screen.Right - l, (int)(b + m) - l); if (Left > l || Right < l + w || Width > w + S(420) || Height != PlateH + Edge + Room) { l = Math.Max(screen.Left, l - S(110)); w = Math.Min(screen.Right - l, w + S(220)); Fit(new Rectangle(l, screen.Bottom - PlateH - Edge - Room, w, PlateH + Edge + Room)); } } // 늘어날 여유를 두어 움직이는 동안 창 크기는 그대로
        protected override void Plates(List<GlassPane> l) { if (X.Length > 0) l.Add(Plate(new RectangleF(X[0] - 4 * s - Left, Room, X[X.Length - 1] + W[W.Length - 1] + 4 * s - X[0] + 4 * s, PlateH))); }
        protected override Rectangle Floor() { if (X.Length == 0) return Rectangle.Empty; int up = amp.X > .01f ? (int)(Foot - Px * (1 + (Grow - 1) * amp.X)) : Room, l = (int)(X[0] - 4 * s - Left); return Rectangle.FromLTRB(l, up, (int)(X[X.Length - 1] + W[W.Length - 1] + 4 * s - Left), Height); }

        protected override void Draw(Graphics g)
        {
            int px = (int)Math.Round(Px); if (px != smallPx) { foreach (var b in small.Values) b.Dispose(); small.Clear(); smallPx = px; } float bottom = Foot; g.InterpolationMode = InterpolationMode.Bilinear;
            int hi = held == null ? -1 : apps.IndexOf(held), n = Math.Min(apps.Count, X.Length); for (int o = 0; o <= n; o++)
            {
                int i = o < n ? o : hi; if (i < 0 || (o < n && i == hi)) continue; var a = apps[i]; if (Sep(i, 16 * s) > 0) using (var p = new Pen(Color.FromArgb(50, Ink), Math.Max(1, s))) { float lx = (float)Math.Round(X[i] - Left - 8 * s) + .5f; g.DrawLine(p, lx, Room + 12 * s, lx, Room + PlateH - 12 * s); }
                float full1 = Px * Z[i], pr = a == pressed ? press.X : 0, z = full1 * (.6f + .4f * a.Size.X), cx = X[i] - Left + W[i] / 2 + a.Slide.X;
                float air = a.HopLeft > 0 ? 4 * a.Hop * (1 - a.Hop) : 0, land = a.HopLeft > 0 ? Math.Max(0, 1 - Math.Min(a.Hop, 1 - a.Hop) / .16f) : 0; // 던진 공처럼 뜨고, 닿을 때 납작해진다
                float sx = 1 + .09f * pr + .10f * land, sy = 1 - .15f * pr - .16f * land, zw = z * sx, zh = z * sy, hop = air * 26 * s, x = cx - zw / 2, y = bottom - zh - hop; bool rest1 = Z[i] <= 1.0005f && a.Size.Still && a.HopLeft == 0 && pr == 0 && a.Slide.Still && a.Slide.X == 0; if (a.Icon != null && z >= 2)
                {
                    if (rest1) { Bitmap b; if (!small.TryGetValue(a, out b)) { b = new Bitmap(px, px, PixelFormat.Format32bppPArgb); using (var c = Graphics.FromImage(b)) { c.InterpolationMode = InterpolationMode.HighQualityBicubic; c.PixelOffsetMode = PixelOffsetMode.HighQuality; c.DrawImage(a.Icon, 0, 0, px, px); } small[a] = b; } g.DrawImage(b, new Rectangle((int)Math.Round(x), (int)Math.Round(y), px, px)); }
                    else if (pr > .01f || a.Size.X < .995f) using (var at = new ImageAttributes()) { var m = new ColorMatrix(); m.Matrix00 = m.Matrix11 = m.Matrix22 = landed ? 1 : 1 - .18f * Math.Max(0, pr); m.Matrix33 = Math.Max(0, Math.Min(1, a.Size.X)); at.SetColorMatrix(m); g.DrawImage(a.Icon, new[] { new PointF(x, y), new PointF(x + zw, y), new PointF(x, y + zh) }, new RectangleF(0, 0, a.Icon.Width, a.Icon.Height), GraphicsUnit.Pixel, at); }
                    else g.DrawImage(a.Icon, new RectangleF(x, y, zw, zh), new RectangleF(0, 0, a.Icon.Width, a.Icon.Height), GraphicsUnit.Pixel);
                }
                if (a.Windows.Count > 0) { bool act = a.Windows.Contains(front); float dw = (act ? 12 : a.Alert ? 8 : 4) * s, dh = 4 * s; using (var b = new SolidBrush(a.Alert ? Color.FromArgb(255, 149, 0) : act ? Accent : Color.FromArgb(150, Ink))) using (var p = Ui.RoundRect(new RectangleF(cx - dw / 2, Room + PlateH - (Settings.Current.DockPad / 2f + 4) * s, dw, dh), dh / 2)) g.FillPath(b, p); }
            }
            if (over >= 0 && over < apps.Count && amp.T > 0 && peek == null && !menu && held == null) Bubble(g, load != null && apps[over].Special == 2 ? "휴지통에 버리기" : apps[over].Name, X[over] - Left + W[over] / 2, bottom - Px * Z[over] - 8 * s);
        }

        int Hit(Point p) { float x = p.X + Left; if (p.Y > Height) return -1; for (int i = 0; i < X.Length && i < apps.Count; i++) if (x >= X[i] && x < X[i] + W[i] && p.Y >= Foot - 4 * s - Px * Z[i]) return i; return -1; }
        // 고정한 앱 끌기: 잡은 자리 그대로 따라오고 옆 앱은 비켜난다. 줄 끝에서는 점점 버틴다
        void Drag1()
        {
            float c = mx - grab; int i = apps.IndexOf(held), first = 0, last = 0; if (i < 0) { held = null; return; } if (held.Special == 1) last = apps.Count - 2; else while (last + 1 < apps.Count && (apps[last + 1].Pinned || (apps[last + 1].Special == 1 && !tail))) last++;
            while (true) { int j = i > first && c < X[i - 1] + W[i - 1] / 2 ? i - 1 : i < last && c > X[i + 1] + W[i + 1] / 2 ? i + 1 : -1; if (j < 0) break; var n = apps[j]; float was = X[j] + n.Slide.X; apps[j] = held; apps[i] = n; if (held.Special == 1) tail = j == apps.Count - 2; Layout1(); n.Slide.X = was - X[i]; n.Slide.T = 0; i = j; }
            float lo = X[first] + W[first] / 2, hi = X[last] + W[last] / 2; if (c < lo) c = lo - Pull(lo - c); if (c > hi) c = hi + Pull(c - hi); held.Slide.Set(c - X[i] - W[i] / 2);
        }
        // 시작 단추를 휴지통 옆이나 맨 앞으로. 지나온 앱들은 미끄러져 자리를 바꾼다
        void ToTail(bool on)
        {
            var a = StartApp; if (a == null) return; Layout1(); var was = new Dictionary<DockApp, float>(); for (int i = 0; i < apps.Count && i < X.Length; i++) was[apps[i]] = X[i] + apps[i].Slide.X; apps.Remove(a); tail = on; apps.Insert(on ? apps.Count - 1 : 0, a); Layout1(); for (int i = 0; i < apps.Count && i < X.Length; i++) { float x; if (was.TryGetValue(apps[i], out x)) { apps[i].Slide.X = x - X[i]; apps[i].Slide.T = 0; } } move.Go();
        }
        float Pull(float d) { return d * Step1 * .55f / (Step1 + .55f * d); }
        void Drop() { if (held == null) return; var a = held; if (a.Special == 1) { int i = apps.IndexOf(a), pins = 0; foreach (var x in apps) if (x.Pinned) pins++; if (i > pins && !tail) ToTail(true); } held = null; a.Slide.T = 0; a.Slide.V = Math.Max(-3000, Math.Min(3000, speed)); pressed = null; press.Set(0); SavePins(); move.Go(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) Drop(); base.OnMouseCaptureChanged(e); }
        protected override void OnMouseMove(MouseEventArgs e) { mx = e.X + Left; int now = Environment.TickCount; if (now != lastAt) { speed = now - lastAt > 80 ? 0 : speed * .5f + (mx - lastX) * 1000 / (now - lastAt) * .5f; lastX = mx; lastAt = now; } if (held == null && down >= 0 && down < apps.Count && e.Button == MouseButtons.Left && (apps[down].Pinned || apps[down].Special == 1) && Math.Abs(mx - downX) > 8 * s) { held = apps[down]; grab = downX - X[down] - W[down] / 2; down = -1; press.T = 0; if (peek != null) peek.Close(); } if (held != null) { amp.T = 1; move.Go(); return; } if (pressed != null && down >= 0) { press.T = Hit(e.Location) == down ? 1 : 0; if (!press.Still) move.Go(); } over = Hit(e.Location); amp.T = 1; if (Motion.Calm) amp.Set(0); Layout1(); move.Go(); if (!hover.Enabled) hover.Start(); }
        protected override void OnMouseLeave(EventArgs e) { if (held != null) return; over = down = -1; amp.T = 0; press.T = 0; move.Go(); Redraw(); base.OnMouseLeave(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { Wheel1(e.Delta); } int turn; internal void Wheel1(int d) { if (!Settings.Current.TaskbarWheelVolume) return; turn += d; int n = turn / 120; if (n != 0) { turn -= n * 120; SgcApp.Instance.VolumeOsd.Step(n); } }
        // ---- 파일을 끌고 왔을 때: 휴지통에 놓으면 버리고, 앱 위에 잠깐 머물면 그 창이 앞으로 온다 ----
        string[] load; int hoverAt; DockApp hovered; IDropTargetHelper ghost; bool filled;
        static string[] Files(DragEventArgs e) { try { return e.Data.GetDataPresent(DataFormats.FileDrop) && (e.AllowedEffect & DragDropEffects.Move) != 0 ? e.Data.GetData(DataFormats.FileDrop) as string[] : null; } catch (Exception) { return null; } }
        protected override void OnDragEnter(DragEventArgs e) { load = Files(e); hovered = null; try { if (ghost == null) ghost = (IDropTargetHelper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("4657278A-411B-11D2-839A-00C04FD918D0"))); } catch (Exception) { } Over1(e); var p = new Point(e.X, e.Y); try { if (ghost != null) ghost.DragEnter(Handle, (System.Runtime.InteropServices.ComTypes.IDataObject)e.Data, ref p, (int)e.Effect); } catch (Exception) { ghost = null; } } // 끌고 온 파일 그림도 독 위에서 계속 보이게
        protected override void OnDragOver(DragEventArgs e) { Over1(e); var p = new Point(e.X, e.Y); try { if (ghost != null) ghost.DragOver(ref p, (int)e.Effect); } catch (Exception) { } }
        void Over1(DragEventArgs e)
        {
            mx = e.X; int i = Hit(PointToClient(new Point(e.X, e.Y))); var a = i >= 0 && i < apps.Count ? apps[i] : null; over = i; amp.T = 1; if (Motion.Calm) amp.Set(0); if (a != hovered) { hovered = a; hoverAt = Environment.TickCount; pressed = a; landed = false; press.T = a != null && a.Special == 2 && load != null ? .6f : 0; }
            e.Effect = a != null && a.Special == 2 && load != null ? DragDropEffects.Move : DragDropEffects.None; if (a != null && a.Windows.Count > 0 && hoverAt != 0 && Environment.TickCount - hoverAt > 500) { hoverAt = 0; var w = a.Windows.Contains(front) ? front : a.Windows[0]; Win.Activate(w); } move.Go();
        }
        protected override void OnDragLeave(EventArgs e) { try { if (ghost != null) ghost.DragLeave(); } catch (Exception) { } Out1(); }
        void Out1() { load = null; hovered = null; over = -1; amp.T = 0; press.T = 0; move.Go(); Redraw(); }
        protected override void OnDragDrop(DragEventArgs e)
        {
            var p = new Point(e.X, e.Y); try { if (ghost != null) ghost.Drop((System.Runtime.InteropServices.ComTypes.IDataObject)e.Data, ref p, (int)e.Effect); } catch (Exception) { } var l = load; bool trash = hovered != null && hovered.Special == 2; e.Effect = DragDropEffects.None; /*옮겼다고 답하면 끌어 온 쪽에서 원본을 또 지우려 한다*/ if (trash) { pressed = hovered; landed = true; press.Set(1); } Out1(); if (!trash || l == null || l.Length == 0) return;
            var t = new Thread(() => { try { var op = new FILEOP { hwnd = IntPtr.Zero, func = 3, from = string.Join("\0", l) + "\0\0", flags = 0x40 | 0x10 | 0x4000 }; int r = SHFileOperationW(ref op); if (r != 0) SgcApp.StartLog("dock trash: " + r); } catch (Exception x) { SgcApp.StartLog("dock trash: " + x.Message); } Trash1(); }) { IsBackground = false, Name = "dock trash" }; t.SetApartmentState(ApartmentState.STA); t.Start(); // 휴지통으로 보낸다. 휴지통에 못 들어가 아주 지워질 파일이면 Windows가 먼저 물어본다
        }
        // 비었을 때와 찼을 때의 휴지통 그림
        void Trash1() { try { var q = new BININFO { size = Marshal.SizeOf(typeof(BININFO)) }; if (SHQueryRecycleBinW(null, ref q) != 0) return; bool full1 = q.count > 0; BeginInvoke((Action)(() => { if (ended || full1 == filled) return; var a = apps[apps.Count - 1]; var b = DockApps.Stock(full1 ? 32 : 31, PX); if (a.Special != 2 || b == null) return; filled = full1; Bitmap o; if (small.TryGetValue(a, out o)) { o.Dispose(); small.Remove(a); } a.Icon.Dispose(); a.Icon = b; Redraw(); })); } catch (Exception) { } }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FILEOP { public IntPtr hwnd; public uint func; [MarshalAs(UnmanagedType.LPWStr)] public string from; [MarshalAs(UnmanagedType.LPWStr)] public string to; public ushort flags; public int aborted; public IntPtr names; [MarshalAs(UnmanagedType.LPWStr)] public string title; } [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FILEOP op);
        [StructLayout(LayoutKind.Sequential)] struct BININFO { public int size; public long bytes, count; } [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBinW(string root, ref BININFO i);
        [ComImport, Guid("4657278B-411B-11D2-839A-00C04FD918D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDropTargetHelper { void DragEnter(IntPtr h, System.Runtime.InteropServices.ComTypes.IDataObject d, ref Point p, int e); void DragLeave(); void DragOver(ref Point p, int e); void Drop(System.Runtime.InteropServices.ComTypes.IDataObject d, ref Point p, int e); void Show([MarshalAs(UnmanagedType.Bool)] bool on); }

        float downX; protected override void OnMouseDown(MouseEventArgs e) { down = Hit(e.Location); downX = e.X + Left; if (down >= 0) { pressed = apps[down]; landed = false; press.T = 1; move.Go(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            press.T = 0; move.Go(); if (held != null) { Drop(); return; } int i = Hit(e.Location); bool ok = i >= 0 && i == down; down = -1; if (e.Button == MouseButtons.Right) { Menu1(ok ? apps[i] : null, e.Location); return; } if (!ok) return; var a = apps[i]; if (e.Button == MouseButtons.Middle) { if (Settings.Current.TaskbarMiddleClose) CloseAll(a); return; } if (e.Button != MouseButtons.Left) return;
            quiet = a; if (peek != null) { bool same = peek.App == a; if (same && !peek.Pinned && a.Windows.Count > 1) { peek.Pinned = true; return; } bool shut = same && peek.Pinned; peek.Close(); if (shut) return; } if (a.Special == 1) { Out.Tap(VK.LWIN); return; } if (a.Special == 2) { Run("shell:RecycleBinFolder"); return; } if (a.Windows.Count == 0 || (ModifierKeys & Keys.Shift) != 0) { Start1(a); return; }
            if (a.Windows.Count == 1) { var w = a.Windows[0]; if (w == front && !Wev.IsIconic(w)) ShowWindowAsync(w, 6); else Win.Activate(w); return; } Peek1(a, i, true);
        }
        // ---- 창 미리보기: 창이 하나든 여럿이든 아이콘에 잠깐 머물면 나온다 ----
        readonly System.Windows.Forms.Timer hover = new System.Windows.Forms.Timer { Interval = 40 }; DockApp under, quiet; /*방금 누른 앱. 벗어났다 와야 다시 나온다*/ int since, seenAt;
        void Peek1(DockApp a, int i, bool pinned)
        {
            bool swap = peek != null; if (swap) { peek.Opacity = 0; peek.Close(); Wev.DwmFlush(); } var p = new DockPeek(a, front) { Pinned = pinned, Spare = q => Hit(PointToClient(q)) >= 0 }; peek = p; p.FormClosed += delegate { if (peek == p) peek = null; Redraw(); };
            seenAt = Environment.TickCount; p.Open(new Point((int)(X[i] + W[i] / 2), Top + (int)Math.Min(Room, Foot - Px * Grow + 4 * s)), swap); Redraw(); if (!hover.Enabled) hover.Start(); // 커진 아이콘에 닿지 않게 그 위에 띄운다
        }
        void Hover1()
        {
            int now = Environment.TickCount; var a = over >= 0 && over < apps.Count ? apps[over] : null; if (a != under) { under = a; since = now; if (a != quiet) quiet = null; } if (ended || full || (a == null && peek == null)) { hover.Stop(); return; }
            if (menu || held != null || load != null || down >= 0) { since = now; return; } if (a != null && a.Windows.Count > 0 && a != quiet && (peek == null || peek.App != a) && now - since >= (peek != null ? 160 : 300)) { Peek1(a, over, false); return; }
            if (peek == null) return; if (a == peek.App || (a == null && peek.Near(MousePosition))) seenAt = now; else if (now - seenAt > 300 && (!peek.Pinned || a != null)) peek.Close();
        }
        void Start1(DockApp a) { if (a.Launch == null) return; if (a.Windows.Count == 0) { a.HopLeft = 8; a.Hop = 0; a.LaunchedAt = Environment.TickCount; if (!Motion.Calm) move.Go(); else a.HopLeft = 0; } Run(a.Launch); }
        void Run(string t) { ThreadPool.QueueUserWorkItem(delegate { try { Process.Start(t.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ? new ProcessStartInfo("explorer.exe", t) : new ProcessStartInfo(t) { UseShellExecute = true, WorkingDirectory = t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(t) : "" }); } catch (Exception e) { SgcApp.StartLog("dock run: " + e.Message); } }); }
        void CloseAll(DockApp a) { foreach (var w in a.Windows.ToArray()) PostMessage(w, 0x112, (IntPtr)0xF060, IntPtr.Zero); }
        void Menu1(DockApp a, Point at)
        {
            var m = new SoftMenu(); if (a != null && a.Special == 0)
            {
                foreach (var w in a.Windows) { var h = w; string t = Win.Title(h); if (t.Length > 48) t = t.Substring(0, 48) + "…"; m.Items.Add(new ToolStripMenuItem(t.Replace("&", "&&"), null, delegate { Win.Activate(h); }) { Checked = h == front }); } if (a.Windows.Count > 0) m.Items.Add(new ToolStripSeparator());
                if (a.Launch != null) m.Items.Add(a.Windows.Count > 0 ? "새 창 열기" : "열기", null, delegate { Start1(a); }); if (a.Pinned || a.Launch != null) m.Items.Add(a.Pinned ? "독에서 빼기" : "독에 유지", null, delegate { PinSwap(a); }); if (a.Windows.Count > 0) m.Items.Add(new ToolStripSeparator()); if (a.Windows.Count > 0) m.Items.Add(a.Windows.Count > 1 ? "모든 창 닫기" : "창 닫기", null, delegate { CloseAll(a); });
            }
            else { if (a != null && a.Special == 1) { bool end = tail; m.Items.Add(end ? "맨 앞으로 옮기기" : "휴지통 옆으로 옮기기", null, delegate { ToTail(!end); SavePins(); }); m.Items.Add(new ToolStripSeparator()); } if (a != null && a.Special == 2) m.Items.Add("휴지통 열기", null, delegate { Run("shell:RecycleBinFolder"); }); m.Items.Add("작업 관리자", null, delegate { Run("taskmgr.exe"); }); m.Items.Add("DockBar 설정", null, delegate { SgcApp.Instance.RunOnUi(() => SgcApp.Instance.ShowDashboard()); }); }
            if (peek != null) peek.Close(); menu = true; Redraw(); Win.Activate(Handle); m.Closed += delegate { menu = false; Redraw(); BeginInvoke((Action)(() => m.Dispose())); }; m.Show(PointToScreen(new Point(at.X, Room - S(4))), ToolStripDropDownDirection.AboveRight);
        }
        void PinSwap(DockApp a) { int i = apps.IndexOf(a); if (a.Pinned) { a.Pin = null; apps.RemoveAt(i); int to = End1; apps.Insert(to, a); } else { a.Pin = a.Launch; apps.RemoveAt(i); int to = 0; for (int j = 0; j < apps.Count; j++) if (apps[j].Pinned || (apps[j].Special == 1 && !tail)) to = j + 1; apps.Insert(to, a); } SavePins(); Apps1(); move.Go(); }
        void SavePins() { var l = new List<string>(); foreach (var a in apps) if (a.Pinned) l.Add(a.Pin); int at = tail ? -1 : apps.IndexOf(StartApp); SgcApp.Instance.RunOnUi(() => { Settings.Current.DockPins = l; Settings.Current.DockStart = at; Settings.Save(); }); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == shell && shell != 0) { int c = (int)m.WParam; IntPtr w = m.LParam; if (c == 4 || c == 0x8004) { if (w != IntPtr.Zero && !Owns(w)) front = w; foreach (var a in apps) if (a.Windows.Contains(front)) a.Alert = false; soon.Stop(); soon.Start(); Redraw(); } else if (c == 1 || c == 2 || c == 6) { if (!soon.Enabled) soon.Start(); } else if (c == 0x8006) foreach (var a in apps) if (a.Windows.Contains(w) && w != front && !a.Alert) { a.Alert = true; if (!Motion.Calm) { a.HopLeft = 3; a.Hop = 0; move.Go(); } Redraw(); } return; }
            if (m.Msg == created && created != 0 && !ended) { int n = 0; var t = new System.Windows.Forms.Timer { Interval = 300 }; t.Tick += delegate { Native1(); if (ended || ++n > 20) t.Dispose(); }; t.Start(); }
            if (m.Msg == 0x8123) { if ((int)m.WParam == 2) { Full1(); soon.Stop(); soon.Start(); } return; } // 전체 화면 프로그램 앞에서는 비킨다
            base.WndProc(ref m);
        }
        // 시험용: 자리와 상태를 파일로 적는다
        static readonly string testOut = Environment.GetEnvironmentVariable("SGCTOYS_DOCK_TEST"); void Report() { var b = new System.Text.StringBuilder(); for (int i = 0; i < apps.Count && i < X.Length; i++) b.Append((apps[i].Special == 1 ? "start" : apps[i].Name + " " + Path.GetFileName(apps[i].Exe)) + "|" + (int)(X[i] + W[i] / 2) + "|" + apps[i].Windows.Count + "|" + (apps[i].Pinned ? "pin" : "") + "|" + apps[i].Aumid + "|icon " + (apps[i].Icon != null) + "\n"); foreach (var h in status.Hot()) b.Append(h + "\n"); foreach (var t in tray.Icons) b.Append("tray '" + t.Tip.Replace("\n", " ").Replace("|", " ") + "' " + Path.GetFileName(t.Exe) + " id " + t.Id + " shown " + t.Shown + " hidden " + t.Hidden + " v" + t.Version + " img " + (t.Image != null) + "\n"); File.WriteAllText(testOut, b.ToString()); }
    }

    // 트레이 아이콘과 시계
    class DockStatus : DockPane
    {
        readonly DockTray tray; readonly DockBar bar; readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 200 }; string time = "", date = ""; readonly List<KeyValuePair<Rectangle, object>> hot = new List<KeyValuePair<Rectangle, object>>(); object over, down; Point last; int width, timeW; DockMore more; int seen; readonly Spring dent = new Spring(); Motion jelly; string net = "globe"; bool online = true; Bitmap badge; string badgeKey; int second = -1; Font big, small; readonly string face = Ui.Noto ? "Noto Sans KR Medium" : "Malgun Gothic"; string[] lang; int asking; Action poke;
        public DockStatus(DockTray t, DockBar b)
        {
            tray = t; bar = b; Text = "DockStatus"; jelly = new Motion(this, dt => { if (dent.T > 0) dent.Step(dt, .10f, .01f); else dent.Bounce(dt, .32f, .42f, .01f); Paint1(); return !dent.Still; }); Restyle();
            tray.Changed += delegate { int h = Rest().Count; foreach (var i in Front1()) h = h * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(i.Image); if (h != seen) { seen = h; Place(); Redraw(); } if (more != null) more.Invalidate(); }; clock.Tick += delegate { Now1(); Lang(0); }; clock.Start(); Net(); poke = delegate { try { BeginInvoke((Action)(() => Lang(40))); } catch (InvalidOperationException) { } }; DockIme.Key = poke;
        }
        // 입력 언어. 앞 창에 물어보는 일은 다른 스레드에서 하고, 달라졌을 때만 그린다
        void Lang(int wait)
        {
            if (!Settings.Current.DockIme || !Visible || (asking > 0 && wait == 0)) return; var fg = Native.GetForegroundWindow(); if (fg == IntPtr.Zero || bar.Owns(fg) || (more != null && fg == more.Handle)) return; asking++;
            ThreadPool.QueueUserWorkItem(delegate { string[] r = null; try { if (wait > 0) Thread.Sleep(wait); r = DockIme.Read(fg); } catch (Exception) { } try { BeginInvoke((Action)(() => { asking--; if (r == null || (lang != null && r[0] == lang[0] && r[1] == lang[1])) return; lang = r; Redraw(); })); } catch (InvalidOperationException) { } }); // 훅은 바뀌기 전에 불려서 조금 기다린다
        }
        // DockClock이 꺼져 있으면 원래 모양. 날짜는 시간보다 덜 커지게 해서 시간이 먼저 보인다
        bool secs = true, day = true; public void Restyle()
        {
            var c = Settings.Current; bool on = c.DockClockEnabled; float z = on ? c.DockClockSize / 100f : 1; secs = !on || c.DockClockSeconds; day = !on || c.DockClockDate; if (big != null) { big.Dispose(); small.Dispose(); } big = new Font(Ui.Noto ? "Noto Sans KR Medium" : "Segoe UI Semibold", 21 * z * s, GraphicsUnit.Pixel); small = new Font(Ui.FontName, 12 * (1 + (z - 1) * .5f) * s, GraphicsUnit.Pixel);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) timeW = (int)Math.Max(g.MeasureString(secs ? "00:00:00" : "00:00", big, 1000, StringFormat.GenericTypographic).Width, day ? g.MeasureString("2026.12.30. 목요일", small, 1000, StringFormat.GenericTypographic).Width : 0) + S(2); inkT = InkOf("0", big); inkD = InkOf("2026. 목요일", small); second = -1; Now1(); Place();
        }
        RectangleF inkT, inkD; static RectangleF InkOf(string t, Font f) { using (var p = new GraphicsPath()) { p.AddString(t, f.FontFamily, (int)f.Style, f.Size, PointF.Empty, StringFormat.GenericTypographic); return p.GetBounds(); } } // 글자가 실제로 칠해지는 높이
        void Now1() { var n = DateTime.Now; if (n.Second == second) return; second = n.Second; time = n.ToString(secs ? "HH:mm:ss" : "HH:mm"); date = n.ToString("yyyy.MM.dd. ") + "일월화수목금토"[(int)n.DayOfWeek] + "요일"; if (second % 10 == 0) Net(); if (time != shownTime) { shownTime = time; Redraw(); } } string shownTime;
        void Net() { try { bool up = false, wifi = false; foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()) if (n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0) { up = true; if (n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) wifi = true; else { wifi = false; break; } } online = up; if (up) net = wifi ? "wifi" : "globe"; } catch (Exception) { } }
        List<TrayIcon> Front1() { return tray.Icons.FindAll(i => i.Shown && !i.Hidden && i.Image != null); } internal List<TrayIcon> Rest() { return DockTray.Sort(tray.Icons.FindAll(i => !i.Shown && !i.Hidden && i.Image != null)); }
        const int Cell = 32; int Room { get { return S(64); } } public int PlateLeft { get { return Screen.PrimaryScreen.Bounds.Right - S(8) - Wide(); } }
        int Wide() { int n = Front1().Count + 1 + (Settings.Current.DockIme ? 1 : 0) + (Rest().Count > 0 ? 1 : 0); return S(12) + n * S(Cell) + S(10) + timeW + S(16); }
        public void Place() { var b = Screen.PrimaryScreen.Bounds; int w = Wide(); if (w == width && Height == PlateH + Edge + Room && Bottom == b.Bottom && Right == b.Right) return; width = w; Fit(new Rectangle(b.Right - w - S(8) - S(60), b.Bottom - PlateH - Edge - Room, w + S(8) + S(60), PlateH + Edge + Room)); }
        protected override void Plates(List<GlassPane> l) { l.Add(Plate(new RectangleF(S(60), Room, width, PlateH))); } protected override Rectangle Floor() { return Rectangle.FromLTRB(S(60), Room, Width, Height); }
        protected override void Draw(Graphics g)
        {
            hot.Clear(); int x = S(60) + S(12), cy = Room + PlateH / 2, c = S(Cell); using (var ink = new SolidBrush(Ink)) using (var soft = new SolidBrush(Color.FromArgb(200, Ink))) using (var mid = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                Action<object, Action<Rectangle>> cell = (o, d) => { var r = new Rectangle(x, cy - S(18), c, S(36)); hot.Add(new KeyValuePair<Rectangle, object>(r, o)); if (Equals(over, o)) using (var p = Ui.RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height), 9 * s)) using (var b = new SolidBrush(Color.FromArgb(Equals(down, o) ? 52 : 28, Ink))) g.FillPath(b, p); d(r); x += c; }; if (Rest().Count > 0) cell("more", r => Symbol(g, "up", r, 1)); int z = S(22);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; foreach (var i in Front1()) { var t = i; cell(t, r => { var q = new Rectangle(r.X + (r.Width - z) / 2, r.Y + (r.Height - z) / 2, z, z); t.At = new Rectangle(q.X + Left, q.Y + Top, z, z); if (Equals(over, t)) { int gx = (int)Math.Round(z * .07f * dent.X), gy = (int)Math.Round(z * -.11f * dent.X); q.Inflate(gx, gy); } DockTray.Paint(g, t, q, Ink); }); } if (Settings.Current.DockIme) cell("ime", r => { if (lang == null) return; string key = lang[0] + Ink.ToArgb(); if (key != badgeKey) { if (badge != null) badge.Dispose(); badge = Symbols.Badge(lang[0], S(22), S(17), Ink, face); badgeKey = key; } g.DrawImage(badge, r.X + (r.Width - badge.Width) / 2, r.Y + (r.Height - badge.Height) / 2, badge.Width, badge.Height); }); cell("net", r => Symbol(g, net, r, online ? 1 : 0)); x += S(10); var k = new Rectangle(x - S(8), Room + S(7), timeW + S(16), PlateH - S(14)); hot.Add(new KeyValuePair<Rectangle, object>(k, "clock")); if (Equals(over, "clock")) using (var p = Ui.RoundRect(new RectangleF(k.X, k.Y, k.Width, k.Height), 12 * s)) using (var b = new SolidBrush(Color.FromArgb(Equals(down, "clock") ? 52 : 28, Ink))) g.FillPath(b, p);
                using (var right = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip }) { float gap = 7 * s, y = Room + (PlateH - inkT.Height - (day ? gap + inkD.Height : 0)) / 2; g.DrawString(time, big, ink, new RectangleF(x, y - inkT.Y, timeW, big.GetHeight(g)), right); if (day) g.DrawString(date, small, soft, new RectangleF(x, y + inkT.Height + gap - inkD.Y, timeW, small.GetHeight(g) + 2), right); }
            }
            var ti = over as TrayIcon; string tip = ti != null ? ti.Tip : Equals(over, "ime") && lang != null ? (menu ? null : lang[1]) : Equals(over, "net") ? (online ? "인터넷 연결됨" : "인터넷 연결 안 됨") : Equals(over, "more") ? "숨긴 아이콘" : null; if (tip != null && more == null) foreach (var o in hot) if (Equals(o.Value, over)) Bubble(g, tip.Replace("\r", "").Replace("\n", " · "), o.Key.X + o.Key.Width / 2f, Room - 6 * s);
        }
        void Symbol(Graphics g, string name, Rectangle r, int level) { int z = S(20); Symbols.Draw(g, name, new RectangleF(r.X + (r.Width - z) / 2, r.Y + (r.Height - z) / 2, z, z), Ink, level); }
        internal IEnumerable<string> Hot() { foreach (var h in hot) if (h.Value is string) yield return h.Value + "|" + (Left + h.Key.X + h.Key.Width / 2) + "|0"; }
        object Hit(Point p) { foreach (var o in hot) if (o.Key.Contains(p)) return o.Value; return null; }
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Location == last) return; last = e.Location; var o = Hit(e.Location); if (!Equals(o, over)) { over = o; Redraw(); } var t = o as TrayIcon; if (t != null) tray.Send(t, 0x200, PointToScreen(e.Location)); }
        protected override void OnMouseLeave(EventArgs e) { over = down = null; Redraw(); base.OnMouseLeave(e); } protected override void OnMouseWheel(MouseEventArgs e) { bar.Wheel1(e.Delta); }
        protected override void OnMouseDown(MouseEventArgs e) { down = Hit(e.Location); dent.T = 1; jelly.Go(); Redraw(); var t = down as TrayIcon; if (t != null) Press(tray, t, e, false, PointToScreen(e.Location)); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            var o = Hit(e.Location); var d = down; down = null; dent.T = 0; jelly.Go(); Redraw(); var t = d as TrayIcon; if (t != null) { Press(tray, t, e, true, PointToScreen(e.Location)); return; } if (o == null || !Equals(o, d)) return; if (e.Button == MouseButtons.Right && Equals(o, "more")) { Order(e.Location); return; } if (e.Button == MouseButtons.Right && Equals(o, "ime")) { Pick(e.Location); return; } if (e.Button != MouseButtons.Left) return;
            if (Equals(o, "clock")) Out.Combo(VK.LWIN, 'N'); else if (Equals(o, "ime")) { if (lang != null) { DockIme.Switch(lang[2]); Lang(60); } } else if (Equals(o, "net")) Out.Combo(VK.LWIN, 'A'); else if (Equals(o, "more")) { if (more != null) { more.Close(); return; } if (Environment.TickCount - closed < 250) return; more = new DockMore(tray, this); more.FormClosed += delegate { more = null; closed = Environment.TickCount; Redraw(); }; foreach (var q in hot) if (Equals(q.Value, "more")) more.Open(new Point(Left + q.Key.X + q.Key.Width / 2, Top + Room)); }
        }
        int closed; bool menu;
        // 입력 언어 고르기. 고르면 쓰던 창으로 돌아가서 바꾼다
        void Pick(Point at)
        {
            var w = Native.GetForegroundWindow(); var m = new SoftMenu(); foreach (var x in DockIme.Choices()) { var c = x; m.Items.Add(new ToolStripMenuItem(c.Name, null, delegate { ThreadPool.QueueUserWorkItem(delegate { try { DockIme.Set(w, c); } catch (Exception e) { SgcApp.StartLog("dock ime: " + e.Message); } }); }) { Checked = lang != null && lang[0] == c.Mark }); }
            m.Items.Add(new ToolStripSeparator()); m.Items.Add("키보드 언어 추가", null, delegate { try { System.Diagnostics.Process.Start("ms-settings:regionlanguage"); } catch (Exception) { } }); menu = true; Redraw(); Win.Activate(Handle); m.Closed += (o, e) => { menu = false; Redraw(); if (e.CloseReason == ToolStripDropDownCloseReason.Keyboard) Win.Activate(w); BeginInvoke((Action)(() => m.Dispose())); }; m.Show(PointToScreen(new Point(at.X, Room - S(4))), ToolStripDropDownDirection.AboveLeft);
        }
        void Order(Point at)
        {
            var c = Settings.Current; var m = new SoftMenu(); m.Items.Add(new ToolStripMenuItem("숨긴 아이콘을 무지개색 순서로", null, delegate { bool on = !c.TrayRainbow; if (!on) DockTray.Keep(Rest()); else { c.TrayRainbow = true; Settings.Save(); } }) { Checked = c.TrayRainbow }); if (c.TrayRainbow || c.TrayOrder != null) m.Items.Add("켜진 순서로 되돌리기", null, delegate { c.TrayRainbow = false; c.TrayOrder = null; Settings.Save(); }); if (more != null) more.Close(); Win.Activate(Handle); m.Closed += delegate { BeginInvoke((Action)(() => m.Dispose())); }; m.Show(PointToScreen(new Point(at.X, Room - S(4))), ToolStripDropDownDirection.AboveLeft);
        }
        internal static void Press(DockTray tray, TrayIcon t, MouseEventArgs e, bool up, Point at) { uint b = e.Button == MouseButtons.Left ? 0x201u : e.Button == MouseButtons.Right ? 0x204u : e.Button == MouseButtons.Middle ? 0x207u : 0; if (b == 0) return; tray.Send(t, up ? b + 1 : e.Clicks > 1 ? b + 2 : b, at); if (up && t.Version >= 3) { if (e.Button == MouseButtons.Left) tray.Send(t, 0x400, at); if (e.Button == MouseButtons.Right) tray.Send(t, 0x7B, at); } }
        protected override void OnFormClosed(FormClosedEventArgs e) { clock.Dispose(); if (badge != null) badge.Dispose(); if (DockIme.Key == poke) DockIme.Key = null; if (more != null) more.Close(); base.OnFormClosed(e); }
    }

    // 떠 있는 작은 창의 공통: 유리 배경, 바깥을 누르면 닫힘
    abstract class DockPop : Form
    {
        protected readonly float s; protected OsdTheme Theme = OsdTheme.Current(); readonly Backdrop back = new Backdrop(); readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 15 }; bool was = true;
        protected DockPop() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); tick.Tick += delegate { bool d = Out.Down(1) || Out.Down(2) || Out.Down(4), p = d && !was; was = d; if (p && !Mine(MousePosition)) Close(); else Beat(); }; } protected virtual bool Mine(Point p) { return Bounds.Contains(p); } protected virtual void Beat() { }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000088; return c; } } protected override bool ShowWithoutActivation { get { return true; } } protected int S(float v) { return (int)Math.Round(v * s); }
        protected void Rise(Point foot, Size z, bool still = false) { var a = Screen.PrimaryScreen.Bounds; int x = Math.Max(a.Left + S(8), Math.Min(a.Right - z.Width - S(8), foot.X - z.Width / 2)), y = foot.Y - S(10) - z.Height; back.Take(new Rectangle(x, y, z.Width, z.Height + S(20)), s); Bounds = new Rectangle(x, y, z.Width, z.Height); int r = 2, c = ColorTranslator.ToWin32(Theme.Border); Native.DwmSetWindowAttribute(Handle, 33, ref r, 4); Native.DwmSetWindowAttribute(Handle, 34, ref c, 4); Ghost.Rise(this, 8 * s, still); Show(); Wev.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); tick.Start(); }
        protected override void OnPaintBackground(PaintEventArgs e) { back.Paint(e.Graphics, Bounds, Theme); } protected override void OnFormClosed(FormClosedEventArgs e) { tick.Dispose(); back.Dispose(); base.OnFormClosed(e); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } base.WndProc(ref m); }
    }

    // 숨긴 아이콘. 끌면 순서가 바뀌고, 끌지 않고 떼면 그때 앱에 누름을 전한다
    class DockMore : DockPop
    {
        readonly DockTray tray; int over = -1; const int Cols = 7; List<TrayIcon> l; readonly Dictionary<TrayIcon, Spring[]> slot = new Dictionary<TrayIcon, Spring[]>(); readonly Motion move; TrayIcon down, held; MouseEventArgs first; PointF grab; Point mouse; readonly Spring lift = new Spring(); TrayIcon lifted;
        public DockMore(DockTray t, DockStatus d) { Text = "DockMore"; tray = t; l = d.Rest(); move = new Motion(this, Tick); for (int i = 0; i < l.Count; i++) { var r = Cell(i); var q = slot[l[i]] = new[] { new Spring(), new Spring() }; q[0].Set(r.X); q[1].Set(r.Y); } }
        public void Open(Point foot) { int c = Math.Min(Cols, l.Count), r = (l.Count + Cols - 1) / Cols; Rise(foot, new Size(S(16) + c * S(40), S(16) + r * S(40))); }
        Rectangle Cell(int i) { return new Rectangle(S(8) + i % Cols * S(40), S(8) + i / Cols * S(40), S(40), S(40)); } int Hit(Point p) { for (int i = 0; i < l.Count; i++) if (Cell(i).Contains(p)) return i; return -1; }
        void Aim() { for (int i = 0; i < l.Count; i++) { var r = Cell(i); var q = slot[l[i]]; q[0].T = r.X; q[1].T = r.Y; } }
        bool Tick(float dt)
        {
            bool on = false; foreach (var i in l) if (i != held) foreach (var q in slot[i]) if (!q.Still) { q.Step(dt, .28f, .3f); on = true; } if (!lift.Still) { lift.Step(dt, lift.T > 0 ? .14f : .28f, .01f); on = true; } else if (lift.X == 0) lifted = null; Invalidate(); return on;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (l.RemoveAll(i => !tray.Icons.Contains(i)) > 0) { if (held != null && !l.Contains(held)) { held = null; lift.T = 0; } if (down != null && !l.Contains(down)) down = null; over = -1; Aim(); BeginInvoke((Action)(() => move.Go())); } var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; if (over >= 0 && over < l.Count && held == null) One(g, l[over], true); foreach (var i in l) if (i != lifted) One(g, i, false); if (lifted != null && l.Contains(lifted)) One(g, lifted, false);
        }
        void One(Graphics g, TrayIcon t, bool back)
        {
            var q = slot[t]; float x = q[0].X, y = q[1].X; if (back) { using (var p = Ui.RoundRect(new RectangleF(x + 2, y + 2, S(40) - 4, S(40) - 4), 8 * s)) using (var b = new SolidBrush(Color.FromArgb(t == down ? 52 : 30, Theme.Text))) g.FillPath(b, p); return; }
            float up = t == lifted ? lift.X : 0; int z = (int)Math.Round(22 * s * (1 + .22f * up)); var r = new Rectangle((int)Math.Round(x + (S(40) - z) / 2f), (int)Math.Round(y + (S(40) - z) / 2f), z, z); if (up == 0) t.At = RectangleToScreen(r); DockTray.Paint(g, t, r, Theme.Text);
        }
        readonly ToolTip tip = new ToolTip(); protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Location == mouse) return; mouse = e.Location; if (down != null && held == null && first.Button == MouseButtons.Left && Math.Max(Math.Abs(e.X - first.X), Math.Abs(e.Y - first.Y)) > 6 * s) { held = lifted = down; down = null; lift.T = 1; over = -1; tip.SetToolTip(this, ""); }
            if (held != null)
            {
                var q = slot[held]; float w = S(40); q[0].Set(Math.Max(S(4), Math.Min(Width - S(4) - w, e.X - grab.X))); q[1].Set(Math.Max(S(4), Math.Min(Height - S(4) - w, e.Y - grab.Y))); int c = Math.Max(0, Math.Min(Cols - 1, (int)((q[0].X + w / 2 - S(8)) / w))), r = Math.Max(0, (int)((q[1].X + w / 2 - S(8)) / w)), to = Math.Min(l.Count - 1, r * Cols + c), at = l.IndexOf(held); if (to != at) { l.RemoveAt(at); l.Insert(to, held); float hx = q[0].X, hy = q[1].X; Aim(); q[0].Set(hx); q[1].Set(hy); } move.Go(); Invalidate(); return;
            }
            int i = Hit(e.Location); if (i != over) { over = i; tip.SetToolTip(this, i >= 0 ? l[i].Tip : ""); Invalidate(); } if (i >= 0 && down == null) tray.Send(l[i], 0x200, PointToScreen(e.Location));
        }
        protected override void OnMouseLeave(EventArgs e) { if (held != null) return; over = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (held != null) return; int i = Hit(e.Location); if (i < 0) return; down = l[i]; first = e; grab = new PointF(e.X - slot[down][0].X, e.Y - slot[down][1].X); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (held != null) { if (e.Button != MouseButtons.Left) return; held = null; lift.T = 0; Aim(); DockTray.Keep(l); move.Go(); return; }
            var t = down; down = null; Invalidate(); int i = Hit(e.Location); if (t == null || e.Button != first.Button || i < 0 || l[i] != t) return; var p = PointToScreen(e.Location); DockStatus.Press(tray, t, first, false, p); DockStatus.Press(tray, t, e, true, p); Close();
        }
        protected override void Dispose(bool d) { if (d) tip.Dispose(); base.Dispose(d); }
    }

    // 앱의 창 미리보기: 작은 화면을 보고 고르거나 닫는다. 닫아도 떠 있고, 다음 창이 마우스 밑으로 와서 이어서 닫을 수 있다
    class DockPeek : DockPop
    {
        [StructLayout(LayoutKind.Sequential)] struct TP { public int flags; public int l, t, r, b, sl, st, sr, sb; public byte alpha; [MarshalAs(UnmanagedType.Bool)] public bool show, client; } [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr d, IntPtr s, out IntPtr t); [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr t); [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr t, ref TP p); [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr t, out Size z); [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        class Card { public IntPtr H, Th; public int Asked; public readonly Spring Slide = new Spring(); }
        public readonly DockApp App; public bool Pinned; /*눌러서 연 것은 마우스가 벗어나도 남는다*/ public Func<Point, bool> Spare; readonly List<Card> cards = new List<Card>(), leaving = new List<Card>(); readonly IntPtr front; readonly Motion move; int over = -1, tw, thh, cols, most, beats; Rectangle full;
        public DockPeek(DockApp a, IntPtr front) { Text = "DockPeek"; App = a; foreach (var w in a.Windows) cards.Add(new Card { H = w }); this.front = front; move = new Motion(this, dt => { bool on = false; foreach (var c in cards) { c.Slide.Step(dt, .24f, .5f); on |= !c.Slide.Still; } Thumbs(); Invalidate(); return on; }); }
        public void Open(Point foot, bool still)
        {
            int n = cards.Count, room = Screen.PrimaryScreen.Bounds.Width - S(40); tw = S(230); most = Math.Max(1, room / tw); thh = S(170); while ((n + most - 1) / most > 3 && tw > S(130)) { tw = tw * 4 / 5; thh = thh * 4 / 5; most = room / tw; } cols = Math.Min(n, most); Rise(foot, Whole(), still); full = Bounds; foreach (var c in cards) DwmRegisterThumbnail(Handle, c.H, out c.Th); Thumbs();
        }
        Size Whole() { return new Size(S(16) + cols * tw, S(16) + (cards.Count + cols - 1) / cols * thh); }
        void Thumbs()
        {
            for (int i = 0; i < cards.Count; i++) { var c = cards[i]; if (c.Th == IntPtr.Zero) continue; Size z; DwmQueryThumbnailSourceSize(c.Th, out z); var r = Pic(i); if (z.Width > 0 && z.Height > 0) { float k = Math.Min((float)r.Width / z.Width, (float)r.Height / z.Height); int w = (int)(z.Width * k), h = (int)(z.Height * k); r = new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h); } var p = new TP { flags = 1 | 4 | 8, l = r.Left, t = r.Top, r = r.Right, b = r.Bottom, alpha = 255, show = true }; DwmUpdateThumbnailProperties(c.Th, ref p); }
        }
        // 마우스가 여기 있으면 닫지 않는다. 독 아이콘에서 올라오는 틈까지 넣는다
        public bool Near(Point p) { return Rectangle.FromLTRB(Left - S(12), Top - S(12), Right + S(12), Bottom + S(30)).Contains(p); }
        protected override bool Mine(Point p) { return base.Mine(p) || (Spare != null && Spare(p)); }
        void CloseCard(int i) { var c = cards[i]; PostMessage(c.H, 0x112, (IntPtr)0xF060, IntPtr.Zero); c.Asked = Environment.TickCount; leaving.Add(c); Take(i); } // 창이 사라지기를 기다리지 않고 바로 뺀다
        void Take(int i)
        {
            var c = cards[i]; if (c.Th != IntPtr.Zero) { DwmUnregisterThumbnail(c.Th); c.Th = IntPtr.Zero; } if (cards.Count == 1) { Close(); return; }
            Shift(() => { cards.RemoveAt(i); int was = cols; cols = Math.Min(cards.Count, most); return cols < was && i == cards.Count ? Left + tw : Left; }); // 맨 끝을 닫으면 앞 창이 마우스 밑으로 온다
        }
        void Back(Card c) { c.Slide.Set(0); DwmRegisterThumbnail(Handle, c.H, out c.Th); Shift(() => { cards.Add(c); cols = Math.Min(cards.Count, most); return Left; }); }
        void Shift(Func<int> change)
        {
            var at = new Dictionary<Card, Point>(); for (int i = 0; i < cards.Count; i++) { var r = Cell(i); at[cards[i]] = new Point(Left + r.X, r.Y / thh); } int foot = Bottom, x = change(); var z = Whole(); x = Math.Max(full.Left, Math.Min(x, full.Right - z.Width)); bool calm = Motion.Calm;
            for (int i = 0; i < cards.Count; i++) { var c = cards[i]; c.Slide.Set(0); Point p; if (!calm && at.TryGetValue(c, out p) && p.Y == Cell(i).Y / thh) c.Slide.X = p.X - x - Cell(i).X; } Bounds = new Rectangle(x, foot - z.Height, z.Width, z.Height); over = Hit(PointToClient(MousePosition)); Thumbs(); Invalidate(); move.Go();
        }
        // 다른 곳에서 닫힌 창은 빼고, 저장할지 물어보느라 안 닫힌 창은 되돌린다
        protected override void Beat()
        {
            if (++beats % 8 != 0) return; for (int i = leaving.Count - 1; i >= 0; i--) { var c = leaving[i]; bool gone = !IsWindow(c.H) || !Wev.IsWindowVisible(c.H); if (gone) leaving.RemoveAt(i); else if (Environment.TickCount - c.Asked > 1500) { leaving.RemoveAt(i); Back(c); } }
            for (int i = cards.Count - 1; i >= 0; i--) if (!IsWindow(cards[i].H) || !Wev.IsWindowVisible(cards[i].H)) { bool end = cards.Count == 1; Take(i); if (end) return; }
        }
        Rectangle Cell(int i) { return new Rectangle(S(8) + i % cols * tw + (int)Math.Round(cards[i].Slide.X), S(8) + i / cols * thh, tw, thh); } Rectangle Pic(int i) { var r = Cell(i); return new Rectangle(r.X + S(8), r.Y + S(32), r.Width - S(16), r.Height - S(40)); } Rectangle Cross(int i) { var r = Cell(i); return new Rectangle(r.Right - S(30), r.Y + S(5), S(24), S(24)); }
        int Hit(Point p) { int x = p.X - S(8), y = p.Y - S(8); if (x < 0 || y < 0 || x >= cols * tw) return -1; int i = y / thh * cols + x / tw; return i < cards.Count ? i : -1; } // 미끄러지는 중에도 도착할 자리로 친다
        protected override void OnPaint(PaintEventArgs e) { var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; for (int i = 0; i < cards.Count; i++) { var r = Cell(i); var w = cards[i].H; if (i == over || w == front) using (var p = Ui.RoundRect(new RectangleF(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4), 8 * s)) using (var b = new SolidBrush(Color.FromArgb(i == over ? 34 : 16, Theme.Text))) g.FillPath(b, p); TextRenderer.DrawText(g, Win.Title(w), Ui.F(9f), new Rectangle(r.X + S(8), r.Y + S(5), r.Width - S(16) - (i == over ? S(24) : 0), S(24)), Theme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix); if (i == over) using (var f = new Font(Ui.IconFontName, 10 * s, GraphicsUnit.Pixel)) TextRenderer.DrawText(g, "\uE8BB", f, Cross(i), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); } }
        protected override void OnMouseMove(MouseEventArgs e) { int i = Hit(e.Location); if (i != over) { over = i; Invalidate(); } } protected override void OnMouseLeave(EventArgs e) { over = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { int i = Hit(e.Location); if (i < 0) return; if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && Cross(i).Contains(e.Location))) { CloseCard(i); return; } if (e.Button != MouseButtons.Left) return; Win.Activate(cards[i].H); Close(); }
        protected override void OnFormClosed(FormClosedEventArgs e) { foreach (var c in cards) if (c.Th != IntPtr.Zero) DwmUnregisterThumbnail(c.Th); base.OnFormClosed(e); }
    }
}
