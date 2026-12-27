// 대시보드: 왼쪽 메뉴 + 오른쪽 설정 페이지 (PowerToys 설정 창 형태)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard : Form
    {
        readonly SgcApp app;
        readonly Panel nav, content;
        readonly List<NavItem> navItems = new List<NavItem>();
        readonly Dictionary<string, Func<Control>> pages = new Dictionary<string, Func<Control>>();
        string currentPage;
        bool syncing; // 설정 → 화면 반영 중에는 이벤트로 저장하지 않음
        readonly List<Action> syncers = new List<Action>(); // 설정이 바깥(트레이)에서 바뀌면 화면 갱신

        static readonly Font TitleFont = Ui.F(20f, true);
        static readonly Font HeaderFont = Ui.F(11f, true);
        static readonly Font BodyFont = Ui.F(10f);
        static readonly Font SmallFont = Ui.F(9f);

        public Dashboard(SgcApp app)
        {
            this.app = app;
            Text = "SGCtoys";
            Icon = Ui.MakeAppIcon(true, 32);
            ClientSize = new Size(960, 760);
            MinimumSize = new Size(760, 480);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Ui.Window;
            Font = BodyFont;

            content = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Window, Padding = new Padding(36, 28, 36, 20) };
            nav = new Panel { Dock = DockStyle.Left, Width = 232, AutoScroll = true, BackColor = Ui.Window, Padding = new Padding(8, 12, 8, 12) };
            Controls.Add(content);
            Controls.Add(nav);

            var brand = new Label
            {
                Text = "SGCtoys", Font = Ui.F(13f, true), ForeColor = Ui.Text,
                Dock = DockStyle.Top, Height = 44, Padding = new Padding(12, 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft
            };

            pages["general"] = BuildGeneral;
            pages["keylayer"] = BuildKeyLayer;
            pages["volume"] = BuildVolume;
            pages["paste"] = BuildPaste;
            pages["vpn"] = BuildVpn;
            pages["otp"] = BuildOtp;
            pages["lighting"] = BuildLighting;
            pages["zip"] = BuildZip;
            pages["lingo"] = BuildLingo;
            pages["record"] = BuildRecord;
            pages["find"] = BuildFind;
            pages["song"] = BuildSong;
            pages["view"] = BuildView;
            pages["play"] = BuildPlay;
            pages["sync"] = BuildSync;
            pages["dock"] = BuildDock; pages["clock"] = BuildClock; pages["glass"] = BuildGlass; pages["size"] = BuildSize; pages["free"] = BuildFree; pages["pick"] = BuildPick;

            // 비슷한 일을 하는 도구는 한 메뉴에 모으고 탭으로 오간다. Dock=Top은 나중에 추가한 것이 위로 가므로 역순으로 추가
            AddNav("light", "\uE781", "조명", new Tool("lighting", "Lighting", () => Settings.Current.LightingWithMonitorOff));
            AddNav("safe", "\uE72E", "인증과 VPN", new Tool("otp", "OTPVault", null), new Tool("vpn", "JapanGate", () => Settings.Current.VpnEnabled && app.Vpn.State == VpnState.Connected));
            AddNav("files", "\uE8B7", "파일", new Tool("size", "SizeDeck", () => Settings.Current.SizeEnabled), new Tool("free", "FreeDeck", () => Settings.Current.FreeEnabled), new Tool("zip", "ZipDeck", () => Settings.Current.ZipEnabled), new Tool("sync", "SyncDeck", () => Settings.Current.SyncEnabled));
            AddNav("docks", "\uE75B", "독과 유리", new Tool("dock", "DockBar", () => Settings.Current.DockEnabled), new Tool("clock", "DockClock", () => Settings.Current.DockClockEnabled), new Tool("glass", "GlassLook", () => Settings.Current.GlassLookEnabled));
            AddNav("sound", "\uE8D6", "음악과 소리", new Tool("song", "SongDeck", () => Settings.Current.SongEnabled), new Tool("volume", "VolumeFlyout", () => Settings.Current.VolumeOsdEnabled));
            AddNav("media", "\uE91B", "사진과 동영상", new Tool("view", "ViewDeck", () => Settings.Current.ViewEnabled), new Tool("play", "PlayDeck", () => Settings.Current.PlayEnabled));
            AddNav("shots", "\uE722", "캡처와 녹화", new Tool("paste", "SnapClip · PasteDrop", () => Settings.Current.PasteImageEnabled || Settings.Current.CaptureEnabled), new Tool("record", "RecDeck", () => Settings.Current.RecordEnabled));
            AddNav("keys", "\uE765", "키보드", new Tool("keylayer", "KeyLayer", () => Settings.Current.KeyLayerEnabled));
            AddNav("search", "\uE721", "찾기와 번역", new Tool("find", "FindDeck", () => Settings.Current.FindEnabled), new Tool("lingo", "LingoDeck", () => Settings.Current.LingoEnabled), new Tool("pick", "TitlePick", null));
            AddNav("home", "\uE713", "일반", new Tool("general", "일반", null));
            nav.Controls.Add(brand);

            Settings.Changed += OnSettingsChanged;
            FormClosed += delegate { Settings.Changed -= OnSettingsChanged; };
            Ui.Dress(this); ShowPage("general");
        }

        void OnSettingsChanged()
        {
            syncing = true;
            try { foreach (var s in syncers) s(); }
            finally { syncing = false; }
            foreach (var n in navItems) n.Invalidate();
        }

        void Save() { if (!syncing) Settings.Save(); }

        // ---------------------------------------------------------------
        // 왼쪽 메뉴
        // ---------------------------------------------------------------
        class Tool { public readonly string Key, Text; public readonly Func<bool> On; public Tool(string key, string text, Func<bool> on) { Key = key; Text = text; On = on; } }
        static readonly Dictionary<string, string> last = new Dictionary<string, string>(); // 메뉴마다 마지막에 본 탭
        void AddNav(string key, string glyph, string text, params Tool[] tools)
        {
            Func<bool> on = () => Array.Exists(tools, t => t.On != null && t.On()); if (tools[0].On == null) on = null;
            var item = new NavItem(key, glyph, text, on, tools) { Dock = DockStyle.Top };
            item.Click += delegate { string k; ShowPage(last.TryGetValue(key, out k) ? k : tools[0].Key); };
            navItems.Add(item);
            nav.Controls.Add(item);
        }

        // 테마나 강조색이 바뀌면 같은 자리에 새로 만든다
        public Dashboard Remake() { var d = new Dashboard(app) { StartPosition = FormStartPosition.Manual, Bounds = Bounds }; d.ShowPage(currentPage); d.Show(); Close(); return d; }

        void ShowPage(string key)
        {
            currentPage = key;
            foreach (var n in navItems) { n.Selected = Array.Exists(n.Tools, t => t.Key == key); if (n.Selected) { shown = n; last[n.Key] = key; } n.Invalidate(); }
            syncers.Clear();
            content.SuspendLayout();
            foreach (Control c in content.Controls) c.Dispose();
            content.Controls.Clear();
            content.Controls.Add(pages[key]());
            content.ResumeLayout();
        }

        NavItem shown; // 지금 고른 메뉴
        class NavItem : Control
        {
            public readonly string Key;
            readonly string glyph, text; public readonly Tool[] Tools;
            readonly Func<bool> status;
            public bool Selected;
            bool hover; readonly Spring push = new Spring(); readonly Motion move;
            static Font iconFont;

            public NavItem(string key, string glyph, string text, Func<bool> status, Tool[] tools)
            {
                Key = key; Tools = tools; this.glyph = glyph; this.text = text; this.status = status; AccessibleName = text; AccessibleRole = AccessibleRole.ListItem;
                Height = 36; Font = BodyFont; TabStop = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                if (iconFont == null) iconFont = new Font(Ui.IconFontName, 12f);
                move = new Motion(this, dt => { push.Step(dt, push.T > 0 ? .10f : .24f, .01f); Invalidate(); return !push.Still; });
            }

            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; push.T = 0; move.Go(); Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { push.T = 1; move.Go(); base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { push.T = 0; move.Go(); base.OnMouseUp(e); }
            protected override void OnClick(EventArgs e) { if (MouseButtons == MouseButtons.None && !ClientRectangle.Contains(PointToClient(MousePosition))) return; base.OnClick(e); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
            protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e); if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) base.OnClick(e); if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) Parent.SelectNextControl(this, e.KeyCode == Keys.Up, true, false, false); // 역순으로 쌓여 있다
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.Clear(Ui.Window); float z = push.X * 1.5f; var r = new RectangleF(z, 1 + z * .6f, Width - 1 - 2 * z, Height - 2 - 1.2f * z);
                if (Selected || hover) using (var b = new SolidBrush(Ui.Mix(Selected ? Ui.NavSelected : Ui.NavHover, Ui.Text, .05f * push.X))) using (var p = Ui.RoundRect(r, 6)) g.FillPath(b, p);
                if (Selected) using (var b = new SolidBrush(Ui.Accent)) Ui.FillPill(g, b, new RectangleF(1 + z, Height / 2f - 8, 3, 16));
                if (Focused && ShowFocusCues) using (var p = Ui.RoundRect(new RectangleF(1, 2, Width - 3, Height - 4), 6)) using (var pen = new Pen(Ui.Text, 1.6f)) g.DrawPath(pen, p);
                bool off = status != null && !status(); Color ink = off && !Selected ? Ui.SubText : Ui.Text;
                TextRenderer.DrawText(g, glyph, iconFont, new Rectangle(14, 0, 24, Height), ink, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, text, Font, new Rectangle(48, 0, Width - (off ? 90 : 54), Height), ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                if (off) TextRenderer.DrawText(g, "끔", SmallFont, new Rectangle(0, 0, Width - 12, Height), Ui.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.Right); // 꺼진 것만 글자로 알린다
            }
        }

        // 한 메뉴에 든 도구를 오가는 탭. 좌우 화살표로도 옮긴다
        class ToolTabs : Control
        {
            readonly Tool[] tools; readonly string now; readonly Action<string> pick; readonly Rectangle[] at; int hot = -1, down = -1;
            public ToolTabs(Tool[] tools, string now, Action<string> pick)
            {
                this.tools = tools; this.now = now; this.pick = pick; at = new Rectangle[tools.Length]; Font = BodyFont; TabStop = true; AccessibleRole = AccessibleRole.PageTabList; AccessibleName = Array.Find(tools, t => t.Key == now).Text; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
                int h = Font.Height + 14, x = 3; for (int i = 0; i < tools.Length; i++) { int w = TextRenderer.MeasureText(tools[i].Text, Font).Width + Off(i) + 24; at[i] = new Rectangle(x, 3, w, h - 6); x += w + 2; } Size = new Size(x + 1, h); Margin = new Padding(0, 6, 0, 12);
            }
            int Off(int i) { return tools[i].On == null ? 0 : TextRenderer.MeasureText("끔", SmallFont).Width; } // 켜고 꺼도 자리가 밀리지 않게 늘 비워 둔다
            int Hit(Point p) { return p.Y < 0 || p.Y >= Height ? -1 : Array.FindIndex(at, r => p.X >= r.Left - 1 && p.X <= r.Right); }
            void Hot(int i) { if (i == hot) return; hot = i; Invalidate(); }
            protected override void OnMouseMove(MouseEventArgs e) { Hot(Hit(e.Location)); base.OnMouseMove(e); }
            protected override void OnMouseLeave(EventArgs e) { Hot(-1); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = Hit(e.Location); Invalidate(); } base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { int d = down; down = -1; Invalidate(); base.OnMouseUp(e); if (d >= 0 && d == Hit(e.Location) && tools[d].Key != now) pick(tools[d].Key); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
            protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
            protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); int i = Array.FindIndex(tools, t => t.Key == now) + (e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : 0); if (i >= 0 && i < tools.Length && tools[i].Key != now) pick(tools[i].Key); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.Clear(Ui.Window); using (var p = Ui.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), 9)) using (var b = new SolidBrush(Ui.NavSelected)) g.FillPath(b, p);
                for (int i = 0; i < tools.Length; i++)
                {
                    bool sel = tools[i].Key == now, off = tools[i].On != null && !tools[i].On(); var r = at[i]; if (sel || hot == i) using (var p = Ui.RoundRect(new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), 6)) using (var b = new SolidBrush(sel ? (Ui.Text.R > 128 ? Ui.Mix(Ui.NavSelected, Ui.Text, .16f) : Ui.Card) : Ui.Mix(Ui.NavSelected, Ui.Text, down == i ? .10f : .05f))) g.FillPath(b, p);
                    if (sel && Focused && ShowFocusCues) using (var p = Ui.RoundRect(new RectangleF(r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3), 5)) using (var pen = new Pen(Ui.Text, 1.6f)) g.DrawPath(pen, p);
                    int w = Off(i); var ink = sel ? Ui.Text : Ui.SubText; if (!off) w = 0; TextRenderer.DrawText(g, tools[i].Text, Font, new Rectangle(r.X, r.Y, r.Width - w, r.Height), ink, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    if (off) TextRenderer.DrawText(g, "끔", SmallFont, new Rectangle(r.X, r.Y, r.Width - 8, r.Height), Ui.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                }
            }
        }

        // ---------------------------------------------------------------
        // 페이지 구성 도우미
        // ---------------------------------------------------------------
        // 세로로 쌓이는 스크롤 페이지. 카드 너비는 창 너비를 따라간다.
        FlowLayoutPanel NewPage(string title, string subtitle)
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, BackColor = Ui.Window, Padding = new Padding(0, 0, 12, 12)
            };
            bool many = shown != null && shown.Tools.Length > 1; flow.Controls.Add(new Label { Text = many ? shown.AccessibleName : title, Font = TitleFont, ForeColor = Ui.Text, AutoSize = true, Margin = new Padding(0, 0, 0, 4) });
            if (many)
            {
                var tabs = new ToolTabs(shown.Tools, currentPage, k => BeginInvoke((Action)(() => { ShowPage(k); foreach (Control p in content.Controls) foreach (Control t in p.Controls) if (t is ToolTabs) t.Focus(); })));
                syncers.Add(tabs.Invalidate); flow.Controls.Add(tabs);
            }
            if (subtitle != null)
                flow.Controls.Add(new Label { Text = subtitle, Font = BodyFont, ForeColor = Ui.SubText, AutoSize = true, Margin = new Padding(0, 0, 0, 18) });
            flow.Resize += delegate { FitWidth(flow); };
            flow.ControlAdded += delegate { FitWidth(flow); };
            return flow;
        }

        static void FitWidth(FlowLayoutPanel flow)
        {
            int w = flow.ClientSize.Width - flow.Padding.Horizontal;
            foreach (Control c in flow.Controls)
            {
                if (!(c is Card || c is SectionLabel)) continue;
                c.Width = Math.Max(200, w);
                if (c is Card) c.Height = c.GetPreferredSize(Size.Empty).Height; // 너비에 맞춘 높이
            }
        }

        class SectionLabel : Label { }

        static SectionLabel Section(string text)
        {
            return new SectionLabel { Text = text, Font = HeaderFont, ForeColor = Ui.Text, Height = 30, Margin = new Padding(0, 14, 0, 4), TextAlign = ContentAlignment.BottomLeft };
        }

        // 흰 바탕의 둥근 카드 (안에 행들을 세로로 쌓음)
        class Card : Panel
        {
            readonly TableLayoutPanel table;
            public Card()
            {
                BackColor = Ui.Window;
                Margin = new Padding(0, 0, 0, 4);
                Padding = new Padding(18, 10, 18, 10);
                AutoSize = false; // 크기는 FitWidth에서 정한다 (AutoSize면 스크롤 영역이 실제보다 길게 잡힘)
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Ui.Card };
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                Controls.Add(table);
            }

            public Card Add(Control c)
            {
                c.Dock = DockStyle.Fill; var note = c as Label; // 비어 있는 안내 글은 자리를 차지하지 않는다
                if (note != null) { Action fit = () => { note.Visible = note.Text.Length > 0; if (Parent != null) Height = GetPreferredSize(Size.Empty).Height; }; note.TextChanged += delegate { fit(); }; note.Visible = note.Text.Length > 0; }
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                table.Controls.Add(c, 0, table.RowCount++);
                return this;
            }

            // 너비는 바깥에서 정하고 높이만 내용에 맞춘다
            public override Size GetPreferredSize(Size proposed)
            {
                var inner = table.GetPreferredSize(new Size(Width - Padding.Horizontal, 0));
                return new Size(Width, inner.Height + Padding.Vertical);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Ui.Window);
                using (var p = Ui.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), 10))
                {
                    using (var b = new SolidBrush(Ui.Card)) g.FillPath(b, p);
                    using (var pen = new Pen(Ui.Border)) g.DrawPath(pen, p);
                }
            }
        }

        // 제목·설명 왼쪽, 컨트롤 오른쪽인 한 줄
        static Control Row(string title, string desc, Control right)
        {
            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Ui.Card, Margin = new Padding(0, 6, 0, 6) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var left = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill, BackColor = Ui.Card, Margin = new Padding(0) };
            left.Controls.Add(new Label { Text = title, Font = BodyFont, ForeColor = Ui.Text, AutoSize = true, Margin = new Padding(0, 2, 0, 0) });
            if (!string.IsNullOrEmpty(desc))
                left.Controls.Add(new Label { Text = desc, Font = SmallFont, ForeColor = Ui.SubText, AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(0, 2, 0, 2) });
            t.Controls.Add(left, 0, 0);
            if (right != null)
            {
                right.Anchor = AnchorStyles.Right;
                right.Margin = new Padding(16, 0, 0, 0);
                t.Controls.Add(right, 1, 0);
            }
            return t;
        }

        static Control Divider()
        {
            return new Panel { Height = 1, BackColor = Ui.Border, Margin = new Padding(0, 4, 0, 4) };
        }

        // 설정 값과 연결된 토글 (바깥에서 바뀌면 따라 바뀜)
        ToggleSwitch BoundToggle(Func<bool> get, Action<bool> set)
        {
            var t = new ToggleSwitch();
            t.SetSilently(get());
            t.CheckedChanged += delegate { if (syncing) return; set(t.Checked); Save(); };
            syncers.Add(() => t.SetSilently(get()));
            return t;
        }

        Card ModuleCard(string glyph, string title, string desc, Func<bool> get, Action<bool> set) { return new Card().Add(ModuleRow(glyph, title, desc, get, set)); }

        // 같은 무리의 모듈은 카드 하나에 줄로 모은다
        static Card Group(params Control[] rows) { var c = new Card(); for (int i = 0; i < rows.Length; i++) { if (i > 0) c.Add(Divider()); c.Add(rows[i]); } return c; }

        Control ModuleRow(string glyph, string title, string desc, Func<bool> get, Action<bool> set)
        {
            var icon = new Label { Text = glyph, Font = new Font(Ui.IconFontName, 16f), ForeColor = Ui.Text, AutoSize = true, Margin = new Padding(0, 4, 12, 0) };
            var t = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, BackColor = Ui.Card, Margin = new Padding(0, 6, 0, 6) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var row = Row(title, desc, null);
            row.Margin = new Padding(0);
            var toggle = BoundToggle(get, set);
            toggle.Anchor = AnchorStyles.Right;
            t.Controls.Add(icon, 0, 0);
            t.Controls.Add(row, 1, 0);
            t.Controls.Add(toggle, 2, 0);
            return t;
        }

        // ---------------------------------------------------------------
        // 페이지: 일반
        // ---------------------------------------------------------------
        Control BuildGeneral()
        {
            var page = NewPage("일반", "모듈을 켜고 끄고, 이 PC의 설정을 옮겨요");

            var startup = new ToggleSwitch();
            startup.SetSilently(Startup.IsEnabled());
            startup.CheckedChanged += delegate { if (syncing) return; Startup.Set(startup.Checked); Save(); };
            syncers.Add(() => startup.SetSilently(Startup.IsEnabled()));
            page.Controls.Add(new Card().Add(Row("Windows 시작 시 실행", "로그인하면 트레이에서 조용히 시작해요.", startup)));
            var get = new PushButton { Text = "지금 확인", AutoSize = true }; var upRow = Row("업데이트", " ", get); var say = (Label)((TableLayoutPanel)upRow).GetControlFromPosition(0, 0).Controls[1]; var look = new Timer { Interval = 300 }; get.Disposed += delegate { look.Dispose(); };
            Action upShow = () =>
            {
                var v = Updater.Newer; string t = "지금 " + Updater.Mine + " 버전이에요. " + (Updater.Status.Length > 0 ? Updater.Status : v != null ? v + " 버전이 나왔어요." + (Updater.Installed ? "" : " 직접 빌드한 폴더라 페이지만 열어요.") : ""); if (say.Text != t) say.Text = t;
                string b = Updater.Busy ? (v != null ? "멈추기" : "확인 중") : v == null ? "지금 확인" : Updater.Installed ? "업데이트" : "페이지 열기"; if (get.Text != b) { get.Text = b; get.Primary = v != null && !Updater.Busy; get.Invalidate(); }
            }; look.Tick += delegate { upShow(); }; upShow(); look.Start(); get.Click += delegate { if (Updater.Busy) Updater.Cancel(); else if (Updater.Newer != null) Updater.Install(); else Updater.Check(null); upShow(); };
            page.Controls.Add(new Card().Add(upRow).Add(Divider()).Add(Row("새 버전 자동 확인", "하루에 몇 번 GitHub에서 버전만 확인하고 새 버전은 한 번만 알려요. 누르기 전에는 받지 않아요.", BoundToggle(() => Settings.Current.UpdateCheck, v => Settings.Current.UpdateCheck = v))));
            page.Controls.Add(Section("찾기와 번역"));
            page.Controls.Add(Group(
                ModuleRow("\uE721", "FindDeck", "Alt+Space로 파일, 프로그램, 계산을 한 번에 찾기", () => Settings.Current.FindEnabled, v => Settings.Current.FindEnabled = v),
                ModuleRow("\uE8C1", "LingoDeck", "글을 고르고 Ctrl+C를 두 번 누르면 PC 안에서 번역", () => Settings.Current.LingoEnabled, v => Settings.Current.LingoEnabled = v)));
            page.Controls.Add(new Card().Add(Row("TitlePick", "유튜브 제목을 드래그해서 고르기. Chrome에 확장을 한 번 넣어야 해요.", PickLink())));
            page.Controls.Add(Section("키보드"));
            page.Controls.Add(Group(
                ModuleRow("\uE765", "KeyLayer", "CapsLock 레이어, Ctrl+Q로 창 닫기, Alt+키로 앱 전환", () => Settings.Current.KeyLayerEnabled, v => Settings.Current.KeyLayerEnabled = v),
                ModuleRow("\uE72E", "LockFlyout", "Caps·Num·Scroll Lock, Insert, 한/영이 바뀌면 작은 표시창", () => Settings.Current.LockKeysEnabled, v => Settings.Current.LockKeysEnabled = v)));
            page.Controls.Add(Section("캡처와 녹화"));
            page.Controls.Add(Group(
                ModuleRow("\uE722", "SnapClip", "F1을 누르고 영역을 끌거나 창을 클릭하면 클립보드로 복사", () => Settings.Current.CaptureEnabled, v => Settings.Current.CaptureEnabled = v),
                ModuleRow("\uE8C8", "PasteDrop", "탐색기에서 Ctrl+V 하면 클립보드 이미지를 PNG 파일로 저장", () => Settings.Current.PasteImageEnabled, v => Settings.Current.PasteImageEnabled = v),
                ModuleRow("\uE7C8", "RecDeck", "화면 영역, 창, 모니터를 소리와 함께 mp4로 녹화", () => Settings.Current.RecordEnabled, v => Settings.Current.RecordEnabled = v)));
            page.Controls.Add(Section("사진과 동영상"));
            page.Controls.Add(Group(
                ModuleRow("\uE91B", "ViewDeck", "그림을 넘겨 보고 90도 돌려 저장", () => Settings.Current.ViewEnabled, v => Settings.Current.ViewEnabled = v),
                ModuleRow("\uE714", "PlayDeck", "찍은 지점으로 정확히 가고 90도 돌려 저장하는 동영상 플레이어", () => Settings.Current.PlayEnabled, v => Settings.Current.PlayEnabled = v)));
            page.Controls.Add(Section("음악과 소리"));
            page.Controls.Add(Group(
                ModuleRow("\uE8D6", "SongDeck", "재생 중인 곡을 작업 표시줄과 화면 위쪽에 표시", () => Settings.Current.SongEnabled, v => Settings.Current.SongEnabled = v),
                ModuleRow("\uE767", "VolumeFlyout", "볼륨 키를 누르면 모서리에 작은 표시창", () => Settings.Current.VolumeOsdEnabled, v => Settings.Current.VolumeOsdEnabled = v),
                ModuleRow("\uE9E9", "AppMixer", "트레이에서 앱별 음량과 출력 장치 조절", () => Settings.Current.MixerEnabled, v => Settings.Current.MixerEnabled = v),
                ModuleRow("\uE90E", "TaskbarTweaks 휠 음량", "작업 표시줄 위에서 휠을 굴려 음량 조절", () => Settings.Current.TaskbarWheelVolume, v => Settings.Current.TaskbarWheelVolume = v)));
            page.Controls.Add(Section("독과 유리, 창"));
            page.Controls.Add(Group(
                ModuleRow("\uE75B", "DockBar", "작업 표시줄 대신 Mac 스타일 독과 시계 쓰기", () => Settings.Current.DockEnabled, v => Settings.Current.DockEnabled = v),
                ModuleRow("\uE823", "DockClock", "독 시계의 크기와 초, 날짜 고르기", () => Settings.Current.DockClockEnabled, v => Settings.Current.DockClockEnabled = v),
                ModuleRow("\uE790", "GlassLook", "모든 유리판의 투명도, 흐림, 테두리 빛 고르기", () => Settings.Current.GlassLookEnabled, v => Settings.Current.GlassLookEnabled = v),
                ModuleRow("\uE8BB", "TaskbarTweaks 가운데 클릭", "실행 중인 앱 버튼을 가운데 클릭하면 창 닫기", () => Settings.Current.TaskbarMiddleClose, v => Settings.Current.TaskbarMiddleClose = v),
                ModuleRow("\uE7C4", "SnapGlide", "창을 놓으면 가까운 가장자리에 붙고, 던지면 미끄러져요 (Alt를 누르면 그대로)", () => Settings.Current.SnapGlideEnabled, v => Settings.Current.SnapGlideEnabled = v),
                ModuleRow("\uEA8F", "NoticeSpot", "Windows 알림을 화면 오른쪽 위에 띄우기", () => Settings.Current.NoticeSpotEnabled, v => Settings.Current.NoticeSpotEnabled = v)));
            page.Controls.Add(Section("파일"));
            page.Controls.Add(Group(
                ModuleRow("\uE8B7", "SizeDeck", "탐색기 창 아래쪽에 폴더 크기, 누르면 큰 것부터 보기", () => Settings.Current.SizeEnabled, v => Settings.Current.SizeEnabled = v),
                ModuleRow("\uE785", "FreeDeck", "사용 중이라 못 지울 때, 잡고 있는 프로그램을 보고 바로 끝내기", () => Settings.Current.FreeEnabled, v => Settings.Current.FreeEnabled = v),
                ModuleRow("\uF012", "ZipDeck", "탐색기 우클릭으로 압축하고 풀기, 압축 파일 안 보기", () => Settings.Current.ZipEnabled, v => Settings.Current.ZipEnabled = v),
                ModuleRow("\uE895", "SyncDeck", "Syncthing을 켜 두고 동기화 상태를 트레이에 표시", () => Settings.Current.SyncEnabled, v => Settings.Current.SyncEnabled = v)));
            page.Controls.Add(Section("모니터와 조명"));
            page.Controls.Add(Group(
                ModuleRow("\uE706", "Brightness", "트레이에서 모니터별 밝기 조절과 모두 끄기", () => Settings.Current.BrightnessEnabled, v => Settings.Current.BrightnessEnabled = v),
                ModuleRow("\uE781", "Lighting", "모니터를 모두 끌 때 본체 조명도 끄고, 입력이 있으면 되돌리기", () => Settings.Current.LightingWithMonitorOff, v => Settings.Current.LightingWithMonitorOff = v)));
            page.Controls.Add(Section("그 밖에"));
            page.Controls.Add(Group(
                ModuleRow("\uE9D9", "CatMeter", "CPU를 많이 쓸수록 빨리 달리는 트레이 고양이", () => Settings.Current.CatMeterEnabled, v => Settings.Current.CatMeterEnabled = v),
                ModuleRow("\uE8BD", "TalkDeck", "카카오톡 아래 광고를 가리고 목록을 그만큼 늘리기", () => Settings.Current.TalkEnabled, v => Settings.Current.TalkEnabled = v)));

            page.Controls.Add(Section("제외 프로그램"));
            page.Controls.Add(BuildExclusionCard());

            page.Controls.Add(Section("설정 옮기기"));
            var save = new PushButton { Text = "내보내기…", AutoSize = true };
            save.Click += delegate { using (var d = new SaveFileDialog { Filter = "SGCtoys 설정|*.json", FileName = "SGCtoys-settings.json" }) if (d.ShowDialog(this) == DialogResult.OK) try { Bundle.Export(d.FileName); } catch (Exception e) { MessageBox.Show(this, "내보내지 못했어요. " + e.Message, "SGCtoys"); } };
            var load = new PushButton { Text = "가져오기…", AutoSize = true };
            load.Click += delegate { using (var d = new OpenFileDialog { Filter = "SGCtoys 설정|*.json" }) if (d.ShowDialog(this) == DialogResult.OK) try { Bundle.Import(d.FileName); Settings.Save(); MessageBox.Show(this, "설정을 가져왔어요. 이 창을 닫았다 열면 바뀐 값이 보여요.", "SGCtoys"); } catch (Exception) { MessageBox.Show(this, "SGCtoys 설정 파일이 아니거나 깨졌어요. 지금 설정은 그대로예요.", "SGCtoys"); } };
            page.Controls.Add(new Card().Add(Row("설정 내보내기", "다른 PC에서 설치 파일 옆에 두면 이 설정 그대로 시작해요. OTP는 들어가지 않아요.", save)).Add(Divider()).Add(Row("설정 가져오기", "지금 설정은 settings.json.bak으로 남겨 둬요.", load)));

            page.Controls.Add(Section("정보"));
            var openFolder = new LinkLabel { Text = "설정 폴더 열기", AutoSize = true, LinkColor = Ui.Accent, Font = BodyFont };
            openFolder.LinkClicked += delegate
            {
                System.IO.Directory.CreateDirectory(Settings.Dir);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Settings.Dir + "\"") { UseShellExecute = true });
            };
            page.Controls.Add(new Card()
                .Add(Row("SGCtoys", "실행 파일: " + Application.ExecutablePath, null))
                .Add(Divider())
                .Add(Row("설정 파일", Settings.FilePath, openFolder)));
            return page;
        }

        Card BuildExclusionCard()
        {
            var list = new ListBox { Height = 110, IntegralHeight = false, BorderStyle = BorderStyle.None, Font = BodyFont, Margin = new Padding(0, 6, 0, 6) };
            Action reload = () =>
            {
                list.Items.Clear();
                foreach (var p in Settings.Current.ExcludedProcesses) list.Items.Add(p);
            };
            reload();
            syncers.Add(reload);

            var input = new ComboBox { Width = 260, Font = BodyFont, DropDownStyle = ComboBoxStyle.DropDown };
            input.DropDown += delegate
            {
                // 지금 창이 떠 있는 프로그램 목록
                var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var h in Win.Find(w => Win.Title(w).Length > 0))
                {
                    string n = Win.ProcessName(h);
                    if (n.Length > 0) names.Add(n);
                }
                input.Items.Clear();
                foreach (var n in names) input.Items.Add(n);
            };
            var add = new PushButton { Text = "추가", AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
            var remove = new PushButton { Text = "선택 삭제", AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
            add.Click += delegate
            {
                string n = input.Text.Trim();
                if (n.Length == 0) return;
                if (!n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n += ".exe";
                foreach (var p in Settings.Current.ExcludedProcesses)
                    if (string.Equals(p, n, StringComparison.OrdinalIgnoreCase)) { input.Text = ""; return; }
                Settings.Current.ExcludedProcesses.Add(n);
                input.Text = "";
                Save();
            };
            remove.Click += delegate
            {
                if (list.SelectedItem == null) return;
                Settings.Current.ExcludedProcesses.Remove((string)list.SelectedItem);
                Save();
            };

            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Ui.Card, Margin = new Padding(0, 0, 0, 4) };
            bar.Controls.Add(input);
            bar.Controls.Add(add);
            bar.Controls.Add(remove);

            return new Card()
                .Add(Row("이 프로그램이 앞에 있으면 키 입력을 건드리지 않아요",
                    "게임 안티치트 대비용이에요. KeyLayer는 항상 따르고, 볼륨 표시는 음악과 소리의 VolumeFlyout에서 정할 수 있어요. (CapsLock 끄기 유지는 예외)", null))
                .Add(list)
                .Add(bar);
        }

        // ---------------------------------------------------------------
        // 페이지: KeyLayer
        // ---------------------------------------------------------------
        // ---------------------------------------------------------------
        // 페이지: 볼륨 표시
        // ---------------------------------------------------------------
        Control BuildVolume()
        {
            var page = NewPage("VolumeFlyout", "볼륨 키를 누르면 화면 하단 중앙의 Windows 표시 대신 작은 표시창을 띄워요");
            page.Controls.Add(ModuleCard("\uE767", "VolumeFlyout 사용", "끄면 볼륨 키가 Windows 기본 동작으로 돌아가요.",
                () => Settings.Current.VolumeOsdEnabled, v => Settings.Current.VolumeOsdEnabled = v));

            page.Controls.Add(Section("동작"));

            var step = new NumericUpDown { Minimum = 1, Maximum = 20, Width = 70, Font = BodyFont, TextAlign = HorizontalAlignment.Right };
            step.Value = Settings.Current.VolumeStep;
            step.ValueChanged += delegate { if (syncing) return; Settings.Current.VolumeStep = (int)step.Value; Save(); };
            syncers.Add(() => step.Value = Settings.Current.VolumeStep);

            var show = new NumericUpDown { Minimum = 0.3m, Maximum = 10m, DecimalPlaces = 1, Increment = 0.1m, Width = 70, Font = BodyFont, TextAlign = HorizontalAlignment.Right };
            show.Value = Settings.Current.OsdShowMs / 1000m;
            show.ValueChanged += delegate { if (syncing) return; Settings.Current.OsdShowMs = (int)(show.Value * 1000); Save(); };
            syncers.Add(() => show.Value = Settings.Current.OsdShowMs / 1000m);

            var posKeys = new[] { "BottomRight", "BottomLeft", "TopRight", "TopLeft" };
            var pos = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, Font = BodyFont };
            pos.Items.AddRange(new object[] { "오른쪽 아래", "왼쪽 아래", "오른쪽 위", "왼쪽 위" });
            Action loadPos = () => pos.SelectedIndex = Math.Max(0, Array.IndexOf(posKeys, Settings.Current.OsdPosition));
            loadPos();
            pos.SelectedIndexChanged += delegate { if (syncing) return; Settings.Current.OsdPosition = posKeys[pos.SelectedIndex]; Save(); };
            syncers.Add(loadPos);

            var follow = BoundToggle(() => Settings.Current.VolumeFollowsExclusion, v => Settings.Current.VolumeFollowsExclusion = v);
            var anyChange = BoundToggle(() => Settings.Current.VolumeShowOnAnyChange, v => Settings.Current.VolumeShowOnAnyChange = v);

            var preview = new PushButton { Text = "미리보기", AutoSize = true };
            preview.Click += delegate { app.VolumeOsd.Preview(); };

            page.Controls.Add(new Card()
                .Add(Row("조절 단위 (%)", "볼륨 키를 한 번 누를 때 바뀌는 양", step))
                .Add(Divider())
                .Add(Row("표시 시간 (초)", "마지막으로 누른 뒤 표시창이 사라지기 시작할 때까지", show))
                .Add(Divider())
                .Add(Row("위치", "주 모니터의 작업 표시줄을 뺀 영역 기준", pos))
                .Add(Divider())
                .Add(Row("다른 방법으로 바꿔도 표시", "Windhawk 휠 조절, Stream Deck, 작업 표시줄 슬라이더 등으로 음량이 바뀌어도 표시창을 띄워요.", anyChange))
                .Add(Divider())
                .Add(Row("제외 프로그램에서는 끄기", "켜 두면 제외 프로그램(게임 등)이 앞에 있을 때 볼륨 키를 건드리지 않아요. 그때는 Windows 기본 표시가 떠요.", follow))
                .Add(Divider())
                .Add(Row("표시창 확인", "지금 음량으로 표시창을 한 번 띄워 봐요.", preview)));
            page.Controls.Add(Section("LockFlyout"));
            page.Controls.Add(ModuleCard("\uE72E", "LockFlyout 사용", "잠금 키나 한/영이 바뀌면 볼륨 표시와 같은 자리에 잠깐 알려 줘요.",
                () => Settings.Current.LockKeysEnabled, v => Settings.Current.LockKeysEnabled = v));
            page.Controls.Add(new Card()
                .Add(Row("Caps Lock", "KeyLayer가 켜져 있으면 CapsLock을 레이어 키로 쓰고 있어서 뜨지 않아요.", BoundToggle(() => Settings.Current.LockKeyCaps, v => Settings.Current.LockKeyCaps = v))).Add(Divider())
                .Add(Row("Num Lock", "", BoundToggle(() => Settings.Current.LockKeyNum, v => Settings.Current.LockKeyNum = v))).Add(Divider())
                .Add(Row("Scroll Lock", "", BoundToggle(() => Settings.Current.LockKeyScroll, v => Settings.Current.LockKeyScroll = v))).Add(Divider())
                .Add(Row("Insert", "", BoundToggle(() => Settings.Current.LockKeyInsert, v => Settings.Current.LockKeyInsert = v))).Add(Divider())
                .Add(Row("한/영", "", BoundToggle(() => Settings.Current.LockKeyHangul, v => Settings.Current.LockKeyHangul = v))));
            return page;
        }

        // ---------------------------------------------------------------
        // 페이지: VPN
        // ---------------------------------------------------------------
        Control BuildVpn()
        {
            var vpn = app.Vpn;
            var page = NewPage("JapanGate", "VPN Gate(츠쿠바대 공개 VPN)의 일본 서버에 OpenVPN으로 연결해요");
            page.Controls.Add(ModuleCard("\uE705", "트레이 메뉴에 VPN 표시", "트레이 아이콘 메뉴에서 바로 연결/해제할 수 있어요. 끄면 연결도 끊어요.",
                () => Settings.Current.VpnEnabled, v => Settings.Current.VpnEnabled = v));

            page.Controls.Add(Section("연결"));
            var status = new Label { AutoSize = true, Font = BodyFont, ForeColor = Ui.Text };
            var connect = new PushButton { AutoSize = true, MinimumSize = new Size(110, 0) };
            connect.Click += delegate
            {
                if (vpn.State == VpnState.Connected || vpn.State == VpnState.Connecting) { vpn.Disconnect(); return; }
                app.ToggleVpn();
            };
            page.Controls.Add(new Card().Add(Row("상태", null, connect)).Add(status));

            page.Controls.Add(Section("일본 서버"));
            var lv = new ListView
            {
                View = View.Details, FullRowSelect = true, MultiSelect = false, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BorderStyle = BorderStyle.None, Font = BodyFont, Height = 300, Margin = new Padding(0, 4, 0, 4)
            };
            lv.Columns.Add("서버", 200);
            lv.Columns.Add("점수", 100, HorizontalAlignment.Right);
            lv.Columns.Add("핑(ms)", 70, HorizontalAlignment.Right);
            lv.Columns.Add("속도(Mbps)", 100, HorizontalAlignment.Right);
            lv.Columns.Add("접속자", 70, HorizontalAlignment.Right);
            var refresh = new PushButton { Text = "목록 새로고침", AutoSize = true };
            var pick = new PushButton { Text = "선택한 서버로 연결", AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
            var listNote = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText, Margin = new Padding(12, 6, 0, 0) };

            Action fill = () =>
            {
                lv.BeginUpdate();
                lv.Items.Clear();
                foreach (var s in vpn.Servers)
                {
                    var it = new ListViewItem(new[] { s.HostName, s.Score.ToString("N0"), s.Ping.ToString(), s.SpeedMbps.ToString("0.0"), s.Sessions.ToString() });
                    it.Tag = s;
                    if (vpn.Current == s && vpn.State == VpnState.Connected) it.Font = Ui.F(10f, true);
                    lv.Items.Add(it);
                }
                lv.EndUpdate();
                listNote.Text = vpn.Servers.Count == 0 ? "목록을 아직 받지 않았어요." : vpn.Servers.Count + "개 (점수 높은 순)";
            };
            Action update = () =>
            {
                status.Text = vpn.StatusText;
                status.ForeColor = vpn.State == VpnState.Error ? Ui.Danger : Ui.Text;
                bool busy = vpn.State == VpnState.Connected || vpn.State == VpnState.Connecting;
                connect.Text = vpn.State == VpnState.Connected ? "연결 끊기" : vpn.State == VpnState.Connecting ? "연결 취소" : "가장 좋은 서버로 연결";
                connect.Enabled = vpn.State != VpnState.Disconnecting && Settings.Current.VpnEnabled;
                pick.Enabled = !busy && vpn.State != VpnState.Disconnecting && Settings.Current.VpnEnabled;
                fill();
                foreach (var n in navItems) n.Invalidate();
            };
            refresh.Click += delegate
            {
                refresh.Enabled = false;
                listNote.Text = "받는 중…";
                vpn.RefreshServers(err => { refresh.Enabled = true; if (err != null) listNote.Text = "받지 못했어요: " + err; });
            };
            pick.Click += delegate
            {
                if (lv.SelectedItems.Count == 0) return;
                vpn.Connect((VpnServer)lv.SelectedItems[0].Tag);
            };
            lv.DoubleClick += delegate { pick.PerformClick(); };

            Action onChanged = () => { if (!page.IsDisposed) update(); };
            vpn.Changed += onChanged;
            page.Disposed += delegate { vpn.Changed -= onChanged; };
            syncers.Add(update);
            update();
            if (vpn.Servers.Count == 0 && Settings.Current.VpnEnabled) refresh.PerformClick();

            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Ui.Card, Margin = new Padding(0, 4, 0, 4) };
            bar.Controls.Add(refresh); bar.Controls.Add(pick); bar.Controls.Add(listNote);
            page.Controls.Add(new Card().Add(lv).Add(bar));

            page.Controls.Add(Section("알아 둘 점"));
            page.Controls.Add(new Card()
                .Add(Row("자원봉사 서버예요", "VPN Gate 서버는 개인·단체가 무료로 여는 서버라 속도와 수명이 들쭉날쭉하고, 운영자가 접속 기록을 남길 수 있어요. 은행·계정 로그인 같은 민감한 일에는 쓰지 않는 게 좋아요.", null))
                .Add(Divider())
                .Add(Row("연결 방식", "설치된 OpenVPN 서비스로 연결해서 관리자 확인 창이 뜨지 않아요. 연결 기록: " + VpnModule.LogPath, null)));
            return page;
        }

        // ---------------------------------------------------------------
        // 페이지: 이미지 붙여넣기
        // ---------------------------------------------------------------
        Control BuildPaste()
        {
            var page = NewPage("SnapClip · PasteDrop", "F1로 화면을 캡처하고, 탐색기에서 Ctrl+V로 바로 PNG 파일로 저장해요");
            page.Controls.Add(ModuleCard("\uE722", "SnapClip 사용 (F1)", "제외 프로그램(게임 등)이 앞에 있으면 F1을 그대로 넘겨요.",
                () => Settings.Current.CaptureEnabled, v => Settings.Current.CaptureEnabled = v));
            page.Controls.Add(new Card()
                .Add(Row("영역 캡처", "F1 → 마우스로 끌어서 영역 선택 → 놓으면 클립보드로 복사", null))
                .Add(Divider())
                .Add(Row("창 캡처", "F1 → 끌지 않고 창을 클릭하면 그 창만 복사", null))
                .Add(Divider())
                .Add(Row("취소", "Esc 또는 마우스 오른쪽 버튼", null)));
            page.Controls.Add(ModuleCard("\uE8C8", "PasteDrop 사용", "키보드 훅을 쓰지 않고, 탐색기·바탕화면이 앞에 있을 때만 Ctrl+V를 받아요.",
                () => Settings.Current.PasteImageEnabled, v => Settings.Current.PasteImageEnabled = v));

            page.Controls.Add(Section("파일 이름"));
            var example = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText };
            var prefix = new TextBox { Width = 160, Font = BodyFont, Text = Settings.Current.PasteFilePrefix };
            Action updateExample = () => example.Text = "예: " + prefix.Text + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
            updateExample();
            prefix.TextChanged += delegate
            {
                updateExample();
                if (syncing) return;
                string bad = new string(System.IO.Path.GetInvalidFileNameChars());
                if (prefix.Text.IndexOfAny(bad.ToCharArray()) >= 0) return;
                Settings.Current.PasteFilePrefix = prefix.Text;
                Save();
            };
            syncers.Add(() => { if (prefix.Text != Settings.Current.PasteFilePrefix) prefix.Text = Settings.Current.PasteFilePrefix; });

            page.Controls.Add(new Card()
                .Add(Row("파일 이름 앞부분", "뒤에는 저장한 날짜와 시간이 붙어요.", prefix))
                .Add(example));

            page.Controls.Add(Section("동작 방식"));
            page.Controls.Add(new Card()
                .Add(Row("저장 위치", "탐색기면 지금 보고 있는 폴더(활성 탭), 바탕화면이면 바탕화면", null))
                .Add(Divider())
                .Add(Row("그대로 넘기는 경우", "클립보드에 이미지가 없거나 파일 복사 상태이거나, 이름 바꾸기·주소창·검색창에 입력 중이면 원래 Ctrl+V로 동작해요.", null)));
            return page;
        }
    }
}
