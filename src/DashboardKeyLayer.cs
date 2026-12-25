// 대시보드: KeyLayer 키 배치 편집 (CapsLock 레이어, Alt 앱 전환)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildKeyLayer()
        {
            var page = NewPage("KeyLayer", "CapsLock을 누른 채로 쓰는 키 레이어와 Alt+키 앱 전환. 더블클릭해서 고쳐요");
            page.Controls.Add(ModuleCard("\uE765", "KeyLayer 사용", "끄면 CapsLock도 원래대로 동작해요. 제외 프로그램이 앞에 있으면 CapsLock 끄기만 유지해요.",
                () => Settings.Current.KeyLayerEnabled, v => Settings.Current.KeyLayerEnabled = v));

            page.Controls.Add(ModuleCard("\uE765", "오른쪽 Win(Super) 키 끄기", "실수로 눌려 Windows 단축키가 실행되지 않게 해요. 왼쪽 Win은 그대로예요. KeyLayer를 켰을 때만 동작해요.",
                () => Settings.Current.RightWinOff, v => Settings.Current.RightWinOff = v));

            // ---- CapsLock 레이어 ----
            page.Controls.Add(Section("CapsLock 레이어"));
            var layerList = NewList(new object[] { "누르는 키", 190 }, new object[] { "종류", 100 }, new object[] { "동작", 260 });
            Action fillLayer = () =>
            {
                var sel = layerList.SelectedItems.Count > 0 ? layerList.SelectedItems[0].Tag : null;
                layerList.BeginUpdate();
                layerList.Items.Clear();
                foreach (var b in Settings.Current.CapsLayer
                    .OrderBy(x => KeyOrder(x.Key)).ThenBy(x => x.Shift))
                {
                    var it = new ListViewItem(new[] { b.TriggerText, b.KindLabel, b.Kind == LayerBinding.KindText ? "\"" + b.Value + "\"" : b.Value }) { Tag = b };
                    layerList.Items.Add(it);
                    if (b == sel) it.Selected = true;
                }
                layerList.EndUpdate();
            };
            Func<LayerBinding> selLayer = () => layerList.SelectedItems.Count > 0 ? (LayerBinding)layerList.SelectedItems[0].Tag : null;
            Action<LayerBinding> editLayer = orig =>
            {
                using (var f = new LayerEditForm(orig == null ? new LayerBinding("", LayerBinding.KindKey, "") : orig.Clone()))
                {
                    while (f.ShowDialog(this) == DialogResult.OK)
                    {
                        var b = f.Result;
                        var dup = Settings.Current.CapsLayer.FirstOrDefault(x => x != orig && string.Equals(x.Key, b.Key, StringComparison.OrdinalIgnoreCase) && x.Shift == b.Shift);
                        if (dup != null)
                        {
                            MessageBox.Show(this, b.TriggerText + "는 이미 \"" + dup.Value + "\"에 쓰고 있어요.", "KeyLayer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            continue;
                        }
                        int i = orig == null ? -1 : Settings.Current.CapsLayer.IndexOf(orig);
                        if (i >= 0) Settings.Current.CapsLayer[i] = b; else Settings.Current.CapsLayer.Add(b);
                        Save();
                        break;
                    }
                }
            };
            layerList.DoubleClick += delegate { var b = selLayer(); if (b != null) editLayer(b); };
            var layerBar = ButtonBar(
                "추가", (Action)(() => editLayer(null)),
                "수정", (Action)(() => { var b = selLayer(); if (b != null) editLayer(b); }),
                "삭제", (Action)(() => { var b = selLayer(); if (b != null) { Settings.Current.CapsLayer.Remove(b); Save(); } }),
                "기본값으로", (Action)(() =>
                {
                    if (MessageBox.Show(this, "CapsLock 레이어를 처음 배치로 되돌릴까요?", "KeyLayer", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                    Settings.Current.CapsLayer = KeyLayerDefaults.Layer(); Save();
                }));
            page.Controls.Add(new Card().Add(layerList).Add(layerBar)
                .Add(Row("종류", "키 바꾸기: 누르고 있는 동안 다른 키처럼 동작 (Caps+Shift+H = Shift+←로 선택).  단축키: \"Ctrl+Right\", 여러 개는 \"Ctrl+Right, Left\"처럼 쉼표로.  글자 입력: 적은 글자를 그대로 입력.", null)));

            // ---- Alt 앱 전환 ----
            page.Controls.Add(Section("Alt + 키로 앱 전환"));
            var appList = NewList(new object[] { "키", 80 }, new object[] { "이름", 150 }, new object[] { "찾을 창", 170 }, new object[] { "없으면 실행", 300 });
            Action fillApps = () =>
            {
                var sel = appList.SelectedItems.Count > 0 ? appList.SelectedItems[0].Tag : null;
                appList.BeginUpdate();
                appList.Items.Clear();
                foreach (var h in Settings.Current.AppHotkeys.OrderBy(x => KeyOrder(x.Key)))
                {
                    var it = new ListViewItem(new[] { "Alt + " + h.Key, h.Name, h.MatchText, h.Mode == AppHotkey.ModeExplorer ? "내 PC" : h.Run }) { Tag = h };
                    appList.Items.Add(it);
                    if (h == sel) it.Selected = true;
                }
                appList.EndUpdate();
            };
            Func<AppHotkey> selApp = () => appList.SelectedItems.Count > 0 ? (AppHotkey)appList.SelectedItems[0].Tag : null;
            Action<AppHotkey> editApp = orig =>
            {
                using (var f = new AppEditForm(orig == null ? new AppHotkey("", "", AppHotkey.MatchExe, "", "") : orig.Clone()))
                {
                    while (f.ShowDialog(this) == DialogResult.OK)
                    {
                        var h = f.Result;
                        var dup = Settings.Current.AppHotkeys.FirstOrDefault(x => x != orig && string.Equals(x.Key, h.Key, StringComparison.OrdinalIgnoreCase));
                        if (dup != null)
                        {
                            MessageBox.Show(this, "Alt + " + h.Key + "는 이미 " + dup.Name + "에 쓰고 있어요.", "KeyLayer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            continue;
                        }
                        int i = orig == null ? -1 : Settings.Current.AppHotkeys.IndexOf(orig);
                        if (i >= 0) Settings.Current.AppHotkeys[i] = h; else Settings.Current.AppHotkeys.Add(h);
                        Save();
                        break;
                    }
                }
            };
            appList.DoubleClick += delegate { var h = selApp(); if (h != null) editApp(h); };
            var appBar = ButtonBar(
                "추가", (Action)(() => editApp(null)),
                "수정", (Action)(() => { var h = selApp(); if (h != null) editApp(h); }),
                "삭제", (Action)(() => { var h = selApp(); if (h != null) { Settings.Current.AppHotkeys.Remove(h); Save(); } }),
                "기본값으로", (Action)(() =>
                {
                    if (MessageBox.Show(this, "Alt 앱 전환을 처음 배치로 되돌릴까요?", "KeyLayer", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                    Settings.Current.AppHotkeys = KeyLayerDefaults.Apps(); Save();
                }));
            page.Controls.Add(new Card().Add(appList).Add(appBar)
                .Add(Row("동작", "앱이 없으면 실행, 뒤에 있으면 앞으로, 이미 앞에 있으면 최소화해요.", null)));

            // ---- 고정 ----
            page.Controls.Add(Section("고정 단축키"));
            page.Controls.Add(new Card()
                .Add(Row("Ctrl + Q", "지금 창 닫기", null)).Add(Divider())
                .Add(Row("Ctrl + F10", "Ctrl이 눌린 채로 남았을 때 풀기", null)));

            syncers.Add(fillLayer);
            syncers.Add(fillApps);
            fillLayer();
            fillApps();
            return page;
        }

        static ListView NewList(params object[][] cols)
        {
            var lv = new ListView
            {
                View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.None,
                Font = BodyFont, Height = 300, Margin = new Padding(0, 4, 0, 4)
            };
            foreach (var c in cols) lv.Columns.Add((string)c[0], (int)c[1]);
            return lv;
        }

        static Control ButtonBar(params object[] pairs)
        {
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Ui.Card, Margin = new Padding(0, 4, 0, 4) };
            for (int i = 0; i < pairs.Length; i += 2)
            {
                var a = (Action)pairs[i + 1];
                var b = new PushButton { Text = (string)pairs[i], AutoSize = true, Margin = new Padding(i == 0 ? 0 : 6, 0, 0, 0) };
                b.Click += delegate { a(); };
                bar.Controls.Add(b);
            }
            return bar;
        }

        // 목록 정렬: 숫자 → 글자 → 나머지
        static string KeyOrder(string k)
        {
            if (string.IsNullOrEmpty(k)) return "9";
            char c = char.ToUpperInvariant(k[0]);
            if (k.Length == 1 && c >= '0' && c <= '9') return "0" + k;
            if (k.Length == 1 && c >= 'A' && c <= 'Z') return "1" + k;
            return "2" + k;
        }
    }

    // 키 하나를 눌러서 입력하는 칸
    class KeyCaptureBox : TextBox
    {
        public KeyCaptureBox()
        {
            ReadOnly = true;
            BackColor = Ui.Field;
            Cursor = Cursors.Hand;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            int vk = (int)(keyData & Keys.KeyCode);
            if (vk == 0x10 || vk == 0x11 || vk == 0x12 || KeyNames.IsModifier(vk)) return true;
            string n = KeyNames.Name(vk);
            if (n != null) { Text = n; SelectAll(); }
            return true;
        }
    }

    // Ctrl/Alt/Shift를 함께 누른 단축키 하나를 입력하는 칸. 누르면 Captured("Ctrl+F3")로 알린다
    class ShortcutCaptureBox : TextBox
    {
        public event Action<string> Captured;

        public ShortcutCaptureBox()
        {
            ReadOnly = true;
            BackColor = Ui.Field;
            Cursor = Cursors.Hand;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            int vk = (int)(keyData & Keys.KeyCode);
            if (KeyNames.IsModifier(vk) || KeyNames.Name(vk) == null) return true;
            var mods = new List<int>();
            if ((keyData & Keys.Control) != 0) mods.Add(VK.LCONTROL);
            if ((keyData & Keys.Alt) != 0) mods.Add(VK.LMENU);
            if ((keyData & Keys.Shift) != 0) mods.Add(VK.LSHIFT);
            var h = Captured;
            if (h != null) h(ShortcutStep.Format(mods, vk));
            return true;
        }
    }

    abstract class EditDialog : Form
    {
        protected readonly TableLayoutPanel grid;
        protected readonly Label error;
        static readonly Font F = Ui.F(10f);

        protected EditDialog(string title)
        {
            Text = title;
            Font = F;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(0, 0, 20, 16);
            BackColor = Ui.Window;

            var outer = new FlowLayoutPanel { Location = new Point(20, 16), FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            error = new Label { AutoSize = true, ForeColor = Ui.Danger, MaximumSize = new Size(460, 0), Margin = new Padding(0, 8, 0, 0) };
            var ok = new PushButton { Primary = true, Text = "저장", AutoSize = true };
            var cancel = new PushButton { Text = "취소", AutoSize = true, DialogResult = DialogResult.Cancel };
            ok.Click += delegate { string e = Validate2(); if (e == null) { DialogResult = DialogResult.OK; } else error.Text = e; };
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
            outer.Controls.Add(grid); outer.Controls.Add(error); outer.Controls.Add(buttons);
            Controls.Add(outer);
            AcceptButton = ok; CancelButton = cancel; Ui.Dress(this);
        }

        protected T AddRow<T>(string label, T c, string hint = null) where T : Control
        {
            int r = grid.RowCount++;
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 12, 4) }, 0, r);
            if (hint == null) grid.Controls.Add(c, 1, r);
            else
            {
                var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
                c.Margin = new Padding(3, 4, 3, c is ComboBox ? 6 : 2);
                p.Controls.Add(c);
                p.Controls.Add(new Label { Text = hint, AutoSize = true, ForeColor = Ui.SubText, Font = Ui.F(8.5f), MaximumSize = new Size(340, 0), Margin = new Padding(3, 2, 3, 4) });
                grid.Controls.Add(p, 1, r);
            }
            return c;
        }

        protected abstract string Validate2(); // 문제 없으면 null
    }

    class LayerEditForm : EditDialog
    {
        readonly KeyCaptureBox key;
        readonly CheckBox shift;
        readonly ComboBox kind, value;
        readonly Label valueHint;
        public LayerBinding Result { get; private set; }

        static readonly string[] Kinds = { LayerBinding.KindKey, LayerBinding.KindShortcut, LayerBinding.KindText };

        public LayerEditForm(LayerBinding b) : base("CapsLock 레이어")
        {
            key = AddRow("누르는 키", new KeyCaptureBox { Width = 120, Text = b.Key }, "칸을 누르고 키를 누르세요 (Caps + 이 키)");
            shift = AddRow("", new CheckBox { Text = "Shift도 함께 누를 때만", AutoSize = true, Checked = b.Shift });
            kind = AddRow("종류", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 });
            kind.Items.AddRange(new object[] { "키 바꾸기", "단축키 보내기", "글자 입력" });
            kind.SelectedIndex = Math.Max(0, Array.IndexOf(Kinds, b.Kind));
            value = AddRow("동작", new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 240, Text = b.Value }, " ");
            valueHint = (Label)((FlowLayoutPanel)value.Parent).Controls[1];
            kind.SelectedIndexChanged += delegate { UpdateKind(); };
            UpdateKind();
            value.Text = b.Value;
        }

        void UpdateKind()
        {
            string t = value.Text;
            value.Items.Clear();
            if (kind.SelectedIndex == 0)
            {
                value.Items.AddRange(KeyNames.Common().ToArray());
                valueHint.Text = "목록에서 고르거나 키 이름을 적으세요. 예: Left, Home, Esc, CapsLock";
            }
            else if (kind.SelectedIndex == 1)
            {
                value.Items.AddRange(new object[] { "Ctrl+Right", "Ctrl+Left", "Ctrl+Home", "Ctrl+End", "Ctrl+Backspace", "Ctrl+Z", "Ctrl+Shift+Z", "Ctrl+Right, Left", "Win+D", "Alt+F4" });
                valueHint.Text = "예: Ctrl+Right.  여러 개를 차례로: Ctrl+Right, Left";
            }
            else valueHint.Text = "적은 글자를 그대로 입력해요. 예: =>";
            value.Text = t;
        }

        protected override string Validate2()
        {
            if (KeyNames.Parse(key.Text) == 0) return "누르는 키를 정하세요.";
            if (key.Text == "CapsLock") return "CapsLock 자체는 쓸 수 없어요.";
            string v = value.Text;
            string k = Kinds[kind.SelectedIndex];
            if (k == LayerBinding.KindKey)
            {
                if (KeyNames.Parse(v) == 0) return "모르는 키 이름이에요: " + v;
                v = KeyNames.Name(KeyNames.Parse(v)) ?? v.Trim();
            }
            else if (k == LayerBinding.KindShortcut)
            {
                string err;
                if (ShortcutStep.Parse(v, out err) == null) return err;
                v = v.Trim();
            }
            else if (string.IsNullOrEmpty(v)) return "입력할 글자를 적으세요.";
            Result = new LayerBinding(key.Text, k, v, shift.Checked);
            return null;
        }
    }

    class AppEditForm : EditDialog
    {
        readonly KeyCaptureBox key;
        readonly TextBox name, run, args;
        readonly ComboBox mode, match, matchValue;
        public AppHotkey Result { get; private set; }

        static readonly string[] Modes = { AppHotkey.ModeToggle, AppHotkey.ModeAllWindows, AppHotkey.ModeToggleFirst, AppHotkey.ModeExplorer };
        static readonly string[] Matches = { AppHotkey.MatchExe, AppHotkey.MatchTitle, AppHotkey.MatchClass };

        public AppEditForm(AppHotkey h) : base("Alt 앱 전환")
        {
            key = AddRow("키", new KeyCaptureBox { Width = 120, Text = h.Key }, "칸을 누르고 키를 누르세요 (Alt + 이 키)");
            name = AddRow("이름", new TextBox { Width = 240, Text = h.Name });
            mode = AddRow("동작", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 });
            mode.Items.AddRange(new object[] { "앞 창 최소화 / 앞으로", "그 앱 창 전부 함께 최소화 / 하나씩 복원", "찾은 첫 창 최소화 (스토어 앱)", "파일 탐색기 전용" });
            mode.SelectedIndex = Math.Max(0, Array.IndexOf(Modes, h.Mode));
            match = AddRow("창 찾는 방법", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 });
            match.Items.AddRange(new object[] { "실행 파일 이름", "창 제목에 포함", "창 종류(클래스)" });
            match.SelectedIndex = Math.Max(0, Array.IndexOf(Matches, h.Match));
            matchValue = AddRow("찾을 값", new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 240, Text = h.MatchValue }, "목록은 지금 열려 있는 창들이에요. 예: chrome.exe");
            foreach (var w in Win.Find(x => Win.Title(x).Length > 0))
            {
                string p = Win.ProcessName(w);
                if (!string.IsNullOrEmpty(p) && !matchValue.Items.Contains(p)) matchValue.Items.Add(p);
            }
            matchValue.Sorted = true;
            matchValue.Text = h.MatchValue;

            var runRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            run = new TextBox { Width = 300, Text = h.Run };
            var browse = new PushButton { Text = "찾아보기…", AutoSize = true };
            browse.Click += delegate
            {
                using (var d = new OpenFileDialog { Filter = "프로그램|*.exe;*.lnk;*.bat;*.cmd|모든 파일|*.*" })
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        run.Text = d.FileName;
                        if (match.SelectedIndex == 0 && matchValue.Text.Length == 0 && d.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            matchValue.Text = System.IO.Path.GetFileName(d.FileName);
                        if (name.Text.Length == 0) name.Text = System.IO.Path.GetFileNameWithoutExtension(d.FileName);
                    }
            };
            runRow.Controls.Add(run); runRow.Controls.Add(browse);
            AddRow("없으면 실행", runRow, "프로그램 경로, 또는 스토어 앱은 shell:AppsFolder\\… (%APPDATA% 같은 변수 사용 가능)");
            args = AddRow("실행 인수", new TextBox { Width = 300, Text = h.Args });

            mode.SelectedIndexChanged += delegate { UpdateMode(); };
            UpdateMode();

            // 콤보 상자가 만들어질 때 목록에서 앞부분만 같은 항목("Claude" → "claude.exe")을 멋대로 고르므로, 뜬 뒤 원래 값으로 되돌림
            string origValue = h.MatchValue;
            Shown += delegate { matchValue.SelectedIndex = -1; matchValue.Text = origValue; };
        }

        void UpdateMode()
        {
            bool explorer = mode.SelectedIndex == 3;
            match.Enabled = matchValue.Enabled = run.Enabled = args.Enabled = !explorer;
            if (mode.SelectedIndex == 1) match.SelectedIndex = 0; // 창 전부: 실행 파일 이름으로만
        }

        protected override string Validate2()
        {
            int vk = KeyNames.Parse(key.Text);
            if (vk == 0) return "키를 정하세요.";
            if (vk == 0x09 || vk == 0x73 || vk == 0x20 || vk == VK.ESCAPE) return "Alt + " + key.Text + "는 Windows 기본 단축키라 쓸 수 없어요.";
            if (name.Text.Trim().Length == 0) return "이름을 적으세요.";
            string m = Modes[mode.SelectedIndex];
            if (m != AppHotkey.ModeExplorer)
            {
                if (matchValue.Text.Trim().Length == 0) return "찾을 값을 적으세요.";
                if (run.Text.Trim().Length == 0) return "없을 때 실행할 것을 적으세요.";
            }
            Result = new AppHotkey(key.Text, name.Text.Trim(), Matches[match.SelectedIndex], matchValue.Text.Trim(), run.Text.Trim(), args.Text.Trim(), m);
            return null;
        }
    }
}
