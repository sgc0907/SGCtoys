// TaskbarTweaks: Windhawk 모드 두 개를 옮긴 것
// - taskbar-volume-control: 작업 표시줄 위에서 휠을 굴리면 음량 조절 (SGCtoys 볼륨 표시창 사용)
// - taskbar-button-click: 작업 표시줄 앱 버튼을 가운데 클릭하면 그 창 닫기
//   (점프 목록을 열고 맨 아래 "창 닫기/모든 창 닫기"를 고르는 방식. 실행 중인 앱 버튼에서만 동작)
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace SGCtoys
{
    class TaskbarTweaksModule : IModule
    {
        public string Id { get { return "TaskbarTweaks"; } }
        public string Name { get { return "TaskbarTweaks"; } }
        public bool Enabled { get; private set; }

        const int WH_MOUSE_LL = 14, WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_MOUSEWHEEL = 0x20A;
        readonly VolumeOsdModule volume;
        IntPtr hook;
        HookProc proc;
        bool middleSwallowed;
        int wheelAcc;

        public TaskbarTweaksModule(VolumeOsdModule volume) { this.volume = volume; }

        public void SetEnabled(bool on)
        {
            if (on == Enabled) return;
            Enabled = on;
            if (on)
            {
                proc = Callback;
                HookThread.Invoke(() => { hook = SetWindowsHookEx(WH_MOUSE_LL, proc, Native.GetModuleHandle(null), 0); }); // 전용 훅 스레드
                if (!timerStarted) { timerStarted = true; HookThread.Every(20000, Reattach); } // 떼인 훅 되살리기 (KeyboardHook과 같은 이유)
            }
            else if (hook != IntPtr.Zero) { var h = hook; hook = IntPtr.Zero; HookThread.Invoke(() => UnhookWindowsHookEx(h)); }
        }

        bool timerStarted;
        void Reattach()
        {
            if (hook == IntPtr.Zero) return;
            var fresh = SetWindowsHookEx(WH_MOUSE_LL, proc, Native.GetModuleHandle(null), 0);
            if (fresh == IntPtr.Zero) return;
            var old = hook; hook = fresh;
            UnhookWindowsHookEx(old);
        }

        IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                int msg = wParam.ToInt32();
                if (m.dwExtraInfo != Out.Marker)
                {
                    if (msg == WM_MOUSEWHEEL && Settings.Current.TaskbarWheelVolume && OverTaskbar(m.pt))
                    {
                        // 고해상도 휠은 120보다 작게 여러 번 오므로 모아서 한 칸씩
                        wheelAcc += (short)(m.mouseData >> 16);
                        int steps = wheelAcc / 120;
                        if (steps != 0) { wheelAcc -= steps * 120; volume.Step(steps); }
                        return (IntPtr)1;
                    }
                    if (Settings.Current.TaskbarMiddleClose)
                    {
                        if (msg == WM_MBUTTONDOWN && OverTaskbar(m.pt)) { middleSwallowed = true; return (IntPtr)1; }
                        if (msg == WM_MBUTTONUP && middleSwallowed)
                        {
                            middleSwallowed = false;
                            var pt = m.pt;
                            Worker.Enqueue(() => CloseAt(pt));
                            return (IntPtr)1;
                        }
                    }
                }
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        static bool OverTaskbar(POINT pt)
        {
            IntPtr h = WindowFromPoint(pt);
            if (h == IntPtr.Zero) return false;
            string c = Win.ClassName(GetAncestor(h, 2 /*GA_ROOT*/));
            return c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        // 작업 스레드: 실행 중인 앱 버튼인지 확인 → 오른쪽 클릭으로 점프 목록 → 맨 아래 "창 닫기"
        static void CloseAt(POINT pt)
        {
            bool isRunningButton = false;
            try
            {
                var el = AutomationElement.FromPoint(new System.Windows.Point(pt.X, pt.Y));
                string cls = el.Current.ClassName ?? "", name = el.Current.Name ?? "";
                // Windows 11: Taskbar.TaskListButtonAutomationPeer, 이름에 "실행 중인 창 N개" / "N running window"
                isRunningButton = cls.Contains("TaskListButton") && (name.Contains("실행 중") || name.IndexOf("running", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch { }
            if (!isRunningButton)
            {
                // 앱 버튼이 아니면 원래 가운데 클릭을 그대로 돌려준다
                MouseAt(pt, 0x0020, 0x0040);
                return;
            }
            MouseAt(pt, 0x0008, 0x0010); // 오른쪽 클릭
            Thread.Sleep(350);           // 점프 목록이 뜰 때까지
            Out.Tap(VK.UP);               // 맨 아래 항목 = 창 닫기 / 모든 창 닫기
            Thread.Sleep(40);
            Out.Tap(VK.RETURN);
        }

        static void MouseAt(POINT pt, uint down, uint up)
        {
            var inputs = new Native.INPUT[2];
            inputs[0].type = 0; inputs[0].u.mi.dwFlags = down; inputs[0].u.mi.dwExtraInfo = Out.Marker;
            inputs[1].type = 0; inputs[1].u.mi.dwFlags = up; inputs[1].u.mi.dwExtraInfo = Out.Marker;
            Native.SendInput(2, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }
        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr hMod, uint tid);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, int flags);
    }
}
