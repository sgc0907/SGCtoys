// SongDeck의 좋아요: Spotify 창 아래쪽의 좋아요 표시를 Windows 접근성 기능(화면 읽기 프로그램이 쓰는 길)으로 읽고, Spotify의 좋아요 단축키를 그 창에만 보낸다.
// Spotify에 아무것도 넣지 않고 로그인도 필요 없다. 창이 가려지거나 최소화되면 Spotify가 화면 정보를 멈추므로, 그때는 창을 투명하게 만든 채 잠깐 깨운다.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace SGCtoys
{
    static class SpotifyLike
    {
        static readonly object gate = new object(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static Thread eye; static bool on, can, known, liked, before, press; static string title, seen; public static event Action Changed;

        // Spotify 창이 있으면 누를 수 있다. 아직 상태를 못 읽었으면 빈 하트로 보인다
        public static bool Can(string t) { lock (gate) return on && can && t != null && t == seen; }
        public static bool Liked { get { lock (gate) return known && liked; } }
        public static void Set(bool v) { lock (gate) { if (on == v) return; on = v; if (!v) can = false; else if (eye == null) { eye = new Thread(Run) { IsBackground = true, Name = "Spotify like" }; eye.SetApartmentState(ApartmentState.MTA); eye.Start(); } } wake.Set(); Tell(); }
        // 지금 보이는 Spotify 곡. 다른 앱이거나 곡이 없으면 null이고, 그동안에는 아무 일도 하지 않는다
        public static void Watch(string t) { lock (gate) { if (title == t) return; title = t; } wake.Set(); }
        // 하트는 바로 바꿔 보여 주고 곧 Spotify의 실제 상태로 맞춘다. 아직 모르던 곡이 이미 좋아요라면 끄지 않고 채운 하트로만 보여 준다
        public static void Toggle() { lock (gate) { if (!can || press) return; press = true; before = liked; if (known) liked = !liked; } wake.Set(); Tell(); }
        static void Tell() { var c = Changed; if (c != null) c(); }

        static void Run()
        {
            int misses = 0, woke = 0; string last = null;
            while (true)
            {
                string t; bool go, knew, was; lock (gate) { t = on ? title : null; go = press; knew = known && seen == title; was = press ? before : liked; }
                if (t == null) { now1 = null; last = null; lock (gate) { can = known = press = false; seen = null; } wake.WaitOne(); continue; }
                bool? now = null; bool there = false; if (last != t) { last = t; misses = woke = 0; }
                try
                {
                    window = SongReader.SpotifyWindow(); there = window != IntPtr.Zero; if (there) Heal();
                    if (there && go) now = Press(t, knew, was);
                    else if (there)
                    {
                        now = Look(t); misses = now == null ? misses + 1 : 0;
                        /* 곡이 바뀌었는데 화면 정보가 옛것이면 가려져서 멈춘 것이다. 곡마다 두 번까지만 깨운다. 최소화된 창은 누를 때만 깨운다 */
                        if (now == null && misses >= (woke == 0 ? 2 : 6) && woke < 2 && IsWindowVisible(window) && !IsIconic(window) && GetForegroundWindow() != window && !SongUi.FullScreen()) { woke++; using (new Awake()) now = Wait(t, null, 1200); }
                    }
                }
                catch (Exception e) { now1 = null; if (!(e is ElementNotAvailableException || e is COMException || e is InvalidOperationException)) SgcApp.StartLog("spotify like: " + e.Message); }
                bool diff; lock (gate) { if (press && !go) continue; bool k = now != null || knew, l = now ?? was; diff = can != there || known != k || liked != l || seen != t || go; can = there; known = k; liked = l; seen = t; press = false; } if (diff) Tell();
                wake.WaitOne(!there ? 5000 : now == null && misses < 3 ? 400 : 2000); // Spotify 안에서 누른 좋아요도 따라간다
            }
        }
        static bool? Press(string t, bool knew, bool was)
        {
            using (new Awake())
            {
                Thread.Sleep(250); /* 깨어난 화면 정보가 새로 올 때까지 */ var now = Wait(t, null, 1200); if (now == null || (now.Value && !(knew && was))) return now;
                bool want = !now.Value; if (knew && was != now.Value) return now; Keys(); return Wait(t, want, 1500);
            }
        }
        static bool? Wait(string t, bool? want, int ms) { var w = System.Diagnostics.Stopwatch.StartNew(); while (true) { var r = Look(t); if ((r != null && (want == null || r == want)) || w.ElapsedMilliseconds > ms) return r; Thread.Sleep(60); } }

        // ---- Spotify 창에서 찾기 ----
        // 이름에 곡 제목이 들어 있는 첫 칸이고 바로 옆이 재생 버튼 묶음(버튼 셋 이상과 위치 막대)인 것이 지금 곡 자리다. 그 안의 마지막 아이콘 버튼이 좋아요이고, 강조색이면 저장된 곡이다.
        // 버튼 이름은 언어마다 다르고 나머지 클래스 이름은 Spotify가 업데이트될 때마다 바뀌어서 쓰지 않는다
        static AutomationElement now1; static IntPtr window;
        static readonly PropertyCondition isGroup = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group), isButton = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), isSlider = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Slider);
        static bool? Look(string t)
        {
            if (now1 != null) try { if (!(now1.Current.Name ?? "").Contains(t)) now1 = null; } catch (ElementNotAvailableException) { now1 = null; } if (now1 == null) { Find(t); if (now1 == null) return null; }
            var cr = new CacheRequest(); cr.Add(AutomationElement.ClassNameProperty); cr.Add(AutomationElement.IsEnabledProperty); cr.Add(AutomationElement.IsTogglePatternAvailableProperty); AutomationElementCollection all; using (cr.Activate()) all = now1.FindAll(TreeScope.Descendants, isButton);
            bool? r = null; foreach (AutomationElement e in all) { string k = e.Cached.ClassName ?? ""; if (!k.Contains("icon-only") || !e.Cached.IsEnabled || (bool)e.GetCachedPropertyValue(AutomationElement.IsTogglePatternAvailableProperty)) continue; bool y = k.Contains("color-text-bright-accent"), n = k.Contains("color-text-subdued"); if (y || n) r = y; } return r;
        }
        static void Find(string t)
        {
            var root = AutomationElement.FromHandle(window); var cr = new CacheRequest(); cr.Add(AutomationElement.NameProperty); AutomationElementCollection all; using (cr.Activate()) all = root.FindAll(TreeScope.Descendants, isGroup);
            foreach (AutomationElement e in all) { if (!(e.Cached.Name ?? "").Contains(t) || TreeWalker.ControlViewWalker.GetPreviousSibling(e) != null) continue; var s = TreeWalker.ControlViewWalker.GetNextSibling(e); if (s == null || s.FindAll(TreeScope.Descendants, isButton).Count < 3 || s.FindFirst(TreeScope.Descendants, isSlider) == null) continue; bool outer = false; foreach (AutomationElement g in s.FindAll(TreeScope.Subtree, isGroup)) if ((g.Current.Name ?? "").Contains(t)) { outer = true; break; } if (outer) continue; /* 옆 묶음 안에 곡 이름이 또 있으면 목록의 줄이다 */ now1 = e; return; }
        }
        // 버튼을 직접 누르면 Spotify 창이 앞으로 튀어나오고, 저장된 곡에서는 플레이리스트 목록이 뜬다. 그래서 Spotify의 좋아요 단축키 Alt+Shift+B를 그 창에만 보낸다
        static void Keys()
        {
            uint id, me = GetCurrentThreadId(), th = GetWindowThreadProcessId(window, out id); if (th == 0 || !AttachThreadInput(me, th, true)) return;
            try
            {
                var old = new byte[256]; GetKeyboardState(old); var k = (byte[])old.Clone(); k[0x10] = k[0xA0] = k[0x12] = k[0xA4] = 0x80; k[0x11] = k[0xA2] = k[0xA3] = 0; SetKeyboardState(k); IntPtr r; bool back = GetForegroundWindow() != window; /* 뒤에 있는 창은 키를 버리므로 잠깐 활성이라고 알려 준다. 실제 포커스는 옮기지 않는다 */
                try { if (back) SendMessageTimeout(window, 6, (IntPtr)1, IntPtr.Zero, 2, 1000, out r); SendMessageTimeout(window, 0x104, (IntPtr)0x42, (IntPtr)0x20300001, 2, 1000, out r); SendMessageTimeout(window, 0x105, (IntPtr)0x42, (IntPtr)unchecked((int)0xE0300001), 2, 1000, out r); if (back) SendMessageTimeout(window, 6, IntPtr.Zero, IntPtr.Zero, 2, 1000, out r); } finally { SetKeyboardState(old); }
            }
            finally { AttachThreadInput(me, th, false); }
        }

        // ---- 보이지 않게 깨우기 ----
        // 투명하고 클릭이 통과하는 채로 맨 위에 잠깐 올렸다가 있던 자리로 돌려놓는다. 이미 앞에 있는 창은 건드리지 않는다
        const int Veil = 0x80000 | 0x20 | 0x8000000;
        sealed class Awake : IDisposable
        {
            readonly IntPtr w = window, front = GetForegroundWindow(), prev; readonly int ex; readonly bool hid, ico, skip;
            public Awake()
            {
                skip = front == w; if (skip) return; hid = !IsWindowVisible(w); ico = IsIconic(w); prev = GetWindow(w, 3); ex = GetWindowLong(w, -20);
                SetWindowLong(w, -20, ex | Veil); SetLayeredWindowAttributes(w, 0, 0, 2); if (ico || hid) { ShowWindow(w, ico ? 4 : 8); Front(); } SetWindowPos(w, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
            }
            // 최소화에서 깨어난 Spotify는 스스로 앞자리를 가져간다. 쓰던 창에 바로 돌려준다
            void Front()
            {
                for (int i = 0; i < 40; i++)
                {
                    if (GetForegroundWindow() == w) { uint id, me = GetCurrentThreadId(), th = GetWindowThreadProcessId(w, out id); bool a = AttachThreadInput(me, th, true); SetForegroundWindow(front); if (a) AttachThreadInput(me, th, false); if (GetForegroundWindow() != w) return; }
                    Thread.Sleep(5);
                }
            }
            public void Dispose()
            {
                if (skip) return; SetWindowLong(w, -20, ex | 0x80000 | 0x20); /* 활성화 안 됨 표시가 남은 채로 최소화하면 작업 표시줄이 없는 창처럼 화면 구석에 제목 조각이 남는다 */ SetWindowPos(w, (IntPtr)(-2), 0, 0, 0, 0, 0x13); if (ico) ShowWindow(w, 7); if (hid) ShowWindow(w, 0); if (!ico && !hid && prev != IntPtr.Zero && (GetWindowLong(prev, -20) & 8) == 0) SetWindowPos(w, prev, 0, 0, 0, 0, 0x13);
                Thread.Sleep(30); SetWindowLong(w, -20, ex);
            }
        }
        // 깨우던 중에 SGCtoys가 꺼졌다면 투명한 채로 남아 있을 수 있다. 다음에 보자마자 되돌린다
        static void Heal() { int ex = GetWindowLong(window, -20); if ((ex & Veil) == Veil) { SetWindowPos(window, (IntPtr)(-2), 0, 0, 0, 0, 0x13); SetWindowLong(window, -20, ex & ~Veil); } }
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c); [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v); [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint c, byte a, uint f); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId(); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id); [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
        [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] k); [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] k); [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
    }
}
