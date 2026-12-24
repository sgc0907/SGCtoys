// SyncDeck: Syncthing을 켜 두고 상태를 트레이에서 보여 준다 (SyncTrayzor 대체). 동기화 자체는 Syncthing이 한다.
// SyncTrayzor가 쓰이는 동안에는 새로 켜지 않고 이미 도는 Syncthing에 붙기만 한다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;

namespace SGCtoys
{
    class SyncFolder { public string Id, Name, Path, State = ""; public bool Paused, Bad; public long NeedBytes, NeedFiles, AllBytes; public int Percent = 100; }
    class SyncDevice { public string Name; public bool On, Paused; }
    enum SyncState { Off, Starting, Idle, Busy, Alone, Trouble }
    class SyncStatus { public SyncState State; public string Text = ""; public List<SyncFolder> Folders = new List<SyncFolder>(); public List<SyncDevice> Devices = new List<SyncDevice>(); public double Down, Up; }

    // 내 PC의 Syncthing과 이야기한다. 주소와 열쇠는 Syncthing 설정에서 그때그때 읽고 어디에도 적지 않는다
    class SyncApi
    {
        readonly string address, key, self;
        SyncApi(string a, string k, string s) { address = a; key = k; self = s; }
        public string Url { get { return address; } }
        public static SyncApi Open(string home)
        {
            var x = XDocument.Load(Path.Combine(home, "config.xml")).Root; var g = x.Element("gui"); string a = (string)g.Element("address"); int port; IPAddress ip; var p = a.LastIndexOf(':');
            if (p < 0 || !int.TryParse(a.Substring(p + 1), out port)) throw new InvalidDataException("Syncthing 주소를 읽지 못했어요."); string host = a.Substring(0, p); if (host.Length == 0 || host == "0.0.0.0" || host == "[::]") host = "127.0.0.1";
            if (host != "localhost" && !(IPAddress.TryParse(host.Trim('[', ']'), out ip) && IPAddress.IsLoopback(ip))) host = "127.0.0.1"; // 열쇠는 이 PC 밖으로 보내지 않는다
            return new SyncApi(((string)g.Attribute("tls") == "true" ? "https://" : "http://") + host + ":" + port, (string)g.Element("apikey"), "");
        }
        HttpWebRequest Req(string path, string method)
        {
            var r = (HttpWebRequest)WebRequest.Create(address + path); r.Method = method; r.Headers["X-API-Key"] = key; r.Timeout = r.ReadWriteTimeout = 15000; r.Proxy = null; r.AllowAutoRedirect = false; r.ServicePoint.Expect100Continue = false; if (method != "GET") r.ContentLength = 0;
            if (address.StartsWith("https")) r.ServerCertificateValidationCallback = delegate { return true; }; // 자기 서명 인증서, 이 PC 안에서만
            return r;
        }
        // 이 PC의 보안 프로그램이 새 연결을 가끔 끊는다. 연결을 이어 쓰고, 대답 없이 끊기면 몇 번 더 해 본다
        T Try<T>(Func<T> f) { for (int i = 0; ; i++) try { return f(); } catch (WebException e) { if (i >= 5 || e.Response != null || e.Status == WebExceptionStatus.ConnectFailure || e.Status == WebExceptionStatus.Timeout) throw; Thread.Sleep(40 * i); } }
        public XElement Get(string path) { return Try(() => { using (var a = Req(path, "GET").GetResponse()) using (var s = a.GetResponseStream()) using (var m = new MemoryStream()) { s.CopyTo(m); m.Position = 0; return XElement.Load(JsonReaderWriterFactory.CreateJsonReader(m, System.Xml.XmlDictionaryReaderQuotas.Max)); } }); }
        public void Post(string path) { Try(() => { using (Req(path, "POST").GetResponse()) return true; }); }
    }

    class SyncModule
    {
        const int TrayId = 11;
        public bool Enabled { get; private set; } public SyncStatus Now { get { return now; } } public event Action Changed;
        readonly Action<Action> ui; volatile SyncStatus now = new SyncStatus(); volatile bool running; readonly AutoResetEvent wake = new AutoResetEvent(false); NotifyIcon tray; SyncFlyout flyout; string look; DateTime closedAt; Process mine; int starts; DateTime firstStart; volatile string startError;
        public SyncModule(Action<Action> ui) { this.ui = ui; }

        // ---------------- 어디에 있는지: SyncTrayzor가 쓰던 것을 그대로 이어받는다 ----------------
        static string App(Environment.SpecialFolder f, string p) { return Path.Combine(Environment.GetFolderPath(f), p); }
        public static string Home
        {
            get
            {
                string s = Settings.Current.SyncHome; if (!string.IsNullOrEmpty(s) && File.Exists(Path.Combine(s, "config.xml"))) return s; // 다른 PC에서 가져온 설정이면 여기 없을 수 있다
                try { var x = XDocument.Load(App(Environment.SpecialFolder.ApplicationData, @"SyncTrayzor\config.xml")).Root.Element("SyncthingCustomHomePath"); if (x != null && File.Exists(Path.Combine(x.Value, "config.xml"))) return x.Value; } catch (Exception) { }
                return App(Environment.SpecialFolder.LocalApplicationData, "Syncthing");
            }
        }
        static string Own { get { return Path.Combine(Settings.Dir, @"syncthing\syncthing.exe"); } } static string Theirs { get { return App(Environment.SpecialFolder.ApplicationData, @"SyncTrayzor\syncthing.exe"); } }
        public static bool HasEngine { get { return File.Exists(Own) || File.Exists(Theirs); } }
        // SyncTrayzor가 켜져 있거나 시작 프로그램에 있으면 그쪽이 Syncthing을 맡는다. 둘이 같이 켜면 서로 부딪친다
        public static bool Other
        {
            get
            {
                var p = Process.GetProcessesByName("SyncTrayzor"); foreach (var x in p) x.Dispose(); if (p.Length > 0) return true;
                try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) if (k == null || k.GetValue("SyncTrayzor") == null) return false; using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")) { var b = k == null ? null : k.GetValue("SyncTrayzor") as byte[]; if (b != null && b.Length > 0 && (b[0] & 1) == 1) return false; } } catch (Exception) { return false; }
                return File.Exists(App(Environment.SpecialFolder.LocalApplicationData, @"Programs\SyncTrayzor\SyncTrayzor.exe"));
            }
        }
        static bool Alive() { var p = Process.GetProcessesByName("syncthing"); foreach (var x in p) x.Dispose(); return p.Length > 0; }

        // ---------------- 켜고 끄기 ----------------
        public void SetEnabled(bool on)
        {
            if (on) MakeIcon(); if (on == Enabled) return; Enabled = on;
            if (!on) { running = false; wake.Set(); if (flyout != null) flyout.Close(); if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } look = null; return; }
            var m = new SoftMenu(); m.Items.Add("동기화 상태", null, delegate { Toggle(); }); m.Items.Add("Syncthing 설정 열기", null, delegate { OpenWeb(); }); m.Items.Add("지금 다시 확인", null, delegate { Rescan(); }); m.Items.Add(new ToolStripSeparator()); m.Items.Add("SGCtoys 대시보드", null, delegate { SgcApp.Instance.ShowDashboard(); });
            tray = Ui.NewTray(TrayId); tray.ContextMenuStrip = m; tray.Text = "SyncDeck"; MakeIcon(); tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Toggle(); }; tray.Visible = true;
            running = true; starts = 0; startError = null; new Thread(Loop) { IsBackground = true, Name = "SyncDeck" }.Start();
        }
        // SGCtoys를 끝낼 때: 우리가 켠 Syncthing만 끈다
        public void Shutdown() { bool ours = mine != null; SetEnabled(false); if (!ours) return; try { SyncApi.Open(Home).Post("/rest/system/shutdown"); } catch (Exception) { } }

        // 원래 자리의 것을 먼저 쓴다. 방화벽 허용이 그 경로에 걸려 있어서 자리를 바꾸면 허용 창이 또 뜬다
        // SyncTrayzor를 지우면 그 설정과 syncthing.exe도 사라질 수 있다. 쓰던 자리를 적어 두고 엔진을 하나 챙겨 둔다
        void Keep()
        {
            try { string h = Home; if (Settings.Current.SyncHome != h && File.Exists(Path.Combine(h, "config.xml"))) ui(() => { Settings.Current.SyncHome = h; Settings.Save(); }); } catch (Exception) { }
            try { if (!File.Exists(Own) && File.Exists(Theirs)) { Directory.CreateDirectory(Path.GetDirectoryName(Own)); File.Copy(Theirs, Own + ".tmp", true); File.Move(Own + ".tmp", Own); } } catch (Exception e) { startError = e.Message; }
        }

        void Loop()
        {
            Keep();
            while (running)
            {
                SyncStatus s; try { s = Read(); }
                catch (Exception e) { if (!(e is WebException)) SgcApp.StartLog("sync: " + e.GetType().Name + " " + e.Message); misses++; s = misses < 3 && now.Folders.Count > 0 && Alive() ? now : Down(e); }
                if (!running) return; now = s; ui(() => { if (!Enabled) return; MakeIcon(); if (flyout != null) flyout.Refresh2(); var h = Changed; if (h != null) h(); });
                wake.WaitOne(s.State == SyncState.Busy || s.State == SyncState.Starting || flyout != null ? 2000 : 10000); // 가만히 있을 때는 10초에 한 번
            }
        }

        SyncStatus Down(Exception e)
        {
            string home = Home; if (!File.Exists(Path.Combine(home, "config.xml"))) return new SyncStatus { State = SyncState.Off, Text = "Syncthing 설정을 찾지 못했어요." };
            if (Other) return new SyncStatus { State = Alive() ? SyncState.Starting : SyncState.Off, Text = Alive() ? "Syncthing이 켜지는 중이에요." : "SyncTrayzor가 Syncthing을 켤 때까지 기다려요." };
            if (Alive()) return new SyncStatus { State = SyncState.Starting, Text = "Syncthing이 켜지는 중이에요." };
            if (!HasEngine) return new SyncStatus { State = SyncState.Off, Text = "syncthing.exe를 찾지 못했어요." };
            if (DateTime.UtcNow > firstStart.AddMinutes(10)) { firstStart = DateTime.UtcNow; starts = 0; } // 10분에 세 번까지만 다시 켠다
            if (starts >= 3) return new SyncStatus { State = SyncState.Trouble, Text = "Syncthing이 자꾸 꺼져요. " + (startError ?? "") }; starts++;
            try
            {
                Keep();
                string exe = File.Exists(Theirs) ? Theirs : Own; mine = Process.Start(new ProcessStartInfo(exe, "serve --no-browser --no-console --home=\"" + home.TrimEnd('\\') + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = home }); mine.PriorityClass = ProcessPriorityClass.BelowNormal; SgcApp.StartLog("syncthing started");
            }
            catch (Exception x) { startError = x.Message; }
            return new SyncStatus { State = SyncState.Starting, Text = "Syncthing을 켜는 중이에요." };
        }

        static string S(XElement e, string n) { var x = e.Element(n); return x == null ? "" : x.Value; } static long L(XElement e, string n) { double v; return double.TryParse(S(e, n), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? (long)v : 0; } static bool B(XElement e, string n) { return S(e, n) == "true"; }
        int misses; long inLast = -1, outLast; DateTime lastAt;
        SyncStatus Read()
        {
            var api = SyncApi.Open(Home); var s = new SyncStatus(); string me = S(api.Get("/rest/system/status"), "myID");
            foreach (var f in api.Get("/rest/config/folders").Elements())
            {
                var o = new SyncFolder { Id = S(f, "id"), Path = S(f, "path"), Paused = B(f, "paused") }; o.Name = S(f, "label"); if (o.Name.Length == 0) o.Name = o.Id; s.Folders.Add(o); if (o.Paused) continue;
                var d = api.Get("/rest/db/status?folder=" + Uri.EscapeDataString(o.Id)); o.State = S(d, "state"); o.NeedBytes = L(d, "needBytes"); o.NeedFiles = L(d, "needTotalItems"); if (o.NeedFiles == 0) o.NeedFiles = L(d, "needFiles"); o.AllBytes = L(d, "globalBytes"); o.Bad = o.State == "error" || L(d, "pullErrors") > 0 || L(d, "errors") > 0;
                o.Percent = o.AllBytes > 0 ? (int)Math.Floor(100.0 * Math.Max(0, o.AllBytes - o.NeedBytes) / o.AllBytes) : 100; if (o.NeedFiles > 0 && o.Percent > 99) o.Percent = 99;
            }
            var names = new Dictionary<string, XElement>(); foreach (var d in api.Get("/rest/config/devices").Elements()) names[S(d, "deviceID")] = d;
            var c = api.Get("/rest/system/connections"); var con = c.Element("connections");
            if (con != null) foreach (var d in con.Elements()) { var at = d.Attribute("item"); string id = at != null ? at.Value : d.Name.LocalName; if (id == me) continue; XElement n; names.TryGetValue(id, out n); s.Devices.Add(new SyncDevice { Name = n != null && S(n, "name").Length > 0 ? S(n, "name") : id.Substring(0, Math.Min(7, id.Length)), On = B(d, "connected"), Paused = B(d, "paused") }); }
            var t = c.Element("total"); if (t != null) { long i = L(t, "inBytesTotal"), u = L(t, "outBytesTotal"); double sec = (DateTime.UtcNow - lastAt).TotalSeconds; if (inLast >= 0 && sec > .5 && i >= inLast) { s.Down = (i - inLast) / sec; s.Up = (u - outLast) / sec; } inLast = i; outLast = u; lastAt = DateTime.UtcNow; }
            misses = 0; starts = 0; Judge(s); return s;
        }

        // 한 줄로 알려 줄 상태를 고른다. 급한 것부터
        public static void Judge(SyncStatus s)
        {
            var live = s.Folders.Where(f => !f.Paused).ToList(); var bad = live.Where(f => f.Bad).ToList(); long need = live.Sum(f => f.NeedFiles); bool work = live.Any(f => f.State.StartsWith("sync"));
            if (s.Folders.Count == 0) { s.State = SyncState.Trouble; s.Text = "아직 동기화할 폴더가 없어요."; }
            else if (bad.Count > 0) { s.State = SyncState.Trouble; s.Text = bad[0].Name + (bad.Count > 1 ? " 외 " + (bad.Count - 1) + "곳" : "") + "에서 맞추지 못한 파일이 있어요."; }
            else if (live.Count == 0 || (s.Devices.Count > 0 && s.Devices.All(d => d.Paused))) { s.State = SyncState.Alone; s.Text = "모두 멈춰 두었어요."; }
            else if (s.Devices.Count > 0 && !s.Devices.Any(d => d.On)) { s.State = SyncState.Alone; s.Text = need > 0 ? "받을 파일이 " + need.ToString("N0") + "개 남았는데 연결된 기기가 없어요." : "연결된 기기가 없어요."; }
            else if (need > 0 || work) { s.State = SyncState.Busy; s.Text = "파일 " + need.ToString("N0") + "개를 받는 중이에요."; }
            else if (live.Any(f => f.State.StartsWith("scan"))) { s.State = SyncState.Busy; s.Text = "바뀐 파일을 찾는 중이에요."; }
            else { s.State = SyncState.Idle; s.Text = "모두 최신이에요."; }
        }

        // ---------------- 동작 ----------------
        public void OpenWeb() { Work(a => Process.Start(new ProcessStartInfo(a.Url) { UseShellExecute = true })); }
        public void Rescan() { Work(a => a.Post("/rest/db/scan")); }
        public void Pause(bool on) { Work(a => a.Post(on ? "/rest/system/pause" : "/rest/system/resume")); }
        void Work(Action<SyncApi> f) { ThreadPool.QueueUserWorkItem(delegate { try { f(SyncApi.Open(Home)); } catch (Exception) { ui(() => { if (flyout != null) flyout.Say("Syncthing이 대답하지 않아요."); }); } wake.Set(); }); }
        public void Toggle()
        {
            if (flyout != null) { flyout.Close(); return; } if ((DateTime.UtcNow - closedAt).TotalMilliseconds < 300) return; var f = flyout = new SyncFlyout(this); f.FormClosed += delegate { closedAt = DateTime.UtcNow; if (flyout == f) flyout = null; }; f.ShowFlyout(); wake.Set();
        }

        void MakeIcon()
        {
            if (tray == null) return; bool light = Ui.TaskbarIsLight(); var s = now; string k = light + "/" + s.State + "/" + Ui.TrayIconSize;
            string t = "SyncDeck: " + s.Text; tray.Text = t.Length > 63 ? t.Substring(0, 62) + "…" : t; if (k == look) return; look = k;
            var old = tray.Icon; Color c = light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White; bool dim = s.State == SyncState.Off || s.State == SyncState.Alone || s.State == SyncState.Starting;
            tray.Icon = Ui.MakeGlyphIcon(s.State == SyncState.Trouble ? "\uE7BA" : s.State == SyncState.Busy ? "\uE895" : dim ? "\uF384" : "\uE753", Ui.TrayIconSize, dim ? Color.FromArgb(150, c) : c); if (old != null) old.Dispose();
        }
    }

    // 트레이를 누르면 뜨는 창: 전체 상태 한 줄, 폴더, 기기, 동작 셋
    class SyncFlyout : Form
    {
        const int Wd = 360, Pad = 16, Head = 58, RowH = 52, DevH = 30, Foot = 52; static readonly string[] Labels = { "Syncthing 설정", "다시 확인", "" };
        readonly SyncModule m; readonly OsdTheme theme = OsdTheme.Current(); readonly Backdrop back = new Backdrop(); float s = 1; Font name, small, title, glyph; string said; object hot, press; bool inside, wasDown = true; readonly Spring push = new Spring(); readonly Motion move; DateTime shown;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 33 };
        public SyncFlyout(SyncModule m)
        {
            this.m = m; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; KeyPreview = true; Text = "SyncDeck"; BackColor = theme.Background; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            tick.Tick += delegate { bool d = (Native.GetAsyncKeyState(1) & 0x8000) != 0 || (Native.GetAsyncKeyState(2) & 0x8000) != 0; bool p = d && !wasDown; wasDown = d; if (p && !Bounds.Contains(MousePosition)) Close(); };
            move = new Motion(this, dt => { push.Step(dt, push.T > 0 ? .10f : .24f, .01f); if (push.Still && push.T == 0 && MouseButtons == MouseButtons.None) press = null; Invalidate(); return !push.Still; });
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80; c.ClassStyle |= 0x20000; return c; } }
        SyncStatus N { get { return m.Now; } }
        public void ShowFlyout()
        {
            var h = Handle; using (var g = CreateGraphics()) s = g.DpiX / 96f; name = new Font(Ui.FontName, 14 * s, GraphicsUnit.Pixel); small = new Font(Ui.FontName, 12 * s, GraphicsUnit.Pixel); title = new Font(Ui.Noto ? "Noto Sans KR Medium" : Ui.FontName, 15 * s, GraphicsUnit.Pixel); glyph = new Font(Ui.IconFontName, 16 * s, GraphicsUnit.Pixel);
            int r = 2; Native.DwmSetWindowAttribute(h, 33, ref r, 4); int b = ColorTranslator.ToWin32(theme.Border); Native.DwmSetWindowAttribute(h, 34, ref b, 4);
            var a = Screen.PrimaryScreen.WorkingArea; int side = S(Wd + 24); back.Take(new Rectangle(a.Right - side, a.Top, side, a.Height), s); Place(); shown = DateTime.UtcNow; Ghost.Rise(this, 10 * s); Show(); Win.Activate(Handle); tick.Start();
        }
        int S(float v) { return (int)Math.Round(v * s); }
        void Place() { var a = Screen.PrimaryScreen.WorkingArea; int h = Math.Min(S(Head + N.Folders.Count * RowH + (N.Devices.Count > 0 ? 28 + N.Devices.Count * DevH : 0) + Foot), a.Height - S(24)), w = S(Wd); var r = new Rectangle(a.Right - w - S(12), a.Bottom - h - S(12), w, h); if (Bounds != r) Bounds = r; }
        public void Refresh2() { said = null; Place(); Invalidate(); }
        public void Say(string t) { said = t; Invalidate(); }
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e); if ((DateTime.UtcNow - shown).TotalMilliseconds < 800 && Win.ProcessName(Native.GetForegroundWindow()).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) { BeginInvoke((Action)(() => { if (!IsDisposed) Win.Activate(Handle); })); return; } Close(); // 트레이를 누른 직후 작업 표시줄이 포커스를 가져가는 일은 무시
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }
        protected override void OnFormClosed(FormClosedEventArgs e) { tick.Dispose(); back.Dispose(); base.OnFormClosed(e); foreach (var f in new[] { name, small, title, glyph }) if (f != null) f.Dispose(); }

        RectangleF Folder(int i) { return new RectangleF(S(6), S(Head + i * RowH), ClientSize.Width - S(12), S(RowH)); }
        RectangleF Btn(int i) { float w = (ClientSize.Width - S(2 * Pad) - S(16)) / 3f; return new RectangleF(S(Pad) + i * (w + S(8)), ClientSize.Height - S(Foot - 6), w, S(32)); }
        object Under(Point p) { for (int i = 0; i < 3; i++) if (Btn(i).Contains(p)) return "b" + i; for (int i = 0; i < N.Folders.Count; i++) if (Folder(i).Contains(p)) return i; return null; }
        bool Halted { get { return N.Devices.Count > 0 && N.Devices.All(d => d.Paused); } }
        static string Bytes(double b) { return b >= 1L << 40 ? (b / (1L << 40)).ToString("0.0") + "TB" : b >= 1 << 30 ? (b / (1 << 30)).ToString("0.0") + "GB" : b >= 1 << 20 ? (b / (1 << 20)).ToString("0.0") + "MB" : Math.Ceiling(b / 1024).ToString("0") + "KB"; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; back.Paint(g, Bounds, theme); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; var st = N; Color ink = theme.Text, sub = Ui.Mix(ink, theme.Background, .32f); var L = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding; var C = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding; int w = ClientSize.Width;
            string rate = st.State == SyncState.Busy && st.Down + st.Up > 2048 ? "받기 " + Bytes(st.Down) + "/초, 보내기 " + Bytes(st.Up) + "/초" : null;
            TextRenderer.DrawText(g, said ?? (st.Text.Length == 0 ? "상태를 읽는 중이에요." : st.Text), title, new Rectangle(S(Pad), S(rate == null ? 14 : 8), w - S(2 * Pad), S(28)), ink, L); if (rate != null) TextRenderer.DrawText(g, rate, small, new Rectangle(S(Pad), S(33), w - S(2 * Pad), S(18)), sub, L);
            for (int i = 0; i < st.Folders.Count; i++)
            {
                var f = st.Folders[i]; var r = Folder(i); Face(g, r, i, 0); int x = S(Pad) + S(34), rw = w - x - S(Pad); TextRenderer.DrawText(g, "\uE8B7", glyph, new Rectangle(S(Pad), (int)r.Y, S(22), S(RowH)), ink, C);
                string say = f.Paused ? "멈춤" : f.Bad ? "맞추지 못한 파일 있음" : f.NeedFiles > 0 ? f.Percent + "%" : f.State.StartsWith("scan") ? "확인 중" : f.State == "idle" || f.State.Length == 0 ? "최신" : f.State.StartsWith("sync") ? "받는 중" : "준비 중"; int sw = TextRenderer.MeasureText(g, say, small, Size.Empty, TextFormatFlags.NoPadding).Width;
                TextRenderer.DrawText(g, say, small, new Rectangle(w - S(Pad) - sw, (int)r.Y + S(7), sw, S(20)), sub, L); TextRenderer.DrawText(g, f.Name, name, new Rectangle(x, (int)r.Y + S(6), rw - sw - S(10), S(22)), ink, L);
                TextRenderer.DrawText(g, f.NeedBytes > 0 ? Bytes(f.NeedBytes) + " 남음" : f.Path + (f.AllBytes > 0 ? "  " + Bytes(f.AllBytes) : ""), small, new Rectangle(x, (int)r.Y + S(27), rw, S(18)), sub, L);
                if (f.NeedFiles > 0) { var bar = new RectangleF(x, r.Y + S(47), rw, 3 * s); using (var b = new SolidBrush(Color.FromArgb(70, ink))) Ui.FillPill(g, b, bar); bar.Width = Math.Max(bar.Height, bar.Width * f.Percent / 100f); using (var b = new SolidBrush(theme.Fill)) Ui.FillPill(g, b, bar); }
            }
            if (st.Devices.Count > 0)
            {
                int y = S(Head + st.Folders.Count * RowH); TextRenderer.DrawText(g, "기기", small, new Rectangle(S(Pad), y + S(6), S(200), S(20)), sub, L); y += S(28);
                foreach (var d in st.Devices) { TextRenderer.DrawText(g, "\uE7F8", glyph, new Rectangle(S(Pad), y, S(22), S(DevH)), d.On ? ink : sub, C); TextRenderer.DrawText(g, d.Name, name, new Rectangle(S(Pad + 34), y, w - S(150), S(DevH)), d.On ? ink : sub, L); string t = d.Paused ? "멈춤" : d.On ? "연결됨" : "연결 안 됨"; TextRenderer.DrawText(g, t, small, new Rectangle(w - S(110), y, S(110 - Pad), S(DevH)), sub, L & ~TextFormatFlags.EndEllipsis | TextFormatFlags.Right); y += S(DevH); }
            }
            for (int i = 0; i < 3; i++) { var r = Btn(i); Face(g, r, "b" + i, .07f); TextRenderer.DrawText(g, i < 2 ? Labels[i] : Halted ? "다시 시작" : "멈추기", small, Rectangle.Round(r), ink, C); }
        }
        void Face(Graphics g, RectangleF r, object key, float rest) { bool h = key.Equals(hot), p = key.Equals(press); float a = rest + (h ? .06f : 0) + (p ? .08f * push.X : 0); if (a <= 0) return; if (p) { float z = push.X * 1.5f * s; r.Inflate(-z, -z * .6f); } using (var q = Ui.RoundRect(r, 6 * s)) using (var b = new SolidBrush(Color.FromArgb((int)(255 * a), theme.Text))) g.FillPath(b, q); }

        protected override void OnMouseMove(MouseEventArgs e) { var u = Under(e.Location); if (!Equals(u, hot)) { hot = u; Invalidate(); } if (press != null && e.Button == MouseButtons.Left) { bool o = Equals(u, press); if (o != inside) { inside = o; push.T = o ? 1 : 0; move.Go(); } } }
        protected override void OnMouseLeave(EventArgs e) { hot = null; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; press = Under(e.Location); if (press == null) return; inside = true; push.T = 1; move.Go(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || press == null) return; var p = press; bool go = Equals(Under(e.Location), p); push.T = 0; move.Go(); if (!go) return;
            if (p is int) { int i = (int)p; if (i < N.Folders.Count && Directory.Exists(N.Folders[i].Path)) { Process.Start("explorer.exe", "\"" + N.Folders[i].Path + "\""); Close(); } else Say("폴더를 찾지 못했어요."); }
            else if ((string)p == "b0") { m.OpenWeb(); Close(); } else if ((string)p == "b1") { Say("바뀐 파일을 찾는 중이에요."); m.Rescan(); } else m.Pause(!Halted);
        }
    }
}
