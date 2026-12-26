// 공용 Win32 선언, 가상 키 코드, 창 조작, 키 출력
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SGCtoys
{
    static class VK
    {
        public const int BACK = 0x08, RETURN = 0x0D, CAPITAL = 0x14, ESCAPE = 0x1B,
            PRIOR = 0x21, NEXT = 0x22, END = 0x23, HOME = 0x24,
            LEFT = 0x25, UP = 0x26, RIGHT = 0x27, DOWN = 0x28,
            INSERT = 0x2D, DELETE = 0x2E, LWIN = 0x5B, RWIN = 0x5C, F10 = 0x79,
            LSHIFT = 0xA0, RSHIFT = 0xA1, LCONTROL = 0xA2, RCONTROL = 0xA3, LMENU = 0xA4, RMENU = 0xA5,
            VOLUME_MUTE = 0xAD, VOLUME_DOWN = 0xAE, VOLUME_UP = 0xAF,
            OEM_PLUS = 0xBB, OEM_COMMA = 0xBC, OEM_MINUS = 0xBD, OEM_PERIOD = 0xBE, OEM_3 = 0xC0;
    }

    static class Native
    {
        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObj, int idChild, uint thread, uint time);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public InputUnion u; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int l, t, r, b; }

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize; public uint flags;
            public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern short VkKeyScan(char ch);
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG msg, IntPtr hWnd, uint min, uint max, uint remove);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc fn, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool altTab);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder sb, ref int size);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    }

    // 창 찾기/조작 (AHK의 WinExist/WinActivate/WinMinimize 동작을 따름)
    static class Win
    {
        public static Func<IntPtr, bool> ByExe(string exe)
        {
            return h => string.Equals(ProcessName(h), exe, StringComparison.OrdinalIgnoreCase);
        }

        // AHK 기본 SetTitleMatchMode 1: 제목이 해당 문자열로 시작
        public static Func<IntPtr, bool> ByTitle(string prefix)
        {
            return h => Title(h).StartsWith(prefix, StringComparison.Ordinal);
        }

        public static Func<IntPtr, bool> ByClass(string cls)
        {
            return h => ClassName(h) == cls;
        }

        // 보이는 최상위 창을 Z순서대로 (DetectHiddenWindows Off)
        public static List<IntPtr> Find(Func<IntPtr, bool> crit)
        {
            var list = new List<IntPtr>();
            Native.EnumWindows((h, l) =>
            {
                if (Native.IsWindowVisible(h) && crit(h)) list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static bool Matches(IntPtr h, Func<IntPtr, bool> crit)
        {
            return h != IntPtr.Zero && Native.IsWindowVisible(h) && crit(h);
        }

        public static string ProcessName(IntPtr h)
        {
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return "";
            IntPtr p = Native.OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
            if (p == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (!Native.QueryFullProcessImageName(p, 0, sb, ref size)) return "";
                return System.IO.Path.GetFileName(sb.ToString());
            }
            finally { Native.CloseHandle(p); }
        }

        public static string Title(IntPtr h)
        {
            var sb = new StringBuilder(512);
            Native.GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        public static string ClassName(IntPtr h)
        {
            if (h == IntPtr.Zero) return "";
            var sb = new StringBuilder(256);
            Native.GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        public static bool IsMinimized(IntPtr h) { return Native.IsIconic(h); }

        public static void Minimize(IntPtr h) { if (h != IntPtr.Zero) Native.ShowWindow(h, 6 /*SW_MINIMIZE*/); }

        public static void Restore(IntPtr h) { Native.ShowWindow(h, 9 /*SW_RESTORE*/); }

        public static void Close(IntPtr h) { if (h != IntPtr.Zero) Native.PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero); }

        public static void Activate(IntPtr h)
        {
            if (h == IntPtr.Zero) return;
            if (Native.IsIconic(h)) Restore(h);
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == h) return;

            uint dummy;
            uint fgThread = Native.GetWindowThreadProcessId(fg, out dummy);
            uint me = Native.GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && Native.AttachThreadInput(me, fgThread, true);
            Native.SetForegroundWindow(h);
            Native.BringWindowToTop(h);
            if (attached) Native.AttachThreadInput(me, fgThread, false);

            if (Native.GetForegroundWindow() != h)
                Native.SwitchToThisWindow(h, true);
        }
    }

    // 키 출력 (SendInput). 모든 자체 입력에 Marker를 달아 공유 훅이 다시 처리하지 않게 한다.
    static class Out
    {
        public static readonly IntPtr Marker = (IntPtr)0x53474354; // "SGCT"

        static readonly HashSet<int> Extended = new HashSet<int>
        {
            VK.LEFT, VK.RIGHT, VK.UP, VK.DOWN, VK.HOME, VK.END, VK.PRIOR, VK.NEXT,
            VK.INSERT, VK.DELETE, VK.RCONTROL, VK.RMENU,
        };

        public static bool Down(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        public static void Key(int vk, bool up)
        {
            var input = new Native.INPUT();
            input.type = 1; // INPUT_KEYBOARD
            input.u.ki.wVk = (ushort)vk;
            input.u.ki.wScan = (ushort)Native.MapVirtualKey((uint)vk, 0);
            input.u.ki.dwFlags = (up ? 0x0002u : 0u) | (Extended.Contains(vk) ? 0x0001u : 0u);
            input.u.ki.dwExtraInfo = Marker;
            Native.SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        public static void Tap(int vk) { Key(vk, false); Key(vk, true); }

        public static void Combo(int mod, int vk) { Key(mod, false); Tap(vk); Key(mod, true); }

        // 문자 하나 입력 (필요하면 Shift 사용, 이미 Shift를 누르고 있으면 그대로)
        public static void Char(char c)
        {
            short r = Native.VkKeyScan(c);
            if (r == -1) return;
            int vk = r & 0xFF;
            bool needShift = (r & 0x100) != 0;
            bool shiftHeld = Down(VK.LSHIFT) || Down(VK.RSHIFT);
            if (needShift && !shiftHeld) Key(VK.LSHIFT, false);
            Tap(vk);
            if (needShift && !shiftHeld) Key(VK.LSHIFT, true);
        }

        public static void Text(string s) { foreach (char c in s) Char(c); }

        // 그사이 손을 뗐으면 되돌리지 않는다. 되돌리면 Shift가 눌린 채로 남는다
        static void Back(int vk, bool was)
        {
            if (!was || !KeyboardHook.Held(vk)) return;
            Key(vk, false); if (!KeyboardHook.Held(vk)) Key(vk, true);
        }

        public static void WithoutShift(Action a)
        {
            bool l = Down(VK.LSHIFT), r = Down(VK.RSHIFT);
            if (l) Key(VK.LSHIFT, true);
            if (r) Key(VK.RSHIFT, true);
            a();
            Back(VK.LSHIFT, l); Back(VK.RSHIFT, r);
        }
    }

    // 훅 콜백에서 무거운 작업을 빼내는 작업 스레드 (LL 훅 타임아웃 방지)
    static class Worker
    {
        static readonly System.Collections.Concurrent.BlockingCollection<Action> queue =
            new System.Collections.Concurrent.BlockingCollection<Action>();

        public static void Start()
        {
            var t = new Thread(() =>
            {
                Native.MSG msg;
                Native.PeekMessage(out msg, IntPtr.Zero, 0, 0, 0); // AttachThreadInput용 메시지 큐 생성
                foreach (var a in queue.GetConsumingEnumerable())
                {
                    try { a(); } catch { }
                }
            });
            t.IsBackground = true;
            t.Name = "SGCtoysWorker";
            t.Start();
        }

        public static void Enqueue(Action a) { queue.Add(a); }
    }
}
