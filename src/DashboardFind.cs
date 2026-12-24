// 대시보드 페이지: FindDeck
using System;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildFind()
        {
            var page = NewPage("FindDeck", "단축키 하나로 파일, 프로그램, 계산을 한 창에서 찾아요");
            page.Controls.Add(ModuleCard("\uE721", "FindDeck 사용", "단축키를 누르고 바로 입력하세요. 다시 누르거나 Esc를 누르면 닫혀요.", () => Settings.Current.FindEnabled, v => Settings.Current.FindEnabled = v));
            var box = new ShortcutCaptureBox { Width = 150, Font = BodyFont }; var note = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText, Margin = new Padding(12, 0, 0, 6) }; Action show = () => box.Text = Settings.Current.FindHotkey.Length == 0 ? "꺼짐" : Settings.Current.FindHotkey;
            Action<string> set = v => { string err = v.Length == 0 || v == "Alt+Space" ? null : v == Settings.Current.OtpHotkey || v == Settings.Current.RecordHotkey ? "다른 기능이 쓰고 있어요." : OtpHotkeyModule.Check(v); if (err != null) { note.Text = v + ": " + err; return; } Settings.Current.FindHotkey = v; Settings.Save(); show(); note.Text = v.Length == 0 ? "단축키를 껐어요." : v + " 키로 바꿨어요."; }; box.Captured += set; show();
            page.Controls.Add(new Card().Add(Row("여는 단축키", "칸을 누르고 쓰고 싶은 키를 누르세요. 제외한 프로그램에서는 열리지 않아요.", box)).Add(ButtonBar("기본값(Alt+Space)", (Action)(() => set("Alt+Space")), "지금 열기", (Action)(() => app.Find.Toggle()))).Add(note));

            var st = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText, Margin = new Padding(12, 0, 0, 6), Text = "확인하는 중" }; var client = new FindClient();
            Action check = () => ThreadPool.QueueUserWorkItem(delegate { string t = !FindClient.HasEngine ? "꺼져 있어요. 켜면 관리자 승인 창이 한 번 떠요." : (client.Status() ?? "켜는 중이에요. 잠시 뒤 다시 확인하세요.") + (FindClient.Outdated ? " 새 버전이 있어요. 켜기를 누르면 바뀌어요." : ""); try { BeginInvoke((Action)(() => st.Text = t)); } catch (InvalidOperationException) { } }); check();
            Action<Func<string>> go = f => { st.Text = "진행하는 중"; ThreadPool.QueueUserWorkItem(delegate { string e = f(); Thread.Sleep(e == null ? 1500 : 0); try { BeginInvoke((Action)(() => { if (e != null) st.Text = e; else check(); })); } catch (InvalidOperationException) { } }); };
            page.Controls.Add(Section("파일 색인")); page.Controls.Add(new Card().Add(Row("모든 디스크의 파일 이름", "NTFS 디스크의 파일 목록을 메모리에 두고 바뀌는 대로 따라가요. 파일 내용은 읽지 않아요.", null)).Add(st).Add(ButtonBar("켜기", (Action)(() => go(FindClient.Install)), "끄기", (Action)(() => go(FindClient.Remove)), "상태 확인", check)));
            page.Controls.Add(Section("이렇게 찾아요"));
            page.Controls.Add(new Card().Add(Row("보고서 2026", "띄어 쓰면 모두 들어간 이름, |는 둘 중 하나, 앞에 !를 붙이면 빼고 찾아요.", null)).Add(Divider()).Add(Row("*.psd   ext:mp4;mkv", "이름 모양이나 확장자로 찾아요.", null)).Add(Divider()).Add(Row("size:>1gb   dm:today   folder:사진", "크기, 바뀐 날짜(dm:2026-12), 폴더만.", null)).Add(Divider()).Add(Row("\\Downloads\\ 영수증", "\\가 있으면 폴더 경로까지 봐요.", null)).Add(Divider())
                .Add(Row("ㅋㅋㅇ   zkzkdh", "프로그램은 초성이나 한영을 바꿔 친 것도 찾아요.", null)).Add(Divider()).Add(Row("12500*1.1   sqrt(2)   30평   10km", "계산 결과는 Enter로 복사돼요.", null)));
            page.Controls.Add(new Card().Add(Row("자주 연 항목", "빈 창에 보여 줄 목록이에요. 이 PC에만 저장돼요.", null)).Add(ButtonBar("기록 지우기", (Action)(() => FindHistory.Clear()))));
            return page;
        }
    }
}
