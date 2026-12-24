// SongDeck: 재생 중인 곡을 작업 표시줄 위젯과 화면 위쪽 창으로 보여 준다 (FluentFlyout 대체)
// 위젯은 탐색기의 작업 표시줄 창 안에 들어가 입력 큐가 연결되므로, SGCtoys 본체가 바빠도 작업 표시줄이 멈추지 않게 화면 스레드를 따로 쓴다.
using System;
using System.Collections.Generic;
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
            if (on) SpotifyLike.Set(Settings.Current.SongLike); if (on == Enabled) { var u = ui; if (u != null) u.Post(u.SettingsChanged); return; }
            Enabled = on; if (!on) SpotifyLike.Set(false);
            if (!on) { var u = ui; ui = null; if (u != null) u.Post(u.Quit); return; }
            var t = new Thread(() => { Application.ThreadException += (x, e) => SgcApp.StartLog("song ui error " + e.Exception); /* 스레드마다 따로 달아야 오류 창이 뜨지 않는다 */ try { using (var u = new SongUi()) { ui = u; if (Enabled) Application.Run(u.Context); } } catch (Exception e) { SgcApp.StartLog("song ui: " + e); } }) { IsBackground = true, Name = "SongDeck ui" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        int wide; public void Restyle() { int w = Settings.Current.SongWidth; var u = ui; if (w == wide || u == null) return; wide = w; u.Post(u.Relayout); } // 막대를 끄는 동안 바로 따라온다
        public void Clicked(Point p) { var u = ui; if (u != null && u.Big) u.Post(() => u.Clicked(p)); }
        public void Mouse(int what) { var u = ui; if (u != null) u.Post(() => u.Remote(what)); } // SongMouse가 부른다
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
        SongWidget widget; SongBars bars; SongFlyout flyout; SongBloom bloom; bool dismissed, settled, opening; int later; public float Angle; public readonly Spring Turn = new Spring(); /*CD가 도는 각도와 빠르기. 작은 판과 큰 판이 이어받는다*/ public const float Speed = 50; /*재생 중에 1초에 도는 각도. 멈추면 관성으로 천천히 선다*/ DateTime pausedAt = DateTime.MinValue; Rectangle start, firstApp; DateTime nextStart; string badgeApp; bool first = true;
        public static Rectangle? TestPlace; // 시험용: 위젯을 놓을 자리 (화면 좌표)

        public SongUi()
        {
            var h = inv.Handle; using (var g = inv.CreateGraphics()) S = g.DpiX / 96f;
            DockModule.SongInked = () => Post(Redraw); flyout = new SongFlyout(this); bloom = new SongBloom(this); check.Tick += delegate { Relayout(); if (Settings.Current.SongWidgetProgress && widget != null && Now != null && Now.Playing) widget.Render(); }; check.Start(); Reader = new SongReader(s => Post(() => Update(s))); Relayout(); liked = () => Post(Redraw); SpotifyLike.Changed += liked;
        }
        public void Post(Action a) { try { inv.BeginInvoke(a); } catch (InvalidOperationException) { } }
        public void Quit() { Context.ExitThread(); }
        public void Dispose() { SpotifyLike.Changed -= liked; SpotifyLike.Watch(null); DockModule.SongInked = null; SongMouse.Corner = Rectangle.Empty; DockModule.SongWindows = new IntPtr[0]; if (SgcApp.Instance != null && SgcApp.Instance.Dock != null) Sink(SgcApp.Instance.Dock); Reader.Stop(); check.Dispose(); holdEnd.Dispose(); SongMouse.Idle = Rectangle.Empty; if (widget != null) widget.Dispose(); if (bars != null) bars.Dispose(); flyout.Dispose(); bloom.Dispose(); inv.Dispose(); }

        // 좋아요: Spotify 창에서 지금 보이는 곡의 좋아요 버튼을 찾았을 때만 나온다
        Action liked; public bool CanLike { get { var n = Now; return n != null && !n.Hold && Settings.Current.SongLike && n.App.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0 && SpotifyLike.Can(n.Title); } }
        public static string Heart { get { return SpotifyLike.Liked ? "\uEB52" : "\uEB51"; } }
        void Update(Song s)
        {
            if (s == null) { if (hold != null) s = hold; } else if (!s.Hold && hold != null && (s.Playing || !Reader.Asking)) hold = null; else if (hold != null) s = hold;
            string old = Now == null ? null : Now.Key; bool changedSong = s != null && s.Key != old;
            if (s == null || changedSong) { if (Art != null) { Art.Dispose(); Art = null; } }
            if (s != null && s.Art != null) { if (Art != null) Art.Dispose(); Art = s.Art; }
            if (s != null && !s.Playing) { if (Now == null || Now.Playing) pausedAt = DateTime.UtcNow; } if (changedSong) dismissed = false;
            Now = s; SpotifyLike.Watch(s != null && !s.Hold && s.App.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0 ? s.Title : null); if (s == null) { CloseBig(); Relayout(); first = false; return; }
            if (s.App != badgeApp) { badgeApp = s.App; Badge = null; string app = s.App; ThreadPool.QueueUserWorkItem(delegate { var b = FindIcon(app); Post(() => { if (badgeApp == app) { Badge = b; Redraw(); } }); }); }
            if (changedSong && bloom.On) { bloom.Fresh(); bloom.Next(); } else if (changedSong && !first && !s.Hold && s.Playing && Settings.Current.SongOnChange && !flyout.Up && Free()) OpenBig(2600);
            first = false; if (widget == null || bars == null || !s.Playing) Relayout(); if (changedSong && widget != null) widget.StartScroll(1500); Redraw(); if (s.Playing && widget != null) widget.Keep();
        }
        // 마우스만으로 조작: 0 이전, 1 재생·멈춤, 2 다음, 3 크게 보기. 눌린 버튼이 잠깐 눌려 보여서 바로 알아챌 수 있다
        public void Remote(int what)
        {
            if (what == 3) { ToggleFlyout(); return; } var n = Now; if (what == 4) { if (n == null) Spotify(); else if (!n.Hold && !n.Playing) Reader.PlayPause(); return; } if (n == null || n.Hold || (what == 0 && !n.CanPrev) || (what == 2 && !n.CanNext)) return; if (bloom.On) bloom.Flash(what); else if (widget != null) widget.Flash(what);
            if (what == 0) Reader.Prev(); else if (what == 1) Reader.PlayPause(); else Reader.Next();
        }
        // 비어 있는 자리에서 휠 버튼을 따닥: Spotify를 켜고 바로 재생. 켜지는 몇 초 동안은 도는 CD로 켜는 중이라고 보여 준다
        Song hold; readonly System.Windows.Forms.Timer holdEnd = new System.Windows.Forms.Timer { Interval = 500 }; DateTime holdUntil;
        void Spotify()
        {
            bool ok; using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"spotify\shell\open")) ok = k != null; /*없는 주소를 열면 Windows가 앱을 찾으라는 창을 띄운다*/ if (ok) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("spotify:") { UseShellExecute = true }).Dispose(); } catch (NullReferenceException) { } catch (Exception e) { ok = false; SgcApp.StartLog("spotify: " + e.Message); }
            if (ok) { Reader.PlaySpotify(); Say("Spotify 켜는 중…", "", true, 32); } else Say("Spotify를 켜지 못했어요", "설치돼 있는지 확인해 주세요", false, 4);
        }
        void Say(string title, string artist, bool spin, int seconds)
        {
            hold = new Song { App = "Spotify.exe", Title = title, Artist = artist, Playing = spin, Hold = true, At = DateTime.UtcNow }; holdUntil = DateTime.UtcNow.AddSeconds(seconds); Update(hold);
            if (holdEnd.Tag == null) { holdEnd.Tag = this; holdEnd.Tick += delegate { if (hold == null) { holdEnd.Stop(); return; } if (DateTime.UtcNow < holdUntil && (!hold.Playing || Reader.Asking)) return; if (hold.Playing) { Say("Spotify를 켰어요", "재생 버튼을 눌러 주세요", false, 5); return; } hold = null; holdEnd.Stop(); Update(null); Reader.Refresh(); }; } holdEnd.Start();
        }
        void Redraw() { if (widget != null) widget.Render(); flyout.Fresh(); bloom.Fresh(); }
        // 독 옆에 곡 정보가 있으면 그 판이 커지고, 없으면 화면 위쪽에 창을 띄운다
        public bool Big { get { return flyout.Up || bloom.Up; } } void CloseBig() { later = 0; flyout.Close2(); bloom.Close2(); }
        void OpenBig(int ms)
        {
            if (bloom.On) { bloom.Open(ms); return; } var dock = SgcApp.Instance == null ? null : SgcApp.Instance.Dock; if (!up && !opening && dock != null && dock.Enabled) { opening = true; try { Relayout(); } finally { opening = false; } }
            if (up && widget != null && bloom.Plan(pane, widget, dock.SongArea().Width)) { if (settled) bloom.Open(ms); else later = ms; } else flyout.Open(ms);
        }
        // 큰 판이 같은 자리에 겹친 뒤 작은 판을 감추고, 끝나면 되돌린다
        public void Covered(bool on) { TaskbarChild.Held = on; var dock = SgcApp.Instance == null ? null : SgcApp.Instance.Dock; if (!on && widget != null) { widget.Render(); widget.StartScroll(700); } foreach (var c in new TaskbarChild[] { widget, bars }) if (c != null && c.Parent2 == IntPtr.Zero) c.Shown(!on); if (dock != null) dock.SongVeil(on); }
        static Bitmap FindIcon(string app) // "Spotify.exe", "Chrome", "SpotifyAB.SpotifyMusic_…!Spotify"
        {
            string n = app.Substring(app.LastIndexOf('!') + 1); if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            foreach (var p in Process.GetProcessesByName(n)) using (p) try { var b = AudioMixer.AppIcon(p.MainModule.FileName); if (b != null) lock (b) return new Bitmap(b); } catch { }
            return null;
        }

        public void KeyShow(bool volume) { if (Now != null && (!volume || Now.Playing) && Free()) OpenBig(3000); }
        public void Clicked(Point p) { if (!Big || Stay || bloom.Up && bloom.Has(p) || flyout.Up && flyout.Has(p)) return; var w = WindowFromPoint(p); if (widget != null && w == widget.Handle || bars != null && w == bars.Handle) return; /*작은 판을 누른 것은 그 판이 여닫는다*/ dismissed = true; CloseBig(); }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        public void ToggleFlyout() { if (Big) { dismissed = true; CloseBig(); } else if (Now != null) { dismissed = false; OpenBig(3000); } }
        // 전체 화면(게임·영상·발표)일 때와 FluentFlyout이 켜져 있을 때는 스스로 뜨지 않는다
        bool Free() { return !Other() && !FullScreen(); }
        public static bool FullScreen() { int st; return SHQueryUserNotificationState(out st) == 0 && st >= 2 && st <= 4; }
        public bool Stay { get { return Settings.Current.SongAlwaysShow && !dismissed && Now != null && Free(); } }
        public void SettingsChanged() { Reader.Refresh(); if (Big) OpenBig(1500); Relayout(); Redraw(); }
        static bool Other() { var tb = FindWindow("Shell_TrayWnd", null); return tb != IntPtr.Zero && Native.FindWindowEx(tb, IntPtr.Zero, null, "TaskbarWindow") != IntPtr.Zero && TestPlace == null; }

        // 독 옆의 곡 정보가 올라오고 내려가는 동안: 유리판이 그림을 받아 같이 움직인다
        bool up; int turn; Rectangle pane;
        void Faces(DockModule dock) { var l = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Rectangle, Bitmap>>(); foreach (var c in new TaskbarChild[] { widget, bars }) { var b = c == null ? null : c.Face(); if (b != null) l.Add(new System.Collections.Generic.KeyValuePair<Rectangle, Bitmap>(c.At, b)); } if (l.Count > 0) dock.SongFaces(l); }
        void Rise(DockModule dock, Rectangle r) { if (up) { dock.Song(r, false, null); return; } up = true; settled = false; int t = ++turn; TaskbarChild.Veil = () => Faces(dock); dock.Song(r, true, () => Post(() => { if (t != turn) return; TaskbarChild.Veil = null; if (widget != null) widget.Reveal(); if (bars != null) bars.Reveal(); Wev.DwmFlush(); Wev.DwmFlush(); /*진짜 창이 화면에 나온 뒤에 그림을 치워야 깜빡이지 않는다*/ dock.SongFaces(null); settled = true; if (later > 0) { int ms = later; later = 0; OpenBig(ms); } })); }
        void Sink(DockModule dock) { if (!up) return; bloom.Drop(); later = 0; up = settled = false; turn++; Faces(dock); TaskbarChild.Veil = null; dock.Song(Rectangle.Empty, false, null); }

        // 시작 버튼 옆 빈자리에 위젯을 맞춘다. 탐색기가 다시 켜지면 새 작업 표시줄에 다시 넣는다
        public void Relayout()
        {
            Theme = OsdTheme.Current(); if (Stay && !Big && !opening) OpenBig(3000); var c = Settings.Current; var dock = SgcApp.Instance == null ? null : SgcApp.Instance.Dock; bool free = dock != null && dock.Enabled && TestPlace == null; var tb = free ? IntPtr.Zero : FindWindow("Shell_TrayWnd", null); RECT r; bool want = c.SongWidget && !(!bloom.On && c.SongHidePaused && Now != null && !Now.Playing && DateTime.UtcNow > pausedAt.AddSeconds(10)), wantBars = c.SongBars && Now != null && Now.Playing && !FullScreen(); bool show = Now != null && (want || wantBars) && tb != IntPtr.Zero && !Other(); Rectangle at = Rectangle.Empty, ab = Rectangle.Empty;
            if (free) // DockBar를 쓸 때: 독 왼쪽 빈자리에 같은 유리판을 깔고 그 위에
            {
                var room = dock.SongArea(); int bw = c.SongBars ? SongBars.WidthAt(S) : 0, bg = bw > 0 && c.SongWidget ? (int)(8 * S) : 0, h = (int)(48 * S), pad = (int)(Math.Max(6, Math.Min(16, c.DockPad)) * S), w = Math.Min(c.SongWidget ? (int)(c.SongWidth * S) : 0, room.Width - 2 * pad - bg - bw); show = (Now != null || bloom.On) && (want || wantBars) && !room.IsEmpty && w >= (c.SongWidget ? (int)(160 * S) : 0);
                if (show) { at = new Rectangle(room.X + pad, room.Y + (room.Height - h) / 2, w, h); ab = new Rectangle(want ? at.Right + bg : at.X, at.Y, bw, h); } SongMouse.Corner = Rectangle.Empty; pane = show ? new Rectangle(room.X, room.Y, 2 * pad + (want ? w : 0) + (wantBars ? bw : 0) + (want && wantBars ? bg : 0), room.Height) : Rectangle.Empty; if (show) { var sc = Screen.PrimaryScreen.Bounds; SongMouse.Corner = Rectangle.FromLTRB(sc.Left, pane.Top, pane.Right, sc.Bottom); SongMouse.Plate = pane; SongMouse.Idle = Rectangle.Empty; Rise(dock, pane); } else { Sink(dock); var sc = Screen.PrimaryScreen.Bounds; SongMouse.Idle = room.IsEmpty ? Rectangle.Empty : Rectangle.FromLTRB(sc.Left, room.Top, room.Right, sc.Bottom); }
            }
            else if (Off() && show && GetWindowRect(tb, out r))
            {
                if (DateTime.UtcNow > nextStart) { nextStart = DateTime.UtcNow.AddSeconds(start.IsEmpty ? 3 : 30); ThreadPool.QueueUserWorkItem(delegate { Rectangle x, y; FindButtons(tb, out x, out y); Post(() => { if (x != start || y != firstApp) { start = x; firstApp = y; Relayout(); } }); }); }
                RECT k = r, t = r; var re = Native.FindWindowEx(tb, IntPtr.Zero, "ReBarWindow32", null); var ts = re == IntPtr.Zero ? re : Native.FindWindowEx(re, IntPtr.Zero, "MSTaskSwWClass", null); if (ts != IntPtr.Zero) GetWindowRect(ts, out k); var tn = Native.FindWindowEx(tb, IntPtr.Zero, "TrayNotifyWnd", null); if (tn != IntPtr.Zero) GetWindowRect(tn, out t);
                int bw = c.SongBars ? SongBars.WidthAt(S) : 0, bg = bw > 0 && c.SongWidget ? (int)(8 * S) : 0, full = (c.SongWidget ? (int)((c.SongWidth - 16) * S) : 0) + bg + bw, h = (int)(40 * S), gap = (int)(8 * S), x0 = r.l + (int)(12 * S), limit = firstApp.Width > 0 ? firstApp.Left : k.l; if (start.Width > 0) { if (start.Left - r.l < 150 * S) x0 = start.Right + 2 * gap; else limit = Math.Min(limit, start.Left); }
                int w = Math.Min(full, limit - gap - x0); int least = (c.SongWidget ? (int)(160 * S) : 0) + bg + bw; if (w < least) { w = full; x0 = t.l - w - 2 * gap; } // 왼쪽 정렬이면 트레이 앞에
                w -= bg + bw; at = new Rectangle(x0 - r.l, (r.b - r.t - h) / 2, w, h); if (TestPlace != null) { at = TestPlace.Value; at.Offset(-r.l, -r.t); } ab = new Rectangle(want ? at.Right + bg : at.X, at.Y, bw, h); show = !start.IsEmpty;
            }
            else show = false;
            if (widget != null && (!show || !want || widget.Parent2 != tb || !widget.Alive)) { widget.Dispose(); widget = null; }
            if (bars != null && (!show || !wantBars || bars.Parent2 != tb || !bars.Alive)) { bars.Dispose(); bars = null; }
            if (show && want) { if (widget == null) widget = new SongWidget(this, tb, at); widget.Buddy = bars == null ? IntPtr.Zero : bars.Handle; widget.Put(at); }
            if (show && wantBars) { if (bars == null) bars = new SongBars(this, tb, ab); bars.Buddy = widget == null ? IntPtr.Zero : widget.Handle; bars.Put(ab); }
            if (TaskbarChild.Veil != null) TaskbarChild.Veil(); var sw = new System.Collections.Generic.List<IntPtr>(); if (free) sw.Add(bloom.Handle); if (free && widget != null) sw.Add(widget.Handle); if (free && bars != null) sw.Add(bars.Handle); var had = DockModule.SongWindows; bool other = had.Length != sw.Count; for (int i = 0; !other && i < had.Length; i++) other = had[i] != sw[i]; if (other) { DockModule.SongWindows = sw.ToArray(); if (free) dock.SongSeen(); }
        }
        bool Off() { SongMouse.Corner = SongMouse.Idle = Rectangle.Empty; if (up) { bloom.Drop(); later = 0; up = settled = false; turn++; TaskbarChild.Veil = null; } return true; } // 독이 꺼지면 원래 작업 표시줄 안으로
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
        // 유리 위의 한 줄. 넘치면 …로 자르지 않고 끝을 흐려서 사라지게 한다. 넘친 길이를 돌려준다
        static readonly FontFamily medium = FindMedium(); static FontFamily FindMedium() { try { return new FontFamily("Noto Sans KR Medium"); } catch (ArgumentException) { return null; } }
        public static float Line(Graphics g, string s, RectangleF r, float px, bool strong, Color c, float off, float fade)
        {
            using (var f = strong && medium != null ? new Font(medium, px, GraphicsUnit.Pixel) : new Font(OsdTheme.TextFontName, px, GraphicsUnit.Pixel)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
            {
                float w = g.MeasureString(s, f, 10000, sf).Width, over = w - r.Width; if (over <= 0) { using (var b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf); return 0; }
                float q = Math.Min(.4f, fade / r.Width), all = w + Gap(px), near = Math.Min(off, all - off), left = Math.Min(1, near / fade), right = Math.Min(1, (over + near) / fade); /*흐르는 동안에는 뒤에 같은 글이 이어진다*/ Func<float, Color> A = k => Color.FromArgb((int)(c.A * Math.Max(0, Math.Min(1, k))), c);
                using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), c, c, 0f)) { b.InterpolationColors = new ColorBlend { Positions = new[] { 0, q, 1 - q, 1 }, Colors = new[] { A(1 - left), c, c, A(1 - right) } }; b.WrapMode = WrapMode.TileFlipX; var st = g.Save(); g.SetClip(r); g.DrawString(s, f, b, new RectangleF(r.X - off, r.Y, w + 4, r.Height), sf); if (off > 0) g.DrawString(s, f, b, new RectangleF(r.X - off + all, r.Y, w + 4, r.Height), sf); g.Restore(st); } return over;
            }
        }
        static float Gap(float px) { return px * 2.6f; } public static float Lap(float over, float width, float px) { return over > 0 ? over + width + Gap(px) : 0; } // 한 바퀴 길이. 0이면 다 보여서 흐를 일이 없다
        public static void Text(Graphics g, string s, RectangleF r, float px, FontStyle st, Color c, StringAlignment al)
        {
            using (var f = new Font(OsdTheme.TextFontName, px, st, GraphicsUnit.Pixel)) using (var b = new SolidBrush(c)) using (var sf = new StringFormat { Alignment = al, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) g.DrawString(s, f, b, r, sf);
        }

        public struct RECT { public int l, t, r, b; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);
    }

    // 긴 제목 흐르기: 천천히 출발해 한 바퀴 돌고 처음 자리에 살며시 선다. 끝에서 처음으로 튀지 않는다
    class Ticker
    {
        static readonly Stopwatch clock = Stopwatch.StartNew(); double at; bool on; public float Off; public bool On { get { return on; } }
        public void Start(int delay) { at = clock.Elapsed.TotalSeconds + delay / 1000.0; on = Settings.Current.SongWidgetScroll; Off = 0; } public void Stop() { on = false; Off = 0; }
        // 한 박자. 다시 그려야 하면 true. rest초 쉬고 또 돈다. 0이면 한 바퀴로 끝
        public bool Step(float lap, float s, double rest)
        {
            if (!on) return false; double t = clock.Elapsed.TotalSeconds - at; if (t < 0) return false; if (lap <= 0 || !Settings.Current.SongWidgetScroll) { bool was = Off != 0; Stop(); return was; }
            const double ramp = .6; double v = 36 * s, end = lap / v + ramp; if (t >= end) { Off = 0; if (rest > 0) at = clock.Elapsed.TotalSeconds + rest; else on = false; return true; }
            double u = end - t, d = t < ramp ? v * t * t / (2 * ramp) : u < ramp ? lap - v * u * u / (2 * ramp) : v * (t - ramp / 2); if (d < 0) d = 0; if (d > lap) d = lap; Off = (float)d; return true;
        }
    }

    // ---------------- 작업 표시줄 위젯 (투명 배경이라 UpdateLayeredWindow로 그린다) ----------------
    class SongWidget : TaskbarChild
    {
        readonly SongUi u; int hot = -1, down = -1; bool tracking;
        public SongWidget(SongUi u, IntPtr parent, Rectangle at) : base(parent, at, false)
        {
            this.u = u;
            roll.Tick += delegate { Roll(); }; for (int i = 0; i < 6; i++) { glow[i] = new Spring(); push[i] = new Spring(); } beat.Tick += delegate { Beat(); };
            Render(); Stir(); StartScroll(1500);
        }
        public override void Dispose() { if (flash != null) flash.Dispose(); roll.Dispose(); beat.Dispose(); if (still != null) still.Dispose(); disc.Dispose(); base.Dispose(); }
        // 긴 제목은 재생 중이거나 마우스를 올려 둔 동안 쉬어 가며 계속 돈다. 멈춘 곡은 돌던 바퀴만 마친다
        readonly System.Windows.Forms.Timer roll = new System.Windows.Forms.Timer { Interval = 15 }; readonly Ticker slide = new Ticker(); float over, lap;
        public void Keep() { if (!roll.Enabled && lap > 0 && !Held && Settings.Current.SongWidgetScroll) StartScroll(1500); } // 다시 재생하면 또 흐른다
        public void StartScroll(int delay) { slide.Start(delay); if (slide.On && Alive) roll.Start(); else roll.Stop(); }
        void Roll()
        {
            if (Held && Bare) { roll.Stop(); slide.Stop(); return; } /*큰 판에 덮인 동안 흘러가 버리지 않게. 다시 드러나면 처음부터 돈다*/ if (slide.Step(lap, u.S, tracking ? 1.8 : u.Now != null && u.Now.Playing ? 3 : 0)) Render(); if (!slide.On) roll.Stop();
        }
        public void Put(Rectangle r)
        {
            bool size = Move(r);
            string k = Ui.TaskbarIsLight().ToString(); if (size || k != look) { look = k; Render(); }
        }
        string look;
        public bool Like { get { return u.CanLike && at.Width >= 270 * u.S; } } float Edge { get { return Btn(Like ? -1 : 0).X; } } // 글자가 끝나는 곳
        // -1 좋아요, 0 이전, 1 재생, 2 다음
        public RectangleF Btn(int i) { if (Bare) { float q = (i == 1 ? 36 : 32) * u.S, cx = at.Width - (i == 2 ? 16 : i == 1 ? 51 : i == 0 ? 86 : 119) * u.S; return new RectangleF(cx - q / 2, (at.Height - q) / 2, q, q); } float z = 26 * u.S; return new RectangleF(at.Width - (3 - i) * (z + u.S) - 5 * u.S, (at.Height - z) / 2, z, z); }

        // ---- 독 옆: 판을 깔지 않고 독의 유리 위에 바로 놓는다. 글자색은 유리가 고른 색을 따른다 ----
        bool Bare { get { return Parent2 == IntPtr.Zero; } }
        readonly Spring[] glow = new Spring[6], push = new Spring[6]; /*0 전체, 1~3 이전·재생·다음, 4 CD, 5 좋아요*/ readonly System.Windows.Forms.Timer beat = new System.Windows.Forms.Timer { Interval = 31 }; readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch(); readonly SongDisc disc = new SongDisc();
        void Stir()
        {
            if (!Bare || Held || u.Now == null) return; for (int i = 0; i < 6; i++) { glow[i].T = hot == i && (i == 0 || Can(i)) ? 1 : 0; push[i].T = down == i && hot == i ? 1 : 0; } u.Turn.T = u.Now.Playing ? SongUi.Speed : 0;
            if (Motion.Calm) { u.Turn.Set(0); for (int i = 0; i < 6; i++) { glow[i].Set(glow[i].T); push[i].Set(push[i].T); } return; } if (!beat.Enabled && Busy()) { clock.Restart(); beat.Interval = Fast() ? 15 : 31; beat.Start(); }
        }
        bool Can(int b) { var n = u.Now; return n != null && (b == 1 ? n.CanPrev : b == 3 ? n.CanNext : true); }
        bool Fast() { for (int i = 0; i < 6; i++) if (!glow[i].Still || !push[i].Still) return true; return false; } bool Busy() { return u.Turn.X != 0 || u.Turn.T != 0 || Fast(); }
        void Beat()
        {
            if (Held) { beat.Stop(); return; }             float dt = Math.Min(.1f, (float)clock.Elapsed.TotalSeconds); clock.Restart(); u.Turn.Step(dt, u.Turn.T > 0 ? .7f : 1.6f, .3f); u.Angle = (u.Angle + u.Turn.X * dt) % 360; for (int i = 0; i < 6; i++) { glow[i].Step(dt, .16f, .01f); push[i].Step(dt, push[i].T > 0 ? .10f : .24f, .01f); }
            int want = Fast() ? 15 : 31; if (beat.Interval != want) beat.Interval = want; if (!Busy()) beat.Stop(); if (u.Now != null && Alive) RenderBare(u.Now);
        }
        // CD 말고는 가만히 있으니 바뀔 때만 새로 그려 두고, 도는 동안에는 이 그림 위에 CD만 얹는다
        Bitmap still; string stillKey;
        void Still1(Song n, float s, Color ink, int px)
        {
            var key = new System.Text.StringBuilder(n.Title).Append('\n').Append(n.Artist).Append('\n').Append(ink.ToArgb()).Append(' ').Append(at.Width).Append(' ').Append(at.Height).Append(' ').Append(s).Append(' ').Append(slide.Off).Append(n.Playing).Append(Can(1)).Append(Can(3)).Append(Settings.Current.SongWidgetScroll); key.Append(Like ? SongUi.Heart : ""); for (int i = 1; i < 6; i++) key.Append(' ').Append(glow[i].X).Append(' ').Append(push[i].X); if (Settings.Current.SongWidgetProgress && n.Length > TimeSpan.Zero) key.Append(" p").Append((int)(n.Now.TotalSeconds / n.Length.TotalSeconds * 180)); string k = key.ToString(); if (still != null && k == stillKey) return; stillKey = k;
            if (still != null) still.Dispose(); still = new Bitmap(at.Width, at.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(still))
            {
                g.Clear(Color.FromArgb(1, 0, 0, 0)); /*투명해 보여도 눌리게*/ g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float x = px + 12 * s, w = Edge - x - 6 * s; bool two = n.Artist.Length > 0; over = SongUi.Line(g, n.Title, new RectangleF(x, two ? 4 * s : 0, w, two ? 21 * s : at.Height), 14 * s, true, ink, slide.Off, 18 * s); lap = SongUi.Lap(over, w, 14 * s); if (two) SongUi.Line(g, n.Artist, new RectangleF(x, 25 * s, w, 18 * s), 12 * s, false, Color.FromArgb(185, ink), 0, 18 * s);
                for (int i = Like ? -1 : 0; i < 3; i++)
                {
                    var b = Btn(i); int j = i < 0 ? 5 : i + 1; float h = glow[j].X, d = push[j].X, e = 1 - .08f * d; if (h > .01f) using (var br = new SolidBrush(Color.FromArgb((int)(Math.Min(1, h) * (26 + 22 * d)), ink))) g.FillEllipse(br, b.X + b.Width * (1 - e) / 2, b.Y + b.Height * (1 - e) / 2, b.Width * e, b.Height * e);
                    if (i == 1 && Settings.Current.SongWidgetProgress && n.Length > TimeSpan.Zero) { float v = (float)Math.Max(0, Math.Min(1, n.Now.TotalSeconds / n.Length.TotalSeconds)); var q = RectangleF.Inflate(b, -1.5f * s, -1.5f * s); using (var pen = new Pen(Color.FromArgb(46, ink), 2 * s)) g.DrawEllipse(pen, q); if (360 * v >= 1) using (var pen = new Pen(Color.FromArgb(230, ink), 2 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, q, -90, 360 * v); /*아주 짧은 호는 GDI+가 OutOfMemory를 낸다*/ }
                    SongUi.Glyph(g, i < 0 ? SongUi.Heart : i == 0 ? SongUi.Prev : i == 2 ? SongUi.Next : n.Playing ? SongUi.Pause : SongUi.Play, b, (i == 1 ? 18 : i < 0 ? 15 : 14) * s * e, Can(j) ? ink : Color.FromArgb(80, ink));
                }
            }
        }
        void RenderBare(Song n)
        {
            float s = u.S; int argb = DockModule.SongInk; Color ink = argb == 0 ? u.Theme.Text : Color.FromArgb(argb); int px = Math.Min(at.Height, (int)(48 * s)); disc.Make(u.Art, px); Still1(n, s, ink, px); var bmp = still.Clone(new Rectangle(0, 0, still.Width, still.Height), still.PixelFormat); using (var g = Graphics.FromImage(bmp))
            {
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float k = 1 - .05f * push[0].X + .02f * glow[0].X * (1 - push[0].X), cx = px / 2f, cy = at.Height / 2f, z = (px - 2 * s) * k; disc.Draw(g, cx, cy, z, u.Angle);
            }
            Blit(bmp);
        }

        public void Render()
        {
            var n = u.Now; if (n == null || !Alive) return; if (Bare) { RenderBare(n); Stir(); return; } float s = u.S; Color fg = u.Theme.Text;
            var bmp = new Bitmap(at.Width, at.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); // Blit이 갖고 정리한다
            {
                using (var g = Graphics.FromImage(bmp)) using (var p = Ui.RoundRect(new RectangleF(0.5f, 0.5f, at.Width - 1, at.Height - 1), 6 * s))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias; bool light = fg.R < 128;
                    u.Backdrop(g, p, light ? Color.FromArgb(hot >= 0 ? 150 : 110, 255, 255, 255) : Color.FromArgb(hot >= 0 ? 36 : 22, 255, 255, 255), 90);
                    float z = at.Height - 8 * s; u.Cover(g, new RectangleF(4 * s, 4 * s, z, z), 4 * s, true);
                    float x = z + 12 * s, w = Edge - x - 4 * s; bool two = n.Artist.Length > 0;
                    var tr = new RectangleF(x, two ? 2 * s : 0, w, two ? 20 * s : at.Height);
                    if (Settings.Current.SongWidgetScroll) { tr.X += 2 * s; tr.Width -= 4 * s; over = SongUi.Line(g, n.Title, tr, 13 * s, false, fg, slide.Off, 18 * s); lap = SongUi.Lap(over, tr.Width, 13 * s); }
                    else SongUi.Text(g, n.Title, tr, 13 * s, FontStyle.Regular, fg, StringAlignment.Near); if (two) SongUi.Text(g, n.Artist, new RectangleF(x, 20 * s, w, 17 * s), 11.5f * s, FontStyle.Regular, Color.FromArgb(170, fg), StringAlignment.Near);
                    if (Settings.Current.SongWidgetProgress && n.Length > TimeSpan.Zero)
                    {
                        float v = (float)Math.Min(1, n.Now.TotalSeconds / n.Length.TotalSeconds), bx = x + 2 * s, bl = w - 4 * s;
                        using (var br = new SolidBrush(Color.FromArgb(45, fg))) Ui.FillPill(g, br, new RectangleF(bx, at.Height - 4 * s, bl, 2 * s)); if (v > 0) using (var br = new SolidBrush(u.Theme.Fill)) Ui.FillPill(g, br, new RectangleF(bx, at.Height - 4 * s, Math.Max(2 * s, bl * v), 2 * s));
                    }
                    for (int i = Like ? -1 : 0; i < 3; i++)
                    {
                        int j = i < 0 ? 5 : i + 1; var b = Btn(i); bool can = i == 0 ? n.CanPrev : i == 2 ? n.CanNext : true;
                        if (hot == j && can) using (var q = Ui.RoundRect(b, 4 * s)) using (var br = new SolidBrush(Color.FromArgb(down == hot ? 50 : 28, fg))) g.FillPath(br, q);
                        SongUi.Glyph(g, i < 0 ? SongUi.Heart : i == 0 ? SongUi.Prev : i == 2 ? SongUi.Next : n.Playing ? SongUi.Pause : SongUi.Play, b, 13 * s, can ? fg : Color.FromArgb(80, fg));
                    }
                }
                Blit(bmp);
            }
        }
        int Hit(IntPtr l) { int x = (short)(l.ToInt64() & 0xFFFF), y = (short)((l.ToInt64() >> 16) & 0xFFFF); for (int i = 0; i < 3; i++) if (Btn(i).Contains(x, y)) return i + 1; if (Like && Btn(-1).Contains(x, y)) return 5; if (Bare && Settings.Current.SongMouse && y >= 0 && y < at.Height && x >= 0 && x < Math.Min(at.Height, 48 * u.S)) return 4; return x >= 0 && y >= 0 && x < at.Width && y < at.Height ? 0 : -1; }
        System.Windows.Forms.Timer flash; public void Flash(int i) { if (flash == null) { flash = new System.Windows.Forms.Timer { Interval = 160 }; flash.Tick += delegate { flash.Stop(); down = -1; hot = -1; Render(); }; } hot = down = i + 1; Render(); flash.Stop(); flash.Start(); }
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
                    if (d == 0) u.ToggleFlyout(); else if (d == 1) u.Reader.Prev(); else if (d == 3) u.Reader.Next(); else if (d == 4) u.Remote(1); else if (d == 5) SpotifyLike.Toggle(); else u.Reader.PlayPause(); return;
                case 0x205: return; // 오른쪽 클릭: 작업 표시줄 메뉴가 뜨지 않게
            }
            base.WndProc(ref m);
        }
        [StructLayout(LayoutKind.Sequential)] struct TME { public int cb, flags; public IntPtr h; public int hover; }
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TME t);
    }

    // ---------------- 화면 위쪽 가운데 창 ----------------
    // 독과 같은 유리판. 화면 위에서 튀어 내려왔다가, 살짝 튕긴 뒤 위로 빠진다
    class SongFlyout : DockPane
    {
        const int Wd = 392, Ht = 128, Gap = 14, Side = 28; readonly SongUi u; int hot = -1; bool seeking, compact, stale = true; float seekTo; DateTime closeAt; readonly Pressing touch; readonly Glass shot = new Glass(); LiveGlass live; readonly Spring y = new Spring(); readonly Motion move; Bitmap still; int stillInk; Size size; readonly Ticker slide = new Ticker(); float lap; string sliding; readonly System.Windows.Forms.Timer roll = new System.Windows.Forms.Timer { Interval = 15 };
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 200 };
        public SongFlyout(SongUi u)
        {
            this.u = u; Text = "SongFlyout"; y.Set(1); touch = new Pressing(this, Fresh); move = new Motion(this, Step1);
            roll.Tick += delegate { if (slide.Step(lap, s, 1.8)) Fresh(); if (!slide.On) roll.Stop(); };
            tick.Tick += delegate { var n = Now1(); if (u.Stay || new RectangleF(n.X + Left, n.Y + Top, n.Width, n.Height).Contains(Cursor.Position)) { if (closeAt < DateTime.UtcNow.AddSeconds(1.5)) closeAt = DateTime.UtcNow.AddSeconds(1.5); } else if (DateTime.UtcNow > closeAt) { Close2(); return; } Fresh(); };
        }
        public bool Has(Point p) { return new Rectangle(Left + S(Side), Top + S(Gap), size.Width, size.Height).Contains(p); }
        public bool Up { get { return Visible && y.T == 0; } } // 떠 있는지. 빠지는 중이면 아니다
        public void Fresh() { stale = true; if (Visible) Redraw(); }
        const float Hop1 = 2.9f, Fall = 32; public void Close2() { tick.Stop(); roll.Stop(); slide.Stop(); seeking = false; hot = -1; if (!Up) return; y.V = Math.Min(y.V, -Hop1); y.T = 2; move.Go(); }
        public void Open(int ms)
        {
            var h = Handle; compact = Settings.Current.SongCompact; var a = Screen.PrimaryScreen.WorkingArea; var z = new Size((int)(Wd * s), (int)((compact ? 72 : Ht) * s)); if (z != size) stale = true; size = z; var end = DateTime.UtcNow.AddMilliseconds(ms); if (!Up || end > closeAt) closeAt = end;
            Fit(new Rectangle(a.Left + (a.Width - z.Width) / 2 - S(Side), a.Top, z.Width + 2 * S(Side), z.Height + S(Gap + 64))); if (!Visible) { y.Set(1); try { shot.Take(Bounds, s); } catch (Exception) { } if (shot.Has) { Judge(shot, true); Use(shot, Bounds, Dark); } }
            if (Ui.Clear) { if (live == null) live = new LiveGlass(this, s, (g, r) => { if (!Visible) return; Judge(g, false); Use(g, r, Dark, true); }); if (!live.Broken) live.Set(Bounds, new[] { new Rectangle(Left + S(Side), Top, z.Width, z.Height + S(Gap)) }, new[] { h }); } else if (live != null) live.Pause();
            y.T = 0; stale = true; Paint1(); if (!Visible) Show(); Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); tick.Start(); if (!slide.On) slide.Start(900); roll.Start(); move.Go();
        }
        // 유리를 맑게 해 두었으면 뒤 화면 밝기에, 아니면 테마에 맞춘다. 경계에서는 지금 색을 지켜 깜빡이지 않게
        void Judge(Glass g, bool first)
        {
            bool dark = u.Theme.Text.R > 128; if (GlassLook.Bare) { float l = g.Light(new RectangleF(S(Side), S(Gap), size.Width, size.Height)); dark = l < (first ? 135 : Dark ? 155 : 115); } if (dark == Dark && !first) return; Dark = dark; Accent = OsdTheme.AccentFor(!dark); stale = true;
        }
        bool Step1(float dt)
        {
            if (y.T > 0) { y.X += y.V * dt + Fall / 2 * dt * dt; y.V += Fall * dt; if (y.X >= 1) { y.Set(1); if (live != null) live.Pause(); Hide(); return false; } } else y.Bounce(dt, .44f, .50f, .004f); Paint1(); return !y.Still;
        }
        // 빠른 만큼 세로로 늘고, 되돌아올 때 납작해진다. 화면 위쪽을 기준으로 움직인다
        RectangleF Now1() { float q = y.Still ? 0 : Math.Max(-.06f, Math.Min(.08f, (y.T > 0 ? y.V : -y.V) * .012f)), w = size.Width * (1 - .4f * q), h = size.Height * (1 + q); return new RectangleF(S(Side) + (size.Width - w) / 2, S(Gap) - y.X * (size.Height + S(Gap + 24)), w, h); }
        protected override Rectangle Floor() { return Rectangle.Empty; }
        // 글이 많은 창이라 독보다 뒤 화면을 덜 남기고 밝기도 묶는다
        protected override void Plates(List<GlassPane> l) { var p = Plate(Now1()); p.Rad = 24 * s; p.Free = false; if (p.Keep > 0) p.Keep = .26f; l.Add(p); }
        protected override void Draw(Graphics g)
        {
            if (stale || still == null || stillInk != Ink.ToArgb()) Face1(); if (still == null) return; var r = Now1(); g.InterpolationMode = y.Still ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear; g.DrawImage(still, r, new RectangleF(0, 0, still.Width, still.Height), GraphicsUnit.Pixel);
        }
        Point Loc(MouseEventArgs e) { return new Point(e.X - S(Side), e.Y - S(Gap)); }
        // 0 셔플, 1 이전, 2 재생, 3 다음, 4 반복, 5 좋아요
        RectangleF Btn(int i) { float z = 34 * s; if (i == 5) return !u.CanLike ? RectangleF.Empty : compact ? new RectangleF(size.Width - 14 * s - 4 * (z + 2 * s) + 2 * s, (size.Height - z) / 2, z, z) : new RectangleF(size.Width - 12 * s - z, 7 * s, z, z); if (compact) return i == 0 || i == 4 ? RectangleF.Empty : new RectangleF(size.Width - 14 * s - (4 - i) * (z + 2 * s) + 2 * s, (size.Height - z) / 2, z, z); float l = 130 * s, w = size.Width - l - 18 * s; return new RectangleF(l + (w - 5 * z - 4 * 8 * s) / 2 + i * (z + 8 * s), 58 * s, z, z); }
        RectangleF Bar { get { float l = 130 * s; return new RectangleF(l + 42 * s, 104 * s, size.Width - l - 18 * s - 84 * s, 4 * s); } }
        bool Can(int i) { var n = u.Now; return n != null && (i == 0 ? n.CanShuffle : i == 1 ? n.CanPrev : i == 3 ? n.CanNext : i == 4 ? n.CanRepeat : true); }
        static string T(TimeSpan t) { return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }

        // 창 내용. 바뀔 때만 그려 두고 움직이는 동안에는 이 그림을 늘였다 줄인다
        void Face1()
        {
            var n = u.Now; if (n == null && still != null) return; stale = false; if (n != null && n.Key != sliding) { sliding = n.Key; slide.Start(900); if (Up) roll.Start(); } Color fg = Ink, sub = Color.FromArgb(214, fg); stillInk = fg.ToArgb(); if (still == null || still.Size != size) { if (still != null) still.Dispose(); still = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); }
            using (var g = Graphics.FromImage(still))
            {
                g.Clear(Color.Transparent); if (n == null) return; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; float x, w;
                if (compact) { u.Cover(g, new RectangleF(12 * s, 12 * s, 48 * s, 48 * s), 12 * s, false); x = 74 * s; w = Btn(u.CanLike ? 5 : 1).X - x - 8 * s; lap = SongUi.Lap(SongUi.Line(g, n.Title, new RectangleF(x, 14 * s, w, 24 * s), 15.5f * s, true, fg, slide.Off, 18 * s), w, 15.5f * s); SongUi.Line(g, n.Artist, new RectangleF(x, 38 * s, w, 19 * s), 12.5f * s, false, sub, 0, 18 * s); }
                else { u.Cover(g, new RectangleF(14 * s, 14 * s, 100 * s, 100 * s), 12 * s, false); x = 130 * s; w = size.Width - x - 18 * s - (u.CanLike ? 32 * s : 0); lap = SongUi.Lap(SongUi.Line(g, n.Title, new RectangleF(x, 11 * s, w, 25 * s), 16.5f * s, true, fg, slide.Off, 22 * s), w, 16.5f * s); SongUi.Line(g, n.Artist, new RectangleF(x, 35 * s, w, 20 * s), 13 * s, false, sub, 0, 22 * s); }
                for (int i = compact ? 1 : 0; i < 6; i++)
                {
                    var b = Btn(i); if (b.IsEmpty) continue; bool on = (i == 0 && n.Shuffle) || (i == 4 && n.Repeat > 0); float px = touch.At(i); if ((hot == i || px > 0) && Can(i)) using (var br = new SolidBrush(Color.FromArgb((int)(30 + 26 * px), fg))) g.FillEllipse(br, Pressing.Shrink(b, px, s));
                    SongUi.Glyph(g, i == 5 ? SongUi.Heart : i == 0 ? "\uE8B1" : i == 1 ? SongUi.Prev : i == 2 ? (n.Playing ? SongUi.Pause : SongUi.Play) : i == 3 ? SongUi.Next : n.Repeat == 1 ? "\uE8ED" : "\uE8EE", b, (i == 2 ? 20 : 15) * s, !Can(i) ? Color.FromArgb(80, fg) : on ? Accent : fg);
                }
                if (compact || n.Length <= TimeSpan.Zero) return; var bar = Bar; var now = seeking ? TimeSpan.FromTicks((long)(n.Length.Ticks * (double)seekTo)) : n.Now; float v = (float)Math.Max(0, Math.Min(1, now.TotalSeconds / n.Length.TotalSeconds));
                using (var b = new SolidBrush(Color.FromArgb(64, fg))) Ui.FillPill(g, b, bar); using (var b = new SolidBrush(fg)) { Ui.FillPill(g, b, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * v), bar.Height)); if (hot == 9 || seeking) g.FillEllipse(b, bar.X + bar.Width * v - 6 * s, bar.Y - 4 * s, 12 * s, 12 * s); }
                SongUi.Text(g, T(now), new RectangleF(x - 4 * s, bar.Y - 8 * s, 44 * s, 20 * s), 11.5f * s, FontStyle.Regular, sub, StringAlignment.Near); SongUi.Text(g, T(n.Length), new RectangleF(bar.Right, bar.Y - 8 * s, 46 * s, 20 * s), 11.5f * s, FontStyle.Regular, sub, StringAlignment.Far);
            }
        }
        int Hit(Point p) { for (int i = 0; i < 6; i++) if (Btn(i).Contains(p)) return i; var b = Bar; b.Inflate(4 * s, 9 * s); return !compact && u.Now != null && u.Now.CanSeek && b.Contains(p) ? 9 : -1; }
        void SeekAt(int x) { var b = Bar; seekTo = Math.Max(0, Math.Min(1, (x - b.X) / b.Width)); }
        protected override void OnMouseMove(MouseEventArgs e) { if (seeking) SeekAt(Loc(e).X); int h = Hit(Loc(e)); touch.Move(h); if (h != hot || seeking) { hot = h; Cursor = h >= 0 && (h == 9 || Can(h)) ? Cursors.Hand : Cursors.Default; Fresh(); } }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Fresh(); }
        protected override void OnMouseDown(MouseEventArgs e) { int d = Hit(Loc(e)); if (e.Button == MouseButtons.Left && d >= 0 && d < 9) touch.Down(d); if (e.Button == MouseButtons.Left && d == 9) { seeking = true; SeekAt(Loc(e).X); Fresh(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            var n = u.Now; if (n == null || e.Button != MouseButtons.Left) return;
            if (seeking) { seeking = false; var t = TimeSpan.FromTicks((long)(n.Length.Ticks * (double)seekTo)); n.Position = t; n.At = DateTime.UtcNow; u.Reader.Seek(t); Fresh(); return; }
            int h = Hit(Loc(e)); if (!touch.Up(h) || h < 0 || h == 9 || !Can(h)) return;
            if (h == 0) u.Reader.SetShuffle(!n.Shuffle); else if (h == 1) u.Reader.Prev(); else if (h == 2) u.Reader.PlayPause(); else if (h == 3) u.Reader.Next(); else if (h == 5) SpotifyLike.Toggle(); else u.Reader.SetRepeat(n.Repeat == 0 ? 2 : n.Repeat == 2 ? 1 : 0);
        }
        protected override void Dispose(bool d) { if (d) { tick.Dispose(); roll.Dispose(); if (live != null) live.End(); if (still != null) { still.Dispose(); still = null; } } base.Dispose(d); }
    }
}
