// FindDeck: Alt+Space로 여는 검색 창. 파일·프로그램·계산·명령을 한 줄에서 (Everything, Raycast 자리)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SGCtoys
{
    class FindModule : IKeyModule
    {
        public string Id { get { return "Find"; } } public string Name { get { return "FindDeck"; } } public bool Enabled { get; private set; }
        readonly Action<Action> ui; ShortcutStep hot; int heldVk; FindWindow win; Timer warm;
        public FindModule(Action<Action> ui) { this.ui = ui; }
        public void SetEnabled(bool on) { Enabled = on; if (on && win == null && warm == null) { warm = new Timer { Interval = 4000 }; warm.Tick += delegate { warm.Dispose(); Make(); FindApps.Refresh(); }; warm.Start(); } else if (!on && win != null) win.Hide(); } // 처음 누를 때 바로 뜨도록 미리 만들어 둔다
        public void Reload(string text) { hot = string.IsNullOrEmpty(text) ? null : OtpHotkeyModule.Parse(text); }
        public bool OnKey(int vk, bool up, bool excluded)
        {
            if (up) { if (heldVk != vk) return false; heldVk = 0; return true; } if (heldVk == vk) return true; var h = hot; if (h == null || excluded || vk != h.Key || !OtpHotkeyModule.ModsMatch(h)) return false;
            heldVk = vk; Worker.Enqueue(() => { Out.Key(0xE8, false); Out.Key(0xE8, true); }); ui(Toggle); return true; // Alt를 뗄 때 앞 창의 메뉴가 열리지 않게
        }
        void Make() { if (win == null || win.IsDisposed) win = new FindWindow(); }
        public void Toggle() { Make(); if (win.Visible) win.Hide(); else win.Open(); }
        public void Clicked(Point p) { var w = win; if (w != null && w.Up) ui(() => { if (!w.IsDisposed) w.Clicked(p); }); } // 화면 어디든 마우스를 누르면 SongMouse가 부른다
        public void Shutdown() { if (win != null) win.Close(); }
    }

    class FindWindow : Form
    {
        class Row { public string Head; public FindItem Item; public int Y, H; }
        readonly TextBox box = new TextBox { BorderStyle = BorderStyle.None, MaxLength = 500 }; readonly FindClient files = new FindClient(); readonly FindIcons icons; readonly Timer blink; readonly float s;
        readonly List<Row> rows = new List<Row>(); List<FindItem> found = new List<FindItem>(); int total = -2, ask, sel = -1, scroll, full; double ms; bool caret = true, dark, glass, moved, hold; Color accent; string note; Timer noteOff; Point lastMouse;
        Font big, title, small, head, glyph, answer; readonly Dictionary<Font, Font> hangul = new Dictionary<Font, Font>(); IntPtr mem, dib, old, bits; Bitmap face, list, pill; int[] plate; int fw, fh; readonly Glass shot = new Glass(); Glass back; LiveGlass live; readonly Spring tone = new Spring(); /*어두운 유리 1, 밝은 유리 0*/ bool dirty, plateOld = true, drawing; string pillText; int mode; readonly List<KeyValuePair<Rectangle, int>> hot = new List<KeyValuePair<Rectangle, int>>();
        // 배치: 검색줄(유리 캡슐) + 거르기 단추(유리 원) / 결과(일반 재질) 위에 뜬 동작 단추(유리). 왼쪽 여백·아이콘·글자 시작점을 한 줄로 맞춘다
        int S(float v) { return (int)Math.Round(v * s); } int M { get { return S(44); } } int W { get { return S(720); } } int Bar { get { return S(56); } } int Gap { get { return S(10); } } int Tail { get { return S(60); } } int Pad { get { return S(10); } } int View { get { return S(9 * 48 + 30); } }
        int PanelY { get { return M + Bar + Gap; } } int PanelH { get { return rows.Count == 0 ? 0 : Pad + (sel < 0 ? full + Pad : Math.Min(full + Tail, View)); } } int TextAt { get { return M + S(62); } } int IconAt { get { return M + S(22); } }
        static readonly string[] ModeGlyph = { "\uE71D", "\uE8A5", "\uE8B7" }, ModeHint = { "파일, 프로그램, 계산", "프로그램 찾기", "파일 찾기", "폴더 찾기" }; Rectangle Filter(int i) { return new Rectangle(M + W - (3 - i) * Bar - (2 - i) * S(8), M, Bar, Bar); } Rectangle Field { get { return new Rectangle(M, M, W - 3 * (Bar + S(8)), Bar); } }

        public FindWindow()
        {
            back = shot;             using (var g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f * TextScale(); AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; Text = "FindDeck"; KeyPreview = true; fw = W + 2 * M; fh = PanelY + Pad + View + M; Size = new Size(fw, fh);
            bool noto = Has("Noto Sans KR") && Has("Noto Sans KR Medium"); string f = noto ? "Noto Sans KR" : OsdTheme.TextFontName, m = noto ? "Noto Sans KR Medium" : f; var heavy = noto ? FontStyle.Regular : FontStyle.Bold; // Windows 11에 들어 있는 본고딕. 없으면 Segoe + 맑은 고딕
            big = new Font(f, 20 * s, GraphicsUnit.Pixel); title = new Font(f, 14 * s, GraphicsUnit.Pixel); small = new Font(f, 12 * s, GraphicsUnit.Pixel); head = new Font(m, 12 * s, heavy, GraphicsUnit.Pixel); answer = new Font(m, 26 * s, heavy, GraphicsUnit.Pixel); string gl = "Segoe Fluent Icons"; using (var t = new Font(gl, 10)) if (t.Name != gl) gl = "Segoe MDL2 Assets"; glyph = new Font(gl, 18 * s, GraphicsUnit.Pixel);
            foreach (var x in new[] { big, title, small, head, answer }) hangul[x] = noto ? x : new Font("Malgun Gothic", x.Size * 0.97f, x.Style, GraphicsUnit.Pixel);
            icons = new FindIcons(S(28)); icons.Ready += Redraw; files.Found += (id, l, n, t) => Post(() => { if (id != ask) return; found = l; total = n; ms = t; Build(true); });
            box.Bounds = new Rectangle(TextAt, -S(80), S(600), S(30)); box.Font = big; Controls.Add(box); box.TextChanged += delegate { moved = false; note = null; Search(); }; // 글자 입력(한글 조합 포함)은 보이지 않는 입력칸이 받고, 그리기는 직접 한다
            blink = new Timer { Interval = 530 }; blink.Tick += delegate { caret = !caret; Redraw(); }; var h = Handle; FindApps.Refresh();
        }
        void Post(Action a) { try { if (IsHandleCreated) BeginInvoke(a); } catch (InvalidOperationException) { } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80 | 0x80000; return c; } }
        protected override bool ShowWithoutActivation { get { return false; } }

        static float TextScale() { try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility")) if (k != null) return Math.Min(1.5f, Math.Max(1f, Convert.ToInt32(k.GetValue("TextScaleFactor", 100)) / 100f)); } catch (Exception) { } return 1; } // Windows 글자 크기 설정을 따른다

        void Theme()
        {
            bool light = false, clear = true; try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) if (k != null) { light = Convert.ToInt32(k.GetValue("SystemUsesLightTheme", 0)) != 0; clear = Convert.ToInt32(k.GetValue("EnableTransparency", 1)) != 0; } } catch (Exception) { }
            dark = !light; accent = OsdTheme.Current().Fill;
            glass = clear && !SystemInformation.HighContrast; int v = 1; Native.DwmSetWindowAttribute(Handle, 3, ref v, 4); // 창 여닫는 기본 움직임은 끄고 직접 나타나게 한다
        }
        // 유리를 맑게 해 두면 테마보다 뒤 화면의 밝기가 글자를 좌우한다. 판이 어두워 보일 자리면 어두운 유리와 흰 글자로 연다
        void Suit(float stay)
        {
            if (!GlassLook.Bare) return; float l = back.Light(new RectangleF(M, M, W, fh - 2 * M)); bool now = l < 135 + (dark ? stay : -stay); if (now == dark) return; dark = now; accent = OsdTheme.AccentFor(!dark);
        }
        // 열려 있는 동안 뒤 화면을 계속 따라간다. 우리 창은 빼고 읽는다
        void Follow()
        {
            if (!glass || !Visible) { if (live != null) live.Pause(); return; }
            if (live == null) live = new LiveGlass(this, s, (g, r) => { if (!Visible || hold || !glass || r != Bounds) return; back = g; Suit(20); float t = dark ? 1 : 0; if (tone.T != t) { tone.T = t; if (show.Still) Animate(); else tone.Set(t); } plateOld = true; pillText = null; Redraw(); });
            if (live.Broken) return; var look = new List<Rectangle> { new Rectangle(Left + M, Top + M, W, Bar) }; if (PanelH > 0) look.Add(new Rectangle(Left + M, Top + PanelY, W, PanelH)); live.Set(Bounds, look.ToArray(), new[] { Handle });
        }
        public void Open()
        {
            back = shot;             Theme(); FindApps.Refresh(); var a = Screen.FromPoint(Cursor.Position).WorkingArea; moved = false; note = null; found = new List<FindItem>(); total = -2; mode = 0; box.Text = ""; Location = new Point(a.X + (a.Width - fw) / 2, a.Y + (int)(a.Height * 0.2) - M); roll.Set(0); push.Set(0); hit = null; for (int k = 0; k < 3; k++) lit[k].Set(0); try { bool gone = Ghost.Kill(); if (glass && (gone || Environment.TickCount - closedAt < 60)) { DwmFlush(); if (gone) DwmFlush(); } if (glass) { back.Take(Bounds, s); Suit(0); } else back.Clear(); } catch (Exception) { back.Clear(); } tone.Set(dark ? 1 : 0); plateOld = true; pillText = null; Search(); lastMouse = Cursor.Position;
            opened++; openedAt = Environment.TickCount; again = false; show.Set(0); show.T = 1; grow.Set(PanelH); Paint1(); hold = true; Show(); Win.Activate(Handle); Activate(); box.Focus(); hold = false; caret = true; blink.Start(); Animate(); Follow();
        }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); box.Focus(); } protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); box.Focus(); } // 글자는 늘 입력칸으로
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (hold || !Visible) return; int id = opened; var t = new Timer { Interval = 60 };
            t.Tick += delegate { t.Dispose(); if (!Visible || hold || id != opened || Native.GetForegroundWindow() == Handle) return; if (!again && Environment.TickCount - openedAt < 500) { again = true; Win.Activate(Handle); box.Focus(); } else Hide(); }; t.Start(); } // 여는 순간 앞 창이 포커스를 도로 가져가면 한 번은 되찾는다
        // 포커스가 바뀌지 않는 곳(독, 바탕화면, 창 둘레 그림자)을 눌러도 닫힌다
        public volatile bool Up; [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder t, int n);
        public void Clicked(Point p)
        {
            if (!Visible || hold) return; var q = new Point(p.X - Left, p.Y - Top); if (Field.Contains(q) || new Rectangle(M, PanelY, W, PanelNow).Contains(q)) return; for (int i = 0; i < 3; i++) if (Filter(i).Contains(q)) return;
            var t = new System.Text.StringBuilder(80); GetClassName(WindowFromPoint(p), t, 80); if (t.ToString().IndexOf("IME", StringComparison.OrdinalIgnoreCase) >= 0) return; Hide(); /* 한자·일본어 후보 창을 누른 것은 입력이다 */
        }
        int opened, openedAt; bool again;
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Up = Visible; if (!Visible) { blink.Stop(); closedAt = Environment.TickCount; if (live != null) live.Pause(); back = shot; back.Clear(); files.Ask(++ask, ""); } }

        // 시험용: 가짜 배경 위에 그려 본다
        internal void TestOpen(bool d, Bitmap bg) { Theme(); dark = d; tone.Set(d ? 1 : 0); glass = true; var px = new int[fw * fh]; using (var b = new Bitmap(fw, fh, PixelFormat.Format32bppRgb)) { using (var g = Graphics.FromImage(b)) g.DrawImage(bg, 0, 0, bg.Width, bg.Height); var l = b.LockBits(new Rectangle(0, 0, fw, fh), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); Marshal.Copy(l.Scan0, px, 0, px.Length); b.UnlockBits(l); } back.Use(px, fw, fh, s); plateOld = true; pillText = null; hold = true; Show(); Search(); }
        internal Bitmap TestFace() { return face; } internal void TestPaint(bool all) { if (all) plateOld = true; Paint1(); }

        // ---------------- 찾기 ----------------
        static FindItem[] commands; static FindItem Cmd(string name, string alias, string g, Action run) { var i = FindApps.Make(FindKind.Command, name, "명령", "cmd:" + name, alias, 0); i.Glyph = g; i.Run = run; return i; }
        static FindItem[] Commands
        {
            get
            {
                return commands ?? (commands = new[] {
                    Cmd("모니터 모두 끄기", "monitor off", "\uE7F4", BrightnessModule.TurnOffDisplays), Cmd("화면 녹화", "record", "\uE714", () => Later(() => SgcApp.Instance.Record.Toggle())), Cmd("앱별 소리 조절", "mixer volume", "\uE767", () => Later(() => SgcApp.Instance.Mixer.Toggle())), Cmd("SGCtoys 대시보드", "dashboard settings", "\uE713", () => SgcApp.Instance.ShowDashboard()),
                    Cmd("화면 잠금", "lock", "\uE72E", () => LockWorkStation()), Cmd("절전", "sleep", "\uE708", () => Application.SetSuspendState(PowerState.Suspend, false, false)), Cmd("휴지통 열기", "trash recycle bin", "\uE74D", () => Apps.RunTarget("shell:RecycleBinFolder", "")), Cmd("다운로드 폴더", "downloads", "\uE896", () => Apps.RunTarget("shell:Downloads", "")),
                    Cmd("Windows 업데이트", "update", "\uE895", () => Go("ms-settings:windowsupdate")), Cmd("블루투스 설정", "bluetooth", "\uE702", () => Go("ms-settings:bluetooth")), Cmd("소리 설정", "sound", "\uE767", () => Go("ms-settings:sound")), Cmd("디스플레이 설정", "display", "\uE7F4", () => Go("ms-settings:display")), Cmd("설치된 앱", "uninstall apps", "\uE71D", () => Go("ms-settings:appsfeatures")) });
            }
        }
        static void Later(Action a) { var t = new Timer { Interval = 200 }; t.Tick += delegate { t.Dispose(); a(); }; t.Start(); } // 이 창이 완전히 사라진 뒤에
        static void Go(string u) { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); }
        void Search() { string q = box.Text.Trim(); ask++; if (q.Length > 0 && mode != 1) files.Ask(ask, (mode == 2 ? "file: " : mode == 3 ? "folder: " : "") + q); else { found = new List<FindItem>(); total = -2; } Build(false); }

        void Build(bool keep)
        {
            string q = box.Text.Trim(); var keepItem = keep && moved && sel >= 0 && sel < rows.Count ? rows[sel].Item : null; rows.Clear();
            if (q.Length == 0) { var l = FindHistory.Best(7).FindAll(x => mode == 0 || (mode == 1) == (x.Kind == FindKind.App || x.Kind == FindKind.Command) && (mode != 2 || x.Kind == FindKind.File) && (mode != 3 || x.Kind == FindKind.Folder)); if (l.Count > 0) { Add("자주 연 항목", l); } }
            else
            {
                string shown, r = FindCalc.Eval(q, out shown); if (mode != 0) r = null; if (r != null) rows.Add(new Row { Item = new FindItem { Kind = FindKind.Calc, Title = r, Sub = shown }, H = S(76) });
                bool op = q.IndexOfAny(new[] { '\\', '*', '|', '"' }) >= 0 || System.Text.RegularExpressions.Regex.IsMatch(q, @"\b(ext|size|dm|file|folder):"); var hit = new List<KeyValuePair<double, FindItem>>(); if (!op && mode < 2) foreach (var set in new[] { FindApps.All, Commands }) foreach (var a in set) { double p = FindApps.Match(a, q); if (p > 0) hit.Add(new KeyValuePair<double, FindItem>(p + FindHistory.Boost(a.Target), a)); }
                hit.Sort((a, b) => b.Key.CompareTo(a.Key)); var apps = new List<FindItem>(); var seen = new HashSet<string>(); foreach (var x in hit) if (apps.Count < 5 && (x.Key > 25 || apps.Count == 0) && seen.Add(x.Value.Kind + x.Value.Title)) apps.Add(x.Value); Add("프로그램", apps); Add(mode == 3 ? "폴더" : "파일", found);
                if (total == -1 && !FindClient.HasEngine) rows.Add(new Row { H = S(48), Item = new FindItem { Kind = FindKind.Command, Glyph = "\uE8B7", Title = "파일 검색 켜기", Sub = "관리자 승인이 한 번 필요해요", Run = () => System.Threading.ThreadPool.QueueUserWorkItem(delegate { var e = FindClient.Install(); if (e != null) SgcApp.StartLog("find install: " + e); }) } });
                if (!op && r == null && mode == 0) rows.Add(new Row { H = S(48), Item = new FindItem { Kind = FindKind.Web, Glyph = "\uE774", Title = "“" + q + "” 웹에서 찾기", Sub = "Google", Target = "https://www.google.com/search?q=" + Uri.EscapeDataString(q) } });
            }
            if (q.Length > 0 && rows.Count == 0 && (total >= 0 || mode == 1)) rows.Add(new Row { Head = "찾은 " + (mode == 1 ? "프로그램" : mode == 3 ? "폴더" : "파일") + "이 없어요".Replace("이 없", mode == 3 ? "가 없" : "이 없"), H = S(40) });
            int y = 0; foreach (var x in rows) { x.Y = y; y += x.H; } full = y; sel = keepItem == null ? -1 : rows.FindIndex(x => x.Item != null && x.Item.Kind == keepItem.Kind && x.Item.Target == keepItem.Target); if (sel < 0) { sel = rows.FindIndex(x => x.Item != null); Scroll1(0); } if (roll.T > Limit || !moving) Scroll1(Math.Max(0, Math.Min(scroll, Limit))); if (PanelH != lastPanel) { lastPanel = PanelH; plateOld = true; if (live != null) Follow(); } caret = true; Redraw();
        }
        readonly Spring show = new Spring(), grow = new Spring(); readonly Sheet sheet = new Sheet(); int PanelNow { get { return (int)Math.Round(grow.X); } } // 나타남, 결과 판의 지금 높이
        PointF Pin { get { return new PointF(fw / 2f, M + Bar / 2f); } }
        public new void Hide() { if (Visible && face != null && show.X > .2f) { Ghost.Fade((Bitmap)face.Clone(), Location, Pin, 0); } base.Hide(); }
        int lastPanel; void Mode(int m) { mode = mode == m ? 0 : m; for (int k = 0; k < 3; k++) { if (hit == null) lit[k].Set(mode == k + 1 ? 1 : 0); else lit[k].T = mode == k + 1 ? 1 : 0; } if (hit != null) Animate(); plateOld = true; found = new List<FindItem>(); total = -2; moved = false; Search(); }
        void Add(string head, List<FindItem> l) { if (l.Count == 0) return; rows.Add(new Row { Head = head, H = S(28) }); foreach (var i in l) rows.Add(new Row { Item = i, H = S(48) }); }

        // ---------------- 손맛: 마우스로 만지는 것만 스프링으로 움직인다. 단축키와 화살표는 늘 즉시 ----------------
        readonly Spring roll = new Spring(), push = new Spring(); readonly Spring[] lit = { new Spring(), new Spring(), new Spring() }; volatile bool moving; int closedAt; Stopwatch clock = new Stopwatch(); object hit; Point downAt; int dragBar = -1; bool inside;
        bool Calm { get { bool on = true; SystemParametersInfo(0x1042, 0, ref on, 0); return !on; } } // Windows "애니메이션 효과"를 끈 사람에게는 움직이지 않는다
        void Animate()
        {
            if (Calm) { roll.Set(Math.Max(0, Math.Min(Limit, roll.T))); push.Set(push.T); tone.Set(tone.T); show.Set(show.T); grow.Set(grow.T); foreach (var l in lit) l.Set(l.T); scroll = (int)roll.X; plateOld = true; Redraw(); return; } if (moving) return; moving = true; clock.Restart();
            new System.Threading.Thread(() => { while (moving) { DwmFlush(); var done = new System.Threading.ManualResetEvent(false); try { BeginInvoke((Action)(() => { Tick(); done.Set(); })); } catch (InvalidOperationException) { moving = false; return; } done.WaitOne(200); } }) { IsBackground = true, Name = "FindDeck motion" }.Start(); // 화면이 새로 그려지는 박자에 맞춘다
        }
        void Tick()
        {
            float dt = Math.Min(.034f, (float)clock.Elapsed.TotalSeconds); clock.Restart(); if (!show.Still) { show.Step(dt, .30f, .002f); if (roll.Still && push.Still && grow.Still && lit[0].Still && lit[1].Still && lit[2].Still) { if (!Visible) { moving = false; return; } moving = !show.Still; Push(); return; } } if (!grow.Still) { grow.Step(dt, .24f, .5f); plateOld = true; } roll.Step(dt, .26f, .4f); push.Step(dt, push.T > 0 ? .10f : .24f, .004f); bool glow = false; foreach (var l in lit) if (!l.Still) { l.Step(dt, .22f, .004f); glow = true; } if (!tone.Still) { tone.Step(dt, .30f, .004f); pillText = null; glow = true; } if (glow || (hit is Rectangle && !push.Still)) plateOld = true;
            scroll = (int)Math.Round(roll.X); if (!Visible || (roll.Still && push.Still && !glow && show.Still && grow.Still)) moving = false; if (Visible) Paint1();
        }
        int Limit { get { return Math.Max(0, full + Tail - View); } }
        void Scroll1(int to) { scroll = to; roll.Set(to); }

        // ---------------- 고르기 ----------------
        FindItem Now { get { return sel >= 0 && sel < rows.Count ? rows[sel].Item : null; } }
        void Step(int d) { int i = sel; do i += d; while (i >= 0 && i < rows.Count && rows[i].Item == null); if (i < 0 || i >= rows.Count) { if (d < 0) Scroll1(0); } else { sel = i; moved = true; } See(); }
        void See() { if (sel >= 0 && sel < rows.Count) { var r = rows[sel]; int top = sel > 0 && rows[sel - 1].Head != null ? rows[sel - 1].Y : r.Y; if (top < scroll) Scroll1(top); if (r.Y + r.H > scroll + View - Tail) Scroll1(r.Y + r.H - View + Tail); } Redraw(); }
        void Say(string t) { note = t; if (noteOff != null) noteOff.Dispose(); noteOff = new Timer { Interval = 1600 }; noteOff.Tick += delegate { noteOff.Stop(); note = null; Redraw(); }; noteOff.Start(); Redraw(); }
        void Do(int how) // 0 열기, 1 있는 폴더, 2 관리자로, 3 복사
        {
            var i = Now; if (i == null) return; bool file = i.Kind == FindKind.File || i.Kind == FindKind.Folder;
            try
            {
                if (i.Kind == FindKind.Calc) { Clipboard.SetText(i.Title.Split(' ')[0].Replace(",", "")); if (how == 0) Hide(); else Say("복사했어요"); return; }
                if (how == 3) { Clipboard.SetText(file ? i.Target : i.Title); Say(file ? "경로를 복사했어요" : "이름을 복사했어요"); return; }
                if (file && how != 1 && !File.Exists(i.Target) && !Directory.Exists(i.Target)) { Say("파일이 없거나 열 권한이 없어요"); return; }
                Hide(); FindHistory.Add(i); if (i.Run != null) { i.Run(); return; } if (how == 1 && file) { Process.Start("explorer.exe", "/select,\"" + i.Target + "\""); return; }
                if (i.Kind == FindKind.App && how != 2) { Apps.RunTarget(i.Target, ""); return; } var p = new ProcessStartInfo(i.Target) { UseShellExecute = true }; if (how == 2) p.Verb = "runas"; if (i.Kind == FindKind.File) p.WorkingDirectory = Path.GetDirectoryName(i.Target); Process.Start(p);
            }
            catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode == 1155) Process.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + i.Target); else if (e.NativeErrorCode != 1223) SgcApp.StartLog("find open: " + e.Message); } catch (Exception e) { SgcApp.StartLog("find open: " + e.Message); }
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            switch (k)
            {
                case Keys.Escape: if (box.TextLength > 0) box.Text = ""; else Hide(); return true; case Keys.Down: Step(1); return true; case Keys.Up: Step(-1); return true; case Keys.PageDown: for (int i = 0; i < 7; i++) Step(1); return true; case Keys.PageUp: for (int i = 0; i < 7; i++) Step(-1); return true; case Keys.Tab: Mode((mode + 1) % 4 == 0 ? mode : mode + 1); return true; case Keys.Shift | Keys.Tab: Mode(mode == 0 ? 3 : mode == 1 ? 1 : mode - 1); return true;
                case Keys.Enter: Do(0); return true; case Keys.Control | Keys.Enter: Do(1); return true; case Keys.Control | Keys.Shift | Keys.Enter: Do(2); return true; case Keys.Control | Keys.C: if (box.SelectionLength > 0) return false; Do(3); return true; case Keys.Alt | Keys.F4: Hide(); return true;
            }
            bool r = base.ProcessCmdKey(ref m, k); caret = true; Redraw(); return r; // 화살표로 옮긴 커서를 바로 그린다
        }
        int Hit(Point p) { if (p.X < M || p.X > M + W || p.Y < PanelY + Pad || p.Y >= PanelY + PanelH - S(4) || Act(p) >= 0) return -1; int y = p.Y - PanelY - Pad + scroll; return rows.FindIndex(r => r.Item != null && y >= r.Y && y < r.Y + r.H); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Cursor.Position == lastMouse) return; lastMouse = Cursor.Position; // 가만히 둔 마우스가 선택을 빼앗지 않게
            if (dragBar >= 0) { float tr = View - S(56), th = Math.Max(S(28), tr * View / (full + Tail)); Scroll1((int)Math.Max(0, Math.Min(Limit, (e.Y - dragBar - PanelY - S(28)) * Limit / Math.Max(1, tr - th)))); Redraw(); return; }
            if (hit != null)
            {
                bool far = Math.Abs(e.X - downAt.X) + Math.Abs(e.Y - downAt.Y) > S(10); var n = Now; if (far && hit is int && n != null && (n.Kind == FindKind.File || n.Kind == FindKind.Folder) && (File.Exists(n.Target) || Directory.Exists(n.Target))) { push.T = 0; hit = null; Animate(); hold = true; try { DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { n.Target }), DragDropEffects.Copy | DragDropEffects.Link); } finally { hold = false; } if (Native.GetForegroundWindow() != Handle) Hide(); return; } // 끌어서 다른 창에 놓기
                bool over = Equals(Under(e.Location), hit); if (over != inside) { inside = over; push.T = over ? 1 : 0; Animate(); } return; // 누른 채 벗어나면 취소, 돌아오면 다시 눌림
            }
            int i = Hit(e.Location); if (i >= 0 && i != sel) { sel = i; moved = true; Redraw(); }
        }
        // 정밀 터치패드의 작은 값은 손가락을 그대로 따라가고, 마우스 휠 한 칸은 부드럽게 이어 간다. 끝에서는 살짝 밀렸다 돌아온다
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (full + Tail <= View) return; float by = -e.Delta * S(48) * 2 / 120f, to = roll.T + by; if (to < 0 || to > Limit) { bool edge = roll.T <= 0 && by < 0 || roll.T >= Limit && by > 0; to = Math.Max(0, Math.Min(Limit, to)); if (edge) roll.V = Math.Max(-S(700), Math.Min(S(700), roll.V + by * 7)); } if (e.Delta % 120 != 0 && roll.T != to) Scroll1((int)to); roll.T = to; int i = Hit(e.Location); if (i >= 0) { sel = i; moved = true; } Animate();
        }
        object Under(Point p) { int a = Act(p); if (a >= 0) return "a" + a; for (int k = 0; k < 3; k++) if (Filter(k).Contains(p)) return Filter(k); int i = Hit(p); return i >= 0 ? (object)i : null; }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            downAt = e.Location; if (e.Button == MouseButtons.Right) { int i = Hit(e.Location); if (i >= 0) { sel = i; moved = true; Redraw(); Popup(e.Location); } return; } if (e.Button != MouseButtons.Left) return;
            if (full + Tail > View && e.X > M + W - S(14) && e.X <= M + W && e.Y > PanelY && e.Y < PanelY + PanelH) { float tr = View - S(56), th = Math.Max(S(28), tr * View / (full + Tail)), py = PanelY + S(28) + (tr - th) * scroll / Math.Max(1, Limit); dragBar = e.Y >= py && e.Y <= py + th ? (int)(e.Y - py) : (int)(th / 2); return; }
            hit = Under(e.Location); if (hit != null) { if (hit is int) { sel = (int)hit; moved = true; } inside = true; push.T = 1; Animate(); return; } // 누르는 순간 반응하고, 실행은 뗄 때
            if (Field.Contains(e.Location) && box.TextLength > 0) { using (var g = CreateGraphics()) { int best = 0; float d = 1e9f; for (int k = 0; k <= box.TextLength; k++) { float x = Math.Abs(TextX(g, k) - e.X); if (x < d) { d = x; best = k; } } box.Select(best, 0); if (e.Clicks > 1) box.SelectAll(); } caret = true; Redraw(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return; dragBar = -1; var h = hit; if (h == null) return; bool go = inside && Equals(Under(e.Location), h); push.T = 0; if (go) { if (h is string) Do(int.Parse(((string)h).Substring(1))); else if (h is int) Do((ModifierKeys & Keys.Control) != 0 ? 1 : 0); else for (int k = 0; k < 3; k++) if (Filter(k).Equals(h)) Mode(k + 1); } if (Visible) Animate(); else hit = null;
        }
        float Pressed(object o) { return hit != null && hit.Equals(o) ? push.X : 0; }
        int Act(Point p) { foreach (var x in hot) if (x.Key.Contains(p)) return x.Value; return -1; }
        void Popup(Point p)
        {
            var i = Now; bool file = i.Kind == FindKind.File || i.Kind == FindKind.Folder; var m = new SoftMenu(); m.Items.Add(i.Kind == FindKind.Calc ? "결과 복사" : "열기", null, delegate { Do(0); }); if (file) { m.Items.Add("있는 폴더 열기", null, delegate { Do(1); }); m.Items.Add("경로 복사", null, delegate { Do(3); }); } if (i.Kind == FindKind.App) m.Items.Add("관리자 권한으로 실행", null, delegate { Do(2); }); hold = true; m.Closed += delegate { hold = false; Post(() => m.Dispose()); }; m.Show(this, p);
        }

        // ---------------- 그리기: 투명도가 있는 그림을 만들어 창 전체로 올린다 ----------------
        void Redraw() { if (dirty) return; dirty = true; Post(() => { dirty = false; if (Visible) Paint1(); }); }
        void Paint1() { if (drawing) return; drawing = true; try { Surface(); if (grow.T != PanelH) { grow.T = PanelH; Animate(); } if (plateOld) Plate(); Marshal.Copy(plate, 0, bits, plate.Length); using (var g = Graphics.FromImage(face)) Draw(g); Push(); } finally { drawing = false; } }
        void Push() { if (mem == IntPtr.Zero) return; if (show.X < 1) { sheet.Push(Handle, Location, face, .94f + .06f * show.X, Pin, Math.Min(1, show.X * 1.4f)); return; } var p = Location; var z = new Size(fw, fh); var o = Point.Empty; var b = new BLEND { alpha = 255, fmt = 1 }; UpdateLayeredWindow(Handle, IntPtr.Zero, ref p, ref z, mem, ref o, 0, ref b, 2); }
        void Surface()
        {
            if (face != null) return; IntPtr dc = GetDC(IntPtr.Zero); var b = new BMI { size = 40, w = fw, h = -fh, planes = 1, bpp = 32 }; mem = CreateCompatibleDC(dc); dib = CreateDIBSection(dc, ref b, 0, out bits, IntPtr.Zero, 0); old = SelectObject(mem, dib); ReleaseDC(IntPtr.Zero, dc); face = new Bitmap(fw, fh, fw * 4, PixelFormat.Format32bppPArgb, bits); list = new Bitmap(W, View + Pad, PixelFormat.Format32bppPArgb); plate = new int[fw * fh];
        }
        void Free() { if (live != null) { live.End(); live = null; } sheet.Dispose(); if (face == null) return; face.Dispose(); list.Dispose(); face = null; SelectObject(mem, old); DeleteObject(dib); DeleteDC(mem); mem = IntPtr.Zero; }
        protected override void OnHandleDestroyed(EventArgs e) { Free(); base.OnHandleDestroyed(e); }

        // 조작하는 것은 유리(잘 비치고 가장자리가 휨), 내용이 놓이는 판은 두꺼운 재질(글자가 잘 읽힘)
        static Color Mix(Color a, Color b, float t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
        GlassPane Clear(RectangleF r, float on) { Color t = Mix(Mix(Color.FromArgb(247, 247, 250), Color.FromArgb(22, 22, 26), tone.X), accent, on); return new GlassPane { R = r, Rad = r.Height / 2f, Band = 20 * s, Bend = 34 * s, Keep = glass ? By(.42f, .46f) - .22f * on : 0, Rim = glass ? By(.42f, .60f) : .12f, Shade = dark ? .26f : .13f, Tint = t }; }
        GlassPane Panel() { return new GlassPane { R = new Rectangle(M, PanelY, W, PanelNow), Rad = Math.Min(S(28), PanelNow / 2f), Band = 12 * s, Bend = 16 * s, Keep = glass ? (dark ? .24f : .24f) : 0, Rim = glass ? By(.26f, .55f) : .10f, Shade = dark ? .38f : .22f, Tint = Mix(Color.FromArgb(247, 247, 250), Color.FromArgb(28, 28, 31), tone.X) }; }
        void Plate() { plateOld = false; Array.Clear(plate, 0, plate.Length); var l = new List<GlassPane> { Clear(Field, 0) }; for (int i = 0; i < 3; i++) { RectangleF q = Filter(i); float k = -q.Width * .035f * Pressed(Filter(i)); q.Inflate(k, k); l.Add(Clear(q, lit[i].X)); } if (PanelNow > S(4)) l.Add(Panel()); back.Draw(plate, fw, fh, 0, 0, l, s); }

        static readonly StringFormat Tight = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap }, Dots = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip, Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
        float shift; float TextX(Graphics g, int n) { g.TextRenderingHint = TextRenderingHint.AntiAlias; return TextAt - shift + (n == 0 ? 0 : g.MeasureString(box.Text.Substring(0, Math.Min(n, box.TextLength)), For(big, box.Text), 100000, Tight).Width); }
        int Composing() { IntPtr c = ImmGetContext(box.Handle); if (c == IntPtr.Zero) return 0; int n = ImmGetCompositionStringW(c, 8, IntPtr.Zero, 0); ImmReleaseContext(box.Handle, c); return n > 0 ? n / 2 : 0; }
        static bool Has(string n) { using (var f = new Font(n, 10)) return f.Name == n; }
        Font For(Font f, string t) { if (t != null) foreach (char c in t) if (c >= 0x1100 && (c < 0x2000 || c > 0x2E7F)) return hangul[f]; return f; } // GDI+는 Segoe에 없는 한글을 명조로 바꿔 그린다
        static readonly StringFormat Far = new StringFormat(Dots) { Alignment = StringAlignment.Far };
        static readonly StringFormat Mid = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        float By(float d, float l) { return l + (d - l) * tone.X; } Color Ink { get { return Mix(Color.FromArgb(0x1D, 0x1D, 0x1F), Color.White, tone.X); } } Color Soft { get { return Color.FromArgb(dark ? 185 : 190, Ink); } }
        void Draw(Graphics g)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias; g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; hot.Clear();
            using (var bi = new SolidBrush(Ink)) using (var bs = new SolidBrush(Soft)) using (var ba = new SolidBrush(accent))
            {
                // 검색줄
                var f = Field; float lh = big.GetHeight(g), ty = f.Y + (Bar - lh) / 2; g.DrawString("\uE721", glyph, bs, new RectangleF(IconAt, f.Y, S(28), Bar), Mid); int cl = Composing(), at = Math.Min(box.TextLength, box.SelectionStart + (box.SelectionLength == 0 ? cl : box.SelectionLength)); shift = 0; float cx = TextX(g, at), room = f.Right - S(26); if (cx > room) { shift = cx - room; cx = room; }
                var keep = g.Save(); g.SetClip(new Rectangle(TextAt - S(2), f.Y, f.Right - S(22) - TextAt, Bar)); if (box.TextLength == 0) { using (var b = new SolidBrush(Color.FromArgb(dark ? 130 : 120, Ink))) g.DrawString(ModeHint[mode], For(big, ModeHint[mode]), b, TextAt + (caret ? S(3) : S(3)), ty, Tight); }
                else { if (box.SelectionLength > 0 && cl == 0) { float a = TextX(g, box.SelectionStart), z = TextX(g, box.SelectionStart + box.SelectionLength); using (var bx = new SolidBrush(Color.FromArgb(95, accent))) using (var p = Ui.RoundRect(new RectangleF(a, f.Y + S(14), Math.Max(1, z - a), Bar - S(28)), 4 * s)) g.FillPath(bx, p); } g.DrawString(box.Text, For(big, box.Text), bi, TextAt - shift, ty, Tight); }
                if (caret && (box.SelectionLength == 0 || cl > 0)) using (var p = Ui.RoundRect(new RectangleF(cx, f.Y + (Bar - S(24)) / 2f, Math.Max(2, S(2)), S(24)), s)) g.FillPath(ba, p); g.Restore(keep);
                for (int i = 0; i < 3; i++) { using (var b = new SolidBrush(lit[i].X > .5f ? (accent.GetBrightness() > .55 ? Color.Black : Color.White) : Color.FromArgb(dark ? 220 : 200, Ink))) g.DrawString(ModeGlyph[i], glyph, b, Filter(i), Mid); } if (rows.Count == 0) return;
                // 결과: 따로 그린 뒤 위아래 끝을 서서히 흐리게 (스크롤 끝 효과)
                int vis = PanelNow; if (vis < S(8)) return; using (var c = Graphics.FromImage(list)) { c.Clear(Color.Transparent); c.TextRenderingHint = TextRenderingHint.AntiAlias; c.SmoothingMode = SmoothingMode.AntiAlias; c.PixelOffsetMode = PixelOffsetMode.HighQuality; c.InterpolationMode = InterpolationMode.HighQualityBicubic; c.TranslateTransform(-M, 0); Items(c, vis, bi, bs, ba); } bool more = full + Tail > View; Fade(vis, scroll > 0 ? S(22) : 0, more ? Tail + S(8) : 0);
                keep = g.Save(); using (var p = Ui.RoundRect(new RectangleF(M, PanelY, W, vis), Math.Min(S(28), vis / 2f))) g.SetClip(p); g.PixelOffsetMode = PixelOffsetMode.Default; g.DrawImage(list, new Rectangle(M, PanelY, W, vis), 0, 0, W, vis, GraphicsUnit.Pixel); g.Restore(keep); g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (more) { float all = full + Tail, tr = View - S(56), th = Math.Max(S(28), tr * View / all), py = PanelY + S(28) + (tr - th) * scroll / Math.Max(1, all - View); using (var p = Ui.RoundRect(new RectangleF(M + W - S(7), py, S(3), th), 1.5f * s)) using (var b = new SolidBrush(Color.FromArgb(80, Ink))) g.FillPath(b, p); }
                Actions(g, bi, bs);
            }
        }
        void Fade(int h, int top, int bottom)
        {
            var l = list.LockBits(new Rectangle(0, 0, W, list.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb); var row = new int[W]; for (int y = 0; y < h; y++) { float k = 1; if (y < top) k = (float)y / top; if (h - y < bottom) { float t = (h - y) / (float)bottom; k = Math.Min(k, t < .74f ? 0 : (t - .74f) / .14f); } if (k >= 1) continue; int q = (int)(k * 256); var at = l.Scan0 + y * l.Stride; Marshal.Copy(at, row, 0, W); for (int x = 0; x < W; x++) { int c = row[x]; if (c != 0) row[x] = (int)(((uint)(c >> 24 & 255) * q >> 8) << 24 | ((uint)(c & 0xFF00FF) * q >> 8 & 0xFF00FF) | ((uint)(c >> 8 & 255) * q >> 8) << 8); } Marshal.Copy(row, 0, at, W); } list.UnlockBits(l);
        }
        void Items(Graphics g, int vis, Brush bi, Brush bs, Brush ba)
        {
            float edge = M + W - S(22); for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; int y = Pad + r.Y - scroll; if (y + r.H < 0 || y > vis) continue; if (r.Head != null) { g.DrawString(r.Head, For(head, r.Head), bs, new RectangleF(IconAt, y, W - S(44), r.H), Dots); continue; } var it = r.Item;
                float pr = Pressed(i); var gs = g.Save(); if (pr > 0) { float z = 1 - .018f * pr; g.TranslateTransform(M + W / 2f, y + r.H / 2f); g.ScaleTransform(z, z); g.TranslateTransform(-M - W / 2f, -y - r.H / 2f); }
                if (i == sel) using (var p = Ui.RoundRect(new RectangleF(M + Pad, y, W - 2 * Pad, r.H), S(18))) using (var b = new SolidBrush(Color.FromArgb((int)((dark ? 34 : 24) * (1 + pr * .6f)), Ink))) g.FillPath(b, p); // 판의 둥근 모서리와 중심이 같게
                if (it.Kind == FindKind.Calc) { g.DrawString(it.Sub, For(title, it.Sub), bs, new RectangleF(TextAt, y + S(8), edge - TextAt, S(22)), Dots); g.DrawString(it.Title, For(answer, it.Title), bi, new RectangleF(TextAt, y + S(30), edge - TextAt, S(38)), Dots); g.DrawString("\uE8EF", glyph, ba, new RectangleF(IconAt, y, S(28), r.H), Mid); g.Restore(gs); continue; }
                if (it.Glyph != null || it.Kind == FindKind.Command) { using (var p = Ui.RoundRect(new RectangleF(IconAt, y + S(10), S(28), S(28)), S(8))) g.FillPath(ba, p); using (var b = new SolidBrush(accent.GetBrightness() > 0.55 ? Color.Black : Color.White)) using (var f = new Font(glyph.FontFamily, 15 * s, GraphicsUnit.Pixel)) g.DrawString(it.Glyph ?? GlyphOf(it), f, b, new RectangleF(IconAt, y + S(10), S(28), S(28) + 1), Mid); }
                else { var ic = icons.Get(it); if (ic != null) lock (ic) g.DrawImage(ic, new Rectangle(IconAt, y + S(10), S(28), S(28))); else g.DrawString("\uE7C3", glyph, bs, new RectangleF(IconAt, y + S(10), S(28), S(28)), Mid); }
                bool file = it.Kind == FindKind.File || it.Kind == FindKind.Folder; float room = edge - TextAt; if (it.Right != null) { var c = it.Right.Split('\t'); g.DrawString(c[1], For(small, c[1]), bs, new RectangleF(edge - S(90), y, S(90), r.H), Far); g.DrawString(c[0], For(small, c[0]), bs, new RectangleF(edge - S(166), y, S(72), r.H), Far); room -= S(182); } else if (it.Kind == FindKind.Web) { g.DrawString(it.Sub, For(small, it.Sub), bs, new RectangleF(edge - S(90), y, S(90), r.H), Far); room -= S(106); } // 크기와 날짜는 줄마다 같은 자리에
                if (!file) { g.DrawString(it.Title, For(title, it.Title), bi, new RectangleF(TextAt, y, room, r.H), Dots); g.Restore(gs); continue; }
                g.DrawString(it.Title, For(title, it.Title), bi, new RectangleF(TextAt, y + S(4), room, S(21)), Dots); string sub = Crumbs(g, it, room); g.DrawString(sub, For(small, sub), bs, new RectangleF(TextAt, y + S(25), room, S(18)), Dots); g.Restore(gs);
            }
        }
        // 아래에 떠 있는 유리 단추. 눌러도 되고 단축키로도 된다
        void Actions(Graphics g, Brush bi, Brush bs)
        {
            var n = Now; if (n == null) return; bool file = n.Kind == FindKind.File || n.Kind == FindKind.Folder; string[] t = n.Kind == FindKind.Calc ? new[] { "복사", "Enter" } : file ? new[] { "열기", "Enter", "폴더", "Ctrl+Enter", "경로 복사", "Ctrl+C" } : n.Kind == FindKind.App ? new[] { "열기", "Enter", "관리자로", "Ctrl+Shift+Enter" } : new[] { "실행", "Enter" }; int[] act = file ? new[] { 0, 1, 3 } : new[] { 0, 2 };
            int hh = S(32), by = PanelY + PanelNow - S(10) - hh; if (PanelNow < S(70)) return; float gap = 16 * s, mid = 6 * s, w = gap; var ws = new float[t.Length]; for (int i = 0; i < t.Length; i++) { ws[i] = g.MeasureString(t[i], For(small, t[i]), 1000, Tight).Width; w += ws[i] + (i % 2 == 0 ? mid : gap); } var r = new Rectangle(M + W - S(12) - (int)w, by, (int)w, hh); string key = string.Join("|", t) + PanelNow + mode;
            if (key != pillText) { pillText = key; var px = new int[(r.Width + 2) * (hh + 2)]; var pane = Clear(r, 0); pane.Shade = 0; pane.Band = 12 * s; pane.Bend = 18 * s; pane.Keep *= .75f; pane.Tint = Color.FromArgb(232, Mix(Color.White, Color.FromArgb(58, 58, 63), tone.X)); back.Draw(px, r.Width + 2, hh + 2, r.X - 1, r.Y - 1, new[] { pane }, s); var b = new Bitmap(r.Width + 2, hh + 2, PixelFormat.Format32bppPArgb); var l = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb); Marshal.Copy(px, 0, l.Scan0, px.Length); b.UnlockBits(l); if (pill != null) pill.Dispose(); pill = b; }
            g.DrawImage(pill, new Rectangle(r.X - 1, r.Y - 1, pill.Width, pill.Height)); float x = r.X + gap; for (int i = 0, px0 = 0; i < t.Length; i += 2) { float pw = ws[i] + mid + ws[i + 1] + gap, k = Pressed("a" + act[i / 2]); if (k > 0) using (var p = Ui.RoundRect(new RectangleF(r.X + gap / 2 + px0 + S(1), by + S(4), pw - S(2), hh - S(8)), (hh - S(8)) / 2f)) using (var b = new SolidBrush(Color.FromArgb((int)(46 * k), Ink))) g.FillPath(b, p); px0 += (int)pw; } for (int i = 0; i < t.Length; i++) { g.DrawString(t[i], For(small, t[i]), i % 2 == 0 ? bi : bs, new RectangleF(x, by, ws[i] + S(6), hh), Dots); if (i % 2 == 0) hot.Add(new KeyValuePair<Rectangle, int>(new Rectangle((int)(x - gap / 2), by, (int)(ws[i] + mid + ws[i + 1] + gap), hh), act[i / 2])); x += ws[i] + (i % 2 == 0 ? mid : gap); }
            string info = note ?? (box.TextLength == 0 ? "" : total >= 0 ? (mode == 3 ? "폴더 " : "파일 ") + total.ToString("N0") + "개" + (total > found.Count ? " 중 " + found.Count : "") : total == -1 && FindClient.HasEngine ? "파일 색인을 준비하고 있어요" : ""); g.DrawString(info, For(small, info), note != null ? bi : bs, new RectangleF(IconAt, by, Math.Max(1, r.X - IconAt - S(12)), hh), Dots);
        }
        // C: › Users › … › 폴더. 맑은 고딕은 \\를 원화 기호로 그려서 갈매기표로 바꾸고, 길면 가운데를 줄인다
        string Crumbs(Graphics g, FindItem i, float room)
        {
            string t = i.Sub ?? ""; if (i.Kind != FindKind.File && i.Kind != FindKind.Folder) return t; var p = new List<string>(t.TrimEnd('\\').Split('\\')); string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); if (t.StartsWith(home, StringComparison.OrdinalIgnoreCase) && (t.Length == home.Length || t[home.Length] == '\\')) { p.RemoveRange(0, home.Split('\\').Length); p.Insert(0, "내 폴더"); }
            string r = string.Join(" › ", p.ToArray()); bool cut = false; while (p.Count > 3 && g.MeasureString(r, For(small, r), 100000, Tight).Width > room) { p.RemoveAt(cut ? 2 : 1); if (!cut) { p.Insert(1, "…"); cut = true; } r = string.Join(" › ", p.ToArray()); } return r;
        }
        static string GlyphOf(FindItem i) { foreach (var c in Commands) if (c.Target == i.Target) { i.Run = c.Run; return i.Glyph = c.Glyph; } return i.Glyph = "\uE756"; } // 기록에서 온 명령
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0112 && ((int)m.WParam & 0xFFF0) == 0xF100) return; // Alt로 메뉴 열기 막기
            base.WndProc(ref m);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, fmt; } [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point p, ref Size z, IntPtr src, ref Point o, int key, ref BLEND b, int fl); [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [StructLayout(LayoutKind.Sequential)] struct BMI { public int size, w, h; public short planes, bpp; public int comp, img, xp, yp, used, imp, pal; }
        [DllImport("user32.dll")] static extern bool LockWorkStation(); [DllImport("dwmapi.dll")] static extern int DwmFlush(); [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, ref bool v, int f);
        [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr h); [DllImport("imm32.dll")] static extern bool ImmReleaseContext(IntPtr h, IntPtr c); [DllImport("imm32.dll")] static extern int ImmGetCompositionStringW(IntPtr c, int i, IntPtr b, int n);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h); [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr h, ref BMI b, uint u, out IntPtr bits, IntPtr s, uint o); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
    }
}
