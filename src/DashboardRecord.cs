// 대시보드 페이지: RecDeck
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildRecord()
        {
            var page = NewPage("RecDeck", "화면을 골라 mp4로 녹화해요. 워터마크나 시간 제한이 없어요");
            page.Controls.Add(ModuleCard("\uE714", "RecDeck 사용", "단축키를 누르고 영역을 끌거나 창을 클릭하면 바로 녹화해요. 다시 누르면 저장돼요.", () => Settings.Current.RecordEnabled, v => Settings.Current.RecordEnabled = v));

            var box = new ShortcutCaptureBox { Width = 150, Font = BodyFont }; var note = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText, Margin = new Padding(12, 0, 0, 6) };
            Action show = () => box.Text = Settings.Current.RecordHotkey.Length == 0 ? "꺼짐" : Settings.Current.RecordHotkey;
            Action<string> set = v =>
            {
                string err = v.Length == 0 ? null : v == Settings.Current.OtpHotkey ? "OTPVault가 쓰고 있어요." : OtpHotkeyModule.Check(v);
                if (err != null) { note.Text = v + ": " + err; return; }
                Settings.Current.RecordHotkey = v; Settings.Save(); show(); note.Text = v.Length == 0 ? "단축키를 껐어요. 트레이 메뉴에서 녹화할 수 있어요." : v + " 키로 바꿨어요.";
            };
            box.Captured += set; show();
            page.Controls.Add(new Card().Add(Row("녹화 시작·중지", "칸을 누르고 쓰고 싶은 키를 누르세요. 게임처럼 제외한 프로그램에서는 시작되지 않아요.", box))
                .Add(ButtonBar("기본값(Shift+F1)", (Action)(() => set("Shift+F1")), "단축키 끄기", (Action)(() => set("")))).Add(note));

            var fps = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 }; fps.Items.AddRange(new object[] { "30", "60" }); fps.SelectedItem = Settings.Current.RecordFps.ToString();
            fps.SelectionChangeCommitted += delegate { Settings.Current.RecordFps = int.Parse((string)fps.SelectedItem); Settings.Save(); };
            page.Controls.Add(Section("녹화 설정"));
            page.Controls.Add(new Card()
                .Add(Row("PC 소리 녹음", null, BoundToggle(() => Settings.Current.RecordSound, v => Settings.Current.RecordSound = v))).Add(Divider())
                .Add(Row("마이크 녹음", "기본 마이크 소리를 PC 소리와 섞어요.", BoundToggle(() => Settings.Current.RecordMic, v => Settings.Current.RecordMic = v))).Add(Divider())
                .Add(Row("마우스 포인터 보이기", "끄면 영상에 마우스가 찍히지 않아요.", BoundToggle(() => Settings.Current.RecordCursor, v => Settings.Current.RecordCursor = v))).Add(Divider())
                .Add(Row("초당 장면 수", "60이 부드럽고, 30은 파일이 작아요.", fps)));

            var where = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText, Margin = new Padding(12, 0, 0, 6) };
            Func<string> dir = () => string.IsNullOrEmpty(Settings.Current.RecordDir) ? Recorder.DefaultDir : Settings.Current.RecordDir; Action showDir = () => where.Text = dir(); showDir();
            page.Controls.Add(new Card().Add(Row("저장 폴더", null, null)).Add(where).Add(ButtonBar(
                "바꾸기", (Action)(() => { using (var d = new FolderBrowserDialog { SelectedPath = dir() }) if (d.ShowDialog(this) == DialogResult.OK) { Settings.Current.RecordDir = d.SelectedPath; Settings.Save(); showDir(); } }),
                "폴더 열기", (Action)(() => { try { Directory.CreateDirectory(dir()); Process.Start("explorer.exe", "\"" + dir() + "\""); } catch { } }))));

            page.Controls.Add(Section("영역 고르기"));
            page.Controls.Add(new Card().Add(Row("영역", "마우스로 끌어서 선택", null)).Add(Divider()).Add(Row("창", "창을 클릭. 녹화 중에 창을 옮겨도 녹화 영역은 처음 자리에 있어요.", null)).Add(Divider())
                .Add(Row("모니터 전체", "Enter 키 (마우스가 있는 모니터)", null)).Add(Divider()).Add(Row("취소", "Esc 또는 마우스 오른쪽 버튼", null)));
            ThreadPool.QueueUserWorkItem(delegate { if (Recorder.Ffmpeg() == null) try { BeginInvoke((Action)(() => note.Text = "화면 녹화를 지원하는 FFmpeg(8.1 이상)가 없어서 녹화할 수 없어요.")); } catch { } });
            return page;
        }
    }
}
