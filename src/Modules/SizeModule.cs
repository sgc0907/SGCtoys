// SizeDeck: 탐색기 창 아래쪽에 폴더 크기를 보여 준다 (Windhawk explorer-details-better-file-sizes 대신).
// 탐색기 안에 들어가지 않는다. 지금 폴더와 고른 항목은 셸 COM으로 묻고, 크기는 FindDeck의 색인 도우미에게 묻는다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    class SizeModule
    {
        public bool Enabled { get; private set; } Thread thread; volatile SizeWatch watch;
        public void SetEnabled(bool on)
        {
            if (on == Enabled) return; Enabled = on; if (!on) { var w = watch; watch = null; if (w != null) try { w.BeginInvoke((Action)(() => { w.End(); Application.ExitThread(); })); } catch (InvalidOperationException) { } return; }
            var ready = new ManualResetEvent(false); thread = new Thread(() => { try { var w = new SizeWatch(); var h = w.Handle; watch = w; ready.Set(); w.Begin(); Application.Run(); w.Dispose(); } catch (Exception e) { SgcApp.StartLog("size: " + e); ready.Set(); } }) { IsBackground = true, Name = "SizeDeck" }; thread.SetApartmentState(ApartmentState.STA); thread.Start(); ready.WaitOne(3000);
        }
        public void Restyle() { var w = watch; if (w != null) try { w.BeginInvoke((Action)w.Restyle); } catch (InvalidOperationException) { } }
    }

    class SizeItem { public string Name; public long Size; public bool Dir; }
    enum SizeState { Ok, Old, None, Away } // Old: 도우미가 예전 것, None: 도우미가 없음, Away: 색인하지 않는 디스크
    class SizeAnswer { public SizeState State; public long Total = -1; public List<SizeItem> Items; public int Rest; public long RestSize; }

    // 색인 도우미에게 폴더 크기를 묻는다. 한 스레드에서만 쓴다
    class SizeClient
    {
        NamedPipeClientStream pipe; BinaryReader r; bool old; DateTime oldAt;
        public SizeAnswer Ask(string path, int max)
        {
            if (old && DateTime.UtcNow > oldAt.AddSeconds(5)) old = false; // 그사이 도우미를 새로 깔았을 수 있다
            for (int i = 0; i < 2 && !old; i++)
            {
                bool sent = false; try
                {
                    Connect(); var x = Send(w => { w.Write((byte)4); w.Write(path); w.Write(max); }, ref sent); if (!x.ReadBoolean()) return new SizeAnswer { State = SizeState.Away }; var a = new SizeAnswer { Total = x.ReadInt64(), Items = new List<SizeItem>() }; int n = x.ReadInt32(); for (int k = 0; k < n; k++) a.Items.Add(new SizeItem { Name = x.ReadString(), Size = x.ReadInt64(), Dir = x.ReadBoolean() }); a.Rest = x.ReadInt32(); a.RestSize = x.ReadInt64(); return a;
                }
                catch (Exception) { Drop(); if (sent && i == 1) { old = true; oldAt = DateTime.UtcNow; } else if (!sent && i == 1) return new SizeAnswer { State = SizeState.None }; } // 모르는 물음이면 예전 도우미는 끊는다
            }
            return Before(path);
        }
        // 예전 도우미: 이름으로 찾아 그 폴더 하나의 크기만 안다
        SizeAnswer Before(string path)
        {
            var a = new SizeAnswer { State = SizeState.Old }; if (path.Length <= 3) return a; string dir = Path.GetDirectoryName(path).TrimEnd('\\'), name = Path.GetFileName(path); bool sent = false;
            try { Connect(); Send(w => { w.Write((byte)1); w.Write("folder:\"" + path + "\""); w.Write((byte)2); w.Write(true); }, ref sent); var x = Send(w => { w.Write((byte)2); w.Write(0); w.Write(300); }, ref sent); int n = x.ReadInt32(); for (int i = 0; i < n; i++) { string nm = x.ReadString(), f = x.ReadString(); long s = x.ReadInt64(); x.ReadInt64(); x.ReadBoolean(); if (nm.Equals(name, StringComparison.OrdinalIgnoreCase) && f.Equals(dir, StringComparison.OrdinalIgnoreCase)) { a.Total = s; break; } } }
            catch (Exception) { Drop(); a.State = SizeState.None; } return a;
        }
        BinaryReader Send(Action<BinaryWriter> f, ref bool sent) { var m = new MemoryStream(); f(new BinaryWriter(m, Encoding.UTF8)); pipe.Write(m.ToArray(), 0, (int)m.Length); sent = true; int n = r.ReadInt32(); if (n < 0 || n > 1 << 26) throw new IOException(); return new BinaryReader(new MemoryStream(r.ReadBytes(n)), Encoding.UTF8); }
        void Connect() { if (pipe != null && pipe.IsConnected) return; Drop(); var p = new NamedPipeClientStream(".", "SGCtoys.Find", PipeDirection.InOut); try { p.Connect(150); } catch (Exception) { p.Dispose(); FindClient.Wake(); throw; } pipe = p; r = new BinaryReader(p, Encoding.UTF8); }
        public void Drop() { if (pipe != null) pipe.Dispose(); pipe = null; }

        // 색인에 없는 디스크: 하나씩 직접 센다. 눌렀을 때만 한다
        public static SizeAnswer Count(string path, Func<bool> stop)
        {
            var a = new SizeAnswer { Total = 0, Items = new List<SizeItem>() }; foreach (var e in new DirectoryInfo(path).EnumerateFileSystemInfos()) { if (stop()) return null; var f = e as FileInfo; bool link = (e.Attributes & FileAttributes.ReparsePoint) != 0; long s = f != null ? f.Length : link ? 0 : Deep(e.FullName, stop); a.Items.Add(new SizeItem { Name = e.Name, Size = s, Dir = f == null }); a.Total += s; }
            a.Items.Sort((x, y) => y.Size.CompareTo(x.Size)); if (a.Items.Count > 500) { for (int i = 500; i < a.Items.Count; i++) { a.Rest++; a.RestSize += a.Items[i].Size; } a.Items.RemoveRange(500, a.Items.Count - 500); } return stop() ? null : a;
        }
        static long Deep(string root, Func<bool> stop) { long n = 0; var todo = new Stack<string>(); todo.Push(root); while (todo.Count > 0 && !stop()) { try { foreach (var e in new DirectoryInfo(todo.Pop()).EnumerateFileSystemInfos()) { var f = e as FileInfo; if (f != null) n += f.Length; else if ((e.Attributes & FileAttributes.ReparsePoint) == 0) todo.Push(e.FullName); } } catch (Exception) { } } return n; }
    }

    // 탐색기 보기가 "고른 것이 바뀌었다"고 알려 주는 것
    [ComImport, Guid("62112AA2-EBE4-11CF-A5FB-0020AFE7292D"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    public interface IShellViewEvents { [DispId(200)] void SelectionChanged(); }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class ShellViewSink : IShellViewEvents
    {
        System.Runtime.InteropServices.ComTypes.IConnectionPoint at; int cookie; Action hit; public static ShellViewSink On(object view, Action hit)
        {
            var c = view as System.Runtime.InteropServices.ComTypes.IConnectionPointContainer; if (c == null) return null; var s = new ShellViewSink { hit = hit }; var id = typeof(IShellViewEvents).GUID; c.FindConnectionPoint(ref id, out s.at); s.at.Advise(s, out s.cookie); return s;
        }
        public void SelectionChanged() { var h = hit; if (h != null) h(); }
        public void Off() { hit = null; try { if (at != null) at.Unadvise(cookie); } catch (Exception) { } at = null; }
    }

    // 앞에 있는 탐색기 창을 따라다니며 유리판 두 장(작은 판, 펼친 목록)을 붙인다
    class SizeWatch : Control
    {
        const int Max = 500; readonly Wev.Proc ev; IntPtr fore, move, inside; uint pid; IntPtr win; Wev.R at; bool dragging, ended; readonly System.Windows.Forms.Timer soon = new System.Windows.Forms.Timer { Interval = 80 }, slow = new System.Windows.Forms.Timer { Interval = 2000 }, still = new System.Windows.Forms.Timer { Interval = 260 }, input = new System.Windows.Forms.Timer { Interval = 60 };
        readonly Glass glass = new Glass(); SizePill pill; SizeList list; string folder = "", key = ""; readonly AutoResetEvent wake = new AutoResetEvent(false); readonly object gate = new object(); Ask want; int turn; volatile int counting;
        ShellViewSink sink; string sinkAt = ""; class Ask { public int Turn; public string Folder, Show; public List<string> Dirs; public long Files; public int Picked; public string Name; public bool Open, Count; }
        static readonly string testOut = Environment.GetEnvironmentVariable("SGCTOYS_SIZE_TEST");

        public SizeWatch() { ev = Event; soon.Tick += delegate { soon.Stop(); Look(); }; slow.Tick += delegate { Look(); }; input.Tick += delegate { Input1(); }; still.Tick += delegate { still.Stop(); Snap(); }; }
        // 탐색기는 고른 것이 바뀐 걸 0.5초쯤 늦게 알려 준다. 클릭과 옮기는 키가 눌렸으면 바로 물어본다
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k); static readonly int[] picks = { 1, 2, 0x08, 0x0D, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x41 };
        void Input1() { bool hit = false; foreach (int k in picks) if (GetAsyncKeyState(k) != 0) hit = true; if (hit && !soon.Enabled) soon.Start(); }
        public void Begin()
        {
            pill = new SizePill(); list = new SizeList(); var a = pill.Handle; var b = list.Handle; pill.Pressed += Toggle; list.Picked += Go; list.Update2 += Upgrade; new Thread(Loop) { IsBackground = true, Name = "SizeDeck ask" }.Start();
            fore = Wev.SetWinEventHook(3, 3, IntPtr.Zero, ev, 0, 0, 0); move = Wev.SetWinEventHook(0x000A, 0x000B, IntPtr.Zero, ev, 0, 0, 0); Front(Native.GetForegroundWindow());
        }
        public void End() { if (ended) return; ended = true; turn++; wake.Set(); if (sink != null) sink.Off(); soon.Stop(); slow.Stop(); input.Stop(); still.Stop(); foreach (var h in new[] { fore, move, inside }) if (h != IntPtr.Zero) Wev.UnhookWinEvent(h); pill.Dispose(); list.Dispose(); }
        public void Restyle() { if (!ended && win != IntPtr.Zero) Snap(); }

        void Event(IntPtr hook, uint e, IntPtr w, int obj, int child, uint thread, uint time)
        {
            if (ended) return; if (e == 3) { Front(w); return; } if (win == IntPtr.Zero) return;
            if (e == 0x000A) { if (w == win) dragging = true; return; } if (e == 0x000B) { if (w == win) { dragging = false; Follow(); still.Stop(); still.Start(); } return; }
            if (e == 0x800B) { if (w == win && obj == 0) Follow(); } else if ((e >= 0x8005 && e <= 0x8009) || (e == 0x800C && obj == 0 && w == win)) { if (!soon.Enabled) soon.Start(); }
        }
        void Front(IntPtr w)
        {
            if (w == win && w != IntPtr.Zero) return; if (w == pill.Handle || w == list.Handle) return; bool ours = w != IntPtr.Zero && Win.ClassName(w) == "CabinetWClass"; if (inside != IntPtr.Zero) { Wev.UnhookWinEvent(inside); inside = IntPtr.Zero; } win = ours ? w : IntPtr.Zero; key = ""; turn++;
            if (sink != null) { sink.Off(); sink = null; } pill.Off(); list.Close1(true); slow.Enabled = input.Enabled = ours; if (!ours) { soon.Stop(); still.Stop(); glass.Clear(); return; }
            Wev.GetWindowThreadProcessId(w, out pid); inside = Wev.SetWinEventHook(0x8005, 0x800C, IntPtr.Zero, ev, pid, 0, 0); at = Wev.Frame(w); soon.Stop(); soon.Start();
        }
        // 창이 움직이면 같이 움직인다. 뒤 화면도 같이 움직였으므로 유리는 다시 찍지 않는다
        void Follow()
        {
            var r = Wev.Frame(win); if (r.L == at.L && r.T == at.T && r.Rt == at.Rt && r.B == at.B) return; bool size = r.W != at.W || r.H != at.H; at = r; if (!pill.Visible) return; if (size || Wev.IsIconic(win)) { pill.Off(); list.Close1(true); if (!dragging) { soon.Stop(); soon.Start(); } return; } Place(); if (!dragging) { still.Stop(); still.Start(); }
        }

        // 지금 폴더와 고른 것을 읽는다
        void Look()
        {
            if (ended || win == IntPtr.Zero || dragging) return; if (Wev.IsIconic(win) || !Wev.IsWindowVisible(win)) { pill.Off(); list.Close1(true); return; } var q = new Ask { Dirs = new List<string>() };
            try
            {
                dynamic b = ExplorerTab.Of(win); if (b == null) { None(); return; } dynamic doc = b.Document; string p = doc.Folder.Self.Path; if (!Local(p)) { None(); return; } q.Folder = p; Hear(b, doc, p); dynamic sel = doc.SelectedItems(); int n = sel.Count; q.Picked = n;
                if (n > 0 && n <= 100) for (int i = 0; i < n; i++) { dynamic it = sel.Item(i); string f = it.Path; if (Local(f) && Directory.Exists(f)) { q.Dirs.Add(f); q.Name = Path.GetFileName(f); } else { q.Files += Convert.ToInt64(it.Size); if (n == 1) q.Name = Path.GetFileName(f); } } else q.Picked = 0; // 아주 많이 골랐으면 폴더 전체를 보여 준다
            }
            catch (Exception) { return; } // 탐색기가 바쁘거나 막 닫혔다. 다음에 다시 묻는다
            q.Show = q.Dirs.Count == 1 && q.Picked == 1 ? q.Dirs[0] : q.Folder; q.Open = list.Wanted; string k = q.Folder + "|" + string.Join("|", q.Dirs.ToArray()) + "|" + q.Files + "|" + q.Picked + "|" + q.Open; if (k != key) { turn++; if (q.Folder != folder) { still.Stop(); still.Start(); } key = k; } folder = q.Folder; Send(q);
        }
        // 폴더나 탭이 바뀌면 보기도 새로 생기므로 다시 듣는다
        void Hear(object b, object doc, string p)
        {
            string k = ExplorerTab.TabOf(b) + "|" + p; if (k == sinkAt && sink != null) return; if (sink != null) sink.Off(); sink = null; sinkAt = k; try { sink = ShellViewSink.On(doc, () => { try { BeginInvoke((Action)(() => { if (!ended && !soon.Enabled) soon.Start(); })); } catch (InvalidOperationException) { } }); /* 알림은 다른 스레드로 온다 */ } catch (Exception e) { SgcApp.StartLog("size events: " + e.Message); }
        }
        void None() { key = ""; turn++; pill.Off(); list.Close1(true); }
        static bool Local(string p) { return p != null && p.Length >= 3 && p[1] == ':' && p[2] == '\\'; }
        void Send(Ask q) { q.Turn = turn; lock (gate) want = q; wake.Set(); }

        void Loop()
        {
            var c = new SizeClient(); while (!ended)
            {
                wake.WaitOne(); Ask q; lock (gate) { q = want; want = null; } if (q == null) continue;
                try
                {
                    SizeAnswer body = null; long sum = q.Files; var st = SizeState.Ok; if (q.Count) { counting = q.Turn; body = SizeClient.Count(q.Show, () => turn != q.Turn || ended); counting = -1; if (body == null) continue; sum = body.Total; }
                    else { if (q.Picked == 0 || q.Open) { body = c.Ask(q.Show, q.Open ? Max : 0); if (q.Picked == 0) { sum = body.Total; st = body.State; } } if (q.Picked > 0) foreach (var d in q.Dirs) { var a = c.Ask(d, 0); if (a.Total < 0) { st = a.State; sum = -1; break; } sum += a.Total; if (a.State == SizeState.Old) st = a.State; } }
                    if (st == SizeState.Old && sum < 0 && q.Picked == 0 && q.Folder.Length <= 3) { var v = new DriveInfo(q.Folder); sum = v.TotalSize - v.TotalFreeSpace; }
                    BeginInvoke((Action)(() => Got(q, sum, st, body)));
                }
                catch (InvalidOperationException) { } catch (Exception e) { SgcApp.StartLog("size ask: " + e.Message); }
            }
            c.Drop();
        }
        void Got(Ask q, long sum, SizeState st, SizeAnswer body)
        {
            if (ended || q.Turn != turn || win == IntPtr.Zero || Native.GetForegroundWindow() != win) return; string label = q.Picked == 0 ? "이 폴더" : q.Picked == 1 ? q.Name : q.Picked + "개"; bool away = sum < 0 && st == SizeState.Away;
            if (counting == q.Turn) return; string size = sum >= 0 ? FindClient.Size(sum) : away || st == SizeState.None ? "크기 세기" : "목록"; pill.Set(label, size); needCount = sum < 0 && (away || st == SizeState.None); if (!glass.Has) Snap(); Place(); if (!pill.Visible) pill.On(); if (q.Open || q.Count) { list.Fill(q.Show, body ?? new SizeAnswer { State = st }); Place(); if (!list.Visible) { Snap(); list.Open1(); } } Report(label, size, st, body);
        }
        bool needCount;
        void Toggle()
        {
            if (list.Wanted) { list.Close1(false); key = ""; pill.Lit = false; pill.Redraw(); return; } pill.Lit = true; pill.Redraw(); list.Wanted = true; if (!needCount) { key = ""; Look(); return; }
            turn++; key = ""; slow.Stop(); pill.Set("이 폴더", "세는 중"); Send(new Ask { Folder = folder, Show = folder, Dirs = new List<string>(), Open = true, Count = true });
        }
        // 목록에서 폴더를 누르면 탐색기가 그 폴더로 가고, 파일을 누르면 탐색기에서 골라 준다
        void Go(string dir, SizeItem i)
        {
            try { dynamic b = ExplorerTab.Of(win); if (b == null) return; string p = Path.Combine(dir, i.Name); if (i.Dir) { b.Navigate2(p); return; } dynamic doc = b.Document; string now = doc.Folder.Self.Path; if (!now.Equals(dir, StringComparison.OrdinalIgnoreCase)) { b.Navigate2(dir); return; } doc.SelectItem(doc.Folder.ParseName(i.Name), 1 | 4 | 8 | 16); } catch (Exception e) { SgcApp.StartLog("size go: " + e.Message); }
        }
        void Upgrade() { ThreadPool.QueueUserWorkItem(delegate { string e = FindClient.Install(); try { BeginInvoke((Action)(() => { if (e != null) list.Say(e); else { key = ""; soon.Stop(); soon.Start(); } })); } catch (InvalidOperationException) { } }); }

        int S(float v) { return pill.S1(v); }
        void Place()
        {
            int bottom = at.B - S(3), right = at.Rt - S(84); bool fits = at.W > S(420) && at.H > S(220); if (!fits) { pill.Off(); list.Close1(true); return; } pill.Put(right, bottom); if (list.Wanted) list.Put(at.Rt - S(14), pill.Plate1.Top - S(8), at.T + S(90)); Aim();
        }
        Rectangle strip; void Aim() { var o = new Point(at.Rt, at.B); if (taken.IsEmpty) return; strip = new Rectangle(o.X - taken.X, o.Y - taken.Y, taken.Width, taken.Height); pill.Behind(strip); list.Behind(strip); }
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a); Rectangle taken;
        void Snap()
        {
            if (ended || win == IntPtr.Zero || dragging) return; int w = Math.Min(at.W, S(460)), h = Math.Min(at.H, S(560)); strip = new Rectangle(at.Rt - w, at.B - h, w, h); taken = new Rectangle(w, h, w, h); var hs = new[] { pill.Handle, list.Handle };
            try { if (pill.Visible || list.Visible) { foreach (var x in hs) SetWindowDisplayAffinity(x, 0x11); Wev.DwmFlush(); } glass.Take(strip, pill.Scale1); } catch (Exception) { return; } finally { foreach (var x in hs) SetWindowDisplayAffinity(x, 0); } pill.Use(glass, strip, Ui.Dark); list.Use(glass, strip, Ui.Dark);
        }
        void Report(string label, string size, SizeState st, SizeAnswer b) { if (testOut == null) return; try { File.WriteAllText(testOut, label + "|" + size + "|" + st + "|" + folder + "|pill " + pill.Plate1 + "|list " + (list.Wanted ? list.Bounds + " " + list.RowsAt() : "-") + "|" + (b == null || b.Items == null ? "-" : b.Items.Count + "+" + b.Rest)); } catch (IOException) { } }
    }

    // 작은 판: 이름과 크기. 누르면 목록이 펼쳐진다
    class SizePill : DockPane
    {
        string label = "", size = ""; bool over; public bool Lit; int w; readonly Font strong, soft, glyph; readonly Spring press = new Spring(); readonly Motion move; public event Action Pressed;
        public SizePill() { Text = "SizeDeck"; Cursor = Cursors.Hand; strong = new Font(Ui.Noto ? "Noto Sans KR Medium" : "Segoe UI Semibold", 12.5f * s, GraphicsUnit.Pixel); soft = new Font(Ui.FontName, 12.5f * s, GraphicsUnit.Pixel); glyph = new Font(Ui.IconFontName, 9 * s, GraphicsUnit.Pixel); move = new Motion(this, dt => { press.Step(dt, press.T > 0 ? .10f : .24f, .01f); Paint1(); return !press.Still; }); }
        public int S1(float v) { return S(v); } public float Scale1 { get { return s; } } int H1 { get { return S(24); } } int Pad { get { return S(12); } }
        public Rectangle Plate1 { get { return new Rectangle(Left + Pad, Top + Pad, w, H1); } }
        public void Set(string l, string z) { if (l.Length > 24) l = l.Substring(0, 23) + "…"; if (l == label && z == size) return; label = l; size = z; using (var g = Graphics.FromHwnd(IntPtr.Zero)) w = (int)(g.MeasureString(l, soft, 1000, StringFormat.GenericTypographic).Width + g.MeasureString(z, strong, 1000, StringFormat.GenericTypographic).Width) + S(12 + 8 + 8 + 10 + 12); Redraw(); }
        public void Put(int right, int bottom) { var r = new Rectangle(right - w - Pad, bottom - H1 - Pad, w + 2 * Pad, H1 + 2 * Pad); if (Bounds == r) return; Fit(r); if (Visible) Paint1(); }
        public void Behind(Rectangle r) { if (Strip != r) { Strip = r; if (Visible) Paint1(); } }
        public void On() { Paint1(); Show(); Paint1(); Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); } public void Off() { over = false; Lit = false; if (Visible) Hide(); }
        protected override void Plates(List<GlassPane> l) { float x = 1.2f * s * press.X; var p = Plate(new RectangleF(Pad + x, Pad + x * .5f, w - 2 * x, H1 - x)); p.Rad = (H1 - x) / 2; p.Band = 7 * s; p.Bend = 9 * s; p.Shade *= .6f; l.Add(p); }
        protected override Rectangle Floor() { return new Rectangle(Pad, Pad, w, H1); }
        protected override void Draw(Graphics g)
        {
            if (over || Lit) using (var p = Ui.RoundRect(new RectangleF(Pad, Pad, w, H1), H1 / 2f)) using (var b = new SolidBrush(Color.FromArgb(Lit ? 22 : 14, Ink))) g.FillPath(b, p); float x = Pad + S(12), cy = Pad + H1 / 2f; using (var q = new SolidBrush(Color.FromArgb(178, Ink))) using (var i = new SolidBrush(Ink)) using (var f = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
            { g.DrawString(label, soft, q, new RectangleF(x, Pad, 1000, H1), f); x += g.MeasureString(label, soft, 1000, StringFormat.GenericTypographic).Width + S(8); g.DrawString(size, strong, i, new RectangleF(x, Pad, 1000, H1), f); x += g.MeasureString(size, strong, 1000, StringFormat.GenericTypographic).Width + S(8); g.DrawString(Lit ? "\uE70D" : "\uE70E", glyph, q, new RectangleF(x, Pad, 100, H1), f); }
        }
        protected override void OnMouseEnter(EventArgs e) { over = true; Redraw(); } protected override void OnMouseLeave(EventArgs e) { over = false; press.T = 0; move.Go(); Redraw(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; press.T = 1; move.Go(); } protected override void OnMouseUp(MouseEventArgs e) { press.T = 0; move.Go(); if (e.Button == MouseButtons.Left && Floor().Contains(e.Location) && Pressed != null) Pressed(); }
    }

    // 펼친 목록: 큰 것부터. 줄 뒤에 깔린 막대가 가장 큰 것과 견준 크기다
    class SizeList : DockPane
    {
        string dir = "", say; SizeAnswer a = new SizeAnswer(); public bool Wanted; readonly Spring open = new Spring(), scroll = new Spring(); readonly Motion move; int over = -1, down = -1, h, right, bottom; float turn1; readonly Font head, name, num, glyph; readonly FindIcons icons; public event Action<string, SizeItem> Picked; public event Action Update2;
        public SizeList() { Text = "SizeDeck list"; head = new Font(Ui.Noto ? "Noto Sans KR Medium" : "Segoe UI Semibold", 14 * s, GraphicsUnit.Pixel); name = new Font(Ui.FontName, 13 * s, GraphicsUnit.Pixel); num = new Font(Ui.Noto ? "Noto Sans KR Medium" : "Segoe UI Semibold", 12.5f * s, GraphicsUnit.Pixel); glyph = new Font(Ui.IconFontName, 18 * s, GraphicsUnit.Pixel); icons = new FindIcons(S(20)); icons.Ready += delegate { try { if (IsHandleCreated) BeginInvoke((Action)Redraw); } catch (InvalidOperationException) { } }; move = new Motion(this, Tick); }
        int W1 { get { return S(384); } } int Pad { get { return S(28); } } int HeadH { get { return S(52); } } int RowH { get { return S(34); } } int FootH { get { return a.Rest > 0 ? S(34) : S(10); } }
        List<SizeItem> Items { get { return a.Items ?? none; } } static readonly List<SizeItem> none = new List<SizeItem>();
        bool Talk { get { return say != null || a.State == SizeState.Old || a.State == SizeState.None || a.State == SizeState.Away || Items.Count == 0; } }
        public void Say(string t) { say = t; Redraw(); }
        public void Fill(string d, SizeAnswer x) { if (d != dir) { scroll.Set(0); over = -1; } say = null; dir = d; a = x; scroll.T = Math.Min(scroll.T, Limit()); if (scroll.X > scroll.T) scroll.Set(scroll.T); Redraw(); }
        float Limit() { return Math.Max(0, Items.Count * RowH - View()); } int View() { return h - HeadH - FootH; }
        public void Put(int r, int b, int top) { right = r; bottom = b; int want = Talk ? HeadH + S(76) : HeadH + FootH + Math.Min(Items.Count, 10) * RowH; h = Math.Max(HeadH + S(60), Math.Min(want, b - top)); if (!Talk) h = HeadH + FootH + Math.Max(1, (h - HeadH - FootH) / RowH) * RowH; Move1(); }
        void Move1() { int y = (int)Math.Round((1 - open.X) * S(10)); var r = new Rectangle(right - W1 - Pad, bottom - h - Pad + y, W1 + 2 * Pad, h + 2 * Pad); if (Bounds != r) { Fit(r); if (Visible) Paint1(); } }
        public void Behind(Rectangle r) { if (Strip != r) { Strip = r; if (Visible) Paint1(); } }
        public void Open1() { open.Set(0); open.T = 1; Whole = 0; Move1(); Paint1(); Show(); Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); move.Go(); }
        public void Close1(bool now) { Wanted = false; over = down = -1; if (!Visible) return; if (now) { open.Set(0); Hide(); return; } open.T = 0; move.Go(); }
        bool Tick(float dt)
        {
            if (!open.Still) { open.Step(dt, open.T > 0 ? .30f : .17f, .004f); Whole = (byte)(255 * Math.Max(0, Math.Min(1, open.X))); if (open.T == 0 && open.Still) { Hide(); return false; } Move1(); } if (!scroll.Still) scroll.Step(dt, .22f, .3f); Paint1(); return !open.Still || !scroll.Still;
        }
        protected override void Plates(List<GlassPane> l) { bool clear = Ui.Clear; var p = Plate(new RectangleF(Pad, Pad, W1, h)); p.Keep = clear ? .24f : 0; p.Rim = clear ? (Dark ? .26f : .55f) : .10f; p.Shade = Dark ? .38f : .22f; p.Tint = Dark ? Color.FromArgb(28, 28, 31) : Color.FromArgb(247, 247, 250); l.Add(p); }
        protected override Rectangle Floor() { return Rectangle.Empty; }
        static string Short(Graphics g, string t, Font f, float w) { if (g.MeasureString(t, f, 4000, StringFormat.GenericTypographic).Width <= w) return t; int a = 0, b = t.Length; while (a < b) { int m = (a + b + 1) / 2; if (g.MeasureString(t.Substring(0, m) + "…", f, 4000, StringFormat.GenericTypographic).Width <= w) a = m; else b = m - 1; } return t.Substring(0, a) + "…"; }
        protected override void Draw(Graphics g)
        {
            using (var ink = new SolidBrush(Ink)) using (var soft = new SolidBrush(Color.FromArgb(178, Ink))) using (var mid = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces }) using (var end = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
            {
                float x = Pad + S(18), r = Pad + W1 - S(18); string total = a.Total >= 0 ? FindClient.Size(a.Total) : ""; float tw = g.MeasureString(total, head, 1000, StringFormat.GenericTypographic).Width; string title = dir.Length <= 3 ? dir : Path.GetFileName(dir); g.DrawString(Short(g, title, head, r - x - tw - S(16)), head, ink, new RectangleF(x, Pad + S(2), 1000, HeadH), mid); g.DrawString(total, head, ink, new RectangleF(x, Pad + S(2), r - x, HeadH), end);
                if (Talk) { string t = say ?? (a.State == SizeState.Old ? "목록을 보려면 색인 도우미를 새 버전으로 바꿔야 해요." : a.State != SizeState.Ok ? "이 디스크는 색인하지 않아요." : "비어 있어요."); g.DrawString(t, name, soft, new RectangleF(x, Pad + HeadH - S(6), 1000, S(24)), mid); if (a.State == SizeState.Old) { var b = Button1(); using (var p = Ui.RoundRect(b, b.Height / 2)) using (var f = new SolidBrush(Accent)) g.FillPath(f, p); if (over == -2) using (var p = Ui.RoundRect(b, b.Height / 2)) using (var f = new SolidBrush(Color.FromArgb(down == -2 ? 60 : 28, Color.Black))) g.FillPath(f, p); using (var w = new SolidBrush(Accent.GetBrightness() > .6f ? Color.Black : Color.White)) using (var c = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString("업데이트", num, w, b, c); } return; }
                long top = Math.Max(1, Items[0].Size); int v = View(); var clip = new RectangleF(Pad, Pad + HeadH, W1, v); g.SetClip(clip); int i0 = Math.Max(0, (int)(scroll.X / RowH)); for (int i = i0; i < Items.Count; i++)
                {
                    float y = Pad + HeadH + i * RowH - scroll.X; if (y > clip.Bottom) break; var it = Items[i]; var row = new RectangleF(Pad + S(8), y + S(1), W1 - S(16), RowH - S(2)); float bw = row.Width * (float)(it.Size / (double)top); if (bw >= 1) { bw = Math.Max(bw, S(16)); using (var p = Ui.RoundRect(new RectangleF(row.X, row.Y, bw, row.Height), S(9))) using (var b = new SolidBrush(Color.FromArgb(Dark ? 30 : 20, Ink))) g.FillPath(b, p); }
                    if (i == over) using (var p = Ui.RoundRect(row, S(9))) using (var b = new SolidBrush(Color.FromArgb(down == i ? 44 : 22, Ink))) g.FillPath(b, p);
                    var ic = icons.Get(new FindItem { Kind = it.Dir ? FindKind.Folder : FindKind.File, Target = Path.Combine(dir, it.Name) }); if (ic != null) lock (ic) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(ic, new RectangleF(x, y + (RowH - S(20)) / 2f, S(20), S(20))); }
                    string z = FindClient.Size(it.Size); float zw = g.MeasureString(z, num, 1000, StringFormat.GenericTypographic).Width; g.DrawString(Short(g, it.Name, name, r - x - S(32) - zw - S(12)), name, ink, new RectangleF(x + S(30), y, 2000, RowH), mid); g.DrawString(z, num, soft, new RectangleF(x, y, r - x, RowH), end);
                }
                g.ResetClip(); if (Limit() > 0) { float th = Math.Max(S(24), v * v / (float)(Items.Count * RowH)), ty = clip.Y + (v - th) * Math.Min(1, scroll.X / Limit()); using (var b = new SolidBrush(Color.FromArgb(70, Ink))) Ui.FillPill(g, b, new RectangleF(Pad + W1 - S(6), ty, S(3), th)); }
                if (a.Rest > 0) { var y = Pad + h - FootH; g.DrawString("그 외 " + a.Rest.ToString("N0") + "개", name, soft, new RectangleF(x, y, 1000, FootH - S(2)), mid); g.DrawString(FindClient.Size(a.RestSize), num, soft, new RectangleF(x, y, r - x, FootH - S(2)), end); }
            }
        }
        RectangleF Button1() { return new RectangleF(Pad + S(18), Pad + HeadH + S(26), S(88), S(32)); }
        int Hit(Point p) { if (Talk) return a.State == SizeState.Old && say == null && Button1().Contains(p) ? -2 : -1; if (p.X < Pad || p.X >= Pad + W1 || p.Y < Pad + HeadH || p.Y >= Pad + HeadH + View()) return -1; int i = (int)((p.Y - Pad - HeadH + scroll.X) / RowH); return i < Items.Count ? i : -1; }
        void Hot(int i) { if (i == over) return; over = i; Cursor = i == -1 ? Cursors.Default : Cursors.Hand; Redraw(); }
        protected override void OnMouseMove(MouseEventArgs e) { Hot(Hit(e.Location)); } protected override void OnMouseLeave(EventArgs e) { down = -1; Hot(-1); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = Hit(e.Location); Redraw(); } }
        protected override void OnMouseUp(MouseEventArgs e) { int i = Hit(e.Location), d = down; down = -1; Redraw(); if (d != i || i == -1 || e.Button != MouseButtons.Left) return; if (i == -2) { Say("관리자 승인 창에서 허용해 주세요."); if (Update2 != null) Update2(); return; } if (Picked != null) Picked(dir, Items[i]); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (Talk) return; turn1 = e.Delta / 120f * RowH * 3; scroll.T = Math.Max(0, Math.Min(Limit(), scroll.T - turn1)); move.Go(); }
        internal string RowsAt() { return Talk ? "button " + Rectangle.Round(new RectangleF(Left + Button1().X, Top + Button1().Y, Button1().Width, Button1().Height)) : "rows " + (Left + Pad) + "," + (Top + Pad + HeadH) + " x" + RowH; }
    }
}
