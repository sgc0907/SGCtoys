// RecDeck: 단축키 → 영역(또는 창·모니터)을 고르면 바로 녹화, 다시 누르면 저장 (반디캠 대체)
using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SGCtoys
{
    class RecordModule : IKeyModule
    {
        public string Id { get { return "Record"; } }
        public string Name { get { return "RecDeck"; } }
        public bool Enabled { get; private set; }
        readonly Action<Action> ui; ShortcutStep hot; int heldVk; volatile bool recording;
        CaptureOverlay overlay; Recorder rec; RecordBar bar;

        public RecordModule(Action<Action> ui) { this.ui = ui; }
        public void SetEnabled(bool on) { Enabled = on; }
        public void Reload(string text) { hot = string.IsNullOrEmpty(text) ? null : OtpHotkeyModule.Parse(text); }

        public bool OnKey(int vk, bool up, bool excluded)
        {
            if (vk == 0x1B && overlay != null) { if (!up) ui(() => { if (overlay != null) overlay.Cancel(); }); return true; }
            if (up) { if (heldVk != vk) return false; heldVk = 0; return true; }
            if (heldVk == vk) return true;
            var h = hot; if (h == null || vk != h.Key || !OtpHotkeyModule.ModsMatch(h)) return false;
            if (excluded) { if (recording) ui(Toggle); return false; } // 게임 앞에서는 키를 그대로 넘기되, 녹화 중이면 멈추기는 한다
            heldVk = vk; ui(Toggle); return true;
        }

        // 녹화 중이면 저장하고 끝, 아니면 영역 고르기
        public void Toggle()
        {
            if (rec != null) { Stop(); return; }
            if (overlay != null) { overlay.Cancel(); return; }
            overlay = new CaptureOverlay(Begin); overlay.FormClosed += delegate { overlay = null; };
            overlay.Show(); overlay.Focus(); Win.Activate(overlay.Handle);
        }

        void Begin(Rectangle area)
        {
            if (bar != null && !bar.IsDisposed) bar.Close();
            var s = Settings.Current; string path;
            var r = rec = new Recorder { Cursor = s.RecordCursor }; recording = true; var b = bar = new RecordBar(Recorder.Fit(area, Screen.FromRectangle(area).Bounds), Stop); b.Show();
            try { path = Recorder.NewPath(s.RecordDir); } catch (Exception e) { End(b, null, "저장할 폴더를 만들지 못했어요. " + e.Message); return; }
            r.Started += () => ui(() => { if (!b.IsDisposed) b.Started(); });
            r.Finished += err => ui(() => End(b, r.FilePath, err));
            SetThreadExecutionState(0x80000001); // 녹화 중에는 자동 절전 막기
            r.Start(area, path, s.RecordFps, s.RecordSound, s.RecordMic);
        }
        void Stop() { if (rec == null) return; rec.Stop(); if (bar != null && !bar.IsDisposed) bar.Saving(); }
        void End(RecordBar b, string path, string err)
        {
            rec = null; recording = false; SetThreadExecutionState(0x80000000);
            long size = 0; try { if (path != null && File.Exists(path)) { size = new FileInfo(path).Length; if (size == 0) File.Delete(path); } } catch { }
            SgcApp.StartLog("rec " + (err ?? "ok") + ", " + size / 1024 + "KB");
            if (!b.IsDisposed) b.Done(size > 0 ? path : null, size, err);
        }
        // 프로그램을 끝낼 때: 찍던 것을 저장하고 닫는다
        public void Shutdown() { var r = rec; if (overlay != null) overlay.Cancel(); if (r != null) { r.Stop(); r.WaitDone(8000); } if (bar != null && !bar.IsDisposed) bar.Close(); }
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
    }

    // 녹화 영역 테두리와 조작 막대. 둘 다 녹화 파일에는 찍히지 않는다
    class RecordBar : Form
    {
        class Edge : Form
        {
            readonly Rectangle r; const int T = 3;
            public Edge(Rectangle area)
            {
                var m = Screen.FromRectangle(area).Bounds; r = Rectangle.Inflate(area, T, T); r.Intersect(m); // 모니터 끝에 닿으면 안쪽에
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; BackColor = Color.FromArgb(0xE8, 0x3A, 0x3A); Bounds = r;
                var g = new Region(new Rectangle(0, 0, r.Width, r.Height)); g.Exclude(new Rectangle(T, T, r.Width - 2 * T, r.Height - 2 * T)); Region = g;
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x080800A0; return c; } } // NOACTIVATE|LAYERED|TOOLWINDOW|TRANSPARENT
            protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetLayeredWindowAttributes(Handle, 0, 255, 2); Hide1(Handle); SetBounds(r.X, r.Y, r.Width, r.Height); }
        }
        static void Hide1(IntPtr h) { SetWindowDisplayAffinity(h, 0x11 /*EXCLUDEFROMCAPTURE*/); }

        readonly Edge edge; readonly Rectangle area; readonly Label text; readonly FlowLayoutPanel row; readonly Button stop; readonly Timer tick = new Timer { Interval = 250 };
        readonly Stopwatch time = new Stopwatch(); DateTime closeAt = DateTime.MaxValue; string path; bool blink;

        public RecordBar(Rectangle area, Action onStop)
        {
            this.area = area; edge = new Edge(area);
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            BackColor = Color.FromArgb(0x2B, 0x2B, 0x2B); Font = new Font("Segoe UI", 10f); AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(10, 6, 6, 6), BackColor = BackColor };
            text = new Label { Text = "● 준비 중…", ForeColor = Color.White, AutoSize = true, Margin = new Padding(0, 7, 10, 0) };
            stop = Btn("중지", () => onStop()); row.Controls.Add(text); row.Controls.Add(stop); Controls.Add(row);
            tick.Tick += delegate
            {
                if (closeAt != DateTime.MaxValue) { if (Bounds.Contains(Cursor.Position)) closeAt = DateTime.UtcNow.AddSeconds(4); else if (DateTime.UtcNow > closeAt) Close(); return; }
                if (time.IsRunning) { blink = !blink || time.ElapsedMilliseconds % 1000 < 500; text.Text = "● " + Clock(time.Elapsed); text.ForeColor = time.ElapsedMilliseconds % 1000 < 500 ? Color.FromArgb(255, 110, 110) : Color.White; }
            };
            tick.Start(); SizeChanged += delegate { Place(); }; FormClosed += delegate { tick.Dispose(); if (!edge.IsDisposed) edge.Close(); };
        }
        static string Clock(TimeSpan t) { return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss"); }
        static Button Btn(string s, Action a)
        {
            var b = new Button { Text = s, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(0x45, 0x45, 0x45), Margin = new Padding(0, 0, 4, 0), Padding = new Padding(6, 1, 6, 1), TabStop = false };
            b.FlatAppearance.BorderSize = 0; b.Click += delegate { a(); }; return b;
        }
        // 영역 바로 아래, 자리가 없으면 위, 그것도 없으면 안쪽 아래
        void Place()
        {
            var m = Screen.FromRectangle(area).WorkingArea; int y = area.Bottom + 10; if (y + Height > m.Bottom) y = area.Top - Height - 10; if (y < m.Top) y = Math.Min(area.Bottom, m.Bottom) - Height - 14;
            Location = new Point(Math.Max(m.Left + 4, Math.Min(area.Left + (area.Width - Width) / 2, m.Right - Width - 4)), y);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000080; return c; } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Hide1(Handle); int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Place(); edge.Show(); }

        public void Started() { time.Start(); }
        public void Saving() { time.Stop(); edge.Hide(); text.ForeColor = Color.White; text.Text = "저장하는 중…"; stop.Visible = false; }
        public void Done(string file, long size, string err)
        {
            time.Stop(); edge.Hide(); path = file; text.ForeColor = Color.White; stop.Visible = false;
            text.Text = err != null ? (file == null ? "녹화하지 못했어요. " + err : err + " 그때까지 찍은 건 저장했어요.") : file == null ? "녹화를 취소했어요." : "저장했어요 · " + Clock(time.Elapsed) + " · " + (size / 1048576.0).ToString("0.0") + "MB";
            text.MaximumSize = new Size(560, 0);
            if (file != null)
            {
                row.Controls.Add(Btn("재생", () => { Open(path, null); Close(); }));
                row.Controls.Add(Btn("폴더", () => { Open("explorer.exe", "/select,\"" + path + "\""); Close(); }));
                row.Controls.Add(Btn("파일 복사", () => { try { Clipboard.SetFileDropList(new StringCollection { path }); text.Text = "복사했어요. 붙여넣으면 돼요."; } catch { text.Text = "클립보드를 다른 프로그램이 쓰는 중이에요."; } }));
            }
            row.Controls.Add(Btn("✕", Close)); closeAt = DateTime.UtcNow.AddSeconds(err != null ? 20 : 10);
        }
        static void Open(string f, string a) { try { Process.Start(new ProcessStartInfo(f, a ?? "") { UseShellExecute = true }); } catch { } }

        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
    }
}
