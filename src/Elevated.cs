// 어떤 창이 관리자 권한 프로그램의 것인지. SGCtoys와 도우미(find/)가 같이 쓴다
using System;
using System.Runtime.InteropServices;

namespace SGCtoys
{
    static class Elevated
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid); [DllImport("user32.dll")] static extern bool GetCursorPos(out P p); [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P p);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint p); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr h, uint a, out IntPtr t); [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr t, int c, out int v, int n, out int r);
        [StructLayout(LayoutKind.Sequential)] struct P { public int X, Y; }
        static bool Pid(uint pid)
        {
            var h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return true; // 들여다볼 수 없으면 우리보다 권한이 높은 것
            try { IntPtr t; if (!OpenProcessToken(h, 8, out t)) return true; int v, r; bool ok = GetTokenInformation(t, 20, out v, 4, out r); CloseHandle(t); return !ok || v != 0; } finally { CloseHandle(h); }
        }
        public static bool Window(IntPtr w) { uint pid; if (w == IntPtr.Zero) return false; GetWindowThreadProcessId(w, out pid); return pid != 0 && Pid(pid); }
        static readonly bool self = Pid((uint)System.Diagnostics.Process.GetCurrentProcess().Id);
        // 지금 들어오는 입력을 Windows가 우리 훅에 주지 않는 상황인지 (관리자 창, 잠금 화면, 관리자 승인 창)
        public static bool Blind() { if (self) return false; var f = GetForegroundWindow(); P p; return f == IntPtr.Zero || Window(f) || (GetCursorPos(out p) && Window(WindowFromPoint(p))); }
    }
}
