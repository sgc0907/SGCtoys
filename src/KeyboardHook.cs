// 모든 모듈이 같이 쓰는 저수준 키보드 훅 하나.
// 등록 순서대로 모듈에 키를 넘기고, 처음 처리한(true를 돌려준) 모듈이 키를 삼킨다.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SGCtoys
{
    interface IModule
    {
        string Id { get; }
        string Name { get; }
        bool Enabled { get; }
        void SetEnabled(bool on);
    }

    interface IKeyModule : IModule
    {
        // excludedForeground: 제외 목록의 프로그램이 앞에 있는지
        // true를 돌려주면 키를 삼킨다. 콜백 안이므로 무거운 작업은 Worker나 BeginInvoke로 넘길 것.
        bool OnKey(int vk, bool up, bool excludedForeground);
    }

    static class KeyboardHook
    {
        static readonly List<IKeyModule> modules = new List<IKeyModule>();
        static Native.LowLevelKeyboardProc proc; // GC 방지
        static IntPtr hook = IntPtr.Zero;

        static IntPtr lastFg = IntPtr.Zero;
        static bool lastFgExcluded;

        public static void Register(IKeyModule m) { modules.Add(m); }

        // UI 스레드에서 호출 (훅 콜백은 이 스레드의 메시지 루프에서 돈다)
        public static bool Install()
        {
            proc = Callback;
            hook = Native.SetWindowsHookEx(13 /*WH_KEYBOARD_LL*/, proc, Native.GetModuleHandle(null), 0);
            return hook != IntPtr.Zero;
        }

        public static void Uninstall()
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }

        // 제외 목록이 바뀌면 캐시를 비운다
        public static void InvalidateExclusion() { lastFg = IntPtr.Zero; }

        public static bool IsExcludedForeground()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == lastFg) return lastFgExcluded;
            lastFg = fg;
            string name = Win.ProcessName(fg);
            lastFgExcluded = false;
            foreach (var p in Settings.Current.ExcludedProcesses)
                if (string.Equals(p, name, StringComparison.OrdinalIgnoreCase)) { lastFgExcluded = true; break; }
            return lastFgExcluded;
        }

        static IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode < 0) return Native.CallNextHookEx(hook, nCode, wParam, lParam);
            var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
            if (k.dwExtraInfo == Out.Marker) return Native.CallNextHookEx(hook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            bool up = msg == 0x0101 || msg == 0x0105; // WM_KEYUP, WM_SYSKEYUP
            int vk = (int)k.vkCode;
            bool excluded = IsExcludedForeground();

            foreach (var m in modules)
            {
                if (!m.Enabled) continue;
                bool handled;
                try { handled = m.OnKey(vk, up, excluded); }
                catch { handled = false; }
                if (handled) return (IntPtr)1;
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }
    }
}
