// Brightness: 모니터별 밝기 (Twinkle Tray 대체)
// - 외부 모니터: DDC/CI (VCP 0x10 밝기)  - 노트북 화면: WMI WmiMonitorBrightness
// 트레이에 해 아이콘을 따로 두고, 누르면 모니터마다 밝기 막대가 있는 창을 띄운다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    class DisplayMonitor
    {
        public string Name;
        public IntPtr Physical;      // DDC/CI 핸들 (0도 정상 값! 1번 모니터가 0이었음)
        public bool HasDdc;          // Physical이 유효한지
        public bool Internal;        // 노트북 화면 (WMI)
        public int Min, Max = 100;
        public int Value;            // 0~100
        public bool Ok;              // 밝기를 읽을 수 있었는지

        // 장치 값 ↔ 0~100
        public int ToDevice(int pct) { return Min + (Max - Min) * pct / 100; }
        public int FromDevice(int v) { return Max == Min ? 0 : (v - Min) * 100 / (Max - Min); }
    }

    static class Monitors
    {
        // 모든 모니터를 찾고 현재 밝기를 읽는다 (DDC/CI는 느리므로 작업 스레드에서 부를 것)
        public static List<DisplayMonitor> Load()
        {
            var list = new List<DisplayMonitor>();
            var names = FriendlyNames();
            var handles = new List<IntPtr>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, IntPtr rc, IntPtr data) => { handles.Add(hMon); return true; }, IntPtr.Zero);
            int index = 0;
            foreach (var hMon in handles)
            {
                index++;
                string code = MonitorCode(hMon);
                string name;
                if (code == null || !names.TryGetValue(code, out name)) name = "모니터 " + index;

                uint n;
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out n) || n == 0) continue;
                var arr = new PHYSICAL_MONITOR[n];
                if (!GetPhysicalMonitorsFromHMONITOR(hMon, n, arr)) continue;
                for (int i = 0; i < arr.Length; i++)
                {
                    var m = new DisplayMonitor { Name = name + (arr.Length > 1 ? " " + (i + 1) : ""), Physical = arr[i].hPhysicalMonitor, HasDdc = true };
                    uint type, cur, max;
                    if (GetVCPFeatureAndVCPFeatureReply(m.Physical, 0x10, out type, out cur, out max) && max > 0)
                    {
                        m.Min = 0; m.Max = (int)max; m.Value = m.FromDevice((int)cur); m.Ok = true;
                    }
                    list.Add(m);
                }
            }
            // 같은 모델이 여러 대면 번호를 붙여 구분
            foreach (var grp in list.GroupBy(x => x.Name).Where(g => g.Count() > 1))
            {
                int k = 0;
                foreach (var m in grp) m.Name += " (" + (++k) + ")";
            }
            // DDC/CI가 안 되는 화면이 노트북 내장 화면일 수 있음 → WMI
            var wmi = ReadWmi();
            if (wmi >= 0)
            {
                var internalMon = list.FirstOrDefault(x => !x.Ok);
                if (internalMon == null) { internalMon = new DisplayMonitor { Name = "내장 화면" }; list.Add(internalMon); }
                internalMon.Internal = true; internalMon.Ok = true; internalMon.Value = wmi;
            }
            return list;
        }

        public static void Release(List<DisplayMonitor> list)
        {
            foreach (var m in list)
                if (m.HasDdc) DestroyPhysicalMonitor(m.Physical);
        }

        public static bool Set(DisplayMonitor m, int pct)
        {
            pct = Math.Max(0, Math.Min(100, pct));
            if (m.Internal) return WriteWmi(pct);
            if (!m.HasDdc) return false;
            // DDC/CI는 모니터가 바쁘면 가끔 실패 → 잠깐 쉬고 몇 번 더 (시험에서 한 대가 첫 시도 실패)
            for (int i = 0; i < 4; i++)
            {
                if (SetVCPFeature(m.Physical, 0x10, (uint)m.ToDevice(pct))) return true;
                System.Threading.Thread.Sleep(60 + i * 60);
            }
            return false;
        }

        // ---- 모니터 이름 (WmiMonitorID의 제품 이름) ----
        static Dictionary<string, string> FriendlyNames()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, UserFriendlyName FROM WmiMonitorID"))
                    foreach (ManagementObject o in s.Get())
                    {
                        // InstanceName 예: DISPLAY\GSM5BBF\5&...  → GSM5BBF
                        var parts = ((string)o["InstanceName"]).Split('\\');
                        var raw = o["UserFriendlyName"] as ushort[];
                        if (parts.Length < 2 || raw == null) continue;
                        string name = new string(raw.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
                        if (name.Length > 0) d[parts[1]] = name;
                    }
            }
            catch { }
            return d;
        }

        // HMONITOR → 모니터 하드웨어 코드 (예: GSM5BBF)
        static string MonitorCode(IntPtr hMon)
        {
            var mi = new MONITORINFOEX(); mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (!GetMonitorInfo(hMon, ref mi)) return null;
            var dd = new DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            if (!EnumDisplayDevices(mi.szDevice, 0, ref dd, 1 /*EDD_GET_DEVICE_INTERFACE_NAME*/)) return null;
            // \\?\DISPLAY#GSM5BBF#5&...#{...}
            var parts = dd.DeviceID.Split('#');
            return parts.Length > 1 ? parts[1] : null;
        }

        // ---- 노트북 화면 (WMI) ----
        static int ReadWmi()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                    foreach (ManagementObject o in s.Get()) return Convert.ToInt32(o["CurrentBrightness"]);
            }
            catch { }
            return -1;
        }

        static bool WriteWmi(int pct)
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                    foreach (ManagementObject o in s.Get()) { o.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)pct }); return true; }
            }
            catch { }
            return false;
        }

        // ---- Win32 ----
        delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc fn, IntPtr data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX
        {
            public int cbSize; public Native.RECT rcMonitor, rcWork; public int dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string dev, int i, ref DISPLAY_DEVICE dd, int flags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string description;
        }
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMon, out uint n);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMon, uint n, [Out] PHYSICAL_MONITOR[] arr);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr h);
        [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, out uint type, out uint cur, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
    }

    class BrightnessModule : IModule
    {
        // 모든 모니터 화면 끄기 (마우스를 움직이거나 키를 누르면 다시 켜짐)
        public static void TurnOffDisplays()
        {
            // 클릭한 손이 떨려 바로 켜지지 않도록 잠깐 기다렸다가 끈다
            var t = new System.Windows.Forms.Timer { Interval = 500 };
            t.Tick += delegate { t.Stop(); t.Dispose(); LightsOff(); SendMessageTimeout((IntPtr)0xFFFF, 0x0112 /*WM_SYSCOMMAND*/, (IntPtr)0xF170 /*SC_MONITORPOWER*/, (IntPtr)2, 2, 1000, IntPtr.Zero); };
            t.Start();
        }
        // 모니터를 끌 때 본체 조명(OpenRGB)도 끄고, 키보드·마우스 입력이 들어오면 되돌린다
        // 조명 연동 기록 (%APPDATA%\SGCtoys\lighting.log) — 화면이 꺼져 있을 때 일어난 일을 나중에 확인
        internal static void LightLog(string what, string err)
        {
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Settings.Dir, "lighting.log"), DateTime.Now.ToString("MM-dd HH:mm:ss ") + what + " " + (err ?? "ok") + Environment.NewLine); } catch { }
        }

        // 모니터 화면 상태에 따라 조명을 끄고 켠다 — "모니터 끄면 같이 꺼지도록".
        // SGCtoys 버튼뿐 아니라 Windows 화면 끄기(전원 설정 시간), 다른 프로그램이 끈 경우도 모두 Windows의 화면 상태 알림(GUID_CONSOLE_DISPLAY_STATE)으로 받는다.
        static bool lightsOff;

        // state: 0 = 꺼짐, 1 = 켜짐, 2 = 어두워짐(무시)
        public static void OnDisplayState(int state)
        {
            LightLog("display state " + state, null);
            if (state == 0) LightsOff();
            else if (state == 1) LightsOn();
        }

        static void LightsOff()
        {
            bool rgb = OpenRgb.Installed, gpu = MysticGpu.Available;
            if (lightsOff || !Settings.Current.LightingWithMonitorOff || (!rgb && !gpu)) return;
            lightsOff = true;
            if (gpu) Worker.Enqueue(() => LightLog("gpu off request", MysticGpu.Request(false)));
            if (rgb) Worker.Enqueue(() => LightLog("off", OpenRgb.TurnOff()));
        }

        static void LightsOn()
        {
            if (!lightsOff) return;
            lightsOff = false;
            if (MysticGpu.Available) Worker.Enqueue(() => LightLog("gpu on request", MysticGpu.Request(true)));
            if (OpenRgb.Installed) Worker.Enqueue(() => LightLog("restore", OpenRgb.Restore()));
        }

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
        static uint LastInput() { var i = new LASTINPUTINFO { cbSize = 8 }; GetLastInputInfo(ref i); return i.dwTime; }

        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, int flags, int timeout, IntPtr result);

        public string Id { get { return "Brightness"; } }
        public string Name { get { return "Brightness"; } }
        public bool Enabled { get; private set; }

        NotifyIcon tray;
        BrightnessFlyout flyout;
        static BrightnessModule current;
        public BrightnessModule() { current = this; }
        public static void TestToggle() { if (current != null) current.Toggle(); }
        DateTime lastHidden;
        bool lastLight;

        public void SetEnabled(bool on)
        {
            if (on == Enabled) return;
            Enabled = on;
            if (on)
            {
                var menu = new SoftMenu();
                menu.Items.Add("모니터 끄기", null, delegate { TurnOffDisplays(); });
                menu.Items.Add("디스플레이 설정 열기", null, delegate { Apps.Run("ms-settings:display"); });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("SGCtoys 대시보드", null, delegate { SgcApp.Instance.ShowDashboard(); });
                tray = Ui.NewTray(3); tray.Text = "Brightness - 모니터 밝기"; tray.ContextMenuStrip = menu;
                tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Toggle(); };
                UpdateIcon();
                tray.Visible = true;
            }
            else
            {
                if (flyout != null) flyout.Close();
                if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            }
        }

        public void UpdateIcon()
        {
            if (tray == null) return;
            bool light = Ui.TaskbarIsLight();
            var old = tray.Icon;
            tray.Icon = Ui.MakeGlyphIcon("\uE706", Ui.TrayIconSize, light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White);
            lastLight = light;
            if (old != null) old.Dispose();
        }

        public void Toggle()
        {
            SgcApp.StartLog("brightness click (flyout " + (flyout == null ? "none" : flyout.Visible ? "visible" : "hidden") + ")");
            if ((DateTime.Now - lastHidden).TotalMilliseconds < 300) return;
            if (flyout != null && flyout.Visible) { flyout.Close(); return; }
            try
            {
                flyout = new BrightnessFlyout();
                var f = flyout;
                f.FormClosed += delegate { lastHidden = DateTime.Now; if (flyout == f) flyout = null; SgcApp.StartLog("brightness flyout closed"); };
                f.ShowFlyout();
                SgcApp.StartLog("brightness flyout shown " + f.Bounds + " visible=" + f.Visible);
            }
            catch (Exception ex) { SgcApp.StartLog("brightness flyout FAILED " + ex.GetType().Name + ": " + ex.Message); flyout = null; }
        }
    }

    // 맨 위 "모두 함께" + 모니터마다 한 줄. AppMixer 창과 같은 모양.
    class BrightnessFlyout : Form
    {
        const int Wd = 360, RowH = 60, Pad = 16;

        class Row { public DisplayMonitor Mon; public RectangleF Bounds, Track, NameRect; public int Value; }

        readonly List<Row> rows = new List<Row>();
        List<DisplayMonitor> monitors;
        OsdTheme theme;
        float s = 1;
        Font nameFont, iconFont, valueFont;
        Row dragging, hover;
        string status = "밝기를 읽는 중…";
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 33 };
        bool wasDown = true; readonly Backdrop back = new Backdrop();

        // 끄는 중에 DDC/CI 명령이 쌓이지 않도록 모니터마다 마지막 값만 보낸다
        readonly Dictionary<DisplayMonitor, int> pending = new Dictionary<DisplayMonitor, int>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool closing;

        public BrightnessFlyout()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            tick.Tick += delegate { if (ClickedOutside()) { SgcApp.StartLog("brightness close: clicked outside"); Close(); } };
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80; cp.ClassStyle |= 0x00020000; return cp; }
        }

        public void ShowFlyout()
        {
            theme = OsdTheme.Current();
            BackColor = theme.Background;
            CreateHandle();
            using (var g = CreateGraphics()) s = g.DpiX / 96f;
            nameFont = new Font(OsdTheme.TextFontName, 14f * s, GraphicsUnit.Pixel);
            valueFont = nameFont;
            iconFont = new Font(Ui.IconFontName, 16f * s, GraphicsUnit.Pixel);
            int round = 2; Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
            int border = ColorTranslator.ToWin32(theme.Border); Native.DwmSetWindowAttribute(Handle, 34, ref border, 4); var wa = Screen.PrimaryScreen.WorkingArea; int side = (int)((Wd + 24) * s); back.Take(new Rectangle(wa.Right - side, wa.Top, side, wa.Height), s);
            Layout2();
            shownAt = DateTime.Now;
            Ghost.Rise(this, 10 * s); Show();
            Win.Activate(Handle);
            tick.Start();

            new Thread(Worker) { IsBackground = true }.Start();
        }

        // 작업 스레드: 모니터 읽기 → 이후 밝기 쓰기
        void Worker()
        {
            var list = Monitors.Load();
            SgcApp.StartLog("brightness monitors loaded: " + list.Count);
            if (closing) { Monitors.Release(list); return; }
            BeginInvoke((Action)(() =>
            {
                monitors = list;
                rows.Clear();
                var ok = list.Where(m => m.Ok).ToList();
                if (ok.Count > 1) rows.Add(new Row { Mon = null, Value = (int)ok.Average(m => m.Value) });
                foreach (var m in list) rows.Add(new Row { Mon = m, Value = m.Value });
                status = list.Count == 0 ? "모니터를 찾지 못했어요." : null;
                Layout2();
            }));
            while (!closing)
            {
                wake.WaitOne(500);
                KeyValuePair<DisplayMonitor, int>[] todo;
                lock (pending) { todo = pending.ToArray(); pending.Clear(); }
                foreach (var kv in todo) Monitors.Set(kv.Key, kv.Value);
            }
            Monitors.Release(list);
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { closing = true; wake.Set(); tick.Stop(); back.Dispose(); base.OnFormClosed(e); }
        // 트레이 아이콘을 누른 직후엔 Windows가 포커스를 작업 표시줄로 되돌려 창이 바로 꺼지는 일이 있다 → 처음 0.8초는 닫지 말고 다시 앞으로
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            string fg = Win.ProcessName(Native.GetForegroundWindow());
            if ((DateTime.Now - shownAt).TotalMilliseconds < 800 && fg.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
            {
                SgcApp.StartLog("brightness deactivated by shell right after show -> reactivate");
                BeginInvoke((Action)(() => { if (!IsDisposed) Win.Activate(Handle); }));
                return;
            }
            SgcApp.StartLog("brightness close: deactivated, foreground=" + fg);
            Close();
        }
        DateTime shownAt;
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }

        bool ClickedOutside()
        {
            bool down = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x02) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x04) & 0x8000) != 0;
            bool pressed = down && !wasDown; wasDown = down;
            return pressed && !Bounds.Contains(Control.MousePosition);
        }

        void Layout2()
        {
            float y = 0;
            foreach (var r in rows)
            {
                r.Bounds = new RectangleF(0, y, Wd * s, RowH * s);
                r.NameRect = new RectangleF(Pad * s, y + 8 * s, (Wd - Pad * 2) * s, 20 * s);
                r.Track = new RectangleF(52 * s, y + RowH * s - 19 * s, (Wd - 52 - 56) * s, 4 * s);
                y += RowH * s;
            }
            if (rows.Count == 0) y = RowH * s;
            offRect = new RectangleF(Pad * s, y + 6 * s, (Wd - Pad * 2) * s, 32 * s);
            y += 44 * s;
            int w = (int)(Wd * s), h = (int)(y + 8 * s);
            var wa = Screen.PrimaryScreen.WorkingArea;
            int m = (int)(12 * s);
            Bounds = new Rectangle(wa.Right - w - m, wa.Bottom - h - m, w, h);
            Invalidate();
        }

        void SetValue(Row r, int v)
        {
            v = Math.Max(0, Math.Min(100, v));
            var targets = r.Mon == null ? rows.Where(x => x.Mon != null && x.Mon.Ok).ToList() : new List<Row> { r };
            r.Value = v;
            foreach (var t in targets) { t.Value = v; lock (pending) pending[t.Mon] = v; }
            wake.Set();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            back.Paint(g, Bounds, theme);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color sub = Color.FromArgb((theme.Text.R + theme.Background.R * 2) / 3, (theme.Text.G + theme.Background.G * 2) / 3, (theme.Text.B + theme.Background.B * 2) / 3);
            if (status != null)
            {
                TextRenderer.DrawText(g, status, nameFont, ClientRectangle, sub, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            // 맨 아래: 모니터 끄기 버튼
            using (var p = Ui.RoundRect(Pressing.Shrink(offRect, touch.At(0), s), 6 * s))
            {
                using (var b = new SolidBrush(offHover ? Color.FromArgb((int)(24 + 22 * touch.At(0)), theme.Text) : Color.FromArgb(10, theme.Text))) g.FillPath(b, p);
                using (var pen = new Pen(theme.Border)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, "\uE7E8", iconFont, new Rectangle((int)(offRect.X + 10 * s), (int)offRect.Y, (int)(24 * s), (int)offRect.Height), theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "모니터 모두 끄기", nameFont, new Rectangle((int)(offRect.X + 40 * s), (int)offRect.Y, (int)(offRect.Width - 40 * s), (int)offRect.Height), theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            foreach (var r in rows)
            {
                bool usable = r.Mon == null || r.Mon.Ok;
                string name = r.Mon == null ? "모든 모니터" : r.Mon.Name + (r.Mon.Ok ? "" : "  (DDC/CI 꺼짐)");
                TextRenderer.DrawText(g, name, nameFont, Rectangle.Round(r.NameRect), usable ? theme.Text : sub, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                var ir = new RectangleF(Pad * s, r.Bounds.Y + RowH * s - 30 * s, 24 * s, 24 * s);
                TextRenderer.DrawText(g, r.Mon == null ? "\uE7F4" : "\uE706", iconFont, Rectangle.Round(ir), usable ? theme.Text : sub,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                var t = r.Track;
                using (var b = new SolidBrush(theme.Track)) Ui.FillPill(g, b, t);
                if (!usable) continue;
                float v = r.Value / 100f;
                if (v > 0) using (var b = new SolidBrush(theme.Fill)) Ui.FillPill(g, b, new RectangleF(t.X, t.Y, Math.Max(t.Height, t.Width * v), t.Height));
                float cx = t.X + t.Width * v, cy = t.Y + t.Height / 2, ro = 10 * s, ri = (r == dragging ? 7 : r == hover ? 6 : 5) * s;
                using (var b = new SolidBrush(theme.Background)) g.FillEllipse(b, cx - ro, cy - ro, ro * 2, ro * 2);
                using (var pen = new Pen(theme.Border)) g.DrawEllipse(pen, cx - ro, cy - ro, ro * 2, ro * 2);
                using (var b = new SolidBrush(theme.Fill)) g.FillEllipse(b, cx - ri, cy - ri, ri * 2, ri * 2);
                TextRenderer.DrawText(g, r.Value.ToString(), valueFont, new Rectangle((int)((Wd - 48) * s), (int)(cy - 10 * s), (int)(34 * s), (int)(20 * s)), theme.Text,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (r.Mon == null) using (var pen = new Pen(theme.Border)) g.DrawLine(pen, 0, r.Bounds.Bottom - 1, r.Bounds.Width, r.Bounds.Bottom - 1);
            }
        }

        RectangleF offRect;
        bool offHover; Pressing touchOff; Pressing touch { get { return touchOff ?? (touchOff = new Pressing(this, Invalidate)); } }

        Row RowAt(Point p) { foreach (var r in rows) if (r.Bounds.Contains(p) && (r.Mon == null || r.Mon.Ok)) return r; return null; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && offRect.Contains(e.Location)) { touch.Down(0); return; }
            var r = RowAt(e.Location);
            if (r == null || e.Button != MouseButtons.Left) return;
            var t = r.Track; t.Inflate(10 * s, 12 * s);
            if (!t.Contains(e.Location)) return;
            dragging = r; Capture = true;
            SetValue(r, (int)Math.Round((e.X - r.Track.X) / r.Track.Width * 100));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging != null) { SetValue(dragging, (int)Math.Round((e.X - dragging.Track.X) / dragging.Track.Width * 100)); return; }
            var r = RowAt(e.Location);
            bool oh = offRect.Contains(e.Location); touch.Move(oh ? 0 : -1);
            if (r != hover || oh != offHover) { hover = r; offHover = oh; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e) { dragging = null; Capture = false; Invalidate(); if (e.Button == MouseButtons.Left && touch.Up(offRect.Contains(e.Location) ? 0 : -1)) { Close(); BrightnessModule.TurnOffDisplays(); } }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var r = RowAt(PointToClient(MousePosition));
            if (r == null) return;
            SetValue(r, (r.Value / 5 + (e.Delta > 0 ? 1 : -1)) * 5 + (e.Delta < 0 && r.Value % 5 != 0 ? 5 : 0));
        }
    }
}
