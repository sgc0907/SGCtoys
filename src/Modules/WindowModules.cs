// Windhawk 모드 두 개를 옮긴 것. 다른 프로그램 안에 들어가지 않고 창 위치만 밖에서 바꾼다.
// - NoticeSpot (notifications-placement): Windows 알림을 주 모니터 오른쪽 위에
// - SnapGlide (slick-window-arrangement): 창을 놓으면 살짝 미끄러지다가 가까운 가장자리에 붙는다. Alt를 누른 채 놓으면 그대로
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    static class Wev
    {
        public delegate void Proc(IntPtr hook, uint ev, IntPtr w, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, Proc f, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out R v, int n);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        public struct R { public int L, T, Rt, B; public int W { get { return Rt - L; } } public int H { get { return B - T; } } }
        public static bool Cloaked(IntPtr h) { int c; return DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0; }
        public static R Frame(IntPtr h) { R r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r); return r; } // 보이지 않는 테두리를 뺀 실제 크기
    }

    class NoticeSpotModule
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string text);
        public bool Enabled { get; private set; } readonly Wev.Proc ev; IntPtr show, move; uint pid; IntPtr toast; int burst, burstAt;
        public NoticeSpotModule() { ev = Event; }
        public void SetEnabled(bool on)
        {
            if (on == Enabled) return; Enabled = on; if (on) { show = Wev.SetWinEventHook(0x8018, 0x8018, IntPtr.Zero, ev, 0, 0, 0); return; } // 가려져 있던 창이 드러날 때
            Wev.UnhookWinEvent(show); if (move != IntPtr.Zero) Wev.UnhookWinEvent(move); show = move = toast = IntPtr.Zero; pid = 0;
        }
        void Event(IntPtr hook, uint e, IntPtr w, int obj, int child, uint thread, uint time)
        {
            if (!Enabled || obj != 0 || w == IntPtr.Zero) return; if (e == 0x8018) { if (!Is(w)) return; toast = w; uint p; Wev.GetWindowThreadProcessId(w, out p); if (p != pid) { if (move != IntPtr.Zero) Wev.UnhookWinEvent(move); pid = p; move = Wev.SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, ev, p, 0, 0); } } // 그 뒤로는 알림 프로그램의 움직임만 듣는다
            if (w == toast) Place();
        }
        static bool Is(IntPtr w) { string t = Win.Title(w); return (t == "새 알림" || t == "New notification") && Win.ClassName(w) == "Windows.UI.Core.CoreWindow" && Win.ProcessName(w).Equals("ShellExperienceHost.exe", StringComparison.OrdinalIgnoreCase); }
        void Place()
        {
            Wev.R r; if (!Wev.GetWindowRect(toast, out r)) return; var a = Screen.PrimaryScreen.WorkingArea; int x = a.Right - r.W, y = a.Top; if (r.L == x && r.T == y) return;
            int now = Environment.TickCount; if (now - burstAt > 1000) { burstAt = now; burst = 0; } if (++burst > 120) return; Wev.SetWindowPos(toast, IntPtr.Zero, x, y, 0, 0, 0x4015); // Windows와 서로 밀어내기를 끝없이 하지 않게
        }
    }

    class SnapGlideModule
    {
        [DllImport("user32.dll")] static extern bool IsWindowArranged(IntPtr h); [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h); delegate bool EnumProc(IntPtr h, IntPtr p); [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc e, IntPtr p);
        public bool Enabled { get; private set; } readonly Wev.Proc ev; IntPtr hook; IntPtr held; Wev.R from; readonly System.Windows.Forms.Timer sample = new System.Windows.Forms.Timer { Interval = 10 }; readonly List<KeyValuePair<long, Point>> trail = new List<KeyValuePair<long, Point>>(); static readonly Stopwatch clock = Stopwatch.StartNew(); int turn;
        public SnapGlideModule() { ev = Event; sample.Tick += delegate { Wev.R r; if (Wev.GetWindowRect(held, out r)) Mark(r); }; }
        public void SetEnabled(bool on) { if (on == Enabled) return; Enabled = on; if (on) hook = Wev.SetWinEventHook(0x000A, 0x000B, IntPtr.Zero, ev, 0, 0, 0); else { Wev.UnhookWinEvent(hook); sample.Stop(); Interlocked.Increment(ref turn); } }
        void Mark(Wev.R r) { long t = clock.ElapsedMilliseconds; trail.Add(new KeyValuePair<long, Point>(t, new Point(r.L, r.T))); while (trail.Count > 2 && t - trail[0].Key > 140) trail.RemoveAt(0); }

        void Event(IntPtr h, uint e, IntPtr w, int obj, int child, uint thread, uint time)
        {
            if (!Enabled || obj != 0) return; Interlocked.Increment(ref turn); // 다시 잡으면 움직이던 것을 바로 멈춘다
            if (e == 0x000A) { held = w; trail.Clear(); if (Wev.GetWindowRect(w, out from)) { Mark(from); sample.Start(); } return; }
            sample.Stop(); if (w != held) return; Wev.R r; if (!Wev.GetWindowRect(w, out r)) return; Mark(r);
            if (r.W != from.W || r.H != from.H || (r.L == from.L && r.T == from.T) || Wev.IsZoomed(w) || Wev.IsIconic(w) || Arranged(w) || (Control.ModifierKeys & Keys.Alt) != 0) return; // 크기 조절, 화면 가장자리 붙이기, 최대화는 Windows에 맡긴다
            var a = trail[0]; var b = trail[trail.Count - 1]; float vx = 0, vy = 0; long dt = b.Key - a.Key; Point past = a.Value; if (dt > 20) { long rest = 0; for (int i = trail.Count - 1; i > 0 && trail[i].Value == b.Value; i--) rest = b.Key - trail[i].Key; if (rest < 60) { vx = (b.Value.X - past.X) * 1000f / dt; vy = (b.Value.Y - past.Y) * 1000f / dt; } } // 멈췄다가 놓으면 미끄러지지 않는다
            var end = Land(w, r, vx, vy, Cursor.Position); if (end.X == r.L && end.Y == r.T) return; int my = turn; ThreadPool.QueueUserWorkItem(delegate { Glide(w, r, end, vx, vy, my); });
        }
        static bool Arranged(IntPtr w) { try { return IsWindowArranged(w); } catch (EntryPointNotFoundException) { return false; } }

        // 던진 속도로 어디쯤 멈출지 먼저 정하고, 25픽셀 안에 가장자리가 있으면 거기로 맞춘다
        static Point Land(IntPtr w, Wev.R r, float vx, float vy, Point cur)
        {
            const float Drag = 10.4f; float x = r.L + vx / Drag, y = r.T + vy / Drag; int gx = cur.X - r.L, gy = cur.Y - r.T; var to = Screen.FromPoint(new Point((int)x + gx, (int)y + gy)).WorkingArea; // 잡고 있던 점이 화면 밖으로 나가지 않게
            x = Math.Max(to.Left - gx, Math.Min(to.Right - 1 - gx, x)); y = Math.Max(to.Top - gy, Math.Min(to.Bottom - 1 - gy, y)); var f = Wev.Frame(w); int bl = f.L - r.L, bt = f.T - r.T, fw = f.W, fh = f.H; return Magnet(w, new Point((int)Math.Round(x), (int)Math.Round(y)), bl, bt, fw, fh);
        }
        static Point Magnet(IntPtr w, Point p, int bl, int bt, int fw, int fh)
        {
            int near = 25; try { near = (int)(25 * GetDpiForWindow(w) / 96); } catch (EntryPointNotFoundException) { } var boxes = new List<Wev.R>(); uint me = (uint)Process.GetCurrentProcess().Id;
            EnumWindows((h, q) => { if (h == w || !Wev.IsWindowVisible(h) || Wev.IsIconic(h) || ((long)Wev.GetWindowLongPtr(h, -20) & 0x08000080) != 0 || Wev.Cloaked(h)) return true; var r = Wev.Frame(h); if (r.W > 0 && r.H > 0) boxes.Add(r); return true; }, IntPtr.Zero);
            int l = p.X + bl, t = p.Y + bt, bx = near + 1, by = near + 1, dx = 0, dy = 0;
            Action<int, bool, int> X = (edge, right, over) => { int d = edge - (right ? l + fw : l); if (Math.Abs(d) < bx) { bx = Math.Abs(d); dx = d; } }; Action<int, bool, int> Y = (edge, bottom, over) => { int d = edge - (bottom ? t + fh : t); if (Math.Abs(d) < by) { by = Math.Abs(d); dy = d; } };
            foreach (var s in Screen.AllScreens) { var a = s.WorkingArea; if (t < a.Bottom && t + fh > a.Top) { X(a.Left, false, 0); X(a.Right, true, 0); } if (l < a.Right && l + fw > a.Left) { Y(a.Top, false, 0); Y(a.Bottom, true, 0); } }
            for (int i = 0; i < boxes.Count; i++)
            {
                var o = boxes[i]; if (t < o.B + near && t + fh > o.T - near) { if (Seen(boxes, i, o.Rt, Math.Max(t, o.T), Math.Min(t + fh, o.B), true)) { X(o.Rt, false, 0); if (Touch(t, fh, o.T, o.B, near)) X(o.Rt, true, 0); } if (Seen(boxes, i, o.L, Math.Max(t, o.T), Math.Min(t + fh, o.B), true)) { X(o.L, true, 0); if (Touch(t, fh, o.T, o.B, near)) X(o.L, false, 0); } }
                if (l < o.Rt + near && l + fw > o.L - near) { if (Seen(boxes, i, o.B, Math.Max(l, o.L), Math.Min(l + fw, o.Rt), false)) { Y(o.B, false, 0); if (Touch(l, fw, o.L, o.Rt, near)) Y(o.B, true, 0); } if (Seen(boxes, i, o.T, Math.Max(l, o.L), Math.Min(l + fw, o.Rt), false)) { Y(o.T, true, 0); if (Touch(l, fw, o.L, o.Rt, near)) Y(o.T, false, 0); } }
            }
            int nt = t + dy; bool grab = false; foreach (var s in Screen.AllScreens) if (new Rectangle(l + dx, nt, fw, 2).IntersectsWith(s.WorkingArea)) grab = true; return grab ? new Point(p.X + dx, p.Y + dy) : p; // 제목 줄이 화면 밖으로 나가면 다시 못 잡는다
        }
        static bool Touch(int a, int n, int s, int e, int near) { return Math.Abs(a - e) <= near || Math.Abs(a + n - s) <= near; } // 옆에 나란히 붙을 때만 같은 쪽 선도 맞춘다
        static bool Seen(List<Wev.R> all, int i, int line, int a, int b, bool vert) // 다른 창에 다 가려진 가장자리에는 붙지 않는다
        {
            if (b <= a) return true; int mid = (a + b) / 2, open = 0; foreach (int c in new[] { a + 1, mid, b - 1 }) { bool hid = false; for (int k = 0; k < i && !hid; k++) { var o = all[k]; hid = vert ? line > o.L && line < o.Rt && c >= o.T && c < o.B : line > o.T && line < o.B && c >= o.L && c < o.Rt; } if (!hid) open++; } return open > 0;
        }

        void Glide(IntPtr w, Wev.R r, Point end, float vx, float vy, int my)
        {
            if (Motion.Calm) { Wev.SetWindowPos(w, IntPtr.Zero, end.X, end.Y, 0, 0, 0x4215); return; } var x = new Spring { X = r.L, T = end.X, V = vx }; var y = new Spring { X = r.T, T = end.Y, V = vy }; double speed = Math.Sqrt(vx * vx + vy * vy); float resp = speed > 200 ? .52f : .24f; // 던졌으면 길게, 붙기만 하면 짧게
            var t = Stopwatch.StartNew(); int px = r.L, py = r.T; while (my == turn && Enabled) { Wev.DwmFlush(); float dt = Math.Min(.034f, (float)t.Elapsed.TotalSeconds); t.Restart(); x.Step(dt, resp, .4f); y.Step(dt, resp, .4f); int nx = (int)Math.Round(x.X), ny = (int)Math.Round(y.X); if ((nx != px || ny != py) && my == turn) { if (!Wev.SetWindowPos(w, IntPtr.Zero, nx, ny, 0, 0, 0x4215)) return; px = nx; py = ny; } if (x.Still && y.Still) return; if (Wev.IsZoomed(w) || Wev.IsIconic(w)) return; }
        }
    }
}
