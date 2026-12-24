// PlayDeck의 재생 엔진 연결: libmpv(models\mpv\libmpv-2.dll)를 전용 스레드 하나로 다룬다.
// mpv가 우리 창 안에 자기 창을 만들 때 화면 스레드의 응답을 기다리므로, 화면 스레드에서는 기다리는 호출을 쓰지 않는다 (서로 기다리다 멈춤).
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SGCtoys
{
    class Mpv
    {
        public static string Dll { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"models\mpv\libmpv-2.dll"); } }
        volatile IntPtr h; readonly object gate = new object(); readonly Thread th; bool ended;
        public Action<string, string> Changed = delegate { }; public Action Loaded = delegate { }, Restarted = delegate { }, Gone = delegate { }; public Action<string> Failed = delegate { }; // 전용 스레드에서 불린다
        static readonly string[] watch = { "time-pos", "duration", "pause", "eof-reached", "volume", "mute", "speed", "track-list", "container-fps", "dwidth", "dheight", "sub-delay", "ab-loop-a", "ab-loop-b", "video-codec", "hwdec-current" };

        public Mpv(IntPtr window, string[] options)
        {
            th = new Thread(() => Run(window, options)) { IsBackground = true, Name = "PlayDeck mpv" }; th.Start();
        }
        void Run(IntPtr window, string[] options)
        {
            try
            {
                if (LoadLibraryW(Dll) == IntPtr.Zero) { Failed("재생 엔진 파일(models\\mpv\\libmpv-2.dll)이 없어요"); return; }
                var m = mpv_create(); if (m == IntPtr.Zero) { Failed("재생 엔진을 켜지 못했어요"); return; }
                Set(m, "wid", window.ToInt64().ToString()); foreach (var o in options) { int i = o.IndexOf('='); int rc = Set(m, o.Substring(0, i), o.Substring(i + 1)); if (rc < 0) SgcApp.StartLog("mpv option " + o + ": " + rc); }
                int r = mpv_initialize(m); if (r < 0) { mpv_terminate_destroy(m); Failed("재생 엔진을 켜지 못했어요 (" + r + ")"); return; }
                for (int i = 0; i < watch.Length; i++) mpv_observe_property(m, (ulong)(i + 1), U(watch[i]), 1);
                lock (gate) { h = m; Monitor.PulseAll(gate); }
                while (true)
                {
                    var e = (Event)Marshal.PtrToStructure(mpv_wait_event(m, -1), typeof(Event));
                    if (e.id == 1) break; if (e.id == 8) Loaded(); else if (e.id == 21) Restarted();
                    else if (e.id == 7) { if (Marshal.ReadInt32(e.data) == 4) Failed("이 파일은 재생할 수 없어요. 깨졌거나 모르는 형식이에요"); }
                    else if (e.id == 22) { var p = (Prop)Marshal.PtrToStructure(e.data, typeof(Prop)); Changed(watch[(int)e.user - 1], p.format == 1 ? Str(Marshal.ReadIntPtr(p.data)) : null); }
                }
                lock (gate) { h = IntPtr.Zero; ended = true; } mpv_terminate_destroy(m);
            }
            catch (Exception e) { SgcApp.StartLog("mpv: " + e); Failed("재생 엔진에 문제가 생겼어요"); }
            finally { lock (gate) { h = IntPtr.Zero; ended = true; Monitor.PulseAll(gate); } Gone(); }
        }
        // 기다리지 않고 맡긴다. 엔진이 아직 준비 중이면 준비되는 대로
        public void Do(params string[] a)
        {
            lock (gate) if (h != IntPtr.Zero) { Send(a); return; } else if (ended) return;
            ThreadPool.QueueUserWorkItem(delegate { lock (gate) { while (h == IntPtr.Zero && !ended) Monitor.Wait(gate); if (h != IntPtr.Zero) Send(a); } });
        }
        public void Set(string name, string value) { Do("set", name, value); }
        void Send(string[] a)
        {
            var p = new IntPtr[a.Length + 1]; try { for (int i = 0; i < a.Length; i++) { var b = U(a[i]); p[i] = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p[i], b.Length); } mpv_command_async(h, 0, p); } finally { foreach (var x in p) if (x != IntPtr.Zero) Marshal.FreeHGlobal(x); }
        }
        static int Set(IntPtr m, string k, string v) { return mpv_set_option_string(m, U(k), U(v)); }
        static byte[] U(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
        static string Str(IntPtr p) { if (p == IntPtr.Zero) return null; int n = 0; while (Marshal.ReadByte(p, n) != 0) n++; var b = new byte[n]; Marshal.Copy(p, b, 0, n); return Encoding.UTF8.GetString(b); }

        [StructLayout(LayoutKind.Sequential)] struct Event { public int id, error; public ulong user; public IntPtr data; }
        [StructLayout(LayoutKind.Sequential)] struct Prop { public IntPtr name; public int format; public IntPtr data; }
        const string L = "libmpv-2.dll"; const CallingConvention C = CallingConvention.Cdecl;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string f);
        [DllImport(L, CallingConvention = C)] static extern IntPtr mpv_create();
        [DllImport(L, CallingConvention = C)] static extern int mpv_initialize(IntPtr h);
        [DllImport(L, CallingConvention = C)] static extern void mpv_terminate_destroy(IntPtr h);
        [DllImport(L, CallingConvention = C)] static extern int mpv_set_option_string(IntPtr h, byte[] k, byte[] v);
        [DllImport(L, CallingConvention = C)] static extern int mpv_command_async(IntPtr h, ulong id, IntPtr[] args);
        [DllImport(L, CallingConvention = C)] static extern int mpv_observe_property(IntPtr h, ulong id, byte[] name, int format);
        [DllImport(L, CallingConvention = C)] static extern IntPtr mpv_wait_event(IntPtr h, double timeout);
    }
}
