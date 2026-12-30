// DockBar의 트레이: 앱들이 Windows 작업 표시줄에 보내는 트레이 아이콘 소식을 같이 받는다.
// 이름이 Shell_TrayWnd인 창을 맨 위에 두면 앱의 소식이 여기로 먼저 온다. 읽고 나서 진짜 작업 표시줄에 그대로 넘기므로, 독을 끄면 원래 트레이가 그대로 이어진다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace SGCtoys
{
    class TrayIcon { public IntPtr Hwnd; public uint Id, Callback, Version, Pid; public Guid Guid; public Bitmap Image; public string Tip = "", Exe = ""; public bool Hidden, Shown, Plain; public Rectangle At; float? hue;
        public string File1 { get { return Path.GetFileName(Exe).ToLowerInvariant(); } } public string Key { get { return File1 + "|" + (Guid != Guid.Empty ? Guid.ToString() : Id.ToString()); } }
        // 무지개 자리: 빨강 0 → 보라 → 분홍 344, 흑백은 1000부터 밝은 순. 처음 본 그림으로 정해 두어 아이콘이 깜빡이거나 바뀌어도 자리가 안 흔들린다
        public float Hue
        {
            get
            {
                if (hue != null) return hue.Value; if (Image == null) return 2000; var bin = new float[36]; float all = 0, tint = 0, lum = 0; for (int y = 0; y < Image.Height; y++) for (int x = 0; x < Image.Width; x++) { var c = Image.GetPixel(x, y); float a = c.A / 255f; int hi = Math.Max(c.R, Math.Max(c.G, c.B)), lo = Math.Min(c.R, Math.Min(c.G, c.B)); float v = (hi - lo) / 255f; all += a; lum += a * (hi + lo) / 510f; if (v < .12f) continue; tint += a * v; bin[(int)(c.GetHue() / 10) % 36] += a * v; }
                if (all <= 0) return 2000; if (Plain || tint / all < .10f) { hue = 1000 + (1 - lum / all) * 100; return hue.Value; } int top = 0; float most = -1; for (int i = 0; i < 36; i++) { float t = bin[(i + 35) % 36] + bin[i] * 1.5f + bin[(i + 1) % 36]; if (t > most) { most = t; top = i; } }
                float l = bin[(top + 35) % 36], r = bin[(top + 1) % 36], at = top * 10 + 5 + 10 * (r - l) / Math.Max(.001f, l + bin[top] + r); if (at >= 345) at -= 360; hue = at; return at;
            }
        }
    }

    class DockTray : IDisposable
    {
        delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l); [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WC { public uint style; public WndProc proc; public int a, b; public IntPtr inst, icon, cur, bg; public string menu, name; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WC c); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool UnregisterClassW(string c, IntPtr i); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex, string c, string t, uint st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l); [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr p, IntPtr a, string c, string t); [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
        [DllImport("user32.dll")] static extern bool SendNotifyMessageW(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint m, uint a, IntPtr p); [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h); [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint p); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, int f, StringBuilder s, ref int n);
        const string Cls = "Shell_TrayWnd"; readonly WndProc proc; IntPtr me; public IntPtr Real { get; private set; }
        public readonly List<TrayIcon> Icons = new List<TrayIcon>(); public event Action Changed; static Dictionary<string, bool> choice;

        public static IntPtr FindReal(IntPtr mine) { IntPtr h = IntPtr.Zero; while ((h = FindWindowExW(IntPtr.Zero, h, Cls, null)) != IntPtr.Zero) if (h != mine && Win.ProcessName(h).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return h; return IntPtr.Zero; }
        public DockTray() { proc = Proc; }
        public void Start()
        {
            Real = FindReal(IntPtr.Zero); Recall(); var c = new WC { proc = proc, name = Cls }; RegisterClassW(ref c); me = CreateWindowExW(0x08000088, Cls, "", 0x82000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); if (me == IntPtr.Zero) return; ChangeWindowMessageFilterEx(me, 0x4A, 1, IntPtr.Zero); Band(); Front(); WatchPicks();
        }
        public void Call() // 자리를 다 잡은 뒤에 부른다. 가짜 창이 맨 앞에 있어야 아이콘이 이쪽으로 온다
        {
            Front(); SendNotifyMessageW((IntPtr)0xFFFF, RegisterWindowMessageW("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero); // 앱들에게 아이콘을 다시 알려 달라고 한다
        }
        public bool First { get { return me == IntPtr.Zero || FindWindowExW(IntPtr.Zero, IntPtr.Zero, Cls, null) == me; } } // 앱들이 찾는 창이 이쪽인지
        public void Front() { if (me != IntPtr.Zero) Wev.SetWindowPos(me, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
        // 자리 예약은 진짜 작업 표시줄이 직접 받아야 한다. 가짜 창을 거치면 함께 보낸 메모리를 탐색기가 열지 못한다
        public void Straight(Action a) { Wev.SetWindowPos(me, new IntPtr(-2), 0, 0, 0, 0, 0x13); Wev.SetWindowPos(me, new IntPtr(1), 0, 0, 0, 0, 0x13); try { a(); } finally { Front(); } }
        public void Refind() { Real = FindReal(me); Band(); } // 탐색기가 다시 켜졌을 때
        // 앱이 작업 표시줄 단추를 다루려면(ITaskbarList) 맨 앞의 Shell_TrayWnd에 달린 단추 창 번호를 읽는다. 없으면 실패하고, Muse처럼 그대로 꺼지는 앱도 있다. 진짜 것을 같이 달아 둔다.
        // 탐색기가 막 켜졌을 때는 아직 없을 수 있어 Sweep에서도 맞춘다
        const string BandName = "TaskbandHWND"; IntPtr band;
        void Band() { if (me == IntPtr.Zero) return; var b = Real == IntPtr.Zero ? IntPtr.Zero : GetPropW(Real, BandName); if (b == band) return; if (b == IntPtr.Zero) RemovePropW(me, BandName); else if (!SetPropW(me, BandName, b)) return; band = b; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetPropW(IntPtr h, string n); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetPropW(IntPtr h, string n, IntPtr v); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemovePropW(IntPtr h, string n);
        public void Dispose() { if (quit != null) { quit.Set(); quit = null; } if (me != IntPtr.Zero) { RemovePropW(me, BandName); band = IntPtr.Zero; DestroyWindow(me); me = IntPtr.Zero; UnregisterClassW(Cls, IntPtr.Zero); } foreach (var i in Icons) if (i.Image != null) i.Image.Dispose(); Icons.Clear(); }

        IntPtr Pass(uint m, IntPtr w, IntPtr l) { IntPtr r = IntPtr.Zero; if (Real != IntPtr.Zero) SendMessageTimeoutW(Real, m, w, l, 2, 1500, out r); return r; }
        IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            try
            {
                if (m == 0x4A && l != IntPtr.Zero)
                {
                    long kind = (long)Marshal.ReadIntPtr(l); int n = Marshal.ReadInt32(l, 8); IntPtr p = Marshal.ReadIntPtr(l, 16);
                    if (kind == 3 && n >= 40) { var at = Where(p); if (at != IntPtr.Zero) return at; }
                    var r = Pass(m, w, l); if (kind == 1 && n >= 300 && Take(p, n, r != IntPtr.Zero)) return (IntPtr)1; return r;
                }
                if (m >= 0x400 && m < 0x8000) return Pass(m, w, l);
            }
            catch (Exception e) { SgcApp.StartLog("dock tray: " + e.Message); }
            return DefWindowProcW(h, m, w, l);
        }
        static IntPtr Hw(IntPtr p, int o) { return new IntPtr(Marshal.ReadInt32(p, o)); }
        TrayIcon Find(IntPtr hwnd, uint id, Guid g) { return Icons.Find(i => g != Guid.Empty ? i.Guid == g : i.Guid == Guid.Empty && i.Hwnd == hwnd && i.Id == id); }
        IntPtr Where(IntPtr p) // 앱이 자기 아이콘 자리를 물을 때 (창을 그 위에 띄우려고)
        {
            int msg = Marshal.ReadInt32(p, 4); var g = (Guid)Marshal.PtrToStructure(p + 24, typeof(Guid)); var i = Find(Hw(p, 16), (uint)Marshal.ReadInt32(p, 20), g); if (i == null || i.At.IsEmpty) return IntPtr.Zero; int x = msg == 1 ? i.At.Left : i.At.Right, y = msg == 1 ? i.At.Top : i.At.Bottom; return new IntPtr((y & 0xFFFF) << 16 | x & 0xFFFF);
        }
        bool Take(IntPtr p, int n, bool real)
        {
            if (Marshal.ReadInt32(p) != 0x34753423) return false; int msg = Marshal.ReadInt32(p, 4), size = Marshal.ReadInt32(p, 8); IntPtr hw = Hw(p, 12); uint id = (uint)Marshal.ReadInt32(p, 16); int f = Marshal.ReadInt32(p, 20); var g = (f & 0x20) != 0 && size >= 952 && n >= 960 ? (Guid)Marshal.PtrToStructure(p + 944, typeof(Guid)) : Guid.Empty; var i = Find(hw, id, g);
            if (msg == 2) { if (i == null) return false; Icons.Remove(i); if (i.Image != null) i.Image.Dispose(); Tell(); return true; }
            if (msg == 4) { if (i == null) return false; i.Version = (uint)Marshal.ReadInt32(p, 808); return true; } if (msg == 3) return i != null; if (msg != 0 && msg != 1) return false;
            if (i == null) { if ((msg == 1 && !(real && (f & 3) == 3)) || !IsWindow(hw)) return false; /*고치라는 소식이라도 진짜 작업 표시줄이 아는 아이콘이면 받는다*/ i = new TrayIcon { Hwnd = hw, Id = id, Guid = g }; Wev.GetWindowThreadProcessId(hw, out i.Pid); i.Exe = Exe(i.Pid); i.Shown = Promoted(i.Exe, id, g); Icons.Add(i); }
            i.Hwnd = hw; if ((f & 1) != 0) i.Callback = (uint)Marshal.ReadInt32(p, 24); if ((f & 4) != 0) i.Tip = Marshal.PtrToStringUni(p + 32, 128).Split('\0')[0]; if ((f & 8) != 0 && (Marshal.ReadInt32(p, 292) & 1) != 0) i.Hidden = (Marshal.ReadInt32(p, 288) & 1) != 0;
            if ((f & 2) != 0) { var b = Picture(Hw(p, 28)); var was = i.Image; i.Image = b; i.Plain = b != null && Grey(b); if (was != null) was.Dispose(); } Tell(); return true;
        }
        void Tell() { var c = Changed; if (c != null) c(); }
        static Bitmap Picture(IntPtr h) { if (h == IntPtr.Zero) return null; try { using (var i = Icon.FromHandle(h)) return i.ToBitmap(); } catch (Exception) { return null; } }
        // 한 가지 무채색으로만 그린 아이콘은 판 색에 맞춰 다시 칠한다 (흰 아이콘이 밝은 판에서 사라지지 않게)
        static bool Grey(Bitmap b)
        {
            int n = 0, lo = 255, hi = 0; for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) { var c = b.GetPixel(x, y); if (c.A < 200) continue; int a = Math.Max(c.R, Math.Max(c.G, c.B)), i = Math.Min(c.R, Math.Min(c.G, c.B)); if (a - i > 24) return false; lo = Math.Min(lo, i); hi = Math.Max(hi, a); n++; } return n > 0 && hi - lo < 70;
        }
        public static void Paint(Graphics g, TrayIcon t, Rectangle q, Color ink)
        {
            if (t.Image == null) return; if (!t.Plain) { g.DrawImage(t.Image, q); return; } using (var at = new System.Drawing.Imaging.ImageAttributes()) { var m = new System.Drawing.Imaging.ColorMatrix { Matrix00 = 0, Matrix11 = 0, Matrix22 = 0, Matrix40 = ink.R / 255f, Matrix41 = ink.G / 255f, Matrix42 = ink.B / 255f }; at.SetColorMatrix(m); g.DrawImage(t.Image, q, 0, 0, t.Image.Width, t.Image.Height, GraphicsUnit.Pixel, at); }
        }
        static string Exe(uint pid) { var h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return ""; try { var s = new StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageNameW(h, 0, s, ref n) ? s.ToString() : ""; } finally { CloseHandle(h); } }

        // 켜질 때 딱 한 번만 아이콘을 알리는 앱이 있다(Quick Share). SGCtoys가 다시 켜져도 잃지 않게 적어 두고 이어받는다.
        // 진짜 작업 표시줄에도 아직 있는 것만 되살린다. 그래서 가짜 창을 만들기 전에 불러야 한다
        [StructLayout(LayoutKind.Sequential)] struct NID { public int size; public IntPtr hwnd; public uint id; public Guid guid; } [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NID n, out Native.RECT r);
        static string Book { get { return Path.Combine(Settings.Dir, "tray-icons.txt"); } } string booked;
        void Remember()
        {
            var l = Icons.FindAll(i => i.Image != null && i.Exe != "" && i.File1 != "sgctoys.exe"); var k = new StringBuilder(); foreach (var i in l) k.Append(i.Hwnd).Append('|').Append(i.Id).Append('|').Append(i.Guid).Append('|').Append(i.Callback).Append('|').Append(i.Version).Append('|').Append(i.Hidden).Append('\n'); if (k.ToString() == booked) return; booked = k.ToString();
            try
            {
                var b = new StringBuilder(); foreach (var i in l) using (var m = new MemoryStream()) { i.Image.Save(m, System.Drawing.Imaging.ImageFormat.Png); b.Append(string.Join("\t", new[] { ((long)i.Hwnd).ToString(), i.Id.ToString(), i.Guid.ToString(), i.Callback.ToString(), i.Version.ToString(), i.Hidden ? "1" : "0", i.Pid.ToString(), i.Exe, Convert.ToBase64String(Encoding.UTF8.GetBytes(i.Tip)), Convert.ToBase64String(m.ToArray()) })).Append('\n'); } File.WriteAllText(Book, b.ToString());
            }
            catch (Exception e) { SgcApp.StartLog("dock tray book: " + e.Message); }
        }
        void Recall()
        {
            int n = 0; try
            {
                if (!File.Exists(Book)) return; foreach (var line in File.ReadAllLines(Book)) try
                    {
                        var a = line.Split('\t'); if (a.Length != 10) continue; var i = new TrayIcon { Hwnd = new IntPtr(long.Parse(a[0])), Id = uint.Parse(a[1]), Guid = new Guid(a[2]), Callback = uint.Parse(a[3]), Version = uint.Parse(a[4]), Hidden = a[5] == "1", Pid = uint.Parse(a[6]), Exe = a[7], Tip = Encoding.UTF8.GetString(Convert.FromBase64String(a[8])) };
                        uint pid; if (!IsWindow(i.Hwnd)) continue; Wev.GetWindowThreadProcessId(i.Hwnd, out pid); if (pid != i.Pid || !Exe(pid).Equals(i.Exe, StringComparison.OrdinalIgnoreCase)) continue;
                        var q = new NID { hwnd = i.Guid == Guid.Empty ? i.Hwnd : IntPtr.Zero, id = i.Guid == Guid.Empty ? i.Id : 0, guid = i.Guid }; q.size = Marshal.SizeOf(q); Native.RECT r; if (Shell_NotifyIconGetRect(ref q, out r) != 0) continue;
                        using (var m = new MemoryStream(Convert.FromBase64String(a[9]))) using (var b = new Bitmap(m)) i.Image = new Bitmap(b); i.Plain = Grey(i.Image); i.Shown = Promoted(i.Exe, i.Id, i.Guid); Icons.Add(i); n++;
                    } catch (Exception) { }
            }
            catch (Exception e) { SgcApp.StartLog("dock tray book: " + e.Message); } if (n > 0) SgcApp.StartLog("dock tray: kept " + n + " icons from before");
        }

        // Windows 설정에서 "작업 표시줄에 표시"로 고른 아이콘인지. 안 고른 것은 펼침 창으로
        static bool Promoted(string exe, uint id, Guid g)
        {
            var l = picks ?? (picks = ReadPicks()); string name = Path.GetFileName(exe).ToLowerInvariant(); bool any = false, all = true;
            foreach (var p in l) { if (p.File != name) continue; if (g != Guid.Empty) { if (p.Guid == g) return p.On; } else if (p.Id == id) { any = true; all &= p.On; } } return any && all;
        }
        class Pick { public string File; public uint? Id; public Guid Guid; public bool On; }
        static volatile List<Pick> picks; volatile bool repick; AutoResetEvent quit;
        static List<Pick> ReadPicks()
        {
            var l = new List<Pick>(); try { using (var k = Registry.CurrentUser.OpenSubKey(PickKey)) if (k != null) foreach (var s in k.GetSubKeyNames()) try { using (var q = k.OpenSubKey(s))
                            {
                                var path = q == null ? null : q.GetValue("ExecutablePath") as string; if (path == null) continue; var p = new Pick { File = Path.GetFileName(path).ToLowerInvariant(), On = Convert.ToInt32(q.GetValue("IsPromoted", 0)) != 0 }; Guid g; if (Guid.TryParse(q.GetValue("IconGuid") as string, out g)) p.Guid = g; var u = q.GetValue("UID"); if (u != null) p.Id = unchecked((uint)Convert.ToInt64(u)); l.Add(p);
                            } } catch (Exception) { } } catch (Exception) { } return l;
        }
        // 설정에서 표시 여부를 바꾸면 켜 둔 채로 따라간다. 여기서는 목록만 새로 읽고, 아이콘은 Sweep이 화면 스레드에서 옮긴다
        const string PickKey = @"Control Panel\NotifyIconSettings"; [DllImport("advapi32.dll")] static extern int RegNotifyChangeKeyValue(IntPtr k, bool sub, int filter, IntPtr ev, bool async);
        void WatchPicks()
        {
            var end = quit = new AutoResetEvent(false); var t = new Thread(() =>
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(PickKey)) using (var ev = new AutoResetEvent(false))
                    {
                        if (k == null) return;
                        while (RegNotifyChangeKeyValue(k.Handle.DangerousGetHandle(), true, 5, ev.SafeWaitHandle.DangerousGetHandle(), true) == 0)
                        {
                            picks = ReadPicks(); repick = true; if (WaitHandle.WaitAny(new WaitHandle[] { end, ev }) == 0) return; if (end.WaitOne(700)) return;
                        }
                    }
                }
                catch (Exception e) { SgcApp.StartLog("dock tray picks: " + e.Message); }
            }); t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
        }
        bool Repick() { if (!repick) return false; repick = false; bool any = false; foreach (var i in Icons) { bool on = Promoted(i.Exe, i.Id, i.Guid); if (on != i.Shown) { i.Shown = on; any = true; } } return any; }
        // 숨긴 아이콘 순서. 새로 온 아이콘은 뒤에 붙는다
        static int Place(List<string> o, TrayIcon t) { int i = o.IndexOf(t.Key); if (i >= 0) return i; i = o.FindIndex(k => k.StartsWith(t.File1 + "|", StringComparison.Ordinal)); return i < 0 ? int.MaxValue : i; } // 켤 때마다 번호가 바뀌는 앱은 파일 이름으로
        public static List<TrayIcon> Sort(List<TrayIcon> l)
        {
            var c = Settings.Current; var o = c.TrayOrder; if (!c.TrayRainbow && (o == null || o.Count == 0)) return l; var r = new List<KeyValuePair<double, TrayIcon>>(); for (int i = 0; i < l.Count; i++) r.Add(new KeyValuePair<double, TrayIcon>((c.TrayRainbow ? l[i].Hue : (double)Place(o, l[i])) + i * 1e-4, l[i])); r.Sort((a, b) => a.Key.CompareTo(b.Key)); return r.ConvertAll(x => x.Value);
        }
        // 지금 안 떠 있는 앱의 자리도 남겨 둔다: 예전 순서에서 바로 앞에 있던 것 뒤에
        public static void Keep(List<TrayIcon> l)
        {
            var now = new List<string>(); foreach (var t in l) if (!now.Contains(t.Key)) now.Add(t.Key); var old = Settings.Current.TrayOrder; if (old != null) for (int i = 0; i < old.Count; i++) if (!now.Contains(old[i])) now.Insert(i == 0 ? 0 : now.IndexOf(old[i - 1]) + 1, old[i]); if (now.Count > 200) now.RemoveRange(200, now.Count - 200); Settings.Current.TrayOrder = now; Settings.Current.TrayRainbow = false; Settings.Save();
        }
        public void Sweep() { Band(); Remember(); bool gone = Repick(); for (int i = Icons.Count - 1; i >= 0; i--) if (!IsWindow(Icons[i].Hwnd)) { if (Icons[i].Image != null) Icons[i].Image.Dispose(); Icons.RemoveAt(i); gone = true; } if (gone) Tell(); }

        // 마우스 동작을 앱에 전한다 (버전 4는 좌표와 번호를 담는 방식이 다르다)
        public void Send(TrayIcon i, uint msg, Point at)
        {
            if (i.Callback == 0) return; if (msg != 0x200) AllowSetForegroundWindow(i.Pid); IntPtr w, l; if (i.Version >= 4) { w = new IntPtr((at.Y & 0xFFFF) << 16 | at.X & 0xFFFF); l = new IntPtr((int)((i.Id & 0xFFFF) << 16 | msg)); } else { w = new IntPtr((int)i.Id); l = new IntPtr((int)msg); } SendNotifyMessageW(i.Hwnd, i.Callback, w, l);
        }
    }
}
