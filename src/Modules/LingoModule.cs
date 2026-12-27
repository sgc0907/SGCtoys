// LingoDeck: 글을 고르고 Ctrl+C를 두 번 누르면 번역 창 (DeepL 대체)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    class LingoModule : IKeyModule
    {
        public string Id { get { return "Lingo"; } }
        public string Name { get { return "LingoDeck"; } }
        public bool Enabled { get; private set; }
        readonly Action<Action> ui; LingoWindow win;
        bool held; int firstAt; bool armed; uint seq;

        public LingoModule(Action<Action> ui) { this.ui = ui; }
        public void SetEnabled(bool on)
        {
            if (Enabled && !on) { if (win != null && !win.IsDisposed) win.Close(); ThreadPool.QueueUserWorkItem(delegate { LingoEngine.Stop(); }); }
            Enabled = on; Hot();
        }
        // SGCtoys의 단축키·독이 먼저 뜨게 3초 뒤에 읽는다
        public void Hot() { if (Enabled) LingoEngine.Keep(Settings.Current.LingoHot, 3000); }

        // 키는 절대 삼키지 않는다 (복사는 원래대로 되고, 두 번째에 창만 띄움)
        public bool OnKey(int vk, bool up, bool excluded)
        {
            if (vk == VK.LCONTROL || vk == VK.RCONTROL || vk == 0x11) return false;
            if (vk != 0x43) { if (!up) armed = false; return false; }
            if (up) { held = false; return false; }
            if (held) return false; held = true;
            bool ctrl = Out.Down(VK.LCONTROL) || Out.Down(VK.RCONTROL);
            if (excluded || !ctrl || Out.Down(VK.LSHIFT) || Out.Down(VK.RSHIFT) || Out.Down(VK.LMENU) || Out.Down(VK.RMENU) || Out.Down(VK.LWIN) || Out.Down(VK.RWIN)) { armed = false; return false; }
            Press(Environment.TickCount, GetClipboardSequenceNumber()); return false;
        }
        public void Press(int now, uint clip)
        {
            if (armed && now - firstAt <= 600) { armed = false; uint before = seq; ui(() => FromClipboard(before)); }
            else { armed = true; firstAt = now; seq = clip; }
        }

        // 첫 Ctrl+C 뒤로 클립보드가 바뀌었을 때만 (터미널에서 Ctrl+C 연타로 중단할 때는 안 뜨게)
        void FromClipboard(uint before)
        {
            var w = Stopwatch.StartNew(); var t = new System.Windows.Forms.Timer { Interval = 40 };
            t.Tick += delegate
            {
                if (GetClipboardSequenceNumber() == before) { if (w.ElapsedMilliseconds > 500) t.Dispose(); return; }
                if (w.ElapsedMilliseconds < 120) return; // 두 번째 복사가 끝날 틈
                string s = null; try { if (Clipboard.ContainsText()) s = Clipboard.GetText(); } catch { if (w.ElapsedMilliseconds < 1200) return; }
                t.Dispose(); if (!string.IsNullOrWhiteSpace(s) && Enabled) Show(s);
            };
            t.Start();
        }
        public void Show(string text)
        {
            if (win == null || win.IsDisposed) win = new LingoWindow();
            win.Open(text);
        }
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    }

    class LingoWindow : Form
    {
        const int Max = 20000;
        readonly ComboBox from, to; readonly TextBox src, dst; readonly Label status; readonly CheckBox pin; readonly Button copy;
        readonly System.Windows.Forms.Timer typing = new System.Windows.Forms.Timer { Interval = 700 };
        int run; bool quiet, busy; string result = "";

        public LingoWindow()
        {
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Text = "LingoDeck"; Font = Ui.F(10f); BackColor = Ui.Window; Icon = Ui.MakeAppIcon(true, 32); KeyPreview = true;
            StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false; TopMost = true; ClientSize = new Size(560, 420); MinimumSize = new Size(420, 320);
            var top = new Panel { Dock = DockStyle.Top, Size = new Size(560, 44) };
            from = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(12, 9), Width = 170, DropDownHeight = 340 }; from.Items.Add("자동 감지"); foreach (var l in Lingo.Langs) from.Items.Add(l[1]); from.SelectedIndex = 0;
            var ar = new Label { Text = "→", Location = new Point(188, 12), AutoSize = true, ForeColor = Ui.SubText };
            to = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(216, 9), Width = 130, DropDownHeight = 340 }; foreach (var l in Lingo.Langs) to.Items.Add(l[1]); to.SelectedIndex = 0;
            pin = new CheckBox { Text = "창 고정", AutoSize = true, Dock = DockStyle.Right, Padding = new Padding(0, 0, 8, 0), ForeColor = Ui.SubText };
            top.Controls.AddRange(new Control[] { from, ar, to, pin });
            var split = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(12, 0, 12, 0) };
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 42)); split.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            src = Box(false); dst = Box(true); split.Controls.Add(Frame(src), 0, 0); split.Controls.Add(Frame(dst), 0, 1);
            var bot = new Panel { Dock = DockStyle.Bottom, Size = new Size(560, 46) };
            status = new Label { Location = new Point(12, 13), Size = new Size(420, 20), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right, ForeColor = Ui.SubText, Font = Ui.F(9f), AutoEllipsis = true };
            copy = new PushButton { Primary = true, Text = "복사", Size = new Size(90, 30), Location = new Point(458, 7), Anchor = AnchorStyles.Top | AnchorStyles.Right, Enabled = false };
            copy.Click += delegate { try { Clipboard.SetText(result.Replace("\n", "\r\n")); status.Text = "복사했어요."; } catch { status.Text = "다른 프로그램이 클립보드를 쓰는 중이에요. 다시 눌러 주세요."; } };
            bot.Controls.AddRange(new Control[] { status, copy });
            Controls.Add(split); Controls.Add(bot); Controls.Add(top);
            Ui.Dress(this); typing.Tick += delegate { typing.Stop(); Go(); };
            src.TextChanged += delegate { if (!quiet) { typing.Stop(); typing.Start(); } };
            from.SelectedIndexChanged += delegate { if (!quiet) { AutoTarget(); Go(); } };
            to.SelectionChangeCommitted += delegate { if (Source() == "ko" && Lingo.Langs[to.SelectedIndex][0] != "ko") { Settings.Current.LingoKoreanTo = Lingo.Langs[to.SelectedIndex][0]; Settings.Save(); } Go(); }; // 한국어를 무엇으로 옮길지는 기억
            Deactivate += delegate { if (!pin.Checked) Left(); };
            FormClosed += delegate { run++; typing.Dispose(); LingoEngine.Abort(); };
        }
        static TextBox Box(bool ro) { return new TextBox { Multiline = true, ReadOnly = ro, BorderStyle = BorderStyle.None, BackColor = Ui.Card, ForeColor = Ui.Text, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, Font = Ui.F(ro ? 11f : 10f), MaxLength = Max }; }
        static Panel Frame(Control c) { var p = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Card, Padding = new Padding(10, 8, 4, 8), Margin = new Padding(0, 0, 0, 8) }; p.Controls.Add(c); p.Paint += (s, e) => { var g = e.Graphics; g.Clear(Ui.Window); g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using (var r = Ui.RoundRect(new RectangleF(0, 0, p.Width - 1, p.Height - 1), 10)) using (var b = new SolidBrush(Ui.Card)) using (var q = new Pen(Ui.Border)) { g.FillPath(b, r); g.DrawPath(q, r); } }; p.Resize += delegate { p.Invalidate(); }; return p; }
        // 여는 순간 창끼리 포커스가 오가면 닫지 않고 되찾는다. 그 뒤에 다른 곳을 누르면 닫는다
        int openedAt, tries;
        void Left()
        {
            var t = new System.Windows.Forms.Timer { Interval = 60 };
            t.Tick += delegate
            {
                t.Dispose(); IntPtr f = Native.GetForegroundWindow(); if (IsDisposed || !Visible || pin.Checked || f == Handle) return;
                if (Environment.TickCount - openedAt < 700 && tries < 3) { tries++; SgcApp.StartLog("lingo: focus went to " + Win.ProcessName(f) + " " + Win.ClassName(f) + ", taking it back"); Win.Activate(Handle); dst.Focus(); Left(); }
                else Close();
            };
            t.Start();
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            if (e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; typing.Stop(); Go(); }
            base.OnKeyDown(e);
        }

        public void Open(string text)
        {
            bool cut = text.Length > Max; if (cut) text = text.Substring(0, Max);
            quiet = true; src.Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n"); src.Select(0, 0); if (!Visible) from.SelectedIndex = 0; quiet = false;
            AutoTarget();
            if (!Visible)
            {
                var a = Screen.FromPoint(Cursor.Position).WorkingArea; var c = Cursor.Position; var h = Handle; // 핸들을 먼저 만들어 DPI에 맞는 크기로
                Location = new Point(Math.Max(a.Left + 8, Math.Min(c.X + 16, a.Right - Width - 8)), Math.Max(a.Top + 8, Math.Min(c.Y + 16, a.Bottom - Height - 8)));
                Show();
            }
            openedAt = Environment.TickCount; tries = 0; Win.Activate(Handle); dst.Focus(); Go();
            if (cut) status.Text = "글이 길어 앞의 " + Max.ToString("N0") + "자만 번역해요.";
        }
        string Source() { return from.SelectedIndex > 0 ? Lingo.Langs[from.SelectedIndex - 1][0] : Lingo.Detect(src.Text); }
        void AutoTarget()
        {
            string s = Source(), t = s == "ko" ? Settings.Current.LingoKoreanTo : "ko"; int i = Lingo.Index(t); if (t == s || i < 0) i = Lingo.Index("en");
            to.SelectedIndex = i;
        }

        void Go()
        {
            int id = ++run; LingoEngine.Abort(); string text = src.Text, s = Source(); if (from.SelectedIndex == 0 && s == Lingo.Langs[to.SelectedIndex][0]) AutoTarget();
            string t = Lingo.Langs[to.SelectedIndex][0]; copy.Enabled = false; result = "";
            quiet = true; from.Items[0] = "자동 감지" + (string.IsNullOrWhiteSpace(text) ? "" : ": " + Lingo.Langs[Lingo.Index(s)][1]); quiet = false;
            if (string.IsNullOrWhiteSpace(text)) { dst.Text = ""; status.Text = ""; busy = false; return; }
            if (s == t) { dst.Text = text; status.Text = "같은 언어예요."; return; }
            dst.Text = ""; busy = true; var w = Stopwatch.StartNew(); string latest = null; bool queued = false; object sync = new object();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null, done = null;
                try
                {
                    done = LingoEngine.Translate(text, s, t, () => run != id, m => Ui2(id, () => status.Text = m), p =>
                    {   // 글자가 나오는 대로 보여 주되 화면 갱신은 밀리지 않게 하나씩만
                        lock (sync) { latest = p; if (queued) return; queued = true; }
                        Ui2(id, () => { string v; lock (sync) { v = latest; queued = false; } Put(v); });
                    });
                }
                catch (LingoCanceled) { return; }
                catch (Exception e) { err = e.Message; }
                Ui2(id, () =>
                {
                    busy = false; if (err != null) { status.Text = "번역하지 못했어요. " + err; return; }
                    result = done.Trim(); Put(result); copy.Enabled = result.Length > 0; status.Text = (w.ElapsedMilliseconds / 1000.0).ToString("0.0") + "초 · PC 안에서 번역";
                });
            });
        }
        void Put(string v)
        {
            v = v.Replace("\n", "\r\n"); if (v.StartsWith(dst.Text, StringComparison.Ordinal)) { if (v.Length > dst.TextLength) dst.AppendText(v.Substring(dst.TextLength)); } else dst.Text = v;
            if (!busy) { dst.Select(0, 0); dst.ScrollToCaret(); }
        }
        void Ui2(int id, Action a) { try { BeginInvoke((Action)(() => { if (run == id && !IsDisposed) a(); })); } catch { } }
    }
}
