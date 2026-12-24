// GlassLook: SGCtoys의 모든 유리판이 거쳐 가는 투명도, 흐림, 테두리 빛. 꺼 두면 만들 때 정한 값 그대로
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SGCtoys
{
    static class GlassLook
    {
        static bool On { get { var c = Settings.Current; return c != null && c.GlassLookEnabled; } }
        public static string Key { get { var c = Settings.Current; return On ? c.GlassClear + "," + c.GlassBlur + "," + c.GlassRim : ""; } }
        // 50이 원래 값. 0이면 불투명, 100이면 거의 그대로 비친다
        public static float Keep(float k) { if (!On || k <= 0) return k; float p = Settings.Current.GlassClear / 100f; return p <= .5f ? k * p * 2 : k + (.92f - k) * (p - .5f) * 2; }
        public static float Pull { get { return !On ? .85f : .85f - Math.Max(0, Settings.Current.GlassClear - 50) / 50f * .20f; } } // 투명해질수록 밝기를 덜 묶는다. 글자가 묻히지 않게 끝까지 풀지는 않는다
        public static float Sharp { get { return On ? 1 - Settings.Current.GlassBlur / 100f : 0; } }
        public static float Rim(float r) { return On ? r * Settings.Current.GlassRim / 50f : r; }
    }

    // 값 하나를 끌어서 고르는 막대. 끄는 동안 Moved, 놓으면 Done
    class SoftSlider : Control
    {
        readonly int min, max, home; int v; bool held, over; public event Action<int> Moved; public event Action Done; readonly Spring grip = new Spring(); readonly Motion move; float K { get { return DeviceDpi1 / 96f; } } readonly float DeviceDpi1;
        public SoftSlider(int min, int max, int home)
        {
            this.min = min; this.max = max; this.home = home; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true); using (var g = Graphics.FromHwnd(IntPtr.Zero)) DeviceDpi1 = g.DpiX; Size = new Size((int)(260 * K), (int)(30 * K)); Font = Ui.F(9.5f); BackColor = Ui.Card; TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Slider; move = new Motion(this, dt => { grip.Step(dt, grip.T > 0 ? .10f : .24f, .01f); Invalidate(); return !grip.Still; });
        }
        public int Value { get { return v; } } public void SetSilently(int x) { v = Math.Max(min, Math.Min(max, x)); AccessibleDescription = v + "%"; Invalidate(); }
        float R1 { get { return 9 * K; } } float X0 { get { return R1 + 2; } } float X1 { get { return Width - 52 * K - R1; } } float At(int x) { return X0 + (X1 - X0) * (x - min) / (max - min); }
        void To(int x) { x = Math.Max(min, Math.Min(max, x)); if (x == v) return; SetSilently(x); if (Moved != null) Moved(v); }
        void Drag(int px) { float raw = min + (px - X0) / (X1 - X0) * (max - min); int x = (int)Math.Round(raw); if (Math.Abs(At(home) - px) < 5 * K) x = home; To(x); } // 원래 값 근처에서는 거기에 붙는다
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; Focus(); held = true; grip.T = 1; move.Go(); Drag(e.X); } protected override void OnMouseMove(MouseEventArgs e) { if (held) Drag(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { if (!held) return; held = false; grip.T = 0; move.Go(); if (Done != null) Done(); } protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); } protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { To(home); if (Done != null) Done(); } protected override void OnGotFocus(EventArgs e) { Invalidate(); } protected override void OnLostFocus(EventArgs e) { Invalidate(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { int d = e.KeyCode == Keys.Right || e.KeyCode == Keys.Up ? 1 : e.KeyCode == Keys.Left || e.KeyCode == Keys.Down ? -1 : e.KeyCode == Keys.PageUp ? 10 : e.KeyCode == Keys.PageDown ? -10 : 0; if (d == 0) return; e.Handled = true; To(v + d); } protected override void OnKeyUp(KeyEventArgs e) { if (Done != null) Done(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Ui.Card); g.SmoothingMode = SmoothingMode.AntiAlias; float y = Height / 2f, t = 4 * K, x = At(v), r = R1 - 1.5f * K + (over ? K : 0) - 1.2f * K * grip.X; using (var b = new SolidBrush(Ui.Mix(Ui.Card, Ui.Text, .16f))) { Ui.FillPill(g, b, new RectangleF(X0, y - t / 2, X1 - X0, t)); g.FillRectangle(b, At(home) - K / 2, y + 7 * K, K, 4 * K); } using (var b = new SolidBrush(Ui.Accent)) { Ui.FillPill(g, b, new RectangleF(X0, y - t / 2, Math.Max(t, x - X0), t)); }
            using (var b = new SolidBrush(Ui.Mix(Ui.Card, Color.White, Ui.Dark ? .85f : 1))) g.FillEllipse(b, x - r, y - r, r * 2, r * 2); using (var p = new Pen(Focused ? Ui.Accent : Ui.Mix(Ui.Card, Ui.Text, .28f), Focused ? 1.6f * K : 1)) g.DrawEllipse(p, x - r, y - r, r * 2, r * 2);
            TextRenderer.DrawText(g, v + "%", Font, new Rectangle((int)(Width - 50 * K), 0, (int)(50 * K), Height), Ui.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
