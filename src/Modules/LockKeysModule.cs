// LockFlyout: Caps·Num·Scroll Lock, Insert, 한/영이 바뀌면 볼륨 표시와 같은 자리에 잠깐 알려 준다. 키는 보기만 하고 삼키지 않는다.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SGCtoys
{
    class LockKeysModule : IKeyModule
    {
        public string Id { get { return "LockKeys"; } }
        public string Name { get { return "LockFlyout"; } }
        public bool Enabled { get; private set; }
        const int Hangul = 0x15; static readonly int[] keys = { VK.CAPITAL, 0x90, 0x91, 0x2D };
        readonly OsdForm osd; readonly bool[] last = new bool[4];
        public LockKeysModule(VolumeOsdModule v) { osd = v.Osd; } // 볼륨 표시와 창을 같이 써서 겹치지 않는다

        public void SetEnabled(bool on) // UI 스레드
        {
            if (on && !Enabled) for (int i = 0; i < 4; i++) last[i] = (Native.GetKeyState(keys[i]) & 1) != 0;
            Enabled = on;
        }
        public bool OnKey(int vk, bool up, bool excluded)
        {
            if (up || excluded) return false; int i = Array.IndexOf(keys, vk); if (i < 0 && vk != Hangul) return false; var s = Settings.Current;
            if (!(vk == Hangul ? s.LockKeyHangul : i == 0 ? s.LockKeyCaps : i == 1 ? s.LockKeyNum : i == 2 ? s.LockKeyScroll : s.LockKeyInsert)) return false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(50); // 훅은 상태가 바뀌기 전에 불린다
                int han = vk == Hangul ? HangulState() : -1; if (vk == Hangul && han < 0) return;
                try { osd.BeginInvoke((Action)(() => { if (Enabled) Show(vk, i, han); })); } catch (InvalidOperationException) { }
            });
            return false;
        }
        void Show(int vk, int i, int han)
        {
            if (SongUi.FullScreen()) return;
            if (vk == Hangul) { osd.ShowNote(han == 1 ? "가" : "A", han == 1 ? "한글" : "영문", true, false); return; }
            bool on = (Native.GetKeyState(vk) & 1) != 0; if (on == last[i]) return; // 누르고 있거나 KeyLayer가 CapsLock을 가져간 때
            last[i] = on; if (i == 3) osd.ShowNote("\uE70F", on ? "겹쳐쓰기" : "끼워넣기", on, true); else osd.ShowNote(on ? "\uE72E" : "\uE785", (i == 0 ? "Caps Lock" : i == 1 ? "Num Lock" : "Scroll Lock") + (on ? " 켜짐" : " 꺼짐"), on, true);
        }
        // 1 한글, 0 영문, -1 알 수 없음
        public static int HangulState()
        {
            uint pid; var fg = Native.GetForegroundWindow(); uint tid = Native.GetWindowThreadProcessId(fg, out pid); var gi = new Native.GUITHREADINFO(); gi.cbSize = Marshal.SizeOf(gi);
            var w = Native.GetGUIThreadInfo(tid, ref gi) && gi.hwndFocus != IntPtr.Zero ? gi.hwndFocus : fg; if (((long)GetKeyboardLayout(tid) & 0xFFFF) != 0x412) return -1;
            var ime = ImmGetDefaultIMEWnd(w); IntPtr r; if (ime == IntPtr.Zero || SendMessageTimeout(ime, 0x283, (IntPtr)1, IntPtr.Zero, 2, 200, out r) == IntPtr.Zero) return -1; return (int)((long)r & 1);
        }
        [DllImport("imm32.dll")] static extern IntPtr ImmGetDefaultIMEWnd(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint tid);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr r);
    }
}
