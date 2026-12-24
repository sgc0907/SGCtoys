// 대시보드 페이지: ViewDeck
using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildView()
        {
            var page = NewPage("ViewDeck", "사진과 그림을 빠르게 넘겨 보고, 90도 돌려 바로 저장해요");
            page.Controls.Add(ModuleCard("\uE91B", "ViewDeck 사용", "끄면 우클릭 메뉴와 기본 앱 목록에서 빠져요.", () => Settings.Current.ViewEnabled, v => Settings.Current.ViewEnabled = v));
            var def = new Button { Text = "기본 앱 설정 열기", AutoSize = true, FlatStyle = FlatStyle.System }; def.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=SGCtoys%20ViewDeck") { UseShellExecute = true }); } catch { } };
            var open = new Button { Text = "뷰어 열기", AutoSize = true, FlatStyle = FlatStyle.System }; open.Click += delegate { try { Process.Start(Application.ExecutablePath, "--view"); } catch { } };
            page.Controls.Add(new Card().Add(Row("더블클릭으로 열기", "Windows 설정에서 SGCtoys ViewDeck을 고르면 그림을 더블클릭했을 때 바로 떠요.", def)).Add(Divider()).Add(Row("뷰어 열기", "그림이나 폴더를 창에 끌어다 놓아도 돼요.", open)));
            page.Controls.Add(Section("돌려서 저장"));
            page.Controls.Add(new Card().Add(Row("R 오른쪽 · L 왼쪽", "보고 있는 그 파일만 90도 돌려 바로 저장해요. JPG, PNG, GIF, BMP, TIFF는 화질이 그대로예요. WebP는 다시 압축해서 아주 조금 달라질 수 있어요.", null)));
            page.Controls.Add(Section("단축키"));
            page.Controls.Add(new Card().Add(Row("넘기기", "휠, ← →, Space. 처음과 끝은 Home, End", null)).Add(Divider()).Add(Row("확대", "Ctrl+휠, + -. 창에 맞춤은 0, 원래 크기는 1. 커진 그림은 끌어서 옮겨요.", null)).Add(Divider()).Add(Row("전체 화면", "Enter. 더블클릭하면 창이 최대화돼요. 닫기는 Esc", null)).Add(Divider()).Add(Row("그 밖에", "휴지통으로 Delete, 복사 Ctrl+C, 폴더 열기 Ctrl+E, 사진 정보 I, 슬라이드 쇼 S", null)));
            return page;
        }
    }
}
