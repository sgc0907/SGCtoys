// 유리 뒤의 화면을 계속 따라간다. Windows 돋보기(Magnification API)로 우리 창만 빼고 읽으므로
// 독이 화면 캡처나 녹화에서 사라지지 않고, 움직이는 동안에도 멈추지 않는다.
// 창을 끄는 동안은 초당 60번, 배경화면처럼 저절로 움직이면 20번, 잠잠하면 8번만 본다. 바뀐 게 없으면 다시 그리지 않는다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    class LiveGlass
    {
        class Job { public Rectangle Strip; public Rectangle[] Look; public IntPtr[] Hide; public float Blur; }
        // 돋보기 콜백은 프로그램에서 한 스레드만 등록할 수 있다. 그래서 창이 여럿이어도 스레드 하나가 차례로 읽는다
        static readonly List<LiveGlass> all = new List<LiveGlass>(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static Thread loop; static bool dead; static volatile int screens;
        readonly Control ui; readonly float s; readonly Action<Glass, Rectangle> got; volatile Job job; volatile bool ended, held, poke; int waiting; long hot, moved; public volatile bool Broken; public bool Works; public static int Seen, Made; // 읽은 수, 바뀐 수 (시험용)
        public LiveGlass(Control ui, float s, Action<Glass, Rectangle> got)
        {
            this.ui = ui; this.s = s; this.got = got; lock (all) { if (dead) { Broken = true; return; } all.Add(this); if (loop == null) { Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { screens++; wake.Set(); }; loop = new Thread(Loop) { IsBackground = true, Name = "LiveGlass", Priority = ThreadPriority.AboveNormal }; loop.SetApartmentState(ApartmentState.STA); loop.Start(); } } Poke();
        }
        void Poke() { poke = true; wake.Set(); }
        // strip을 읽되 look 안이 바뀌었을 때만 알린다. hide는 우리 창
        public void Set(Rectangle strip, Rectangle[] look, IntPtr[] hide) { job = new Job { Strip = strip, Look = look, Hide = hide, Blur = GlassLook.Blur }; Poke(); }
        public void Pause() { job = null; } public void End() { ended = true; Poke(); }
        public void Hurry(bool on) { held = on; Interlocked.Exchange(ref moved, Environment.TickCount); if (on) Poke(); } // 창을 끌기 시작했다 / 놓았다

        IntPtr host, mag; Callback back; int[] now, old; int nw, nh, misses, due; bool fresh, first = true; Rectangle size, was; float blur = -1; long seenVis; int filled, unset, made, faults; IntPtr[] hidden = new IntPtr[0]; readonly Glass a = new Glass(), b = new Glass(); readonly Stopwatch sw = new Stopwatch();
        static void Loop()
        {
            bool ok = false; try { ok = MagInitialize(); } catch (Exception e) { SgcApp.StartLog("live glass: " + e.Message); }
            if (!ok) { lock (all) { dead = true; foreach (var g in all) g.Broken = true; all.Clear(); } return; }
            while (true)
            {
                LiveGlass[] l; lock (all) l = all.ToArray(); int rest = l.Length == 0 ? Timeout.Infinite : 500;
                foreach (var g in l)
                {
                    if (g.ended || g.Broken) { if (g.host != IntPtr.Zero) DestroyWindow(g.host); g.host = IntPtr.Zero; lock (all) all.Remove(g); continue; }
                    if (g.poke || unchecked(g.due - Environment.TickCount) <= 0) { g.poke = false; int n = 500; try { n = g.Turn(); } catch (Exception e) { g.Broken = true; SgcApp.StartLog("live glass: " + e.Message); n = 0; } g.due = unchecked(Environment.TickCount + n); }
                    rest = Math.Min(rest, Math.Max(0, unchecked(g.due - Environment.TickCount)));
                }
                if (rest != 0) wake.WaitOne(rest); Pump();
            }
        }
        // 한 번 읽고, 다음에 읽을 때까지 쉴 시간을 준다
        int Turn()
        {
            var j = job; if (j == null) { was = Rectangle.Empty; return 500; } sw.Restart();
            int sc = screens; if (host != IntPtr.Zero && made != sc) { DestroyWindow(host); host = IntPtr.Zero; size = Rectangle.Empty; hidden = new IntPtr[0]; } made = sc; // 모니터 구성이 바뀌면 새로 만든다
            if (host == IntPtr.Zero) { host = CreateWindowExW(0x08080080, "Static", "SGCtoys glass", unchecked((int)0x80000000), 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); mag = CreateWindowExW(0, "Magnifier", "", 0x50000000, 0, 0, 16, 16, host, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); back = Took; if (mag == IntPtr.Zero || !MagSetImageScalingCallback(mag, back)) { Broken = true; SgcApp.StartLog("live glass: no magnifier for " + ui.GetType().Name); return 0; } }
            if (size.Size != j.Strip.Size) { size = j.Strip; SetWindowPos(host, IntPtr.Zero, 0, 0, size.Width, size.Height, 0x16); SetWindowPos(mag, IntPtr.Zero, 0, 0, size.Width, size.Height, 0x16); }
            // 빼 둘 창 목록은 그 창이 화면에 보인 뒤에 넣어야 듣는다. 보이기 전에 넣으면 성공했다면서 무시하므로, 보이는 창이 달라지면 다시 넣는다
            long vis = 0; for (int i = 0; i < j.Hide.Length; i++) if (IsWindowVisible(j.Hide[i])) vis |= 1L << (i & 63); 
            // 모니터가 꺼졌다 켜질 때 등록이 실패하거나 풀리면 유리가 자기 그림을 읽어 계속 번진다. 그래서 1초마다 다시 넣고, 실패하면 이번 장면은 버린다
            int t0 = Environment.TickCount; if (!Same(hidden, j.Hide) || vis != seenVis || unchecked(t0 - filled) >= 1000) { if (!MagSetWindowFilterList(mag, 0, j.Hide.Length, j.Hide)) { hidden = new IntPtr[0]; if (++unset == 5) SgcApp.StartLog("live glass: filter refused for " + ui.GetType().Name); return 200; } unset = 0; hidden = j.Hide; seenVis = vis; filled = t0; } fresh = false; bool died; bool ok = Read(mag, new RECT5 { L = j.Strip.Left, T = j.Strip.Top, R = j.Strip.Right, B = j.Strip.Bottom }, out died) && fresh && nw == j.Strip.Width && nh == j.Strip.Height; Seen++;
            if (died) { SgcApp.StartLog("live glass: magnifier fault " + ++faults + " for " + ui.GetType().Name); DestroyWindow(host); host = IntPtr.Zero; size = was = Rectangle.Empty; hidden = new IntPtr[0]; if (faults >= 3) Broken = true; return 1000; }
            if (!ok) { if (++misses > 20 && !Works) Broken = true; return 200; } misses = 0; Works = true; // 잠금 화면에서는 잠깐 읽히지 않는다
            if (was != j.Strip || blur != j.Blur || Changed(j))
            {
                hot = Environment.TickCount; if (Interlocked.CompareExchange(ref waiting, 1, 0) == 0)
                {
                    was = j.Strip; blur = j.Blur; Made++; var g = first ? a : b; first = !first; g.Use(now, nw, nh, s); var t = now; now = old; old = t; var r = j.Strip; try { ui.BeginInvoke((Action)(() => { try { if (job != null) got(g, r); } finally { try { ui.BeginInvoke((Action)(() => { waiting = 0; })); } catch (InvalidOperationException) { waiting = 0; } } })); } catch (InvalidOperationException) { ended = true; return 0; }
                }
            }
            int now1 = Environment.TickCount; return Math.Max(0, (held || unchecked(now1 - (int)moved) < 400 ? 16 : unchecked(now1 - (int)hot) < 400 ? 50 : 125) - (int)sw.ElapsedMilliseconds);
        }
        // 모니터가 꺼지고 켜지는 순간 Windows 돋보기 안에서 메모리 오류가 나 SGCtoys가 통째로 꺼진 적이 있다(12-26 21:37). 유리 하나 때문에 키보드 훅까지 죽지 않게 여기서 받아 돋보기만 새로 만든다
        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        static bool Read(IntPtr m, RECT5 r, out bool died)
        {
            died = false; try { return MagSetWindowSource(m, r); } catch (AccessViolationException) { died = true; return false; }
        }
        static bool Same(IntPtr[] a, IntPtr[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
        bool Changed(Job j)
        {
            if (old == null || old.Length != now.Length) return true; foreach (var r0 in j.Look) { var r = Rectangle.Intersect(r0, j.Strip); r.Offset(-j.Strip.X, -j.Strip.Y); for (int y = r.Top; y < r.Bottom; y += 2) for (int i = y * nw + r.Left, e = y * nw + r.Right; i < e; i += 3) if (((now[i] ^ old[i]) & 0xFCFCFC) != 0) return true; } return false;
        }
        bool Took(IntPtr w, IntPtr src, MAGHEAD sh, IntPtr dst, MAGHEAD dh, RECT5 a, RECT5 b, IntPtr dirty)
        {
            int cw = (int)sh.w, ch = (int)sh.h; if (sh.stride != cw * 4) return true; if (now == null || now.Length != cw * ch) { now = new int[cw * ch]; old = null; } nw = cw; nh = ch; Marshal.Copy(src, now, 0, now.Length); if (old == null) old = new int[now.Length]; fresh = true; return true;
        }
        static void Pump() { MSG5 m; while (PeekMessageW(out m, IntPtr.Zero, 0, 0, 1)) DispatchMessageW(ref m); }

        [StructLayout(LayoutKind.Sequential)] struct RECT5 { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MAGHEAD { public uint w, h; public Guid format; public uint stride, offset; public IntPtr size; }
        [StructLayout(LayoutKind.Sequential)] struct MSG5 { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); delegate bool Callback(IntPtr w, IntPtr src, MAGHEAD sh, IntPtr dst, MAGHEAD dh, RECT5 a, RECT5 b, IntPtr dirty);
        [DllImport("Magnification.dll")] static extern bool MagInitialize(); [DllImport("Magnification.dll")] static extern bool MagUninitialize(); [DllImport("Magnification.dll")] static extern bool MagSetWindowSource(IntPtr h, RECT5 r); [DllImport("Magnification.dll")] static extern bool MagSetWindowFilterList(IntPtr h, int mode, int n, IntPtr[] l); [DllImport("Magnification.dll")] static extern bool MagSetImageScalingCallback(IntPtr h, Callback c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string c, string t, int style, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l); [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int t, int f);
        [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG5 m, IntPtr h, uint a, uint b, uint f); [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG5 m);
    }
}
