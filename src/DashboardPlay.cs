// 대시보드 페이지: PlayDeck
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildPlay()
        {
            var page = NewPage("PlayDeck", "동영상을 찍은 지점 그대로 이동해 보고, 90도 돌려 저장해요");
            page.Controls.Add(ModuleCard("\uE714", "PlayDeck 사용", File.Exists(Mpv.Dll) ? "끄면 우클릭 메뉴와 기본 앱 목록에서 빠져요." : "재생 엔진 파일(models\\mpv\\libmpv-2.dll)이 없어서 아직 재생할 수 없어요.", () => Settings.Current.PlayEnabled, v => Settings.Current.PlayEnabled = v));
            var def = new Button { Text = "기본 앱 설정 열기", AutoSize = true, FlatStyle = FlatStyle.System }; def.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=SGCtoys%20PlayDeck") { UseShellExecute = true }); } catch { } };
            var open = new Button { Text = "플레이어 열기", AutoSize = true, FlatStyle = FlatStyle.System }; open.Click += delegate { try { Process.Start(Application.ExecutablePath, "--play"); } catch { } };
            page.Controls.Add(new Card().Add(Row("더블클릭으로 열기", "Windows 설정에서 SGCtoys PlayDeck을 고르면 동영상을 더블클릭했을 때 바로 떠요.", def)).Add(Divider()).Add(Row("플레이어 열기", "동영상이나 자막 파일을 창에 끌어다 놓아도 돼요.", open)));
            page.Controls.Add(Section("재생"));
            var secs = new[] { 0.5, 1, 2, 3, 5, 10 }; var step = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120, Font = BodyFont }; foreach (var x in secs) step.Items.Add(x.ToString("0.#") + "초"); step.SelectedIndex = Math.Max(0, Array.IndexOf(secs, Settings.Current.PlayStep)); step.SelectedIndexChanged += delegate { Settings.Current.PlayStep = secs[step.SelectedIndex]; Settings.Save(); };
            var next = new CheckBox { AutoSize = true, Checked = Settings.Current.PlayNext }; next.CheckedChanged += delegate { Settings.Current.PlayNext = next.Checked; Settings.Save(); };
            page.Controls.Add(new Card().Add(Row("← → 이동 간격", "새로 여는 창부터 바뀌어요.", step)).Add(Divider()).Add(Row("끝나면 다음 동영상 재생", "같은 폴더에서 이름 순서로 이어져요.", next)));
            page.Controls.Add(Section("돌려서 저장"));
            page.Controls.Add(new Card().Add(Row("R 오른쪽 · L 왼쪽", "보고 있는 그 파일만 돌려 저장해요. 다시 압축하지 않아 화질과 소리가 그대로예요. MP4, MOV, MKV, WebM만 저장되고 나머지는 화면에서만 돌아가요.", null)));
            page.Controls.Add(Section("단축키"));
            page.Controls.Add(new Card().Add(Row("이동", "← →. Ctrl과 함께 5초, Shift와 함께 30초. 한 장면씩은 , 와 .", null)).Add(Divider()).Add(Row("재생", "Space 재생·멈춤, [ ] 속도, Backspace 원래 속도, B 구간 반복", null)).Add(Divider()).Add(Row("소리와 자막", "휠이나 ↑ ↓ 음량, M 음소거, V 자막 켜기·끄기, Z X 싱크, Alt+↑ ↓ 자막 크기", null)).Add(Divider()).Add(Row("그 밖에", "Enter 전체 화면, PgUp PgDn 앞뒤 동영상, Ctrl+S 장면 저장, Ctrl+E 폴더 열기, Esc 닫기", null)));
            return page;
        }
    }
}
