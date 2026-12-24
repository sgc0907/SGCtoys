// AppMixer: 앱별 음량·출력 장치 (EarTrumpet 대체)
// 트레이에 스피커 아이콘을 따로 두고, 클릭하면 Windows 11 플라이아웃 모양의 창을 띄운다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace SGCtoys
{
    class MixerModule : IModule
    {
        public string Id { get { return "AppMixer"; } }
        public string Name { get { return "AppMixer"; } }
        public bool Enabled { get; private set; }

        NotifyIcon tray;
        MixerFlyout flyout;
        readonly Timer iconTimer = new Timer { Interval = 1000 };
        string iconKey;
        DateTime lastHidden;

        public MixerModule()
        {
            iconTimer.Tick += delegate { UpdateIcon(false); };
        }

        public void SetEnabled(bool on)
        {
            if (on == Enabled) return;
            Enabled = on;
            if (on)
            {
                var menu = new SoftMenu();
                menu.Items.Add("소리 설정 열기", null, delegate { Apps.Run("ms-settings:sound"); });
                menu.Items.Add("Windows 볼륨 믹서 열기", null, delegate { Apps.Run("ms-settings:apps-volume"); });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("SGCtoys 대시보드", null, delegate { SgcApp.Instance.ShowDashboard(); });
                tray = Ui.NewTray(2); tray.Text = "AppMixer - 앱별 음량"; tray.ContextMenuStrip = menu;
                tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Toggle(); };
                UpdateIcon(true);
                tray.Visible = true;
                iconTimer.Start();
            }
            else
            {
                iconTimer.Stop();
                if (flyout != null) flyout.Close();
                if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            }
        }

        public void Toggle()
        {
            // 열려 있을 때 아이콘을 누르면 창이 먼저 비활성화되며 닫히므로, 바로 다시 열지 않는다
            if ((DateTime.Now - lastHidden).TotalMilliseconds < 300) return;
            if (flyout != null && flyout.Visible) { flyout.Close(); return; }
            flyout = new MixerFlyout();
            flyout.FormClosed += delegate { lastHidden = DateTime.Now; flyout = null; UpdateIcon(false); };
            flyout.ShowFlyout();
        }

        // 음량에 맞는 스피커 모양 (작업 표시줄 테마 색)
        public void UpdateIcon(bool force)
        {
            if (tray == null) return;
            string glyph = "\uE995";
            try
            {
                var ep = Audio.Endpoint();
                float v; bool m;
                try { ep.GetMasterVolumeLevelScalar(out v); ep.GetMute(out m); } finally { Audio.Release(ep); }
                int vol = (int)Math.Round(v * 100);
                glyph = m ? "\uE74F" : vol == 0 ? "\uE992" : vol < 34 ? "\uE993" : vol < 67 ? "\uE994" : "\uE995";
                tray.Text = "AppMixer - 음량 " + (m ? "음소거" : vol + "%");
            }
            catch { }
            bool light = Ui.TaskbarIsLight();
            string key = glyph + light + Ui.TrayIconSize;
            if (!force && key == iconKey) return;
            iconKey = key;
            var old = tray.Icon;
            tray.Icon = Ui.MakeGlyphIcon(glyph, Ui.TrayIconSize, light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White);
            if (old != null) old.Dispose();
        }
    }

    // ---------------------------------------------------------------
    // 플라이아웃 창: 맨 위 출력 장치 + 전체 음량, 아래로 앱마다 한 줄
    // ---------------------------------------------------------------
    class MixerFlyout : Form
    {
        const int Wd = 360, RowH = 60, HeadH = 72, Pad = 16, BottomPad = 8; // 96DPI 기준

        class Row
        {
            public AppAudio App;      // null이면 장치 전체(맨 위)
            public RectangleF Bounds, Track, IconRect, NameRect;
            public float ShownPeak;
        }

        readonly List<Row> rows = new List<Row>();
        List<AudioDevice> devices = new List<AudioDevice>();
        OsdTheme theme;
        float s = 1;
        Font nameFont, smallFont, iconFont, valueFont;
        Row dragging, hover;
        readonly Timer tick = new Timer { Interval = 33 };
        int refreshCounter; readonly Backdrop back = new Backdrop();

        public MixerFlyout()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            tick.Tick += delegate
            {
                // 창이 포커스를 못 받은 채 떴을 수도 있으므로, 비활성화 이벤트만 믿지 않고
                // 창 바깥을 누르면 (트레이 넘침 창·작업 표시줄 포함) 닫는다
                if (!menuOpen && ClickedOutside()) { Close(); return; }
                if (++refreshCounter >= 30) { refreshCounter = 0; Reload(false); }
                Invalidate();
            };
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /*TOOLWINDOW*/; cp.ClassStyle |= 0x00020000; return cp; }
        }

        public void ShowFlyout()
        {
            theme = OsdTheme.Current();
            BackColor = theme.Background;
            CreateHandle();
            using (var g = CreateGraphics()) s = g.DpiX / 96f;
            nameFont = new Font(OsdTheme.TextFontName, 14f * s, GraphicsUnit.Pixel);
            smallFont = new Font(OsdTheme.TextFontName, 12f * s, GraphicsUnit.Pixel);
            valueFont = new Font(OsdTheme.TextFontName, 14f * s, GraphicsUnit.Pixel);
            iconFont = new Font(Ui.IconFontName, 16f * s, GraphicsUnit.Pixel);
            int round = 2;
            Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
            int border = ColorTranslator.ToWin32(theme.Border);
            Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
            var wa = Screen.PrimaryScreen.WorkingArea; int side = (int)((Wd + 24) * s); back.Take(new Rectangle(wa.Right - side, wa.Top, side, wa.Height), s); Reload(true);
            Ghost.Rise(this, 10 * s); Show();
            Win.Activate(Handle);
            tick.Start();
        }

        bool wasDown = true; // 연 직후 눌려 있던 버튼(트레이 클릭)은 무시
        bool ClickedOutside()
        {
            bool down = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x02) & 0x8000) != 0
                     || (Native.GetAsyncKeyState(0x04) & 0x8000) != 0;
            bool pressed = down && !wasDown;
            wasDown = down;
            return pressed && !Bounds.Contains(Control.MousePosition);
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!menuOpen) Close(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }
        protected override void OnFormClosed(FormClosedEventArgs e) { tick.Stop(); back.Dispose(); base.OnFormClosed(e); }

        // 앱 목록을 다시 읽고, 앱이 생기거나 없어졌으면 창 크기를 다시 맞춘다
        void Reload(bool force)
        {
            List<AppAudio> apps;
            try { apps = AudioMixer.Apps(); devices = AudioMixer.OutputDevices(); }
            catch { apps = new List<AppAudio>(); }
            string before = string.Join("|", rows.Where(r => r.App != null).Select(r => r.App.Key));
            string after = string.Join("|", apps.Select(a => a.Key));
            if (!force && before == after)
            {
                // 같은 앱이면 COM 개체만 새로 (세션이 늘어난 경우 대비)
                foreach (var r in rows) if (r.App != null) { var n = apps.FirstOrDefault(a => a.Key == r.App.Key); if (n != null) r.App = n; }
                return;
            }
            rows.Clear();
            rows.Add(new Row());
            foreach (var a in apps) rows.Add(new Row { App = a });
            Layout2();
        }

        void Layout2()
        {
            float y = 0;
            foreach (var r in rows)
            {
                float h = (r.App == null ? HeadH : RowH) * s;
                r.Bounds = new RectangleF(0, y, Wd * s, h);
                r.IconRect = new RectangleF(Pad * s, y + h - 30 * s, 24 * s, 24 * s);
                r.NameRect = new RectangleF(Pad * s, y + (r.App == null ? 12 : 8) * s, (Wd - Pad * 2) * s, 20 * s);
                r.Track = new RectangleF(52 * s, y + h - 20 * s, (Wd - 52 - 56) * s, 6 * s);
                y += h;
            }
            int w = (int)(Wd * s), hgt = (int)(y + BottomPad * s);
            var wa = Screen.PrimaryScreen.WorkingArea;
            int m = (int)(12 * s);
            hgt = Math.Min(hgt, wa.Height - m * 2);
            Bounds = new Rectangle(wa.Right - w - m, wa.Bottom - hgt - m, w, hgt);
            Invalidate();
        }

        // ---- 값 읽기/쓰기 ----
        float GetVol(Row r)
        {
            try
            {
                if (r.App != null) return r.App.Volume;
                var ep = Audio.Endpoint(); try { float v; ep.GetMasterVolumeLevelScalar(out v); return v; } finally { Audio.Release(ep); }
            }
            catch { return 0; }
        }

        bool GetMute(Row r)
        {
            try
            {
                if (r.App != null) return r.App.Muted;
                var ep = Audio.Endpoint(); try { bool m; ep.GetMute(out m); return m; } finally { Audio.Release(ep); }
            }
            catch { return false; }
        }

        void SetVol(Row r, float v)
        {
            v = Math.Max(0, Math.Min(1, v));
            try
            {
                if (r.App != null) { r.App.Volume = v; if (r.App.Muted && v > 0) r.App.Muted = false; }
                else { var ep = Audio.Endpoint(); try { ep.SetMasterVolumeLevelScalar(v, IntPtr.Zero); } finally { Audio.Release(ep); } }
            }
            catch { }
            Invalidate();
        }

        void ToggleMute(Row r)
        {
            try
            {
                if (r.App != null) r.App.Muted = !r.App.Muted;
                else { var ep = Audio.Endpoint(); try { bool m; ep.GetMute(out m); ep.SetMute(!m, IntPtr.Zero); } finally { Audio.Release(ep); } }
            }
            catch { }
            Invalidate();
        }

        // ---- 그리기 ----
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            back.Paint(g, Bounds, theme);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color sub = Blend(theme.Text, theme.Background, 0.4f);

            foreach (var r in rows)
            {
                if (r == hover && r.App != null)
                    using (var b = new SolidBrush(Blend(theme.Text, theme.Background, 0.95f)))
                    using (var p = Ui.RoundRect(new RectangleF(4 * s, r.Bounds.Y + 2 * s, r.Bounds.Width - 8 * s, r.Bounds.Height - 4 * s), 4 * s))
                        g.FillPath(b, p);

                float vol = GetVol(r);
                bool muted = GetMute(r);

                // 이름 줄
                if (r.App == null)
                {
                    var def = devices.FirstOrDefault(d => d.IsDefault);
                    string dev = def != null ? def.Name : "출력 장치 없음";
                    TextRenderer.DrawText(g, dev + (devices.Count > 1 ? "  \uE70D" : ""), nameFont, Rect(r.NameRect), theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    if (devices.Count > 1)
                    {
                        // 펼침 표시(꺾쇠)는 아이콘 글꼴로 다시 그림
                        var size = TextRenderer.MeasureText(g, dev + "  ", nameFont, Size.Empty, TextFormatFlags.NoPadding);
                        using (var f = new Font(Ui.IconFontName, 10f * s, GraphicsUnit.Pixel))
                            TextRenderer.DrawText(g, "\uE70D", f, new Rectangle((int)(r.NameRect.X + size.Width), (int)(r.NameRect.Y + 3 * s), (int)(16 * s), (int)(16 * s)), sub, TextFormatFlags.NoPadding);
                    }
                }
                else
                {
                    string label = r.App.Name;
                    string routed = RoutedName(r.App);
                    TextRenderer.DrawText(g, label, nameFont, Rect(r.NameRect), theme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    if (routed != null)
                    {
                        var size = TextRenderer.MeasureText(g, label, nameFont, Size.Empty, TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, "→ " + routed, smallFont,
                            new Rectangle((int)(r.NameRect.X + size.Width + 8 * s), (int)(r.NameRect.Y + 2 * s), (int)(r.NameRect.Width - size.Width - 8 * s), (int)(18 * s)),
                            sub, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    }
                }

                // 아이콘 (클릭하면 음소거)
                var ir = r.IconRect;
                Bitmap bmp = r.App != null && !r.App.IsSystem ? AudioMixer.AppIcon(r.App.ExePath) : null;
                if (bmp != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, ir);
                    if (muted)
                        using (var f = new Font(Ui.IconFontName, 11f * s, GraphicsUnit.Pixel))
                        using (var bg = new SolidBrush(theme.Background))
                        {
                            var badge = new RectangleF(ir.Right - 11 * s, ir.Bottom - 11 * s, 14 * s, 14 * s);
                            g.FillEllipse(bg, badge);
                            TextRenderer.DrawText(g, "\uE74F", f, Rect(badge), theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                }
                else
                {
                    int v100 = (int)Math.Round(vol * 100);
                    string glyph = muted ? "\uE74F" : r.App != null && r.App.IsSystem ? "\uE7F4" : v100 == 0 ? "\uE992" : v100 < 34 ? "\uE993" : v100 < 67 ? "\uE994" : "\uE995";
                    TextRenderer.DrawText(g, glyph, iconFont, Rect(ir), theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }

                // 막대 + 소리 크기 + 손잡이
                var t = r.Track;
                using (var b = new SolidBrush(theme.Track)) Ui.FillPill(g, b, t);
                float peak = r.App != null ? SafePeak(r.App) : MaxPeak();
                r.ShownPeak = Math.Max(peak, r.ShownPeak * 0.85f);
                float shownVol = muted ? 0 : vol;
                // 정해 둔 음량까지는 옅게, 그 안에서 지금 나는 소리만큼 진하게. 손잡이까지 차면 가장 큰 소리다
                if (shownVol > 0)
                    using (var b = new SolidBrush(Blend(theme.Fill, theme.Background, .55f)))
                        Ui.FillPill(g, b, new RectangleF(t.X, t.Y, Math.Max(t.Height, t.Width * vol), t.Height));
                if (r.ShownPeak > 0.01f && shownVol > 0)
                    using (var b = new SolidBrush(theme.Fill))
                        Ui.FillPill(g, b, new RectangleF(t.X, t.Y, Math.Max(t.Height, t.Width * shownVol * Math.Min(1, r.ShownPeak)), t.Height));
                float cx = t.X + t.Width * vol, cy = t.Y + t.Height / 2;
                float ro = 10 * s, ri = (r == dragging ? 7 : r == hover ? 6 : 5) * s;
                using (var b = new SolidBrush(Blend(theme.Text, theme.Background, 0.85f))) g.FillEllipse(b, cx - ro, cy - ro, ro * 2, ro * 2);
                using (var pen = new Pen(theme.Border, 1)) g.DrawEllipse(pen, cx - ro, cy - ro, ro * 2, ro * 2);
                using (var b = new SolidBrush(muted ? sub : theme.Fill)) g.FillEllipse(b, cx - ri, cy - ri, ri * 2, ri * 2);

                // 숫자
                TextRenderer.DrawText(g, ((int)Math.Round(vol * 100)).ToString(), valueFont,
                    new Rectangle((int)((Wd - 48) * s), (int)(cy - 10 * s), (int)(34 * s), (int)(20 * s)), muted ? sub : theme.Text,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                if (r.App == null)
                    using (var pen = new Pen(theme.Border)) g.DrawLine(pen, 0, r.Bounds.Bottom - 1, r.Bounds.Width, r.Bounds.Bottom - 1);
            }
        }

        static float SafePeak(AppAudio a) { try { return a.Peak; } catch { return 0; } }
        float MaxPeak() { float m = 0; foreach (var r in rows) if (r.App != null && !GetMute(r)) m = Math.Max(m, SafePeak(r.App) * GetVol(r)); return m; }

        string RoutedName(AppAudio a)
        {
            if (a.IsSystem || !AppRouting.Available) return null;
            string id = AppRouting.GetDevice(a.Pid);
            if (id == null) return null;
            var d = devices.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            return d != null ? d.Name : null;
        }

        static Rectangle Rect(RectangleF r) { return Rectangle.Round(r); }
        static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // ---- 마우스 ----
        Row RowAt(Point p) { foreach (var r in rows) if (r.Bounds.Contains(p)) return r; return null; }

        bool OnTrack(Row r, Point p)
        {
            var t = r.Track; t.Inflate(10 * s, 12 * s);
            return t.Contains(p);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var r = RowAt(e.Location);
            if (r == null) return;
            if (e.Button == MouseButtons.Right) { if (r.App != null && !r.App.IsSystem) ShowAppMenu(r, e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            var ir = r.IconRect; ir.Inflate(6 * s, 6 * s);
            if (ir.Contains(e.Location)) { ToggleMute(r); return; }
            if (OnTrack(r, e.Location)) { dragging = r; Capture = true; SetVol(r, (e.X - r.Track.X) / r.Track.Width); return; }
            if (r.App == null && r.NameRect.Contains(e.Location)) ShowDeviceMenu(r);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging != null) { SetVol(dragging, (e.X - dragging.Track.X) / dragging.Track.Width); return; }
            var r = RowAt(e.Location);
            if (r != hover) { hover = r; Invalidate(); }
            Cursor = r != null && (OnTrack(r, e.Location) || (r.App == null && r.NameRect.Contains(e.Location))) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e) { dragging = null; Capture = false; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var r = RowAt(PointToClient(MousePosition));
            if (r == null) return;
            float step = Settings.Current.VolumeStep / 100f;
            SetVol(r, (float)Math.Round((GetVol(r) + (e.Delta > 0 ? step : -step)) / step) * step);
        }

        // ---- 메뉴 ----
        bool menuOpen;

        void ShowDeviceMenu(Row r)
        {
            var menu = new SoftMenu();
            foreach (var d in devices)
            {
                var dev = d;
                var it = new ToolStripMenuItem(d.Name) { Checked = d.IsDefault };
                it.Click += delegate { AudioMixer.SetDefault(dev.Id); Reload(true); };
                menu.Items.Add(it);
            }
            OpenMenu(menu, new Point((int)r.NameRect.X, (int)r.NameRect.Bottom));
        }

        void ShowAppMenu(Row r, Point at)
        {
            var app = r.App;
            var menu = new SoftMenu();
            menu.Items.Add(new ToolStripMenuItem(app.Name) { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());
            if (AppRouting.Available)
            {
                string cur = AppRouting.GetDevice(app.Pid);
                var follow = new ToolStripMenuItem("기본 장치 따라가기") { Checked = cur == null };
                follow.Click += delegate { foreach (int pid in app.Pids) AppRouting.SetDevice(pid, null); Invalidate(); };
                menu.Items.Add(follow);
                foreach (var d in devices)
                {
                    var dev = d;
                    var it = new ToolStripMenuItem("이 장치로: " + d.Name) { Checked = string.Equals(cur, d.Id, StringComparison.OrdinalIgnoreCase) };
                    it.Click += delegate { foreach (int pid in app.Pids) AppRouting.SetDevice(pid, dev.Id); Invalidate(); };
                    menu.Items.Add(it);
                }
            }
            else menu.Items.Add(new ToolStripMenuItem("앱별 출력 장치는 이 Windows에서 쓸 수 없어요") { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(app.Muted ? "음소거 해제" : "음소거", null, delegate { ToggleMute(r); });
            OpenMenu(menu, at);
        }

        void OpenMenu(ContextMenuStrip menu, Point at)
        {
            menuOpen = true;
            menu.Closed += delegate
            {
                menuOpen = false;
                BeginInvoke((Action)(() => { if (!IsDisposed && Form.ActiveForm != this) Win.Activate(Handle); }));
            };
            menu.Show(this, at);
        }
    }
}
