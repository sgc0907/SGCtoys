// TalkDeck: 카카오톡 창 아래 광고를 가리고 그만큼 목록을 늘린다 (KakaoTalkAdBlock 대체).
// 카카오톡 프로그램이나 통신은 건드리지 않고 창 위치만 바꾼다. 끄면 원래대로 돌려 놓는다. 대화 내용은 읽지 않는다.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SGCtoys
{
    class TalkModule
    {
        const string Frame = "EVA_Window_Dblclk", Child = "EVA_ChildWindow"; const int MaxAd = 160;
        delegate void WinEvent(IntPtr hook, uint ev, IntPtr w, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string text);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent f, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        struct R { public int L, T, Rt, B; public int W { get { return Rt - L; } } public int H { get { return B - T; } } }

        public bool Enabled { get; private set; }
        readonly System.Windows.Forms.Timer look = new System.Windows.Forms.Timer { Interval = 3000 }; readonly WinEvent onEvent; readonly IntPtr[] hooks = new IntPtr[2];
        IntPtr main, view, slot, ad; int fixes; DateTime since;
        public TalkModule() { onEvent = Event; look.Tick += delegate { Look(); }; }

        public void SetEnabled(bool on)
        {
            if (on == Enabled) return; Enabled = on; if (on) { look.Start(); Look(); return; }
            look.Stop(); if (main != IntPtr.Zero && IsWindow(main)) Restore(); Drop();
        }

        void Look()
        {
            if (main != IntPtr.Zero && IsWindow(main) && IsWindow(view)) { Apply(); return; } Drop();
            for (var w = IntPtr.Zero; (w = FindWindowEx(IntPtr.Zero, w, Frame, null)) != IntPtr.Zero; )
                for (var c = IntPtr.Zero; (c = FindWindowEx(w, c, Child, null)) != IntPtr.Zero; )
                {
                    var s = new StringBuilder(32); if (GetWindowText(c, s, 32) == 0 || !s.ToString().StartsWith("OnlineMainView", StringComparison.Ordinal)) continue;
                    main = w; view = c; uint pid; GetWindowThreadProcessId(w, out pid);
                    hooks[0] = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, onEvent, pid, 0, 0); hooks[1] = SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, onEvent, pid, 0, 0); Apply(); return; // 창이 나타날 때와 움직일 때만 알려 준다
                }
        }
        void Drop() { for (int i = 0; i < hooks.Length; i++) if (hooks[i] != IntPtr.Zero) { UnhookWinEvent(hooks[i]); hooks[i] = IntPtr.Zero; } main = view = slot = ad = IntPtr.Zero; }
        void Event(IntPtr hook, uint ev, IntPtr w, int obj, int child, uint thread, uint time) { if (Enabled && obj == 0 && (w == main || w == view || w == slot || w == ad || ev == 0x8002)) Apply(); }

        // 광고 자리: 제목 없는 자식 창 가운데 카카오톡 창 바닥에 붙은 낮고 넓은 것
        bool FindSlot(R m, R v)
        {
            R r; if (slot != IntPtr.Zero && IsWindow(slot)) return GetWindowRect(slot, out r) && r.H > 0; slot = IntPtr.Zero;
            for (var c = IntPtr.Zero; (c = FindWindowEx(main, c, Child, null)) != IntPtr.Zero; )
                if (c != view && GetWindowText(c, new StringBuilder(8), 8) == 0 && GetWindowRect(c, out r) && r.H > 20 && r.H <= MaxAd && Math.Abs(r.W - v.W) <= 2 && Math.Abs(r.B - m.B) <= 4 && (r.T >= v.B - 2 || Math.Abs(r.B - v.B) <= 2)) { slot = c; return true; }
            return false;
        }
        // 광고 창: 카카오톡 창이 주인이고 제목이 없으며, 안에 웹 화면이 있고 광고 자리에 꼭 맞게 놓인 창
        void FindAd(R s)
        {
            if (ad != IntPtr.Zero && IsWindow(ad)) return; ad = IntPtr.Zero;
            for (var w = IntPtr.Zero; (w = FindWindowEx(IntPtr.Zero, w, Frame, null)) != IntPtr.Zero; )
            { R r; if (w != main && GetWindow(w, 4) == main && GetWindowText(w, new StringBuilder(8), 8) == 0 && GetWindowRect(w, out r) && r.H <= MaxAd && Math.Abs(r.L - s.L) <= 4 && Math.Abs(r.T - s.T) <= 4 && Math.Abs(r.W - s.W) <= 4 && Web(w, 0)) { ad = w; return; } }
        }
        static bool Web(IntPtr w, int depth) { if (FindWindowEx(w, IntPtr.Zero, "Chrome_WidgetWin_0", null) != IntPtr.Zero) return true; if (depth < 5) for (var c = IntPtr.Zero; (c = FindWindowEx(w, c, Child, null)) != IntPtr.Zero; ) if (Web(c, depth + 1)) return true; return false; }

        void Apply()
        {
            R m, v, s; if (!IsWindowVisible(main) || !IsWindowVisible(view) || !GetWindowRect(main, out m) || !GetWindowRect(view, out v) || m.L <= -30000 || !FindSlot(m, v) || !GetWindowRect(slot, out s)) return; // 트레이에 있거나 잠겨 있을 때는 두고 본다
            FindAd(s); if (ad == IntPtr.Zero) return; // 광고인지 확실하지 않으면 아무것도 바꾸지 않는다
            bool shown = IsWindowVisible(ad), low = v.B != s.B; if (!shown && !low) return;
            if ((DateTime.UtcNow - since).TotalSeconds > 1) { since = DateTime.UtcNow; fixes = 0; } if (++fixes > 60) return; // 카카오톡과 서로 되돌리기를 끝없이 하지 않게
            if (shown) ShowWindowAsync(ad, 0); if (IsWindowVisible(slot)) ShowWindowAsync(slot, 0); if (low) SetWindowPos(view, IntPtr.Zero, 0, 0, v.W, s.B - v.T, 0x4016);
        }
        void Restore()
        {
            R v, s; if (slot == IntPtr.Zero || !GetWindowRect(view, out v) || !GetWindowRect(slot, out s)) return;
            ShowWindowAsync(slot, 8); if (v.B == s.B) SetWindowPos(view, IntPtr.Zero, 0, 0, v.W, s.T - v.T, 0x4016); if (ad != IntPtr.Zero && IsWindow(ad) && IsWindowVisible(main)) ShowWindowAsync(ad, 8);
        }
    }
}
