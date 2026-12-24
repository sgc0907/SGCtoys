// 관리자 권한 창이 앞에 있으면 Windows는 보통 권한인 SGCtoys에 키를 주지 않는다. 그때만 이 도우미가 정해 둔 단축키를 대신 받아 알려 준다.
// 글자 키는 받지 않는다: F키이거나 Ctrl·Alt가 들어간 것만, 많아야 8개. 다른 키는 보지도 적지도 않고 그대로 보낸다. 보통 창 앞에서는 훅을 걸지 않는다.
// 색인 프로세스는 메모리를 정리할 때 멈칫할 수 있어서 따로 뜬 프로세스에서 돈다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using SGCtoys;

namespace SGCfind
{
    static class Keys
    {
        class Hot { public byte Id, Vk, Mods; } class Set { public Hot[] Hots; public HashSet<string> Skip; public uint Client; public Stream To; }
        static volatile Set now; static IntPtr hook; static byte held; static Proc proc; static Ev ev; static uint loop; static readonly AutoResetEvent go = new AutoResetEvent(false); static readonly Queue<KeyValuePair<Set, Hot>> todo = new Queue<KeyValuePair<Set, Hot>>();
        const byte Close = 255;

        // 색인 프로세스가 부른다: 꺼지면 다시 켠다
        public static void Keep(string sid) { new Thread(() => { while (true) { try { using (var p = Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--keys " + sid + " " + Process.GetCurrentProcess().Id) { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(); } catch (Exception) { } Thread.Sleep(5000); } }) { IsBackground = true }.Start(); }

        public static void Run(string sid, int parent)
        {
            new Thread(() => { try { using (var p = Process.GetProcessById(parent)) p.WaitForExit(); } catch (Exception) { } Environment.Exit(0); }) { IsBackground = true }.Start();
            loop = GetCurrentThreadId(); proc = Hook; ev = delegate { Look(); }; SetWinEventHook(3, 3, IntPtr.Zero, ev, 0, 0, 0); new Thread(Tell) { IsBackground = true }.Start(); new Thread(() => Listen(sid)) { IsBackground = true }.Start();
            MSG m; while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { if (m.msg == 0x8001) Look(); DispatchMessage(ref m); }
        }
        // 앞 창이 관리자 권한일 때만 훅을 건다
        static void Look()
        {
            var s = now; var f = GetForegroundWindow(); bool on = s != null && Elevated.Window(f) && !s.Skip.Contains(Name(f)); if (on == (hook != IntPtr.Zero)) return;
            if (on) hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0); else { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; held = 0; }
        }
        static string Name(IntPtr w) { uint pid; GetWindowThreadProcessId(w, out pid); try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName.ToLowerInvariant() + ".exe"; } catch (Exception) { return ""; } }
        static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
        static IntPtr Hook(int n, IntPtr w, IntPtr l)
        {
            var s = now; if (n < 0 || s == null) return CallNextHookEx(IntPtr.Zero, n, w, l); int vk = Marshal.ReadInt32(l), msg = (int)w; if ((Marshal.ReadInt32(l, 8) & 2) != 0) return CallNextHookEx(IntPtr.Zero, n, w, l); // 권한이 낮은 프로그램이 만든 키로는 움직이지 않는다
            if (msg == 0x101 || msg == 0x105) { if (held != 0 && vk == held) { held = 0; return (IntPtr)1; } return CallNextHookEx(IntPtr.Zero, n, w, l); } if (held != 0 && vk == held) return (IntPtr)1; Hot hit = null; foreach (var h in s.Hots) if (h.Vk == vk) { hit = h; int m = (Down(0x11) ? 1 : 0) | (Down(0x12) ? 2 : 0) | (Down(0x10) ? 4 : 0); if (h.Mods == m && !Down(0x5B) && !Down(0x5C)) break; hit = null; }
            if (hit == null) return CallNextHookEx(IntPtr.Zero, n, w, l); held = hit.Vk; lock (todo) if (todo.Count < 8) todo.Enqueue(new KeyValuePair<Set, Hot>(s, hit)); go.Set(); return (IntPtr)1;
        }
        static void Tell()
        {
            while (true)
            {
                go.WaitOne(); while (true)
                {
                    KeyValuePair<Set, Hot> x; lock (todo) { if (todo.Count == 0) break; x = todo.Dequeue(); }
                    try { keybd_event(0xE8, 0, 0, IntPtr.Zero); keybd_event(0xE8, 0, 2, IntPtr.Zero); if (x.Value.Id == Close) { var f = GetForegroundWindow(); if (Elevated.Window(f)) PostMessage(f, 0x112, (IntPtr)0xF060, IntPtr.Zero); continue; } AllowSetForegroundWindow(x.Key.Client); x.Key.To.WriteByte(x.Value.Id); x.Key.To.Flush(); } catch (Exception) { } // 0xE8: Alt를 뗄 때 메뉴가 열리지 않게
                }
            }
        }
        // SGCtoys 하나와 이어진다. 끊기면 단축키를 잊고 다음을 기다린다
        static void Listen(string sid)
        {
            bool first = true; while (true) try
                {
                    using (var p = Program.Open(@"\\.\pipe\SGCtoys.Keys", sid, first))
                    {
                        first = false; p.WaitForConnection(); var r = new BinaryReader(p, Encoding.UTF8); var s = new Set { To = p, Skip = new HashSet<string>() }; GetNamedPipeClientProcessId(p.SafePipeHandle, out s.Client); int n = r.ReadByte(); var l = new List<Hot>(); for (int i = 0; i < n; i++) { var h = new Hot { Id = r.ReadByte(), Vk = r.ReadByte(), Mods = r.ReadByte() }; if (l.Count < 8 && ((h.Mods & 3) != 0 || h.Vk >= 0x70 && h.Vk <= 0x87)) l.Add(h); }
                        int k = r.ReadByte(); for (int i = 0; i < k; i++) s.Skip.Add(r.ReadString().ToLowerInvariant()); s.Hots = l.ToArray(); now = s; PostThreadMessage(loop, 0x8001, IntPtr.Zero, IntPtr.Zero); try { while (p.ReadByte() >= 0) { } } finally { now = null; PostThreadMessage(loop, 0x8001, IntPtr.Zero, IntPtr.Zero); }
                    }
                }
                catch (Exception) { Thread.Sleep(200); }
        }
        delegate IntPtr Proc(int n, IntPtr w, IntPtr l); delegate void Ev(IntPtr h, uint e, IntPtr w, int o, int c, uint t, uint ms); [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint msg; public IntPtr w, l; public uint t; public int x, y; }
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, Ev f, uint p, uint t, uint fl); [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc f, IntPtr m, uint t); [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h); [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b); [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m); [DllImport("user32.dll")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k); [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e); [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint p); [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId(); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n); [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle h, out uint p);
    }
}
