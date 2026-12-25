// 화면 캡처 (Snipaste의 "캡처하고 바로 복사" 대체)
// F1 → 화면을 멈춰 어둡게 덮고, 드래그한 영역(또는 클릭한 창)을 클립보드에 복사한다.
// 공유 키보드 훅으로 F1을 받으므로 제외 프로그램(게임 등)이 앞에 있으면 F1을 그대로 넘긴다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SGCtoys
{
    class CaptureModule : IKeyModule
    {
        public string Id { get { return "Capture"; } }
        public string Name { get { return "SnapClip"; } }
        public bool Enabled { get; private set; }

        const int VK_F1 = 0x70, VK_ESCAPE = 0x1B;
        readonly Control ui;
        CaptureOverlay overlay;
        bool f1Down;

        public CaptureModule(Control ui) { this.ui = ui; }

        public void SetEnabled(bool on) { Enabled = on; }

        public bool OnKey(int vk, bool up, bool excluded)
        {
            // 캡처 중에는 Esc로 취소 (오버레이에 포커스가 없어도 동작하도록 훅에서 처리)
            if (vk == VK_ESCAPE && overlay != null)
            {
                if (!up) ui.BeginInvoke((Action)(() => { if (overlay != null) overlay.Cancel(); }));
                return true;
            }
            if (Windows(vk, up, excluded)) return true;
            if (vk != VK_F1) return false;
            if (up) { bool was = f1Down; f1Down = false; return was; }
            if (excluded || Out.Down(VK.LCONTROL) || Out.Down(VK.RCONTROL) || Out.Down(VK.LMENU) || Out.Down(VK.RMENU)
                || Out.Down(VK.LSHIFT) || Out.Down(VK.RSHIFT) || Out.Down(VK.LWIN) || Out.Down(VK.RWIN))
                return false;
            if (!f1Down) ui.BeginInvoke((Action)Start); // 길게 눌러 자동 반복돼도 한 번만
            f1Down = true;
            return true;
        }

        // Windows 캡처 도구(Win+Shift+S 캡처, T 텍스트 추출, R 녹화)가 뜨지 않게 삼킨다. 'ㅆ'(Shift+T)을 치다 Win이 같이 눌리면 화면이 덮이던 것
        int blocked;
        bool Windows(int vk, bool up, bool excluded)
        {
            if (vk != 'S' && vk != 'T' && vk != 'R') return false;
            if (up) { if (blocked != vk) return false; blocked = 0; return true; }
            if (blocked == vk) return true; // 길게 눌러 반복되는 동안
            bool l = Out.Down(VK.LWIN), r = Out.Down(VK.RWIN);
            if (excluded || !Settings.Current.CaptureBlockWindows || !(l || r) || !(Out.Down(VK.LSHIFT) || Out.Down(VK.RSHIFT))
                || Out.Down(VK.LCONTROL) || Out.Down(VK.RCONTROL) || Out.Down(VK.LMENU) || Out.Down(VK.RMENU)) return false;
            blocked = vk;
            Worker.Enqueue(() => { Out.Key(0xE8, false); Out.Key(0xE8, true); }); // Win을 뗄 때 시작 메뉴가 열리지 않게
            string why = "windows capture blocked: " + (l ? "LWin " : "") + (r ? "RWin " : "") + (Out.Down(VK.LSHIFT) ? "LShift " : "") + (Out.Down(VK.RSHIFT) ? "RShift " : "") + (char)vk;
            ui.BeginInvoke((Action)(() => SgcApp.StartLog(why))); // 어느 Win 키 때문인지 남긴다
            return true;
        }

        public void Start()
        {
            if (overlay != null) return;
            overlay = new CaptureOverlay();
            overlay.FormClosed += delegate { overlay = null; };
            overlay.Show();
            overlay.Focus();
            Win.Activate(overlay.Handle);
        }
    }

    class CaptureOverlay : Form
    {
        readonly Bitmap shot;      // 멈춘 화면
        readonly Bitmap dimmed;    // 어둡게 덮은 화면
        readonly Rectangle virt;   // 전체 화면 영역(화면 좌표)
        readonly List<Rectangle> windows = new List<Rectangle>(); // 클라이언트 좌표, 위에 있는 창부터

        Point dragStart;
        bool dragging, moved;
        Rectangle sel = Rectangle.Empty;   // 클라이언트 좌표
        Rectangle hover = Rectangle.Empty; // 마우스 아래 창
        Point mouse;
        readonly Font labelFont = Ui.F(9f);
        readonly Action<Rectangle> picked; // 있으면 복사하지 않고 고른 영역(화면 좌표)만 알려 준다 (RecDeck). 한 모니터 안으로 제한

        public CaptureOverlay(Action<Rectangle> picked = null)
        {
            this.picked = picked;
            virt = SystemInformation.VirtualScreen;
            shot = new Bitmap(virt.Width, virt.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(shot))
                try { g.CopyFromScreen(virt.Left, virt.Top, 0, 0, virt.Size, CopyPixelOperation.SourceCopy); }
                catch (System.ComponentModel.Win32Exception) { } // 잠금 화면 등에서는 읽을 수 없다
            dimmed = new Bitmap(shot);
            using (var g = Graphics.FromImage(dimmed))
            using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                g.FillRectangle(b, 0, 0, virt.Width, virt.Height);
            CollectWindows();

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = virt;
            TopMost = true;
            Cursor = Cursors.Cross;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            mouse = PointToClientVirt(Control.MousePosition);
            UpdateHover();
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /*TOOLWINDOW*/; return cp; }
        }

        Point PointToClientVirt(Point screen) { return new Point(screen.X - virt.Left, screen.Y - virt.Top); }

        // 보이는 최상위 창들의 실제 테두리(그림자 제외) 수집
        void CollectWindows()
        {
            Native.EnumWindows((h, l) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out cloaked, 4) == 0 && cloaked != 0) return true;
                RECTW r;
                if (DwmGetWindowAttribute(h, 9 /*DWMWA_EXTENDED_FRAME_BOUNDS*/, out r, Marshal.SizeOf(typeof(RECTW))) != 0) return true;
                var rect = Rectangle.FromLTRB(r.l - virt.Left, r.t - virt.Top, r.r - virt.Left, r.b - virt.Top);
                if (rect.Width < 8 || rect.Height < 8) return true;
                windows.Add(rect);
                return true;
            }, IntPtr.Zero);
        }

        void UpdateHover()
        {
            hover = Rectangle.Empty;
            foreach (var w in windows)
                if (w.Contains(mouse)) { hover = Rectangle.Intersect(w, Limit(mouse)); break; }
        }

        // 고를 수 있는 범위 (클라이언트 좌표): 캡처는 전체 화면, 녹화는 그 점이 있는 모니터
        Rectangle Limit(Point p)
        {
            if (picked == null) return new Rectangle(Point.Empty, virt.Size);
            var m = Screen.FromPoint(new Point(p.X + virt.Left, p.Y + virt.Top)).Bounds; m.Offset(-virt.Left, -virt.Top); return m;
        }

        public void Cancel() { Close(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Cancel();
            else if (e.KeyCode == Keys.Enter && picked != null) Finish(Limit(mouse));
            else if (e.KeyCode == Keys.Enter && !sel.IsEmpty) Finish(sel);
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Cancel(); return; }
            if (e.Button != MouseButtons.Left) return;
            dragging = true; moved = false;
            dragStart = e.Location;
            sel = Rectangle.Empty;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var old = DirtyRect();
            mouse = e.Location;
            if (dragging)
            {
                if (!moved && (Math.Abs(e.X - dragStart.X) > 3 || Math.Abs(e.Y - dragStart.Y) > 3)) moved = true;
                if (moved) sel = Rectangle.Intersect(Normalize(dragStart, e.Location), Limit(dragStart));
            }
            else UpdateHover();
            var now = DirtyRect();
            Invalidate(Rectangle.Union(old, now));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !dragging) return;
            dragging = false;
            var r = moved ? sel : hover;
            if (r.Width < 2 || r.Height < 2) { sel = Rectangle.Empty; Invalidate(); return; }
            Finish(r);
        }

        static Rectangle Normalize(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
        }

        // 다시 그려야 하는 영역 (선택 영역 + 테두리 + 크기 표시)
        Rectangle DirtyRect()
        {
            var r = dragging && moved ? sel : hover;
            if (r.IsEmpty) return new Rectangle(mouse.X - 2, mouse.Y - 2, 4, 4);
            r.Inflate(4, 4);
            return Rectangle.Union(r, LabelRect(r));
        }

        Rectangle LabelRect(Rectangle r)
        {
            var size = TextRenderer.MeasureText(r.Width + " × " + r.Height, labelFont);
            int w = size.Width + 12, h = size.Height + 6;
            int y = r.Top - h - 6 >= 0 ? r.Top - h - 6 : r.Top + 6;
            return new Rectangle(r.Left, y, w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.DrawImage(dimmed, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            var r = dragging && moved ? sel : hover;
            if (r.IsEmpty) { PaintHint(g); return; }
            g.DrawImage(shot, r, r, GraphicsUnit.Pixel);
            using (var pen = new Pen(Ui.AccentOnDark, 2f) { Alignment = PenAlignment.Inset })
                g.DrawRectangle(pen, r);

            PaintHint(g);
            var lr = LabelRect(r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Color.FromArgb(220, 0x20, 0x20, 0x20)))
            using (var p = Ui.RoundRect(lr, 4))
                g.FillPath(b, p);
            TextRenderer.DrawText(g, (r.Width) + " × " + (r.Height), labelFont, lr, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        // 녹화용일 때 각 모니터 위쪽에 안내
        void PaintHint(Graphics g)
        {
            if (picked == null) return; const string s = "녹화할 영역을 끌거나 창을 클릭하세요  ·  Enter 모니터 전체  ·  Esc 취소";
            var z = TextRenderer.MeasureText(s, labelFont);
            foreach (var sc in Screen.AllScreens)
            {
                var r = new Rectangle(sc.Bounds.Left - virt.Left + (sc.Bounds.Width - z.Width - 24) / 2, sc.Bounds.Top - virt.Top + 24, z.Width + 24, z.Height + 12);
                using (var b = new SolidBrush(Color.FromArgb(0x20, 0x20, 0x20))) g.FillRectangle(b, r);
                TextRenderer.DrawText(g, s, labelFont, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        void Finish(Rectangle r)
        {
            r = Rectangle.Intersect(r, new Rectangle(Point.Empty, virt.Size));
            if (picked != null) { Close(); r.Offset(virt.Left, virt.Top); picked(r); return; }
            using (var crop = shot.Clone(r, PixelFormat.Format32bppArgb))
                CopyToClipboard(crop);
            Close();
        }

        // 일반 이미지 형식 + PNG 형식을 같이 넣는다 (PNG를 선호하는 앱 대비)
        static void CopyToClipboard(Bitmap bmp)
        {
            var data = new DataObject();
            data.SetData(DataFormats.Bitmap, true, bmp);
            var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            data.SetData("PNG", false, ms);
            for (int i = 0; i < 5; i++)
            {
                try { Clipboard.SetDataObject(data, true); return; }
                catch (ExternalException) { System.Threading.Thread.Sleep(50); } // 다른 프로그램이 클립보드를 잡고 있으면 재시도
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            shot.Dispose(); dimmed.Dispose();
            base.OnFormClosed(e);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECTW { public int l, t, r, b; }
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECTW val, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);
    }
}
