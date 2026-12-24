// 대시보드 페이지: DockClock, GlassLook, SizeDeck
using System;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        // 끄는 동안 화면에 바로 보이고, 놓으면 저장한다. 움직이면 그 모듈이 켜진다
        SoftSlider Slide(int min, int max, int home, Func<int> get, Action<int> set)
        {
            var s = new SoftSlider(min, max, home); s.SetSilently(get()); s.Moved += v => { set(v); app.Restyle(); }; s.Done += delegate { Save(); }; syncers.Add(() => s.SetSilently(get())); return s;
        }

        Control BuildClock()
        {
            var c = new Func<Settings>(() => Settings.Current); var page = NewPage("DockClock", "DockBar 오른쪽 시계의 크기와 보여 줄 것을 골라요");
            page.Controls.Add(ModuleCard("\uE823", "DockClock 사용", "끄면 원래 크기로 초와 날짜까지 보여 줘요.", () => c().DockClockEnabled, v => c().DockClockEnabled = v));
            page.Controls.Add(new Card()
                .Add(Row("크기", "막대를 끌면 시계가 바로 바뀌어요. 두 번 누르면 원래 크기로 돌아가요.", Slide(70, 140, 100, () => c().DockClockSize, v => { c().DockClockSize = v; c().DockClockEnabled = true; }))).Add(Divider())
                .Add(Row("초", "", BoundToggle(() => c().DockClockSeconds, v => { c().DockClockSeconds = v; c().DockClockEnabled = true; }))).Add(Divider())
                .Add(Row("날짜와 요일", "", BoundToggle(() => c().DockClockDate, v => { c().DockClockDate = v; c().DockClockEnabled = true; }))));
            page.Controls.Add(new Card().Add(Row("알아 둘 점", "DockBar를 켰을 때 보이는 시계예요. Windows 작업 표시줄의 시계는 바꾸지 않아요.", null))); return page;
        }

        Control BuildGlass()
        {
            var c = new Func<Settings>(() => Settings.Current); var page = NewPage("GlassLook", "독, FindDeck, 곡 정보 같은 유리판이 얼마나 비칠지 골라요");
            page.Controls.Add(ModuleCard("\uE790", "GlassLook 사용", "끄면 원래 유리로 돌아가요.", () => c().GlassLookEnabled, v => c().GlassLookEnabled = v));
            page.Controls.Add(new Card()
                .Add(Row("투명도", "높일수록 뒤 화면이 더 비쳐요. 80%를 넘기면 배경에 따라 글자가 잘 안 보일 수 있어요.", Slide(0, 100, 50, () => c().GlassClear, v => { c().GlassClear = v; c().GlassLookEnabled = true; }))).Add(Divider())
                .Add(Row("흐림", "낮출수록 뒤 화면의 모양이 또렷하게 보여요.", Slide(0, 100, 100, () => c().GlassBlur, v => { c().GlassBlur = v; c().GlassLookEnabled = true; }))).Add(Divider())
                .Add(Row("테두리 빛", "유리 가장자리가 반짝이는 정도예요.", Slide(0, 100, 50, () => c().GlassRim, v => { c().GlassRim = v; c().GlassLookEnabled = true; })))
                .Add(ButtonBar("원래 값으로", (Action)(() => { c().GlassClear = c().GlassRim = 50; c().GlassBlur = 100; Settings.Save(); }))));
            page.Controls.Add(new Card().Add(Row("알아 둘 점", "막대를 끄는 동안 독과 시계에서 바로 볼 수 있어요. 다른 유리판은 다음에 열 때 바뀌어요. Windows 설정에서 투명 효과를 끄면 유리 대신 단색으로 보여요.", null))); return page;
        }

        Control BuildSize()
        {
            var page = NewPage("SizeDeck", "탐색기 창 아래쪽에 폴더 크기를 보여 줘요");
            page.Controls.Add(ModuleCard("\uE8B7", "SizeDeck 사용", "폴더를 고르면 그 폴더의 크기를, 고르지 않으면 지금 폴더의 크기를 보여 줘요.", () => Settings.Current.SizeEnabled, v => Settings.Current.SizeEnabled = v));
            page.Controls.Add(new Card().Add(Row("큰 것부터 보기", "크기를 누르면 안에 든 항목이 큰 순서로 펼쳐져요. 폴더를 누르면 그 안으로 들어가고, 파일을 누르면 탐색기에서 골라 줘요.", null)).Add(Divider()).Add(Row("크기를 아는 방법", "FindDeck의 파일 색인을 써요. 색인하지 않는 USB 같은 디스크에서는 \"크기 세기\"를 눌렀을 때만 세요.", null))); return page;
        }
    }
}
