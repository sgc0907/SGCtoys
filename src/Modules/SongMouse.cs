// 독 옆 곡 정보를 리모컨처럼: 그 위에서 휠을 굴리면 곡이 넘어가고 휠 버튼을 누르면 재생하거나 멈춘다.
// 화면 왼쪽 아래 구석까지 같은 자리로 쳐서, 조준하지 않고 마우스를 구석으로 던져도 된다. 마우스 훅 스레드에서 불린다.
using System;
using System.Drawing;

namespace SGCtoys
{
    static class SongMouse
    {
        static readonly object gate = new object(); static Rectangle corner; public static Rectangle Corner { get { lock (gate) return corner; } set { lock (gate) corner = value; } } static Rectangle plate; public static Rectangle Plate { get { lock (gate) return plate; } set { lock (gate) plate = value; } } // 판과 화면 구석 사이의 빈틈까지
        static Rectangle idle; public static Rectangle Idle { get { lock (gate) return idle; } set { lock (gate) idle = value; } } static uint tapAt; static int tapX, tapY; [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDoubleClickTime(); // 곡이 없어 비어 있는 자리
        const uint Quiet = 250; // 휠이 이만큼(ms) 쉬어야 다음 곡으로 또 넘긴다. 세게 굴려도 한 곡만 넘어가게
        static uint last; static bool spent, midHeld, leftHeld; static int turn;

        // 여기서 처리했으면 true. under는 마우스 아래 창이고, 볼 필요가 있을 때만 부른다
        public static bool Take(int msg, int x, int y, int delta, uint time, Func<IntPtr> under)
        {
            if (msg == 0x208) { bool h = midHeld; midHeld = false; return h; }
            if (msg == 0x202) { if (!leftHeld) return false; leftHeld = false; if (Corner.Contains(x, y)) Do(3); return true; }
            if (msg == 0x207 && Settings.Current.SongMouse && Idle.Contains(x, y))
            {
                if (!Bottom(under())) return false; midHeld = true; if (tapAt != 0 && time - tapAt <= GetDoubleClickTime() + 100 && Math.Abs(x - tapX) < 16 && Math.Abs(y - tapY) < 16) { tapAt = 0; Do(4); } else { tapAt = time; tapX = x; tapY = y; } return true;
            }
            var c = Corner; if (c.IsEmpty || !Settings.Current.SongMouse) return false; bool near = c.Contains(x, y); if (!near && msg == 0x201) return false;
            var w = under(); bool mine = Array.IndexOf(DockModule.SongWindows, w) >= 0 || (w != IntPtr.Zero && w == DockModule.SongPane); if (msg == 0x201 && Plate.Contains(x, y)) return false; /*판 위는 판이 직접 받는다. 둘레의 그림자도 우리 창이라 구석 클릭은 여기서 받아야 한다*/ if (!mine && !(near && Bottom(w))) return false; // 다른 창이 덮고 있으면 건드리지 않는다
            if (msg == 0x201) { leftHeld = true; return true; } if (msg == 0x207) { midHeld = true; Do(1); return true; }
            if (time - last > Quiet) { spent = false; turn = 0; } last = time; if (spent) return true; turn += delta; if (Math.Abs(turn) >= 120) { spent = true; Do(turn < 0 ? 2 : 0); } return true;
        }
        // 어디든 눌린 자리. 노래 창이 커져 있고 그 바깥이면 바로 작아진다. 클릭은 가로채지 않는다
        public static void Clicked(int x, int y) { var a = SgcApp.Instance; if (a == null) return; if (a.Song != null) a.Song.Clicked(new Point(x, y)); if (a.Find != null) a.Find.Clicked(new Point(x, y)); }
        static bool Bottom(IntPtr w) { string n = Win.ClassName(w); return n == "Progman" || n == "WorkerW" || n == "Shell_TrayWnd"; }
        static void Do(int what) { var a = SgcApp.Instance; if (a != null && a.Song != null) a.Song.Mouse(what); }
    }
}
