// SongDeck: 재생 중인 곡을 작업 표시줄 위젯과 화면 위쪽 창으로 보여 준다 (FluentFlyout 대체)
// 위젯은 탐색기의 작업 표시줄 창 안에 들어가 입력 큐가 연결되므로, SGCtoys 본체가 바빠도 작업 표시줄이 멈추지 않게 화면 스레드를 따로 쓴다.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace SGCtoys
{
    class SongModule : IKeyModule
    {
        public string Id { get { return "Song"; } }
        public string Name { get { return "SongDeck"; } }
        public bool Enabled { get; private set; }
        volatile SongUi ui;

        public void SetEnabled(bool on)
        {
            if (on == Enabled) { var u = ui; if (u != null) u.Post(u.SettingsChanged); return; }
            Enabled = on;
            if (!on) { var u = ui; ui = null; if (u != null) u.Post(u.Quit); return; }
            var t = new Thread(() => { Application.ThreadException += (x, e) => SgcApp.StartLog("song ui error " + e.Exception); /* 스레드마다 따로 달아야 오류 창이 뜨지 않는다 */ try { using (var u = new SongUi()) { ui = u; if (Enabled) Application.Run(u.Context); } } catch (Exception e) { SgcApp.StartLog("song ui: " + e); } }) { IsBackground = true, Name = "SongDeck ui" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        // 보기만 하고 삼키지 않는다
        public bool OnKey(int vk, bool up, bool excluded)
        {
            if (up || excluded) return false; bool media = vk >= 0xB0 && vk <= 0xB3, vol = vk >= 0xAD && vk <= 0xAF;
            if (media || (vol && Settings.Current.SongOnVolume)) { var u = ui; if (u != null) u.Post(() => u.KeyShow(vol)); }
            return false;
        }
    }

    // ---------------- 화면 스레드 ----------------
    class SongUi : IDisposable
    {
        public readonly ApplicationContext Context = new ApplicationContext(); public readonly SongReader Reader; public Song Now; public Bitmap Art, Badge; public OsdTheme Theme = OsdTheme.Current(); public float S;
        readonly Control inv = new Control(); readonly System.Windows.Forms.Timer check = new System.Windows.Forms.Timer { Interval = 1000 };
        SongWidget widget; SongBars bars; SongFlyout flyout; bool dismissed; DateTime pausedAt = DateTime.MinValue; Rectangle start, firstApp; DateTime nextStart; string badgeApp; bool first = true;
        public static Rectangle? TestPlace; // 시험용: 위젯을 놓을 자리 (화면 좌표)

        public SongUi()
        {
            var h = inv.Handle; using (var g = inv.CreateGraphics()) S = g.DpiX / 96f;
            flyout = new SongFlyout(this); check.Tick += delegate { Relayout(); if (Settings.Current.SongWidgetProgress && widget != null && Now != null && Now.Playing) widget.Render(); }; check.Start(); Reader = new SongReader(s => Post(() => Update(s))); Relayout();
        }
        public void Post(Action a) { try { inv.BeginInvoke(a); } catch (InvalidOperationException) { } }
        public void Quit() { Context.ExitThread(); }
        public void Dispose() { DockModule.SongWindows = new IntPtr[0]; if (SgcApp.Instance != null && SgcApp.Instance.Dock != null) Sink(SgcApp.Instance.Dock); Reader.Stop(); check.Dispose(); if (widget != null) widget.Dispose(); if (bars != null) bars.Dispose(); flyout.Dispose(); inv.Dispose(); }

        void Update(Song s)
        {
            string old = Now == null ? null : Now.Key; bool changedSong = s != null && s.Key != old;
            if (s == null || changedSong) { if (Art != null) { Art.Dispose(); Art = null; } }
            if (s != null && s.Art != null) { if (Art != null) Art.Dispose(); Art = s.Art; }
            if (s != null && !s.Playing) { if (Now == null || Now.Playing) pausedAt = DateTime.UtcNow; } if (changedSong) dismissed = false;
            Now = s; if (s == null) { flyout.Close2(); Relayout(); first = false; return; }
            if (s.App != badgeApp) { badgeApp = s.App; Badge = null; string app = s.App; ThreadPool.QueueUserWorkItem(delegate { var b = FindIcon(app); Post(() => { if (badgeApp == app) { Badge = b; Redraw(); } }); }); }
            if (changedSong && !first && s.Playing && Settings.Current.SongOnChange && !flyout.Visible && Free()) flyout.Open(2000);
            first = false; if (widget == null || bars == null || !s.Playing) Relayout(); if (changedSong && widget != null) widget.StartScroll(1500); Redraw();
        }
        void Redraw() { if (widget != null) widget.Render(); if (flyout.Visible) flyout.Invalidate(); }
        static Bitmap FindIcon(string app) // "Spotify.exe", "Chrome", "SpotifyAB.SpotifyMusic_…!Spotify"
        {
            string n = app.Substring(app.LastIndexOf('!') + 1); if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            foreach (var p in Process.GetProcessesByName(n)) using (p) try { var b = AudioMixer.AppIcon(p.MainModule.FileName); if (b != null) lock (b) return new Bitmap(b); } catch { }
            return null;
        }

        public void KeyShow(bool volume) { if (Now != null && (!volume || Now.Playing) && Free()) flyout.Open(3000); }
        public void ToggleFlyout() { if (flyout.Visible) { dismissed = true; flyout.Close2(); } else if (Now != null) { dismissed = false; flyout.Open(3000); } }
        // 전체 화면(게임·영상·발표)일 때와 FluentFlyout이 켜져 있을 때는 스스로 뜨지 않는다
        bool Free() { return !Other() && !FullScreen(); }
        public static bool FullScreen() { int st; return SHQueryUserNotificationState(out st) == 0 && st >= 2 && st <= 4; }
        public bool Stay { get { return Settings.Current.SongAlwaysShow && !dismissed && Now != null && Free(); } }
        public void SettingsChanged() { Reader.Refresh(); if (flyout.Visible) flyout.Open(1500); Relayout(); Redraw(); }
        static bool Other() { var tb = FindWindow("Shell_TrayWnd", null); return tb != IntPtr.Zero && Native.FindWindowEx(tb, IntPtr.Zero, null, "TaskbarWindow") != IntPtr.Zero && TestPlace == null; }

        // 독 옆의 곡 정보가 올라오고 내려가는 동안: 유리판이 그림을 받아 같이 움직인다
        bool up; int turn;
        void Faces(DockModule dock) { var l = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Rectangle, Bitmap>>(); foreach (var c in new TaskbarChild[] { widget, bars }) { var b = c == null ? null : c.Face(); if (b != null) l.Add(new System.Collections.Generic.KeyValuePair<Rectangle, Bitmap>(c.At, b)); } if (l.Count > 0) dock.SongFaces(l); }
        void Rise(DockModule dock, Rectangle r) { if (up) { dock.Song(r, false, null); return; } up = true; int t = ++turn; TaskbarChild.Veil = () => Faces(dock); dock.Song(r, true, () => Post(() => { if (t != turn) return; TaskbarChild.Veil = null; if (widget != null) widget.Reveal(); if (bars != null) bars.Reveal(); dock.SongFaces(null); })); }
        void Sink(DockModule dock) { if (!up) return; up = false; turn++; Faces(dock); TaskbarChild.Veil = null; dock.Song(Rectangle.Empty, false, null); }

        // 시작 버튼 옆 빈자리에 위젯을 맞춘다. 탐색기가 다시 켜지면 새 작업 표시줄에 다시 넣는다
        public void Relayout()
        {
            Theme = OsdTheme.Current(); if (Stay && !flyout.Visible) flyout.Open(3000); var c = Settings.Current; var dock = SgcApp.Instance == null ? null : SgcApp.Instance.Dock; bool free = dock != null && dock.Enabled && TestPlace == null; var tb = free ? IntPtr.Zero : FindWindow("Shell_TrayWnd", null); RECT r; bool want = c.SongWidget && !(c.SongHidePaused && Now != null && !Now.Playing && DateTime.UtcNow > pausedAt.AddSeconds(10)), wantBars = c.SongBars && Now != null && Now.Playing && !FullScreen(); bool show = Now != null && (want || wantBars) && tb != IntPtr.Zero && !Other(); Rectangle at = Rectangle.Empty, ab = Rectangle.Empty;
            if (free) // DockBar를 쓸 때: 독 왼쪽 빈자리에 같은 유리판을 깔고 그 위에
            {
                var room = dock.SongArea(); int bw = c.SongBars ? SongBars.WidthAt(S) : 0, bg = bw > 0 && c.SongWidget ? (int)(8 * S) : 0, h = (int)(40 * S), pad = (int)(12 * S), w = Math.Min(c.SongWidget ? (int)(300 * S) : 0, room.Width - 2 * pad - bg - bw); show = Now != null && (want || wantBars) && !room.IsEmpty && w >= (c.SongWidget ? (int)(160 * S) : 0);
                if (show) { at = new Rectangle(room.X + pad, room.Y + (room.Height - h) / 2, w, h); ab = new Rectangle(want ? at.Right + bg : at.X, at.Y, bw, h); } var pane = show ? new Rectangle(room.X, room.Y, 2 * pad + (want ? w : 0) + (wantBars ? bw : 0) + (want && wantBars ? bg : 0), room.Height) : Rectangle.Empty; if (show) Rise(dock, pane); else Sink(dock);
            }
            else if (Off() && show && GetWindowRect(tb, out r))
            {
                if (DateTime.UtcNow > nextStart) { nextStart = DateTime.UtcNow.AddSeconds(start.IsEmpty ? 3 : 30); ThreadPool.QueueUserWorkItem(delegate { Rectangle x, y; FindButtons(tb, out x, out y); Post(() => { if (x != start || y != firstApp) { start = x; firstApp = y; Relayout(); } }); }); }
                RECT k = r, t = r; var re = Native.FindWindowEx(tb, IntPtr.Zero, "ReBarWindow32", null); var ts = re == IntPtr.Zero ? re : Native.FindWindowEx(re, IntPtr.Zero, "MSTaskSwWClass", null); if (ts != IntPtr.Zero) GetWindowRect(ts, out k); var tn = Native.FindWindowEx(tb, IntPtr.Zero, "TrayNotifyWnd", null); if (tn != IntPtr.Zero) GetWindowRect(tn, out t);
                int bw = c.SongBars ? SongBars.WidthAt(S) : 0, bg = bw > 0 && c.SongWidget ? (int)(8 * S) : 0, full = (c.SongWidget ? (int)(300 * S) : 0) + bg + bw, h = (int)(40 * S), gap = (int)(8 * S), x0 = r.l + (int)(12 * S), limit = firstApp.Width > 0 ? firstApp.Left : k.l; if (start.Width > 0) { if (start.Left - r.l < 150 * S) x0 = start.Right + 2 * gap; else limit = Math.Min(limit, start.Left); }
                int w = Math.Min(full, limit - gap - x0); int least = (c.SongWidget ? (int)(160 * S) : 0) + bg + bw; if (w < least) { w = full; x0 = t.l - w - 2 * gap; } // 왼쪽 정렬이면 트레이 앞에
                w -= bg + bw; at = new Rectangle(x0 - r.l, (r.b - r.t - h) / 2, w, h); if (TestPlace != null) { at = TestPlace.Value; at.Offset(-r.l, -r.t); } ab = new Rectangle(want ? at.Right + bg : at.X, at.Y, bw, h); show = !start.IsEmpty;
            }
            else show = false;
            if (widget != null && (!show || !want || widget.Parent2 != tb || !widget.Alive)) { widget.Dispose(); widget = null; }
            if (bars != null && (!show || !wantBars || bars.Parent2 != tb || !bars.Alive)) { bars.Dispose(); bars = null; }
            if (show && want) { if (widget == null) widget = new SongWidget(this, tb, at); widget.Buddy = bars == null ? IntPtr.Zero : bars.Handle; widget.Put(at); }
            if (show && wantBars) { if (bars == null) bars = new SongBars(this, tb, ab); bars.Buddy = widget == null ? IntPtr.Zero : widget.Handle; bars.Put(ab); }
            if (TaskbarChild.Veil != null) TaskbarChild.Veil(); var sw = new System.Collections.Generic.List<IntPtr>(); if (free && widget != null) sw.Add(widget.Handle); if (free && bars != null) sw.Add(bars.Handle); DockModule.SongWindows = sw.ToArray();
        }
        bool Off() { if (up) { up = false; turn++; TaskbarChild.Veil = null; } return true; } // 독이 꺼지면 원래 작업 표시줄 안으로
        // 시작 버튼과 맨 왼쪽 앱 버튼의 자리 (창 크기로는 실제 버튼 위치를 알 수 없다)
        static void FindButtons(IntPtr tb, out Rectangle start, out Rectangle app)
        {
            start = app = new Rectangle(0, 0, 0, 1); // 못 찾음 (빈 값과 구분)
            try
            {
                foreach (AutomationElement e in AutomationElement.FromHandle(tb).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
                {
                    var b = e.Current.BoundingRectangle; if (b.IsEmpty) continue; var r = new Rectangle((int)b.X, (int)b.Y, (int)b.Width, (int)b.Height);
                    if (e.Current.AutomationId == "StartButton") start = r; else if ((e.Current.ClassName ?? "").Contains("TaskListButton") && (app.Width == 0 || r.Left < app.Left)) app = r;
                }
            }
            catch { }
        }

        // ---- 공통 그리기 ----
        static readonly bool solid = Ui.IconFontName == "Segoe Fluent Icons"; // 채운 모양은 Windows 11 글꼴에만 있다
        public static readonly string Prev = solid ? "\uF8AC" : "\uE892", Play = solid ? "\uF5B0" : "\uE768", Pause = solid ? "\uF8AE" : "\uE769", Next = solid ? "\uF8AD" : "\uE893";
        public void Backdrop(Graphics g, GraphicsPath p, Color baseColor, int alpha) // 앨범 그림을 크게 흐려 배경으로
        {
            using (var b = new SolidBrush(baseColor)) g.FillPath(b, p); if (Art == null) return; var r = p.GetBounds();
            using (var tiny = new Bitmap(4, 3)) using (var soft = new Bitmap(64, 32))
            {
                using (var t = Graphics.FromImage(tiny)) { t.InterpolationMode = InterpolationMode.HighQualityBilinear; t.PixelOffsetMode = PixelOffsetMode.HighQuality; t.DrawImage(Art, new Rectangle(0, 0, 4, 3)); }
                using (var t = Graphics.FromImage(soft)) using (var ia = new System.Drawing.Imaging.ImageAttributes()) { t.InterpolationMode = InterpolationMode.HighQualityBicubic; t.PixelOffsetMode = PixelOffsetMode.HighQuality; ia.SetWrapMode(WrapMode.TileFlipXY); ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha / 255f }); t.DrawImage(tiny, new Rectangle(0, 0, 64, 32), 0, 0, 4, 3, GraphicsUnit.Pixel, ia); }
                using (var tb = new TextureBrush(soft, WrapMode.TileFlipXY)) { tb.TranslateTransform(r.X, r.Y); tb.ScaleTransform(r.Width / 64f, r.Height / 32f); g.FillPath(tb, p); }
            }
        }
        public void Cover(Graphics g, RectangleF r, float round, bool overlay)
        {
            using (var p = Ui.RoundRect(r, round))
            {
                if (Art != null) using (var tb = new TextureBrush(Art, WrapMode.Clamp)) { tb.TranslateTransform(r.X, r.Y); tb.ScaleTransform(r.Width / Art.Width, r.Height / Art.Height); g.FillPath(tb, p); }
                else { using (var b = new SolidBrush(Color.FromArgb(60, Theme.Track))) g.FillPath(b, p); Glyph(g, "\uE8D6", r, r.Height * 0.42f, Theme.Text); }
                if (overlay && Now != null && !Now.Playing) { using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillPath(b, p); Glyph(g, Pause, r, r.Height * 0.45f, Color.White); }
            }
            if (Badge != null) { float z = Math.Max(14 * S, r.Width * 0.3f); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(Badge, r.Right - z * 0.72f, r.Bottom - z * 0.72f, z, z); }
        }
        public static void Glyph(Graphics g, string s, RectangleF r, float px, Color c)
        {
            using (var f = new Font(Ui.IconFontName, px, GraphicsUnit.Pixel)) using (var b = new SolidBrush(c)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip }) g.DrawString(s, f, b, new RectangleF(r.X - r.Width, r.Y - r.Height, r.Width * 3, r.Height * 3), sf);
        }
        public static void Text(Graphics g, string s, RectangleF r, float px, FontStyle st, Color c, StringAlignment al)
        {
            using (var f = new Font(OsdTheme.TextFontName, px, st, GraphicsUnit.Pixel)) using (var b = new SolidBrush(c)) using (var sf = new StringFormat { Alignment = al, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) g.DrawString(s, f, b, r, sf);
        }

        public struct RECT { public int l, t, r, b; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);
    }

    // ---------------- 작업 표시줄 위젯 (투명 배경이라 UpdateLayeredWindow로 그린다) ----------------
    class SongWidget : TaskbarChild
    {
        readonly SongUi u; int hot = -1, down = -1; bool tracking;
        public SongWidget(SongUi u, IntPtr parent, Rectangle at) : base(parent, at, false)
        {
            this.u = u;
            roll.Tick += delegate { Roll(); };
            Render();
        }
        public override void Dispose() { roll.Dispose(); base.Dispose(); }
        // 긴 제목 흐르기: 끝까지 갔다가 잠깐 쉬고 처음으로 (곡이 바뀌거나 마우스를 올렸을 때 한 번)
        readonly System.Windows.Forms.Timer roll = new System.Windows.Forms.Timer { Interval = 33 }; float off, over; DateTime rollAt, endAt;
        public void StartScroll(int delay) { off = 0; endAt = DateTime.MaxValue; if (!Settings.Current.SongWidgetScroll || !Alive) { roll.Stop(); return; } rollAt = DateTime.UtcNow.AddMilliseconds(delay); roll.Start(); }
        void Roll()
        {
            if (DateTime.UtcNow < rollAt) return; if (over <= 0 || DateTime.UtcNow > endAt) { roll.Stop(); off = 0; Render(); return; }
            float n = Math.Min(over, (float)(DateTime.UtcNow - rollAt).TotalSeconds * 30 * u.S); if (n >= over && endAt == DateTime.MaxValue) endAt = DateTime.UtcNow.AddSeconds(1.5); if (n != off) { off = n; Render(); }
        }
        public void Put(Rectangle r)
        {
            bool size = Move(r);
            string k = Ui.TaskbarIsLight().ToString(); if (size || k != look) { look = k; Render(); }
        }
        string look;
        RectangleF Btn(int i) { float z = 26 * u.S; return new RectangleF(at.Width - (3 - i) * (z + u.S) - 5 * u.S, (at.Height - z) / 2, z, z); }

        public void Render()
        {
            var n = u.Now; if (n == null || !Alive) return; float s = u.S; Color fg = u.Theme.Text;
            var bmp = new Bitmap(at.Width, at.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); // Blit이 갖고 정리한다
            {
                using (var g = Graphics.FromImage(bmp)) using (var p = Ui.RoundRect(new RectangleF(0.5f, 0.5f, at.Width - 1, at.Height - 1), 6 * s))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias; bool light = fg.R < 128;
                    u.Backdrop(g, p, light ? Color.FromArgb(hot >= 0 ? 150 : 110, 255, 255, 255) : Color.FromArgb(hot >= 0 ? 36 : 22, 255, 255, 255), 90);
                    float z = at.Height - 8 * s; u.Cover(g, new RectangleF(4 * s, 4 * s, z, z), 4 * s, true);
                    float x = z + 12 * s, w = Btn(0).X - x - 4 * s; bool two = n.Artist.Length > 0;
                    over = 0; var tr = new RectangleF(x, two ? 2 * s : 0, w, two ? 20 * s : at.Height); if (Settings.Current.SongWidgetScroll) using (var f = new Font(OsdTheme.TextFontName, 13 * s, GraphicsUnit.Pixel)) over = g.MeasureString(n.Title, f, 10000, StringFormat.GenericDefault).Width - w;
                    if (off > 0 && over > 0) { g.SetClip(tr); SongUi.Text(g, n.Title, new RectangleF(x - off, tr.Y, w + over + 20 * s, tr.Height), 13 * s, FontStyle.Regular, fg, StringAlignment.Near); g.ResetClip(); }
                    else SongUi.Text(g, n.Title, tr, 13 * s, FontStyle.Regular, fg, StringAlignment.Near); if (two) SongUi.Text(g, n.Artist, new RectangleF(x, 20 * s, w, 17 * s), 11.5f * s, FontStyle.Regular, Color.FromArgb(170, fg), StringAlignment.Near);
                    if (Settings.Current.SongWidgetProgress && n.Length > TimeSpan.Zero)
                    {
                        float v = (float)Math.Min(1, n.Now.TotalSeconds / n.Length.TotalSeconds), bx = x + 2 * s, bl = w - 4 * s;
                        using (var br = new SolidBrush(Color.FromArgb(45, fg))) Ui.FillPill(g, br, new RectangleF(bx, at.Height - 4 * s, bl, 2 * s)); if (v > 0) using (var br = new SolidBrush(u.Theme.Fill)) Ui.FillPill(g, br, new RectangleF(bx, at.Height - 4 * s, Math.Max(2 * s, bl * v), 2 * s));
                    }
                    for (int i = 0; i < 3; i++)
                    {
                        var b = Btn(i); bool can = i == 0 ? n.CanPrev : i == 2 ? n.CanNext : true;
                        if (hot == i + 1 && can) using (var q = Ui.RoundRect(b, 4 * s)) using (var br = new SolidBrush(Color.FromArgb(down == hot ? 50 : 28, fg))) g.FillPath(br, q);
                        SongUi.Glyph(g, i == 0 ? SongUi.Prev : i == 2 ? SongUi.Next : n.Playing ? SongUi.Pause : SongUi.Play, b, 13 * s, can ? fg : Color.FromArgb(80, fg));
                    }
                }
                Blit(bmp);
            }
        }
        int Hit(IntPtr l) { int x = (short)(l.ToInt64() & 0xFFFF), y = (short)((l.ToInt64() >> 16) & 0xFFFF); for (int i = 0; i < 3; i++) if (Btn(i).Contains(x, y)) return i + 1; return x >= 0 && y >= 0 && x < at.Width && y < at.Height ? 0 : -1; }
        void Hot(int h) { if (h != hot) { hot = h; Render(); } }
        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x21: m.Result = (IntPtr)3; return; // MOUSEACTIVATE → NOACTIVATE
                case 0x200: if (!tracking) { var t = new TME { cb = Marshal.SizeOf(typeof(TME)), flags = 2, h = Handle }; TrackMouseEvent(ref t); tracking = true; if (!roll.Enabled) StartScroll(300); } Hot(Hit(m.LParam)); return;
                case 0x2A3: tracking = false; down = -1; Hot(-1); return;
                case 0x201: down = Hit(m.LParam); Render(); return;
                case 0x202:
                    int d = down; down = -1; Render(); if (d < 0 || d != Hit(m.LParam)) return;
                    if (d == 0) u.ToggleFlyout(); else if (d == 1) u.Reader.Prev(); else if (d == 2) u.Reader.PlayPause(); else u.Reader.Next(); return;
                case 0x205: return; // 오른쪽 클릭: 작업 표시줄 메뉴가 뜨지 않게
            }
            base.WndProc(ref m);
        }
        [StructLayout(LayoutKind.Sequential)] struct TME { public int cb, flags; public IntPtr h; public int hover; }
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TME t);
    }

    // ---------------- 화면 위쪽 가운데 창 ----------------
    class SongFlyout : Form
    {
        const int Wd = 380, Ht = 124; readonly SongUi u; int hot = -1; bool seeking, compact; float seekTo; DateTime closeAt; readonly Pressing touch;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 200 }, fade = new System.Windows.Forms.Timer { Interval = 15 };
        public SongFlyout(SongUi u)
        {
            this.u = u; touch = new Pressing(this, Invalidate); FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            tick.Tick += delegate { if (u.Stay || Bounds.Contains(Cursor.Position)) { if (closeAt < DateTime.UtcNow.AddSeconds(1.5)) closeAt = DateTime.UtcNow.AddSeconds(1.5); } else if (DateTime.UtcNow > closeAt) { tick.Stop(); fade.Start(); return; } Invalidate(); };
            fade.Tick += delegate { double o = Opacity - 0.12; if (o <= 0) Close2(); else Opacity = o; };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000080; c.ClassStyle |= 0x20000; return c; } }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } base.WndProc(ref m); }
        public void Close2() { tick.Stop(); fade.Stop(); seeking = false; hot = -1; if (Visible) Hide(); }
        public void Open(int ms)
        {
            BackColor = u.Theme.Background; var h = Handle; compact = Settings.Current.SongCompact; int round = 2; Native.DwmSetWindowAttribute(h, 33, ref round, 4); int border = ColorTranslator.ToWin32(u.Theme.Border); Native.DwmSetWindowAttribute(h, 34, ref border, 4);
            var a = Screen.PrimaryScreen.WorkingArea; int w = (int)(Wd * u.S), ht = (int)((compact ? 68 : Ht) * u.S); var end = DateTime.UtcNow.AddMilliseconds(ms); if (!Visible || end > closeAt) closeAt = end; fade.Stop(); Opacity = 1;
            Bounds = new Rectangle(a.Left + (a.Width - w) / 2, a.Top + (int)(14 * u.S), w, ht); if (!Visible) Show(); Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); tick.Start(); Invalidate();
        }
        // 0 셔플, 1 이전, 2 재생, 3 다음, 4 반복
        RectangleF Btn(int i) { float z = 32 * u.S; if (compact) return i == 0 || i == 4 ? RectangleF.Empty : new RectangleF(ClientSize.Width - 12 * u.S - (4 - i) * (z + 2 * u.S), (ClientSize.Height - z) / 2, z, z); float l = 122 * u.S, w = ClientSize.Width - l - 14 * u.S; return new RectangleF(l + (w - 5 * z - 4 * 8 * u.S) / 2 + i * (z + 8 * u.S), 55 * u.S, z, z); }
        RectangleF Bar { get { float l = 122 * u.S; return new RectangleF(l + 36 * u.S, 101 * u.S, ClientSize.Width - l - 14 * u.S - 72 * u.S, 4 * u.S); } }
        bool Can(int i) { var n = u.Now; return n != null && (i == 0 ? n.CanShuffle : i == 1 ? n.CanPrev : i == 3 ? n.CanNext : i == 4 ? n.CanRepeat : true); }
        static string T(TimeSpan t) { return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var n = u.Now; float s = u.S; Color fg = u.Theme.Text; g.Clear(u.Theme.Background); if (n == null) return; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var p = new GraphicsPath()) { p.AddRectangle(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height)); u.Backdrop(g, p, u.Theme.Background, 70); }
            float x = 122 * s, w = ClientSize.Width - x - 12 * s;
            if (compact) { u.Cover(g, new RectangleF(10 * s, 10 * s, 48 * s, 48 * s), 5 * s, false); x = 70 * s; w = Btn(1).X - x - 4 * s; SongUi.Text(g, n.Title, new RectangleF(x, 13 * s, w, 22 * s), 14 * s, FontStyle.Bold, fg, StringAlignment.Near); SongUi.Text(g, n.Artist, new RectangleF(x, 34 * s, w, 18 * s), 12 * s, FontStyle.Regular, Color.FromArgb(180, fg), StringAlignment.Near); }
            else { u.Cover(g, new RectangleF(14 * s, 14 * s, 96 * s, 96 * s), 6 * s, false); SongUi.Text(g, n.Title, new RectangleF(x, 10 * s, w, 24 * s), 15 * s, FontStyle.Bold, fg, StringAlignment.Center); SongUi.Text(g, n.Artist, new RectangleF(x, 33 * s, w, 19 * s), 12.5f * s, FontStyle.Regular, Color.FromArgb(180, fg), StringAlignment.Center); }
            for (int i = compact ? 1 : 0; i < (compact ? 4 : 5); i++)
            {
                var b = Btn(i); bool on = (i == 0 && n.Shuffle) || (i == 4 && n.Repeat > 0); float px = touch.At(i); if ((hot == i || px > 0) && Can(i)) using (var q = Ui.RoundRect(Pressing.Shrink(b, px, s), 6 * s)) using (var br = new SolidBrush(Color.FromArgb((int)(28 + 26 * px), fg))) g.FillPath(br, q);
                SongUi.Glyph(g, i == 0 ? "\uE8B1" : i == 1 ? SongUi.Prev : i == 2 ? (n.Playing ? SongUi.Pause : SongUi.Play) : i == 3 ? SongUi.Next : n.Repeat == 1 ? "\uE8ED" : "\uE8EE", b, (i == 2 ? 19 : 15) * s, !Can(i) ? Color.FromArgb(70, fg) : on ? u.Theme.Fill : fg);
            }
            if (compact || n.Length <= TimeSpan.Zero) return; var bar = Bar; var now = seeking ? TimeSpan.FromTicks((long)(n.Length.Ticks * (double)seekTo)) : n.Now; float v = (float)Math.Min(1, now.TotalSeconds / n.Length.TotalSeconds);
            using (var b = new SolidBrush(Color.FromArgb(90, u.Theme.Track))) Ui.FillPill(g, b, bar); using (var b = new SolidBrush(u.Theme.Fill)) { Ui.FillPill(g, b, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * v), bar.Height)); if (hot == 9 || seeking) g.FillEllipse(b, bar.X + bar.Width * v - 6 * s, bar.Y - 4 * s, 12 * s, 12 * s); }
            var sub = Color.FromArgb(180, fg); SongUi.Text(g, T(now), new RectangleF(x - 6 * s, bar.Y - 8 * s, 40 * s, 20 * s), 11 * s, FontStyle.Regular, sub, StringAlignment.Center); SongUi.Text(g, T(n.Length), new RectangleF(bar.Right + 2 * s, bar.Y - 8 * s, 40 * s, 20 * s), 11 * s, FontStyle.Regular, sub, StringAlignment.Center);
        }
        int Hit(Point p) { for (int i = 0; i < 5; i++) if (Btn(i).Contains(p)) return i; var b = Bar; b.Inflate(4 * u.S, 9 * u.S); return !compact && u.Now != null && u.Now.CanSeek && b.Contains(p) ? 9 : -1; }
        void SeekAt(int x) { var b = Bar; seekTo = Math.Max(0, Math.Min(1, (x - b.X) / b.Width)); }
        protected override void OnMouseMove(MouseEventArgs e) { if (seeking) SeekAt(e.X); int h = Hit(e.Location); touch.Move(h); if (h != hot || seeking) { hot = h; Cursor = h >= 0 && (h == 9 || Can(h)) ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { int d = Hit(e.Location); if (e.Button == MouseButtons.Left && d >= 0 && d < 9) touch.Down(d); if (e.Button == MouseButtons.Left && d == 9) { seeking = true; SeekAt(e.X); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            var n = u.Now; if (n == null || e.Button != MouseButtons.Left) return;
            if (seeking) { seeking = false; var t = TimeSpan.FromTicks((long)(n.Length.Ticks * (double)seekTo)); n.Position = t; n.At = DateTime.UtcNow; u.Reader.Seek(t); Invalidate(); return; }
            int h = Hit(e.Location); if (!touch.Up(h) || h < 0 || h == 9 || !Can(h)) return;
            if (h == 0) u.Reader.SetShuffle(!n.Shuffle); else if (h == 1) u.Reader.Prev(); else if (h == 2) u.Reader.PlayPause(); else if (h == 3) u.Reader.Next(); else u.Reader.SetRepeat(n.Repeat == 0 ? 2 : n.Repeat == 2 ? 1 : 0);
        }
        protected override void Dispose(bool d) { if (d) { tick.Dispose(); fade.Dispose(); } base.Dispose(d); }
    }
}
