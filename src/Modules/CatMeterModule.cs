// CatMeter: CPU 사용량만큼 빨리 달리는 트레이 고양이. 마우스를 올리면 CPU·RAM·GPU를 보여 준다 (RunCat 대체)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    // ---------------- 사용량 읽기 ----------------
    static class Meter
    {
        public struct Gpu { public bool Ok; public int Load, Temp; public double Used, Total; } // GB
        static long lastIdle, lastAll;

        // 지난번 호출 뒤의 CPU 사용률 (UI 스레드에서만)
        public static double Cpu()
        {
            long i, k, u; if (!GetSystemTimes(out i, out k, out u)) return 0;
            long all = k + u, da = all - lastAll, di = i - lastIdle; bool first = lastAll == 0; lastAll = all; lastIdle = i;
            return first || da <= 0 ? 0 : Math.Max(0, Math.Min(100, 100.0 * (da - di) / da));
        }
        public static void Ram(out double used, out double total)
        {
            var m = new MEM { len = 64 }; GlobalMemoryStatusEx(ref m); total = m.total / 1073741824.0; used = (m.total - m.avail) / 1073741824.0;
        }

        // NVIDIA 드라이버에 들어 있는 NVML. 없으면 GPU 줄을 숨긴다
        static int state; static IntPtr dev; static readonly object gate = new object();
        public static Gpu ReadGpu()
        {
            var g = new Gpu();
            lock (gate)
            {
                try
                {
                    if (state == 0) state = nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out dev) == 0 ? 1 : -1;
                    if (state < 0) return g;
                    UTIL u; NMEM m; uint t;
                    if (nvmlDeviceGetUtilizationRates(dev, out u) != 0 || nvmlDeviceGetMemoryInfo(dev, out m) != 0) { nvmlShutdown(); state = 0; return g; } // 드라이버 업데이트 뒤 등: 다음에 다시
                    g.Ok = true; g.Load = (int)u.gpu; g.Used = m.used / 1073741824.0; g.Total = m.total / 1073741824.0; g.Temp = nvmlDeviceGetTemperature(dev, 0, out t) == 0 ? (int)t : 0;
                }
                catch (DllNotFoundException) { state = -1; } catch (EntryPointNotFoundException) { state = -1; }
            }
            return g;
        }
        [StructLayout(LayoutKind.Sequential)] struct UTIL { public uint gpu, mem; }
        [StructLayout(LayoutKind.Sequential)] struct NMEM { public ulong total, free, used; }
        [StructLayout(LayoutKind.Sequential)] struct MEM { public uint len, load; public ulong total, avail, a, b, c, d, e; }
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlShutdown();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr d, out UTIL u);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr d, out NMEM m);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr d, int sensor, out uint t);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEM m);
    }

    // ---------------- 고양이 그림 ----------------
    static class CatArt
    {
        public const int Frames = 6;
        // 오른쪽으로 뛰는 옆모습 (32×32 좌표). p: 한 걸음 안의 위치 0~1
        public static Bitmap Draw(int frame, int size, Color c)
        {
            const int ss = 4; var big = new Bitmap(size * ss, size * ss);
            using (var g = Graphics.FromImage(big)) using (var b = new SolidBrush(c)) using (var leg = Round(c, 2.9f)) using (var tail = Round(c, 2.5f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(size * ss / 32f, size * ss / 32f);
                double a = 2 * Math.PI * frame / Frames; float e = (float)Math.Cos(a), up = (float)Math.Sin(a); // e: 1 = 쭉 뻗음, -1 = 모음
                float y = 1.2f * -Math.Abs(e) + 0.6f, rx = 9.5f - e * 0.8f, cx = 20.5f + e * 0.8f; // 엉덩이·가슴
                Legs(g, leg, cx, 18.5f + y, 1, a); Legs(g, leg, rx, 18.5f + y, -1, a);
                using (var body = new GraphicsPath()) // 등이 모을 때 둥글게 올라간다
                {
                    float arch = 1.4f - e * 1.6f;
                    body.AddBezier(rx - 3.6f, 17 + y, rx - 2.5f, 11.5f + y - arch, cx - 2, 12 + y - arch, cx + 3.5f, 13 + y);
                    body.AddBezier(cx + 3.5f, 13 + y, cx + 4.5f, 20.5f + y, cx - 2, 21 + y - arch * 0.4f, rx + 4, 20.5f + y - arch * 0.4f);
                    body.AddBezier(rx + 4, 20.5f + y - arch * 0.4f, rx - 1, 22.5f + y, rx - 4, 21 + y, rx - 3.6f, 17 + y); body.CloseFigure(); g.FillPath(b, body);
                }
                g.DrawBezier(tail, rx - 2.4f, 16 + y, rx - 6, 15.5f + y, rx - 6.5f, 11 + y - up, rx - 6 - e, 7.5f + y - up * 2);
                float hx = cx + 5.2f, hy = 10.8f + y - up * 0.6f; // 머리와 귀
                g.FillEllipse(b, hx - 4.7f, hy - 4.1f, 9.4f, 8.4f);
                g.FillPolygon(b, new[] { new PointF(hx - 4.4f, hy - 0.8f), new PointF(hx - 3.7f, hy - 7.4f), new PointF(hx - 0.2f, hy - 3.6f) });
                g.FillPolygon(b, new[] { new PointF(hx + 0.4f, hy - 3.6f), new PointF(hx + 3.7f, hy - 7.2f), new PointF(hx + 4.3f, hy - 0.8f) });
            }
            var small = new Bitmap(size, size); using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(big, new Rectangle(0, 0, size, size)); }
            big.Dispose(); return small;
        }
        static Pen Round(Color c, float w) { return new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }; }
        // 앞다리(dir 1)와 뒷다리(-1)는 같이 뻗고 같이 모은다. 한 쌍은 조금 어긋나게
        static void Legs(Graphics g, Pen p, float x, float y, int dir, double a)
        {
            for (int i = 0; i < 2; i++)
            {
                double t = a - i * 0.75; float reach = (float)Math.Cos(t) * 6.2f * dir, lift = (float)Math.Max(0, -Math.Sin(t) * dir) * 3.2f, fy = 29 - lift - Math.Abs(reach) * 0.35f;
                g.DrawLines(p, new[] { new PointF(x, y), new PointF(x + reach * 0.45f + dir * 0.6f, (y + fy) / 2), new PointF(x + reach, fy) });
            }
        }
    }

    // ---------------- 트레이 ----------------
    class CatMeterModule
    {
        const int TrayId = 10;
        public bool Enabled { get; private set; }
        NotifyIcon tray; Icon[] icons = new Icon[0]; string look; int frame, polls; double cpu;
        readonly System.Windows.Forms.Timer run = new System.Windows.Forms.Timer { Interval = 200 }, sample = new System.Windows.Forms.Timer { Interval = 1000 };
        CatFlyout flyout;

        public CatMeterModule()
        {
            run.Tick += delegate { if (icons.Length > 0) { frame = (frame + 1) % icons.Length; tray.Icon = icons[frame]; } };
            sample.Tick += delegate { Sample(); };
        }

        public void SetEnabled(bool on)
        {
            if (on) MakeIcons(); if (on == Enabled) return; Enabled = on;
            if (on)
            {
                var menu = new ContextMenuStrip();
                menu.Items.Add("작업 관리자", null, delegate { Apps.Run("taskmgr.exe"); });
                menu.Items.Add("SGCtoys 대시보드", null, delegate { SgcApp.Instance.ShowDashboard(); });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("CatMeter 끄기", null, delegate { Settings.Current.CatMeterEnabled = false; Settings.Save(); });
                tray = Ui.NewTray(TrayId); tray.Text = "CatMeter"; tray.ContextMenuStrip = menu; tray.Icon = icons[0];
                tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Apps.Run("taskmgr.exe"); };
                tray.MouseMove += delegate { Hover(); };
                tray.Visible = true; tray.Text = ""; // 기본 말풍선 대신 직접 그린 창을 쓴다
                Meter.Cpu(); run.Start(); sample.Start();
                if (!Settings.Current.CatMeterPlaced) PlaceOnce();
            }
            else
            {
                run.Stop(); sample.Stop(); if (flyout != null) flyout.Close();
                tray.Visible = false; tray.Dispose(); tray = null; foreach (var i in icons) i.Dispose(); icons = new Icon[0]; look = null;
            }
        }

        void MakeIcons()
        {
            bool light = Ui.TaskbarIsLight(); int size = Ui.TrayIconSize; string k = light + "/" + size; if (k == look) return; look = k;
            var old = icons; var n = new Icon[CatArt.Frames]; for (int i = 0; i < n.Length; i++) n[i] = Ui.IconFrom(CatArt.Draw(i, size, light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White));
            icons = n; if (tray != null) tray.Icon = icons[frame % n.Length]; foreach (var i in old) i.Dispose();
        }

        public static int Pace(double cpu) { return (int)Math.Max(45, 230 / (1 + cpu / 12)); } // 한 장면의 길이(ms)
        void Sample()
        {
            cpu = Meter.Cpu(); int t = Pace(cpu); if (Math.Abs(t - run.Interval) > 3) run.Interval = t;
            if (flyout != null) flyout.Push(cpu);
        }

        void Hover()
        {
            if (flyout == null) { var f = flyout = new CatFlyout(cpu); f.FormClosed += delegate { if (flyout == f) flyout = null; }; f.Open(Cursor.Position); }
            flyout.Touch(Cursor.Position);
        }

        // 새 트레이 아이콘은 Windows가 숨김 칸에 넣는다. 처음 한 번만 작업 표시줄에 꺼내 놓고, 그 뒤로는 사용자가 정한 대로 둔다
        void PlaceOnce()
        {
            var t = new System.Windows.Forms.Timer { Interval = 2000 };
            t.Tick += delegate
            {
                bool done = false;
                try
                {
                    using (var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                        if (root != null) foreach (var name in root.GetSubKeyNames()) using (var k = root.OpenSubKey(name, true))
                            if (k != null && string.Equals(k.GetValue("ExecutablePath") as string, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) && Convert.ToInt32(k.GetValue("UID") ?? 0) == TrayId) { k.SetValue("IsPromoted", 1, Microsoft.Win32.RegistryValueKind.DWord); done = true; }
                }
                catch (Exception e) { SgcApp.StartLog("cat place: " + e.Message); done = true; }
                if (!done && ++polls < 15) return;
                t.Dispose(); Settings.Current.CatMeterPlaced = true; Settings.Save();
            };
            t.Start();
        }
    }

    // 마우스를 올린 동안만 떠 있는 창. GPU는 이때만 읽는다
    class CatFlyout : Form
    {
        const int Wd = 290, RowH = 46, Pad = 14;
        readonly OsdTheme theme = OsdTheme.Current(); float s = 1; Font font; Point last, at; double cpu; Meter.Gpu gpu; volatile bool closing;
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 100 };

        public CatFlyout(double cpu)
        {
            this.cpu = cpu; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; BackColor = theme.Background;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            // 아이콘 위에 있는 동안은 움직일 때마다 Touch가 온다. 마지막 위치에서 멀어졌으면 벗어난 것
            watch.Tick += delegate { var c = Cursor.Position; if (Math.Abs(c.X - last.X) > 12 * s || Math.Abs(c.Y - last.Y) > 12 * s) Close(); };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x080000A0; c.ClassStyle |= 0x20000; return c; } } // NOACTIVATE|TOOLWINDOW|TRANSPARENT(클릭 통과)
        public void Touch(Point p) { last = p; }
        public void Push(double c) { cpu = c; Invalidate(); }

        public void Open(Point p)
        {
            last = at = p; var h = Handle; using (var g = CreateGraphics()) s = g.DpiX / 96f; font = new Font(OsdTheme.TextFontName, 13f * s, GraphicsUnit.Pixel);
            int round = 2; Native.DwmSetWindowAttribute(h, 33, ref round, 4); int border = ColorTranslator.ToWin32(theme.Border); Native.DwmSetWindowAttribute(h, 34, ref border, 4);
            Place(); Show(); watch.Start();
            new Thread(() => { while (!closing) { var g = Meter.ReadGpu(); try { BeginInvoke((Action)(() => { bool grow = g.Ok != gpu.Ok; gpu = g; if (grow) Place(); Invalidate(); })); } catch { return; } for (int i = 0; i < 10 && !closing; i++) Thread.Sleep(100); } }) { IsBackground = true, Name = "CatMeter gpu" }.Start();
        }
        void Place()
        {
            var a = Screen.FromPoint(at).WorkingArea; int w = (int)(Wd * s), h = (int)(((gpu.Ok ? 4 : 2) * RowH + Pad) * s), gap = (int)(10 * s);
            Bounds = new Rectangle(Math.Max(a.Left + gap, Math.Min(at.X - w / 2, a.Right - w - gap)), Math.Max(a.Top + gap, Math.Min(a.Bottom - gap, at.Y - (int)(28 * s)) - h), w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(theme.Background); g.SmoothingMode = SmoothingMode.AntiAlias; double u, t; Meter.Ram(out u, out t); int i = 0;
            Row(g, i++, "CPU", Math.Round(cpu) + "%", cpu / 100);
            Row(g, i++, "RAM", u.ToString("0.0") + " / " + Math.Round(t) + "GB  ·  " + Math.Round(100 * u / t) + "%", u / t);
            if (!gpu.Ok) return;
            Row(g, i++, "GPU", (gpu.Temp > 0 ? gpu.Temp + "°C  ·  " : "") + gpu.Load + "%", gpu.Load / 100.0);
            Row(g, i++, "그래픽 메모리", gpu.Used.ToString("0.0") + " / " + Math.Round(gpu.Total) + "GB  ·  " + Math.Round(100 * gpu.Used / gpu.Total) + "%", gpu.Used / gpu.Total);
        }
        void Row(Graphics g, int i, string name, string val, double v)
        {
            int x = (int)(Pad * s), y = (int)((Pad * 0.7f + i * RowH) * s), w = ClientSize.Width - 2 * x; var r = new Rectangle(x, y, w, (int)(20 * s));
            TextRenderer.DrawText(g, name, font, r, theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); TextRenderer.DrawText(g, val, font, r, theme.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            var bar = new RectangleF(x, y + 26 * s, w, 5 * s); using (var b = new SolidBrush(Color.FromArgb(90, theme.Track))) Ui.FillPill(g, b, bar);
            bar.Width = Math.Max(bar.Height, (float)(w * Math.Max(0, Math.Min(1, v)))); using (var b = new SolidBrush(v >= 0.9 ? Color.FromArgb(0xE0, 0x4F, 0x3F) : theme.Fill)) Ui.FillPill(g, b, bar);
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { closing = true; watch.Dispose(); base.OnFormClosed(e); if (font != null) font.Dispose(); }
    }
}
