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
        readonly Control ui; readonly float s; readonly Action<Glass, Rectangle> got; readonly AutoResetEvent wake = new AutoResetEvent(false); volatile Job job; volatile bool ended, held; int waiting; long hot, moved; public volatile bool Broken; public bool Works; public static int Seen, Made; // 읽은 수, 바뀐 수 (시험용)
        public LiveGlass(Control ui, float s, Action<Glass, Rectangle> got) { this.ui = ui; this.s = s; this.got = got; var t = new Thread(Loop) { IsBackground = true, Name = "LiveGlass", Priority = ThreadPriority.AboveNormal }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        // strip을 읽되 look 안이 바뀌었을 때만 알린다. hide는 우리 창
        public void Set(Rectangle strip, Rectangle[] look, IntPtr[] hide) { job = new Job { Strip = strip, Look = look, Hide = hide, Blur = GlassLook.Blur }; wake.Set(); }
        public void Pause() { job = null; } public void End() { ended = true; wake.Set(); }
        public void Hurry(bool on) { held = on; Interlocked.Exchange(ref moved, Environment.TickCount); if (on) wake.Set(); } // 창을 끌기 시작했다 / 놓았다

        IntPtr host, mag; Callback back; int[] now, old; int nw, nh; bool fresh; Rectangle size; IntPtr[] hidden = new IntPtr[0];
        void Loop()
        {
            var a = new Glass(); var b = new Glass(); bool first = true; Rectangle was = Rectangle.Empty; float blur = -1; var sw = new Stopwatch(); try
            {
                if (!MagInitialize()) { Broken = true; return; } host = CreateWindowExW(0x08080080, "Static", "SGCtoys glass", unchecked((int)0x80000000), 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); mag = CreateWindowExW(0, "Magnifier", "", 0x50000000, 0, 0, 16, 16, host, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); back = Took; if (mag == IntPtr.Zero || !MagSetImageScalingCallback(mag, back)) { Broken = true; return; }
                int misses = 0; while (!ended)
                {
                    var j = job; if (j == null) { was = Rectangle.Empty; wake.WaitOne(500); Pump(); continue; } sw.Restart();
                    if (size.Size != j.Strip.Size) { size = j.Strip; SetWindowPos(host, IntPtr.Zero, 0, 0, size.Width, size.Height, 0x16); SetWindowPos(mag, IntPtr.Zero, 0, 0, size.Width, size.Height, 0x16); }
                    if (!Same(hidden, j.Hide)) { hidden = j.Hide; MagSetWindowFilterList(mag, 0, hidden.Length, hidden); } fresh = false; bool ok = MagSetWindowSource(mag, new RECT5 { L = j.Strip.Left, T = j.Strip.Top, R = j.Strip.Right, B = j.Strip.Bottom }) && fresh && nw == j.Strip.Width && nh == j.Strip.Height; Seen++;
                    if (!ok) { if (++misses > 20 && !Works) { Broken = true; return; } wake.WaitOne(200); Pump(); continue; } misses = 0; Works = true; // 잠금 화면에서는 잠깐 읽히지 않는다
                    if (was != j.Strip || blur != j.Blur || Changed(j))
                    {
                        hot = Environment.TickCount; if (Interlocked.CompareExchange(ref waiting, 1, 0) == 0)
                        {
                            was = j.Strip; blur = j.Blur; Made++; var g = first ? a : b; first = !first; g.Use(now, nw, nh, s); var t = now; now = old; old = t; var r = j.Strip; try { ui.BeginInvoke((Action)(() => { try { if (job != null) got(g, r); } finally { try { ui.BeginInvoke((Action)(() => { waiting = 0; })); } catch (InvalidOperationException) { waiting = 0; } } })); } catch (InvalidOperationException) { return; }
                        }
                    }
                    int now1 = Environment.TickCount, rest = (held || unchecked(now1 - (int)moved) < 400 ? 16 : unchecked(now1 - (int)hot) < 400 ? 50 : 125) - (int)sw.ElapsedMilliseconds; if (rest > 0) wake.WaitOne(rest); Pump();
                }
            }
            catch (Exception e) { Broken = true; SgcApp.StartLog("live glass: " + e.Message); }
            finally { if (host != IntPtr.Zero) DestroyWindow(host); MagUninitialize(); }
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
        delegate bool Callback(IntPtr w, IntPtr src, MAGHEAD sh, IntPtr dst, MAGHEAD dh, RECT5 a, RECT5 b, IntPtr dirty);
        [DllImport("Magnification.dll")] static extern bool MagInitialize(); [DllImport("Magnification.dll")] static extern bool MagUninitialize(); [DllImport("Magnification.dll")] static extern bool MagSetWindowSource(IntPtr h, RECT5 r); [DllImport("Magnification.dll")] static extern bool MagSetWindowFilterList(IntPtr h, int mode, int n, IntPtr[] l); [DllImport("Magnification.dll")] static extern bool MagSetImageScalingCallback(IntPtr h, Callback c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string c, string t, int style, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l); [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int t, int f);
        [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG5 m, IntPtr h, uint a, uint b, uint f); [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG5 m);
    }
}
