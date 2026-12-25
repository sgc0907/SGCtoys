// DockBar의 입력 언어 표시: 앞 창이 한글(가)인지 영문(A)인지, 다른 자판이면 그 언어(EN, あ …)를 읽는다. 읽기만 한다.
using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace SGCtoys
{
    static class DockIme
    {
        public static volatile Action Key; // 한/영 키를 누른 순간. 훅 스레드에서 불린다
        const int Ko = 0x412, Ja = 0x411;

        // 앞 창에 물어봐야 해서 느릴 수 있다. UI 스레드에서 부르지 않는다. 잠깐 답이 없으면 null (쓰던 표시를 그대로 둔다)
        public static string[] Read(IntPtr fg)
        {
            uint pid; uint tid = Native.GetWindowThreadProcessId(fg, out pid); if (tid == 0) return null; var gi = new Native.GUITHREADINFO(); gi.cbSize = Marshal.SizeOf(gi);
            var w = Native.GetGUIThreadInfo(tid, ref gi) && gi.hwndFocus != IntPtr.Zero ? gi.hwndFocus : fg; int lang = (int)((long)GetKeyboardLayout(tid) & 0xFFFF); if (lang == 0) lang = (int)((long)GetKeyboardLayout(0) & 0xFFFF); // 콘솔 창은 0을 준다
            if (lang != Ko && lang != Ja) { try { var c = CultureInfo.GetCultureInfo(lang); return new[] { c.TwoLetterISOLanguageName.ToUpperInvariant(), c.NativeName, "" }; } catch (ArgumentException) { return new[] { "?", "알 수 없는 자판", "" }; } }
            var ime = ImmGetDefaultIMEWnd(w); IntPtr r = IntPtr.Zero; bool ok = ime != IntPtr.Zero && SendMessageTimeout(ime, 0x283, (IntPtr)(lang == Ko ? 1 : 5), IntPtr.Zero, 2, 200, out r) != IntPtr.Zero;
            if (!ok) return ime == IntPtr.Zero || Marshal.GetLastWin32Error() == 5 ? (lang == Ko ? new[] { "KO", "한국어 · 이 창은 한글인지 영문인지 알려 주지 않아요", "ko" } : new[] { "JA", "일본어", "ja" }) : null; // 5: 관리자 창
            bool on = ((long)r & 1) != 0; return lang == Ko ? (on ? new[] { "가", "한글 입력 중", "ko" } : new[] { "A", "영문 입력 중", "ko" }) : on ? new[] { "あ", "일본어 입력 중", "ja" } : new[] { "A", "영문 입력 중", "ja" };
        }
        // 누르면 바꾼다. 한국어 자판은 한/영, 나머지는 다음 자판으로
        public static void Switch(string kind) { if (kind == "ko") Out.Tap(0x15); else Out.Combo(VK.LWIN, 0x20); }

        // 우클릭 메뉴에 나올 것: 자판과 (한국어면) 한글 1, 영문 0
        public class Choice { public string Name, Mark; public IntPtr Layout; public int Mode = -1; }
        public static Choice[] Choices()
        {
            var h = new IntPtr[32]; int n = GetKeyboardLayoutList(h.Length, h); var l = new System.Collections.Generic.List<Choice>(); for (int i = 0; i < n; i++)
            {
                int lang = (int)((long)h[i] & 0xFFFF); if (lang == Ko) { l.Add(new Choice { Name = "한글", Mark = "가", Layout = h[i], Mode = 1 }); l.Add(new Choice { Name = "영문", Mark = "A", Layout = h[i], Mode = 0 }); continue; }
                try { var c = CultureInfo.GetCultureInfo(lang); l.Add(new Choice { Name = c.NativeName, Mark = lang == Ja ? "あ" : c.TwoLetterISOLanguageName.ToUpperInvariant(), Layout = h[i] }); } catch (ArgumentException) { }
            }
            return l.ToArray();
        }
        // 메뉴를 열기 전에 쓰던 창으로 돌아간 뒤 바꾼다. UI 스레드에서 부르지 않는다
        public static void Set(IntPtr w, Choice c)
        {
            Win.Activate(w); for (int i = 0; i < 20 && Native.GetForegroundWindow() != w; i++) Thread.Sleep(20); Thread.Sleep(60); if (Native.GetForegroundWindow() != w) return; uint pid, tid = Native.GetWindowThreadProcessId(w, out pid);
            if (((long)GetKeyboardLayout(tid) & 0xFFFF) != ((long)c.Layout & 0xFFFF)) { var gi = new Native.GUITHREADINFO(); gi.cbSize = Marshal.SizeOf(gi); Native.PostMessage(Native.GetGUIThreadInfo(tid, ref gi) && gi.hwndFocus != IntPtr.Zero ? gi.hwndFocus : w, 0x50, IntPtr.Zero, c.Layout); Thread.Sleep(200); } // WM_INPUTLANGCHANGEREQUEST
            if (c.Mode < 0) return; var r = Read(w); if (r != null && r[2] == "ko" && r[0] != c.Mark && r[0] != "KO") Out.Tap(0x15);
        }

        [DllImport("imm32.dll")] static extern IntPtr ImmGetDefaultIMEWnd(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint tid); [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, IntPtr[] l);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr r);
    }
}
