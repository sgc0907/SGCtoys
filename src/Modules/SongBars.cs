// SongDeck의 소리 막대: 나는 소리를 주파수별로 나눠 작업 표시줄에 막대로 그린다. 재생 중일 때만 돈다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    // 소리를 받아 막대 높이(0~1)로 바꾸는 스레드
    class SongSpectrum
    {
        public const int Bars = 15, N = 4096; volatile bool stop; readonly Action<float[]> got;
        public SongSpectrum(Action<float[]> got) { this.got = got; var t = new Thread(Run) { IsBackground = true, Name = "SongDeck bars" }; t.SetApartmentState(ApartmentState.MTA); t.Start(); }
        public void Stop() { stop = true; }
        void Run()
        {
            var tap = new AudioTap(true); var ring = new float[N]; var level = new float[Bars]; long t0 = AudioFeeder.Now, done = 0; bool quiet = false;
            try
            {
                while (!stop)
                {
                    Thread.Sleep(33); tap.Poll(t0); long target = (AudioFeeder.Now - t0) * AudioTap.Rate / 10000000 - 1440; int n = (int)(target - done); if (n <= 0) continue;
                    var mix = new float[n * 2]; tap.Mix(done, n, mix); done = target;
                    int keep = Math.Max(0, N - n); Array.Copy(ring, N - keep, ring, 0, keep); for (int i = keep; i < N; i++) { int k = n - (N - i); ring[i] = (mix[k * 2] + mix[k * 2 + 1]) / 2; }
                    var v = Levels(ring); bool any = false; for (int i = 0; i < Bars; i++) { level[i] = Math.Max(v[i], level[i] - 0.07f); if (level[i] < 0.005f) level[i] = 0; else any = true; }
                    if (any || !quiet) got((float[])level.Clone()); quiet = !any; // 조용하면 다시 그리지 않는다
                }
            }
            catch (Exception e) { SgcApp.StartLog("song bars: " + e.Message); }
            tap.Close();
        }
        // 60Hz~14kHz를 15칸으로. 높은 음은 원래 작게 들리므로 칸마다 조금씩 올려 준다
        public static float[] Levels(float[] x)
        {
            var re = new double[N]; var im = new double[N]; for (int i = 0; i < N; i++) re[i] = x[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N)); Fft(re, im);
            var o = new float[Bars]; for (int b = 0; b < Bars; b++)
            {
                double f0 = 60 * Math.Pow(14000 / 60.0, b / (double)Bars), f1 = 60 * Math.Pow(14000 / 60.0, (b + 1) / (double)Bars); int lo = (int)Math.Round(f0 * N / AudioTap.Rate), hi = Math.Max(lo + 1, (int)Math.Round(f1 * N / AudioTap.Rate)); double m = 0;
                for (int k = lo; k < hi; k++) m = Math.Max(m, re[k] * re[k] + im[k] * im[k]);
                double db = m <= 0 ? -200 : 10 * Math.Log10(m) + 20 * Math.Log10(4.0 / N); o[b] = (float)Math.Max(0, Math.Min(1, (db + 58 + b * 1.6) / 50));
            }
            return o;
        }
        static void Fft(double[] re, double[] im)
        {
            int n = re.Length; for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
            for (int len = 2; len <= n; len <<= 1)
            {
                double a = -2 * Math.PI / len, wr = Math.Cos(a), wi = Math.Sin(a); int h = len / 2;
                for (int i = 0; i < n; i += len) { double cr = 1, ci = 0; for (int k = i; k < i + h; k++) { double xr = re[k + h] * cr - im[k + h] * ci, xi = re[k + h] * ci + im[k + h] * cr; re[k + h] = re[k] - xr; im[k + h] = im[k] - xi; re[k] += xr; im[k] += xi; double t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t; } }
            }
        }
    }

    // 작업 표시줄 안에 들어가는 투명 창의 공통 부분
    abstract class TaskbarChild : NativeWindow, IDisposable
    {
        public readonly IntPtr Parent2; public IntPtr Buddy; protected Rectangle at;
        public bool Alive { get { return Handle != IntPtr.Zero && IsWindow(Handle); } }
        protected TaskbarChild(IntPtr parent, Rectangle at, bool through)
        {
            Parent2 = parent; this.at = at;
            CreateHandle(new CreateParams { Caption = "SongDeck", Parent = parent, X = at.X, Y = at.Y, Width = at.Width, Height = at.Height, Style = parent == IntPtr.Zero ? unchecked((int)0x90000000) /*독 옆에 따로 뜰 때: POPUP|VISIBLE*/ : unchecked((int)0x54000000) /*CHILD|VISIBLE|CLIPSIBLINGS*/, ExStyle = 0x08080080 /*NOACTIVATE|LAYERED|TOOLWINDOW*/ | (parent == IntPtr.Zero ? 8 : 0) | (through ? 0x20 : 0) /*TRANSPARENT: 클릭 통과*/ });
        }
        // 창 클래스에 포인터가 없어서 정해 주지 않으면 켜질 때의 모래시계가 그대로 남는다
        protected override void WndProc(ref Message m) { if (m.Msg == 0x20 /*SETCURSOR*/) { Cursor.Current = Cursors.Arrow; m.Result = (IntPtr)1; return; } base.WndProc(ref m); }
        public virtual void Dispose() { if (last != null) { last.Dispose(); last = null; } if (Alive) DestroyHandle(); else ReleaseHandle(); }
        protected bool Move(Rectangle r) // 크기가 바뀌면 true
        {
            bool size = r.Size != at.Size; if (Parent2 == IntPtr.Zero) { if (r != at) { at = r; Native.SetWindowPos(Handle, new IntPtr(-1), r.X, r.Y, r.Width, r.Height, 0x10); } return size; } var prev = GetWindow(Handle, 3 /*HWNDPREV*/);
            if (r != at || (prev != IntPtr.Zero && prev != Buddy)) { at = r; Native.SetWindowPos(Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x10 /*NOACTIVATE*/); } return size;
        }
        // 독 옆에서 올라오고 내려가는 동안에는 유리판이 대신 그린다. 그때는 창에 올리지 않고 그림만 갖고 있다가 알린다
        public static Action Veil; public static bool Held; /*큰 판이 떠 있는 동안에는 화면에 올리지 않고 그림만 갖고 있는다*/ public void Shown(bool on) { if (!Alive) return; if (on) Reveal(); else using (var b = new Bitmap(at.Width, at.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb)) Put1(b); } Bitmap last; public Rectangle At { get { return at; } } public Bitmap Face() { return last == null ? null : (Bitmap)last.Clone(); } public void Reveal() { if (Alive && last != null) Put1(last); }
        protected void Blit(Bitmap bmp) { if (last != null) last.Dispose(); last = bmp; if (Held && Parent2 == IntPtr.Zero) return; if (Veil != null && Parent2 == IntPtr.Zero) Veil(); else Put1(bmp); }
        void Put1(Bitmap bmp)
        {
            IntPtr sc = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(sc), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, hb);
            try { var sz = new SZ { x = at.Width, y = at.Height }; var zero = new SZ(); var bf = new BLEND { alpha = 255, fmt = 1 }; UpdateLayeredWindow(Handle, sc, IntPtr.Zero, ref sz, dc, ref zero, 0, ref bf, 2); }
            finally { SelectObject(dc, old); DeleteObject(hb); DeleteDC(dc); ReleaseDC(IntPtr.Zero, sc); }
        }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int x, y; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, fmt; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr pos, ref SZ size, IntPtr src, ref SZ srcPos, int key, ref BLEND b, int flags);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    }

    class SongBars : TaskbarChild
    {
        readonly SongUi u; readonly SongSpectrum sp; public float[] Level = new float[SongSpectrum.Bars]; bool gone;
        public static int WidthAt(float s) { return (int)((SongSpectrum.Bars * 5 + 1) * s); }
        public SongBars(SongUi u, IntPtr parent, Rectangle at) : base(parent, at, true) { this.u = u; Render(); sp = new SongSpectrum(v => u.Post(() => { if (gone) return; Level = v; Render(); })); }
        public override void Dispose() { gone = true; sp.Stop(); base.Dispose(); }
        public void Put(Rectangle r) { if (Move(r)) Render(); }
        void Render()
        {
            if (!Alive) return; float s = u.S, h = at.Height - (Parent2 == IntPtr.Zero ? 16 : 6) * s; bool mid = Settings.Current.SongBarsCentered;
            var bmp = new Bitmap(at.Width, at.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); // Blit이 갖고 정리한다
            {
                using (var g = Graphics.FromImage(bmp)) using (var b = new SolidBrush(Parent2 == IntPtr.Zero && DockModule.SongInk != 0 ? Color.FromArgb(215, Color.FromArgb(DockModule.SongInk)) : u.Theme.Fill))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; for (int i = 0; i < Level.Length; i++) { float z = Math.Max(3 * s, h * Level[i]); Ui.FillPill(g, b, new RectangleF((1 + i * 5) * s, mid ? (at.Height - z) / 2 : at.Height - (Parent2 == IntPtr.Zero ? 8 : 3) * s - z, 3 * s, z)); }
                }
                Blit(bmp);
            }
        }
    }
}
