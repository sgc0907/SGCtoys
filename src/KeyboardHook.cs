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

    // 저수준 키보드·마우스 훅 전용 스레드 (가장 높은 우선순위, 자체 메시지 루프)
    static class HookThread
    {
        static System.Windows.Forms.Control invoker;
        static readonly System.Threading.ManualResetEvent ready = new System.Threading.ManualResetEvent(false);

        public static void Start()
        {
            if (invoker != null) return;
            var t = new System.Threading.Thread(() =>
            {
                invoker = new System.Windows.Forms.Control();
                invoker.CreateControl();
                var h = invoker.Handle;
                ready.Set();
                System.Windows.Forms.Application.Run();
            });
            t.IsBackground = true;
            t.Priority = System.Threading.ThreadPriority.Highest;
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.Name = "SGCtoys hooks";
            t.Start();
            ready.WaitOne();
        }

        // 훅 스레드에서 주기적으로 실행
        public static void Every(int ms, Action a)
        {
            Invoke(() => { var t = new System.Windows.Forms.Timer { Interval = ms }; t.Tick += delegate { try { a(); } catch { } }; t.Start(); });
        }

        // 훅 스레드에서 실행하고 끝날 때까지 기다림 (SetWindowsHookEx는 루프가 도는 스레드에서 불러야 함)
        public static void Invoke(Action a)
        {
            Start();
            invoker.Invoke(a);
        }
    }

    static class KeyboardHook
    {
        static readonly List<IKeyModule> modules = new List<IKeyModule>();
        static Native.LowLevelKeyboardProc proc; // GC 방지
        static IntPtr hook = IntPtr.Zero;

        static IntPtr lastFg = IntPtr.Zero;
        static bool lastFgExcluded;

        public static void Register(IKeyModule m) { modules.Add(m); }

        // 훅은 전용 스레드(HookThread)에 건다: 콜백이 그 스레드의 메시지 루프에서 돌므로
        // 화면 그리기·캡처 등으로 UI 스레드가 바빠도 키 입력이 늦어지거나 Windows가 훅을 떼어 버리지 않는다.
        public static bool Install()
        {
            proc = Callback;
            HookThread.Invoke(() => { hook = Native.SetWindowsHookEx(13 /*WH_KEYBOARD_LL*/, proc, Native.GetModuleHandle(null), 0); });
            HookThread.Every(20000, Reattach);
            return hook != IntPtr.Zero;
        }

        // Windows는 훅 콜백이 제한 시간(LowLevelHooksTimeout)을 넘기면 알리지 않고 훅을 떼어 버린다 (부팅 직후 부하가 클 때 자주).
        // 떼였는지 알 방법이 없으므로 주기적으로 새로 걸고 예전 것을 푼다 → F1·KeyLayer가 어느 순간 죽은 채로 남지 않음.
        static void Reattach()
        {
            if (hook == IntPtr.Zero) return;
            var fresh = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0);
            if (fresh == IntPtr.Zero) return;
            var old = hook; hook = fresh;
            Native.UnhookWindowsHookEx(old);
        }

        public static void Uninstall()
        {
            var h = hook; hook = IntPtr.Zero;
            if (h != IntPtr.Zero) HookThread.Invoke(() => Native.UnhookWindowsHookEx(h));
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
