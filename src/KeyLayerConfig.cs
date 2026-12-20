// KeyLayer 키 배치 설정 (settings.json에 저장, 대시보드에서 편집)
using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Text;

namespace SGCtoys
{
    // CapsLock 레이어 한 줄: Caps + [Shift+] Key → 동작
    [DataContract]
    class LayerBinding
    {
        public const string KindKey = "Key";           // 다른 키로 바꾸기 (누르고 있는 동안 유지, Shift 등은 그대로)
        public const string KindShortcut = "Shortcut"; // 단축키 보내기 (쉼표로 여러 개를 차례로)
        public const string KindText = "Text";         // 글자 입력

        [DataMember] public string Key;    // 예: "H"
        [DataMember] public bool Shift;    // Caps + Shift + Key 일 때만
        [DataMember] public string Kind;
        [DataMember] public string Value;  // Key: "Left", Shortcut: "Ctrl+Right, Left", Text: "=>"

        public LayerBinding() { }
        public LayerBinding(string key, string kind, string value, bool shift = false) { Key = key; Kind = kind; Value = value; Shift = shift; }

        public string TriggerText { get { return "Caps + " + (Shift ? "Shift + " : "") + Key; } }
        public string KindLabel
        {
            get { return Kind == KindKey ? "키 바꾸기" : Kind == KindShortcut ? "단축키" : "글자 입력"; }
        }
        public LayerBinding Clone() { return (LayerBinding)MemberwiseClone(); }
    }

    // Alt + Key → 앱 전환 (없으면 실행 / 뒤에 있으면 앞으로 / 앞에 있으면 최소화)
    [DataContract]
    class AppHotkey
    {
        public const string MatchExe = "Exe", MatchTitle = "Title", MatchClass = "Class";
        public const string ModeToggle = "Toggle";         // 앞 창만 최소화
        public const string ModeToggleFirst = "ToggleFirst"; // 찾은 첫 창 최소화 (스토어 앱 등)
        public const string ModeAllWindows = "AllWindows"; // 그 프로그램 창 전부 함께 최소화/하나씩 복원
        public const string ModeExplorer = "Explorer";     // 파일 탐색기 전용

        [DataMember] public string Key;
        [DataMember] public string Name;
        [DataMember] public string Match;
        [DataMember] public string MatchValue;
        [DataMember] public string Run;
        [DataMember] public string Args;
        [DataMember] public string Mode;

        public AppHotkey() { }
        public AppHotkey(string key, string name, string match, string matchValue, string run, string args = "", string mode = ModeToggle)
        { Key = key; Name = name; Match = match; MatchValue = matchValue; Run = run; Args = args; Mode = mode; }

        public AppHotkey Clone() { return (AppHotkey)MemberwiseClone(); }

        public string MatchText
        {
            get
            {
                if (Mode == ModeExplorer) return "파일 탐색기 창";
                return (Match == MatchTitle ? "창 제목에 " : Match == MatchClass ? "창 종류 " : "") + MatchValue;
            }
        }
    }

    static class KeyLayerDefaults
    {
        public static List<LayerBinding> Layer()
        {
            string K = LayerBinding.KindKey, S = LayerBinding.KindShortcut, T = LayerBinding.KindText;
            return new List<LayerBinding>
            {
                new LayerBinding("H", K, "Left"), new LayerBinding("J", K, "Down"), new LayerBinding("K", K, "Up"), new LayerBinding("L", K, "Right"),
                new LayerBinding("A", K, "Left"), new LayerBinding("S", K, "Down"), new LayerBinding("D", K, "Right"),
                new LayerBinding("Y", K, "Backspace"),
                new LayerBinding("U", K, "Home"), new LayerBinding("Z", K, "Home"),
                new LayerBinding("I", K, "End"), new LayerBinding("X", K, "End"),
                new LayerBinding("O", K, "Delete"), new LayerBinding("P", K, "Insert"),
                new LayerBinding("7", K, "PageUp"), new LayerBinding("8", K, "PageDown"),
                new LayerBinding("Q", K, "Enter"), new LayerBinding("R", K, "="), new LayerBinding("C", K, "Esc"),
                new LayerBinding("F", K, "CapsLock"),
                new LayerBinding("T", T, "_"),
                new LayerBinding("W", S, "Ctrl+Right"), new LayerBinding("B", S, "Ctrl+Left"),
                new LayerBinding("E", S, "Ctrl+Right, Left"),
                new LayerBinding("G", S, "Ctrl+Home"), new LayerBinding("G", S, "Ctrl+End", true),
                new LayerBinding("1", T, "("), new LayerBinding("2", T, ")"),
                new LayerBinding("3", T, "{"), new LayerBinding("4", T, "}"),
                new LayerBinding("5", T, "["), new LayerBinding("6", T, "]"),
                new LayerBinding("=", T, "=>"), new LayerBinding(",", T, "<-"), new LayerBinding(".", T, "->"),
            };
        }

        public static List<AppHotkey> Apps()
        {
            string E = AppHotkey.MatchExe, Ti = AppHotkey.MatchTitle;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return new List<AppHotkey>
            {
                new AppHotkey("1", "Chrome", E, "chrome.exe", "chrome.exe", "--profile-directory=Default", AppHotkey.ModeAllWindows), // 프로필을 안 정하면 마지막에 쓴 프로필(학교 계정)로 열림
                new AppHotkey("2", "Sublime Text", E, "sublime_text.exe", @"C:\Program Files\Sublime Text\sublime_text.exe"),
                new AppHotkey("3", "카카오톡", E, "KakaoTalk.exe", @"C:\Program Files (x86)\Kakao\KakaoTalk\KakaoTalk.exe", "", AppHotkey.ModeAllWindows),
                new AppHotkey("4", "Spotify", E, "Spotify.exe", @"%APPDATA%\Spotify\Spotify.exe"),
                new AppHotkey("5", "휴대폰과 연결", E, "PhoneExperienceHost.exe", @"shell:AppsFolder\Microsoft.YourPhone_8wekyb3d8bbwe!App", "", AppHotkey.ModeToggleFirst),
                new AppHotkey("9", "Notion", E, "notion.exe", home + @"\AppData\Local\Programs\Notion\Notion.exe"),
                new AppHotkey("V", "VS Code", E, "Code.exe", home + @"\AppData\Local\Programs\Microsoft VS Code\Code.exe"),
                new AppHotkey("C", "Cursor", E, "Cursor.exe", home + @"\AppData\Local\Programs\cursor\Cursor.exe"),
                new AppHotkey("T", "Teams", E, "ms-teams.exe", "ms-teams.exe"),
                new AppHotkey("Q", "Nearby Share", E, "nearby_share.exe", @"shell:AppsFolder\NearbyShare_21hpf16v5xp10!NearbyShare", "", AppHotkey.ModeToggleFirst),
                new AppHotkey("D", "Claude", Ti, "Claude", @"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude", "", AppHotkey.ModeToggleFirst),
                new AppHotkey("W", "Everything", E, "Everything.exe", @"C:\Program Files\Everything\Everything.exe"),
                new AppHotkey("F", "FileZilla", E, "filezilla.exe", @"C:\Program Files\FileZilla FTP Client\filezilla.exe"),
                new AppHotkey("`", "Windows Terminal", E, "WindowsTerminal.exe", "wt.exe"),
                new AppHotkey("E", "파일 탐색기", E, "explorer.exe", "explorer.exe", "", AppHotkey.ModeExplorer),
                new AppHotkey("N", "Samsung Notes", Ti, "Samsung Notes", @"shell:AppsFolder\SAMSUNGELECTRONICSCoLtd.SamsungNotes_wyx1vj98g3asy!App"),
            };
        }
    }

    // 키 이름 ↔ 가상 키 코드
    static class KeyNames
    {
        static readonly Dictionary<string, int> byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, string> byVk = new Dictionary<int, string>();

        static void Add(string name, int vk, params string[] aliases)
        {
            byName[name] = vk;
            if (!byVk.ContainsKey(vk)) byVk[vk] = name;
            foreach (var a in aliases) byName[a] = vk;
        }

        static KeyNames()
        {
            for (char c = 'A'; c <= 'Z'; c++) Add(c.ToString(), c);
            for (char c = '0'; c <= '9'; c++) Add(c.ToString(), c);
            for (int i = 1; i <= 24; i++) Add("F" + i, 0x6F + i);
            Add("Left", VK.LEFT, "←"); Add("Right", VK.RIGHT, "→"); Add("Up", VK.UP, "↑"); Add("Down", VK.DOWN, "↓");
            Add("Home", VK.HOME); Add("End", VK.END); Add("PageUp", VK.PRIOR, "PgUp"); Add("PageDown", VK.NEXT, "PgDn");
            Add("Insert", VK.INSERT, "Ins"); Add("Delete", VK.DELETE, "Del");
            Add("Backspace", VK.BACK, "Back", "BS"); Add("Enter", VK.RETURN, "Return"); Add("Esc", VK.ESCAPE, "Escape");
            Add("Tab", 0x09); Add("Space", 0x20); Add("CapsLock", VK.CAPITAL, "Caps");
            Add("Ctrl", VK.LCONTROL, "Control", "LCtrl"); Add("Shift", VK.LSHIFT, "LShift"); Add("Alt", VK.LMENU, "LAlt"); Add("Win", VK.LWIN, "LWin");
            Add("`", VK.OEM_3, "~"); Add("-", 0xBD); Add("=", VK.OEM_PLUS, "Plus"); Add("[", 0xDB); Add("]", 0xDD); Add("\\", 0xDC);
            Add(";", 0xBA); Add("'", 0xDE); Add(",", VK.OEM_COMMA, "Comma"); Add(".", VK.OEM_PERIOD, "Period"); Add("/", 0xBF);
            Add("PrintScreen", 0x2C, "PrtSc"); Add("Pause", 0x13); Add("Menu", 0x5D, "Apps");
            Add("VolumeMute", VK.VOLUME_MUTE); Add("VolumeDown", VK.VOLUME_DOWN); Add("VolumeUp", VK.VOLUME_UP);
            Add("MediaNext", 0xB0); Add("MediaPrev", 0xB1); Add("MediaStop", 0xB2); Add("MediaPlayPause", 0xB3, "PlayPause");
            // 오른쪽 수정키도 이름은 같게
            byVk[VK.RCONTROL] = "Ctrl"; byVk[VK.RSHIFT] = "Shift"; byVk[VK.RMENU] = "Alt"; byVk[VK.RWIN] = "Win";
            byVk[0x11] = "Ctrl"; byVk[0x10] = "Shift"; byVk[0x12] = "Alt";
        }

        public static int Parse(string name)
        {
            int vk;
            if (name != null && byName.TryGetValue(name.Trim(), out vk)) return vk;
            return 0;
        }

        public static string Name(int vk)
        {
            string n;
            return byVk.TryGetValue(vk, out n) ? n : null;
        }

        public static bool IsModifier(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || (vk >= VK.LSHIFT && vk <= VK.RMENU) || vk == VK.LWIN || vk == VK.RWIN;
        }

        // 선택 목록용 이름들
        public static List<string> Common()
        {
            var l = new List<string> { "Left", "Right", "Up", "Down", "Home", "End", "PageUp", "PageDown", "Backspace", "Delete", "Insert",
                "Enter", "Esc", "Tab", "Space", "CapsLock" };
            for (char c = 'A'; c <= 'Z'; c++) l.Add(c.ToString());
            for (char c = '0'; c <= '9'; c++) l.Add(c.ToString());
            l.AddRange(new[] { "`", "-", "=", "[", "]", "\\", ";", "'", ",", ".", "/" });
            for (int i = 1; i <= 12; i++) l.Add("F" + i);
            l.AddRange(new[] { "PrintScreen", "Menu", "VolumeMute", "VolumeDown", "VolumeUp", "MediaPlayPause", "MediaNext", "MediaPrev" });
            return l;
        }
    }

    // "Ctrl+Right, Left" → 차례로 보낼 단축키 목록
    class ShortcutStep
    {
        public readonly List<int> Mods = new List<int>();
        public int Key;

        // 잘못된 키 이름이 있으면 null과 오류 메시지
        public static List<ShortcutStep> Parse(string text, out string error)
        {
            error = null;
            var steps = new List<ShortcutStep>();
            if (string.IsNullOrWhiteSpace(text)) { error = "단축키를 입력하세요."; return null; }
            foreach (var part in text.Split(','))
            {
                var p = part.Trim();
                if (p.Length == 0) continue;
                var st = new ShortcutStep();
                // "+" 자체가 키 이름일 수 있으므로 마지막 토큰은 따로 처리
                var tokens = p.Split('+');
                for (int i = 0; i < tokens.Length; i++)
                {
                    string t = tokens[i].Trim();
                    if (t.Length == 0) continue;
                    int vk = KeyNames.Parse(t);
                    if (vk == 0) { error = "모르는 키 이름: " + t; return null; }
                    if (i < tokens.Length - 1 && KeyNames.IsModifier(vk)) st.Mods.Add(vk);
                    else if (st.Key == 0) st.Key = vk;
                    else { error = "한 단계에 일반 키는 하나만: " + p; return null; }
                }
                if (st.Key == 0) { error = "키가 빠졌어요: " + p; return null; }
                steps.Add(st);
            }
            if (steps.Count == 0) { error = "단축키를 입력하세요."; return null; }
            return steps;
        }

        public static string Format(IEnumerable<int> mods, int key)
        {
            var sb = new StringBuilder();
            foreach (var m in mods) sb.Append(KeyNames.Name(m)).Append('+');
            sb.Append(KeyNames.Name(key) ?? ("0x" + key.ToString("X2")));
            return sb.ToString();
        }
    }
}
