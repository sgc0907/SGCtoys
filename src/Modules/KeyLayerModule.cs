// KeyLayer: CapsLock 레이어, Ctrl 단축키, Alt+키 앱 전환 (원래 AHK v1 test.ahk 기능)
// 키 배치는 settings.json(CapsLayer, AppHotkeys)에서 읽고 대시보드에서 편집한다
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace SGCtoys
{
    class KeyLayerModule : IKeyModule
    {
        public string Id { get { return "KeyLayer"; } }
        public string Name { get { return "KeyLayer"; } }
        public bool Enabled { get; private set; }

        bool capsDown;
        readonly Dictionary<int, int> heldRemaps = new Dictionary<int, int>(); // 원래 키 -> 눌린 대상 키
        readonly HashSet<int> swallowedUps = new HashSet<int>();

        // settings.json의 키 배치를 훅에서 바로 쓰도록 미리 풀어 둔 표 (Reload에서 통째로 바꿔 끼움)
        class Compiled
        {
            public readonly Dictionary<int, LayerBinding> Plain = new Dictionary<int, LayerBinding>();
            public readonly Dictionary<int, LayerBinding> Shifted = new Dictionary<int, LayerBinding>();
            public readonly Dictionary<LayerBinding, List<ShortcutStep>> Steps = new Dictionary<LayerBinding, List<ShortcutStep>>();
            public readonly Dictionary<int, AppHotkey> Apps = new Dictionary<int, AppHotkey>();
        }
        volatile Compiled table = new Compiled();

        public void Reload()
        {
            var t = new Compiled();
            var s = Settings.Current;
            foreach (var b in s.CapsLayer)
            {
                int vk = KeyNames.Parse(b.Key);
                if (vk == 0) continue;
                if (b.Kind == LayerBinding.KindShortcut)
                {
                    string err;
                    var steps = ShortcutStep.Parse(b.Value, out err);
                    if (steps == null) continue;
                    t.Steps[b] = steps;
                }
                else if (b.Kind == LayerBinding.KindKey && KeyNames.Parse(b.Value) == 0) continue;
                else if (b.Kind == LayerBinding.KindText && string.IsNullOrEmpty(b.Value)) continue;
                (b.Shift ? t.Shifted : t.Plain)[vk] = b;
            }
            foreach (var h in s.AppHotkeys)
            {
                int vk = KeyNames.Parse(h.Key);
                if (vk != 0) t.Apps[vk] = h;
            }
            table = t;
        }

        public void SetEnabled(bool on)
        {
            if (on == Enabled) return;
            Enabled = on;
            if (on)
            {
                // SetCapsLockState AlwaysOff
                if ((Native.GetKeyState(VK.CAPITAL) & 1) != 0)
                    Worker.Enqueue(() => { Out.Key(VK.CAPITAL, false); Out.Key(VK.CAPITAL, true); });
            }
            else ResetState();
        }

        // 화면 잠금 등으로 키 뗌 이벤트를 놓쳤을 때 레이어가 켜진 채 남지 않도록
        public void ResetState()
        {
            capsDown = false;
            foreach (var kv in heldRemaps) { int t = kv.Value; Worker.Enqueue(() => Out.Key(t, true)); }
            heldRemaps.Clear();
            swallowedUps.Clear();
        }

        public bool OnKey(int vk, bool up, bool excluded)
        {
            // CapsLock 자체는 항상 삼킴 (AlwaysOff + 레이어 키)
            if (vk == VK.CAPITAL) { capsDown = !up; return true; }
            // 오른쪽 Win(Super)만 없는 키로. 'ㅆ'(Shift+T)을 치다 같이 눌려 Windows 텍스트 추출(Win+Shift+T)이 뜨던 것. 왼쪽 Win은 그대로
            if (vk == VK.RWIN && Settings.Current.RightWinOff) return !up || !Out.Down(VK.RWIN); // 누른 채로 켰으면 뗌은 넘겨 눌린 채 남지 않게

            if (up)
            {
                int target;
                if (heldRemaps.TryGetValue(vk, out target))
                {
                    heldRemaps.Remove(vk);
                    Worker.Enqueue(() => Out.Key(target, true));
                    return true;
                }
                return swallowedUps.Remove(vk);
            }

            // ---- key down ----
            swallowedUps.Remove(vk);
            int prev;
            if (heldRemaps.TryGetValue(vk, out prev) && !capsDown)
            {
                // CapsLock을 먼저 뗀 뒤 자동반복이 들어온 경우: 리매핑을 정리하고 원래 키로 통과
                heldRemaps.Remove(vk);
                Worker.Enqueue(() => Out.Key(prev, true));
            }

            if (excluded) return false;

            bool shift = Out.Down(VK.LSHIFT) || Out.Down(VK.RSHIFT);
            bool ctrl = Out.Down(VK.LCONTROL) || Out.Down(VK.RCONTROL);
            bool alt = Out.Down(VK.LMENU) || Out.Down(VK.RMENU);
            bool win = Out.Down(VK.LWIN) || Out.Down(VK.RWIN);
            bool noMods = !shift && !ctrl && !alt && !win;

            if (capsDown && CapsLayer(vk, noMods, shift && !ctrl && !alt && !win))
                return true;

            if (ctrl && !alt && !shift && !win)
            {
                if (vk == 'Q') { Worker.Enqueue(() => Win.Close(Native.GetForegroundWindow())); swallowedUps.Add(vk); return true; }
                if (vk == VK.F10) { Worker.Enqueue(() => { Out.Key(VK.LCONTROL, true); Out.Key(VK.RCONTROL, true); }); swallowedUps.Add(vk); return true; }
            }

            if (alt && !ctrl && !shift && !win)
            {
                Action a = AltHotkey(vk);
                if (a != null)
                {
                    // Alt를 뗐을 때 메뉴바가 활성화되지 않도록 마스크 키 전송 (AHK의 MenuMaskKey와 동일)
                    Worker.Enqueue(() => { Out.Key(0xE8, false); Out.Key(0xE8, true); });
                    Worker.Enqueue(a);
                    swallowedUps.Add(vk);
                    return true;
                }
            }
            return false;
        }

        bool CapsLayer(int vk, bool noMods, bool shiftOnly)
        {
            var t = table;
            LayerBinding bind = null;
            if (shiftOnly) t.Shifted.TryGetValue(vk, out bind);
            if (bind == null) t.Plain.TryGetValue(vk, out bind);
            if (bind == null) return false;

            if (bind.Kind == LayerBinding.KindKey)
            {
                // 누르고 있는 동안 대상 키도 눌린 상태 유지 (Shift 등 수정키는 그대로 → Caps+Shift+H = 선택)
                int target = KeyNames.Parse(bind.Value);
                heldRemaps[vk] = target;
                Worker.Enqueue(() => Out.Key(target, false));
                return true;
            }

            // 단축키·글자는 수정키 없이 (또는 Shift 전용 배치일 때 Shift만) 눌렀을 때만
            if (!(noMods || (bind.Shift && shiftOnly))) return false;
            Action a;
            if (bind.Kind == LayerBinding.KindText)
            {
                string text = bind.Value;
                a = () => Out.Text(text);
            }
            else
            {
                List<ShortcutStep> steps;
                if (!t.Steps.TryGetValue(bind, out steps)) return false;
                a = () => { if (shiftOnly) Out.WithoutShift(() => SendSteps(steps)); else SendSteps(steps); };
            }
            Worker.Enqueue(a);
            swallowedUps.Add(vk);
            return true;
        }

        static void SendSteps(List<ShortcutStep> steps)
        {
            for (int i = 0; i < steps.Count; i++)
            {
                if (i > 0) Thread.Sleep(10);
                var st = steps[i];
                foreach (var m in st.Mods) Out.Key(m, false);
                Out.Tap(st.Key);
                for (int j = st.Mods.Count - 1; j >= 0; j--) Out.Key(st.Mods[j], true);
            }
        }

        Action AltHotkey(int vk)
        {
            AppHotkey h;
            if (!table.Apps.TryGetValue(vk, out h)) return null;
            return () => Apps.Launch(h);
        }
    }

    static class Apps
    {
        // 없으면 실행 / 비활성이면 활성화 / 활성이면 최소화
        // minimizeActive=true  → "WinMinimize" (마지막으로 찾은 창 = 활성 창)
        // minimizeActive=false → "WinMinimize, 조건" (조건에 맞는 첫 창)
        public static void Toggle(Func<IntPtr, bool> crit, Action run, bool minimizeActive = true)
        {
            var wins = Win.Find(crit);
            if (wins.Count == 0) { run(); return; }
            IntPtr fg = Native.GetForegroundWindow();
            if (!Win.Matches(fg, crit)) { Win.Activate(wins[0]); return; }
            Win.Minimize(minimizeActive ? fg : wins[0]);
        }

        // 여러 창을 한 번에 최소화 / 하나씩 복원
        public static void ToggleAllWindows(string exe, Action run)
        {
            var crit = Win.ByExe(exe);
            var wins = Win.Find(crit);
            if (wins.Count == 0) { run(); return; }
            IntPtr fg = Native.GetForegroundWindow();
            if (!string.Equals(Win.ProcessName(fg), exe, StringComparison.OrdinalIgnoreCase))
            {
                Win.Activate(wins[0]);
                return;
            }
            int visible = 0;
            foreach (var h in wins) if (!Win.IsMinimized(h)) visible++;
            if (visible >= wins.Count)
            {
                foreach (var h in wins) Win.Minimize(h);
            }
            else
            {
                foreach (var h in wins)
                {
                    if (Win.IsMinimized(h)) { Win.Restore(h); Win.Activate(h); break; }
                }
            }
        }

        public static void ToggleExplorer()
        {
            var crit = Win.ByClass("CabinetWClass");
            IntPtr fg = Native.GetForegroundWindow();
            if (Win.ClassName(fg) == "CabinetWClass")
            {
                foreach (var h in Win.Find(crit)) Win.Minimize(h);
                return;
            }
            var wins = Win.Find(crit);
            if (wins.Count > 0) Win.Activate(wins[0]);
            else Run("explorer.exe", "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}");
        }

        // 설정 한 줄대로 앱 전환
        public static void Launch(AppHotkey h)
        {
            if (h.Mode == AppHotkey.ModeExplorer) { ToggleExplorer(); return; }
            Action run = () => RunTarget(h.Run, h.Args);
            if (h.Mode == AppHotkey.ModeAllWindows && h.Match == AppHotkey.MatchExe) { ToggleAllWindows(h.MatchValue, run); return; }
            Func<IntPtr, bool> crit = h.Match == AppHotkey.MatchTitle ? Win.ByTitle(h.MatchValue)
                : h.Match == AppHotkey.MatchClass ? Win.ByClass(h.MatchValue) : Win.ByExe(h.MatchValue);
            Toggle(crit, run, h.Mode != AppHotkey.ModeToggleFirst);
        }

        // shell:AppsFolder\... 같은 스토어 앱은 탐색기로 실행
        public static void RunTarget(string target, string args)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            target = Environment.ExpandEnvironmentVariables(target.Trim());
            try
            {
                if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) Run("explorer.exe", target);
                else Run(target, args ?? "");
            }
            catch { }
        }

        public static void Run(string file, string args = "")
        {
            var psi = new ProcessStartInfo(file, args) { UseShellExecute = true };
            Process.Start(psi);
        }
    }
}
