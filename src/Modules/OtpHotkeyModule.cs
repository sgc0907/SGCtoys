// 즐겨찾기 OTP 코드를 복사하는 단축키 (기본 F3, 대시보드 OTPVault에서 변경·끄기)
// 원래 F2였으나 탐색기 이름 바꾸기 등과 겹쳐 사용자 요청(12/22)으로 바꿈
using System;
using System.Linq;

namespace SGCtoys
{
    class OtpHotkeyModule : IKeyModule
    {
        public string Id { get { return "OtpHotkey"; } }
        public string Name { get { return "OTPVault 단축키"; } }
        public bool Enabled { get; private set; }

        readonly Func<bool> canCopy;
        readonly Action copy;
        ShortcutStep hot; // 훅 스레드에서 읽으므로 통째로 바꿔 끼운다
        int heldVk;

        public OtpHotkeyModule(Func<bool> canCopy, Action copy) { this.canCopy = canCopy; this.copy = copy; }

        public void SetEnabled(bool on) { Enabled = on; }

        public void Reload(string text) { hot = string.IsNullOrEmpty(text) || Check(text) != null ? null : Parse(text); }

        public static ShortcutStep Parse(string text)
        {
            string err;
            var steps = ShortcutStep.Parse(text, out err);
            return steps != null && steps.Count == 1 ? steps[0] : null;
        }

        // 쓸 수 없는 단축키면 이유, 괜찮으면 null
        public static string Check(string text)
        {
            var st = Parse(text);
            if (st == null) return "단축키를 알아볼 수 없어요.";
            bool ctrl = st.Mods.Contains(VK.LCONTROL), alt = st.Mods.Contains(VK.LMENU);
            bool fkey = st.Key >= 0x70 && st.Key <= 0x87;
            if (!ctrl && !alt && !fkey) return "글자 입력과 겹쳐요. F키를 쓰거나 Ctrl, Alt와 함께 누르세요.";
            if (st.Mods.Count == 0 && st.Key == 0x70) return "F1은 화면 캡처(SnapClip)가 쓰고 있어요.";
            if (ctrl && !alt && st.Key == VK.F10) return "Ctrl+F10은 KeyLayer가 쓰고 있어요.";
            if (alt && !ctrl && st.Key == 0x73) return "Alt+F4는 창 닫기라서 쓸 수 없어요.";
            if (st.Mods.Count == 1 && alt && Settings.Current != null && Settings.Current.AppHotkeys.Any(h => KeyNames.Parse(h.Key) == st.Key))
                return "KeyLayer의 앱 전환 단축키와 겹쳐요.";
            return null;
        }

        public static bool ModsMatch(ShortcutStep h)
        {
            return (Out.Down(VK.LCONTROL) || Out.Down(VK.RCONTROL)) == h.Mods.Contains(VK.LCONTROL)
                && (Out.Down(VK.LMENU) || Out.Down(VK.RMENU)) == h.Mods.Contains(VK.LMENU)
                && (Out.Down(VK.LSHIFT) || Out.Down(VK.RSHIFT)) == h.Mods.Contains(VK.LSHIFT)
                && !Out.Down(VK.LWIN) && !Out.Down(VK.RWIN);
        }

        public bool OnKey(int vk, bool up, bool excluded)
        {
            if (up)
            {
                if (heldVk != vk) return false;
                heldVk = 0;
                return true;
            }
            if (heldVk == vk) return true; // 길게 눌러도 한 번만
            var h = hot;
            if (h == null || vk != h.Key || excluded) return false;
            if (!ModsMatch(h)) return false;
            if (!canCopy()) return false; // 즐겨찾기가 없으면 키를 그대로 넘김
            heldVk = vk;
            copy();
            return true;
        }
    }
}
