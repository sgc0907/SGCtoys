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

        // 훅이 살아 있는지 감시: Windows의 마지막 입력 시각(GetLastInputInfo)이 우리 훅이 본 마지막 이벤트보다 뒤면
        // 그 입력이 우리 훅을 거치지 않은 것 = 훅이 떼인 것 → 등록된 다시 걸기를 실행. 0.025초마다 확인(가벼움).
        static readonly System.Collections.Generic.List<Action> reattach = new System.Collections.Generic.List<Action>();
        static uint lastSeen = (uint)Environment.TickCount, seenBefore;
        static int missed;
        public static int Reattached;
        public static void Seen(uint time) { lastSeen = time; }
        delegate IntPtr MouseProc(int n, IntPtr w, IntPtr l);
        static MouseProc watchProc; static IntPtr watch;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, MouseProc fn, IntPtr hMod, uint tid);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        public static void OnDead(Action a)
        {
            Invoke(() =>
            {
                reattach.Add(a);
                if (reattach.Count > 1) return;
                // 마우스 입력도 "봤다"고 기록하는 감시용 마우스 훅 (작업 표시줄 기능을 꺼도 감시가 맞도록)
                watchProc = (n, w, l) => { if (n >= 0) { Seen((uint)System.Runtime.InteropServices.Marshal.ReadInt32(l, 16)); int m = w.ToInt32(); if (m == 0x201 || m == 0x204 || m == 0x207) SongMouse.Clicked(System.Runtime.InteropServices.Marshal.ReadInt32(l), System.Runtime.InteropServices.Marshal.ReadInt32(l, 4)); } return CallNextHookEx(IntPtr.Zero, n, w, l); };
                watch = SetWindowsHookEx(14 /*WH_MOUSE_LL*/, watchProc, Native.GetModuleHandle(null), 0);
                reattach.Add(() => { var f = SetWindowsHookEx(14, watchProc, Native.GetModuleHandle(null), 0); if (f != IntPtr.Zero) { var o = watch; watch = f; UnhookWindowsHookEx(o); } });
                var t = new System.Windows.Forms.Timer { Interval = 25 };
                t.Tick += delegate
                {
                    var li = new LASTINPUTINFO { cbSize = 8 };
                    if (!GetLastInputInfo(ref li)) return;
                    if ((int)(li.dwTime - lastSeen) > 0) missed = lastSeen == seenBefore ? missed + 1 : 1; else missed = 0; seenBefore = lastSeen; // 그사이 하나라도 봤으면 훅은 살아 있고 조금 늦을 뿐
                    if (missed < 2) return; // 콜백이 막 도는 중일 수 있어 두 번 연속일 때만
                    missed = 0; lastSeen = li.dwTime; if (Environment.TickCount - FarKeys.Fired < 1000 || Elevated.Blind()) return; Reattached++; // 관리자 창 앞에서는 다시 걸어도 받지 못한다
                    foreach (var r in reattach) { try { r(); } catch { } }
                    SgcApp.StartLog("hooks reattached (missed input)");
                };
                t.Start();
            });
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);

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
            HookThread.OnDead(Reattach);
            return hook != IntPtr.Zero;
        }

        // Windows는 훅 콜백이 제한 시간(LowLevelHooksTimeout)을 넘기면 알리지 않고 훅을 떼어 버린다 (부팅 직후 부하가 클 때 자주).
        // 떼였는지는 HookThread가 감시한다: Windows에 입력이 들어왔는데 우리 훅이 못 봤으면 0.05초 안에 다시 건다.
        // 새 훅과 예전 훅이 아주 잠깐 같이 걸려 같은 키가 두 번 올 수 있어, Callback에서 같은 이벤트는 처음 결과를 그대로 돌려준다.
        static void Reattach()
        {
            if (hook == IntPtr.Zero) return;
            var fresh = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0);
            if (fresh == IntPtr.Zero) return;
            var old = hook; hook = fresh;
            Native.UnhookWindowsHookEx(old);
        }

        // 시험용: Windows가 훅을 떼어 낸 상황을 흉내 (핸들 값은 남겨 둠 → 감시가 알아채고 다시 거는지)
        public static void SimulateDrop()
        {
            SgcApp.StartLog("test: keyboard hook dropped");
            HookThread.Invoke(() => Native.UnhookWindowsHookEx(hook));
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
            HookThread.Seen(k.time);
            if (k.dwExtraInfo == Out.Marker) return Native.CallNextHookEx(hook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            // 같은 이벤트가 두 훅으로 두 번 오면(다시 걸기 순간) 처음 결과를 그대로
            if (k.time == lastTime && k.vkCode == lastVk && k.flags == lastFlags && msg == lastMsg)
                return lastSwallowed ? (IntPtr)1 : Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
            lastTime = k.time; lastVk = k.vkCode; lastFlags = k.flags; lastMsg = msg;
            lastSwallowed = Decide(k, msg);
            return lastSwallowed ? (IntPtr)1 : Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        static readonly uint[] downAt = new uint[256]; static readonly uint repeatGap = (uint)((System.Windows.Forms.SystemInformation.KeyboardDelay + 1) * 250 + 150); static uint lastTime, lastVk, lastFlags; static int lastMsg; static bool lastSwallowed;

        // 손가락이 실제로 누르고 있는지 (우리가 만든 키는 빼고)
        public static bool Held(int vk) { return downAt[vk] != 0; }

        static bool Decide(Native.KBDLLHOOKSTRUCT k, int msg)
        {
            bool up = msg == 0x0101 || msg == 0x0105; // WM_KEYUP, WM_SYSKEYUP
            int vk = (int)k.vkCode;
            bool excluded = IsExcludedForeground();
            // 뗌을 놓치면(그사이 관리자 창이 앞에 오는 등) 모듈은 아직 눌린 줄 알고 다음 누름을 반복 입력으로 본다. 반복보다 오래 쉬었다 온 누름이면 먼저 뗀 것으로 알린다
            if (vk < 256) { uint was = downAt[vk]; downAt[vk] = up ? 0 : Math.Max(1, k.time); if (!up && was != 0 && k.time - was > repeatGap) foreach (var m in modules) if (m.Enabled) try { m.OnKey(vk, true, excluded); } catch { } }

            if (vk == 0x15 && !up) { var ime = DockIme.Key; if (ime != null) ime(); }
            foreach (var m in modules)
            {
                if (!m.Enabled) continue;
                bool handled;
                try { handled = m.OnKey(vk, up, excluded); }
                catch { handled = false; }
                if (handled) return true;
            }
            return false;
        }
    }
}
