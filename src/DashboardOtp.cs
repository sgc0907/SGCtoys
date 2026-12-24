// 대시보드: OTPVault (Authenticator)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildOtp()
        {
            var page = NewPage("OTPVault", "2단계 인증 코드(TOTP). 줄을 더블클릭하면 코드가 복사돼요");
            var entries = OtpStore.Load();

            var search = new TextBox { Width = 260, Font = BodyFont };
            var lv = NewList(new object[] { "서비스", 170 }, new object[] { "계정", 210 }, new object[] { "코드", 100 }, new object[] { "남은 초", 60 });
            lv.Height = 380;
            lv.Font = BodyFont;
            var note = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText, Margin = new Padding(12, 6, 0, 0) };

            Action fill = () =>
            {
                string q = search.Text.Trim();
                var sel = lv.SelectedItems.Count > 0 ? lv.SelectedItems[0].Tag : null;
                lv.BeginUpdate();
                lv.Items.Clear();
                var now = DateTime.UtcNow;
                foreach (var e in entries.OrderBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase))
                {
                    if (q.Length > 0 && (e.Label + " " + e.Account).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                    string code;
                    try { code = e.Code(now); } catch { code = "오류"; }
                    if (code.Length == 6) code = code.Substring(0, 3) + " " + code.Substring(3);
                    var it = new ListViewItem(new[] { (e.Favorite ? "★ " : "") + e.Label, e.Account, code, e.SecondsLeft(now).ToString() }) { Tag = e };
                    lv.Items.Add(it);
                    if (e == sel) it.Selected = true;
                }
                lv.EndUpdate();
                note.Text = entries.Count == 0 ? "아직 없어요. 아래 \"파일에서 가져오기\"로 넣어 주세요." : entries.Count + "개";
            };

            // Ente 자동 가져오기 등으로 저장소가 바뀌면 목록 다시 읽기 (열려 있던 화면이 비어 보이던 문제)
            EventHandler reload = (s2, e2) => BeginInvoke((Action)(() => { entries = OtpStore.Load(); fill(); }));
            OtpStore.Changed += reload;
            page.Disposed += delegate { OtpStore.Changed -= reload; };

            // 1초마다 코드·남은 시간 갱신 (목록 깜빡임 없이 글자만 바꿈)
            var timer = new Timer { Interval = 1000 };
            timer.Tick += delegate
            {
                var now = DateTime.UtcNow;
                foreach (ListViewItem it in lv.Items)
                {
                    var e = (OtpEntry)it.Tag;
                    string code;
                    try { code = e.Code(now); } catch { code = "오류"; }
                    if (code.Length == 6) code = code.Substring(0, 3) + " " + code.Substring(3);
                    if (it.SubItems[2].Text != code) it.SubItems[2].Text = code;
                    it.SubItems[3].Text = e.SecondsLeft(now).ToString();
                }
            };
            timer.Start();
            page.Disposed += delegate { timer.Dispose(); };

            Action copy = () =>
            {
                if (lv.SelectedItems.Count == 0) return;
                var e = (OtpEntry)lv.SelectedItems[0].Tag;
                try
                {
                    string code = e.Code(DateTime.UtcNow);
                    Clipboard.SetText(code);
                    note.Text = e.Label + " 코드를 복사했어요. 30초 뒤 클립보드에서 지워요.";
                    // 클립보드에 코드가 오래 남지 않도록
                    var clear = new Timer { Interval = 30000 };
                    clear.Tick += delegate { clear.Dispose(); try { if (Clipboard.ContainsText() && Clipboard.GetText() == code) Clipboard.Clear(); } catch { } };
                    clear.Start();
                }
                catch { }
            };
            lv.DoubleClick += delegate { copy(); };
            lv.KeyDown += (s, ev) => { if (ev.KeyCode == Keys.Enter || (ev.Control && ev.KeyCode == Keys.C)) { copy(); ev.Handled = true; } };
            search.TextChanged += delegate { fill(); };

            Action<string> import = text =>
            {
                int bad;
                int added = OtpStore.Import(entries, text, out bad);
                if (added > 0) OtpStore.Save(entries);
                fill();
                MessageBox.Show(this, added + "개를 가져왔어요." + (bad > 0 ? "\n읽지 못한 줄: " + bad + "개" : "") +
                    (added > 0 ? "\n\n가져온 원본 파일(평문 비밀키)은 이제 지워 주세요." : ""), "OTPVault");
            };

            var bar = ButtonBar(
                "복사", (Action)(() => copy()),
                "파일에서 가져오기…", (Action)(() =>
                {
                    using (var d = new OpenFileDialog { Title = "Ente Auth에서 내보낸 텍스트 파일", Filter = "텍스트|*.txt|모든 파일|*.*" })
                    {
                        if (d.ShowDialog(this) != DialogResult.OK) return;
                        string text;
                        try { text = File.ReadAllText(d.FileName); }
                        catch (Exception ex) { MessageBox.Show(this, "읽지 못했어요: " + ex.Message, "OTPVault"); return; }
                        import(text);
                    }
                }),
                "클립보드에서 가져오기", (Action)(() =>
                {
                    string text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
                    if (text.IndexOf("otpauth://", StringComparison.OrdinalIgnoreCase) < 0) { MessageBox.Show(this, "클립보드에 otpauth:// 줄이 없어요.", "OTPVault"); return; }
                    import(text);
                    Clipboard.Clear();
                }),
                "트레이 즐겨찾기", (Action)(() =>
                {
                    if (lv.SelectedItems.Count == 0) return;
                    var e = (OtpEntry)lv.SelectedItems[0].Tag;
                    bool on = !e.Favorite;
                    foreach (var x in entries) x.Favorite = false; // 하나만
                    e.Favorite = on;
                    OtpStore.Save(entries); fill();
                    SgcApp.Instance.OtpTray.Refresh();
                    note.Text = on ? "트레이 자물쇠를 누르면 " + e.Label + " 코드가 복사돼요." : "트레이 즐겨찾기를 껐어요.";
                }),
                "삭제", (Action)(() =>
                {
                    if (lv.SelectedItems.Count == 0) return;
                    var e = (OtpEntry)lv.SelectedItems[0].Tag;
                    if (MessageBox.Show(this, e.Label + " (" + e.Account + ")을 지울까요?\n지우면 이 PC에서는 코드를 다시 볼 수 없어요.", "OTPVault", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                    entries.Remove(e); OtpStore.Save(entries); fill(); SgcApp.Instance.OtpTray.Refresh();
                }));

            page.Controls.Add(new Card().Add(Row("찾기", null, search)).Add(lv).Add(bar).Add(note));

            // 즐겨찾기 코드 복사 단축키
            var hotBox = new ShortcutCaptureBox { Width = 150, Font = BodyFont };
            var hotNote = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText, Margin = new Padding(12, 0, 0, 6) };
            Action showHot = () => { hotBox.Text = Settings.Current.OtpHotkey.Length == 0 ? "꺼짐" : Settings.Current.OtpHotkey; };
            Action<string> setHot = v =>
            {
                string err = v.Length == 0 ? null : v == Settings.Current.RecordHotkey ? "RecDeck 녹화가 쓰고 있어요." : OtpHotkeyModule.Check(v);
                if (err != null) { hotNote.Text = v + ": " + err; return; }
                Settings.Current.OtpHotkey = v;
                Settings.Save();
                showHot();
                hotNote.Text = v.Length == 0 ? "단축키를 껐어요. 트레이 자물쇠를 누르면 복사돼요." : v + " 키로 바꿨어요.";
            };
            hotBox.Captured += setHot;
            showHot();
            page.Controls.Add(Section("단축키"));
            page.Controls.Add(new Card()
                .Add(Row("즐겨찾기 코드 복사", "칸을 누르고 쓰고 싶은 키를 누르세요. 바로 저장돼요.", hotBox))
                .Add(ButtonBar("기본값(F3)", (Action)(() => setHot("F3")), "단축키 끄기", (Action)(() => setHot(""))))
                .Add(hotNote));

            page.Controls.Add(Section("알아 둘 점"));
            page.Controls.Add(new Card()
                .Add(Row("가져오기", "Ente Auth → 설정 → 데이터 → 코드 내보내기 → \"일반 텍스트\"로 저장한 파일을 고르세요. 가져온 뒤 그 파일은 꼭 지우세요(비밀키가 그대로 들어 있어요).", null))
                .Add(Divider())
                .Add(Row("저장 방식", "비밀키는 Windows 계정에 묶어 암호화(DPAPI)해서 " + OtpStore.FilePath + "에 저장해요. 다른 PC나 다른 계정에서는 풀 수 없어요.", null))
                .Add(Divider())
                .Add(Row("백업", "이 PC가 고장 나면 코드도 사라지니 Ente Auth(또는 다른 백업)는 남겨 두세요.", null)));
            fill();
            return page;
        }
    }
}
