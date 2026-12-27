// 대시보드 페이지: DockBar, DockClock, GlassLook, SizeDeck
using System;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        // 끄는 동안 화면에 바로 보이고, 놓으면 저장한다. 움직이면 그 모듈이 켜진다
        SoftSlider Slide(int min, int max, int home, Func<int> get, Action<int> set, string unit = "%")
        {
            var s = new SoftSlider(min, max, home) { Unit = unit }; s.SetSilently(get()); s.Moved += v => { set(v); app.Restyle(); }; s.Done += delegate { Save(); }; syncers.Add(() => s.SetSilently(get())); return s;
        }

        Control BuildDock()
        {
            var c = new Func<Settings>(() => Settings.Current); var page = NewPage("DockBar", "작업 표시줄 대신 쓰는 독의 위아래 빈칸과 두께를 골라요");
            page.Controls.Add(ModuleCard("\uE75B", "DockBar 사용", "끄면 Windows 작업 표시줄이 돌아와요.", () => c().DockEnabled, v => c().DockEnabled = v));
            page.Controls.Add(new Card()
                .Add(Row("독 위 빈칸", "독과 그 위에 놓인 창 사이예요. 크게 연 창은 여기까지만 내려와요.", Slide(0, 60, 8, () => c().DockTop, v => c().DockTop = v, "px"))).Add(Divider())
                .Add(Row("독 아래 빈칸", "독과 화면 아래쪽 끝 사이예요.", Slide(0, 60, 8, () => c().DockEdge, v => c().DockEdge = v, "px"))).Add(Divider())
                .Add(Row("독 안쪽 여백", "아이콘 위아래와 유리판 사이예요. 늘리면 독이 두꺼워져요.", Slide(0, 40, 8, () => c().DockPad, v => c().DockPad = v, "px")))
                .Add(ButtonBar("원래 값으로", (Action)(() => { c().DockPad = c().DockEdge = c().DockTop = 8; Settings.Save(); }))));
            page.Controls.Add(new Card().Add(Row("입력 언어", "시계 옆에 한글이면 가, 영문이면 A를 보여 줘요. 누르면 한/영이 바뀌고, 오른쪽 버튼으로 누르면 언어를 고를 수 있어요.", BoundToggle(() => c().DockIme, v => { c().DockIme = v; Settings.Save(); }))).Add(Divider()).Add(Row("숨긴 아이콘을 무지개색 순서로", "시계 옆 화살표를 누르면 나오는 아이콘이에요. 끄면 끌어서 바꾼 순서를 따라요.", BoundToggle(() => c().TrayRainbow, v => { c().TrayRainbow = v; Settings.Save(); })))); return page;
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
                .Add(Row("투명도", "높일수록 뒤 화면이 더 비쳐요. 100%는 색을 입히지 않은 맑은 유리예요.", Slide(0, 100, 50, () => c().GlassClear, v => { c().GlassClear = v; c().GlassLookEnabled = true; }))).Add(Divider())
                .Add(Row("흐림", "0%면 뒤 화면이 그대로 보이고, 200%면 색만 은은하게 번져요.", Slide(0, 200, 100, () => c().GlassBlur, v => { c().GlassBlur = v; c().GlassLookEnabled = true; }))).Add(Divider())
                .Add(Row("테두리 빛", "유리 가장자리가 반짝이는 정도예요.", Slide(0, 100, 50, () => c().GlassRim, v => { c().GlassRim = v; c().GlassLookEnabled = true; }))).Add(Divider())
                .Add(Row("굴절", "유리 가장자리에서 뒤 화면이 휘는 정도예요.", Slide(0, 100, 50, () => c().GlassBend, v => { c().GlassBend = v; c().GlassLookEnabled = true; }))).Add(Divider())
                .Add(Row("그림자", "유리판 아래에 드리우는 그림자의 진하기예요.", Slide(0, 100, 50, () => c().GlassShade, v => { c().GlassShade = v; c().GlassLookEnabled = true; })))
                .Add(ButtonBar("원래 값으로", (Action)(() => { c().GlassClear = c().GlassRim = c().GlassBend = c().GlassShade = 50; c().GlassBlur = 100; Settings.Save(); }))));
            page.Controls.Add(new Card().Add(Row("알아 둘 점", "막대를 끄는 동안 독과 시계에서 바로 볼 수 있어요. 다른 유리판은 다음에 열 때 바뀌어요. Windows 설정에서 투명 효과를 끄면 유리 대신 단색으로 보여요.", null))); return page;
        }

        Control BuildFree()
        {
            var page = NewPage("FreeDeck", "사용 중이라 지우지 못할 때, 잡고 있는 프로그램을 알려 줘요");
            page.Controls.Add(ModuleCard("\uE785", "FreeDeck 사용", "Windows의 '사용 중인 폴더', '사용 중인 파일' 창이 뜨면 바로 아래에 나와요. 이름 바꾸기와 옮기기가 막혔을 때도 나와요.", () => Settings.Current.FreeEnabled, v => Settings.Current.FreeEnabled = v));
            page.Controls.Add(new Card().Add(Row("끝내고 다시 시도", "프로그램을 바로 끝내고, 더 잡고 있는 것이 없으면 다시 시도까지 눌러요. 저장하지 않은 내용은 사라져요.", null)).Add(Divider()).Add(Row("끝낼 수 없는 것", "Windows가 돌아가는 데 필요한 프로그램에는 버튼이 없어요. 관리자 권한으로 켠 프로그램은 승인 창이 한 번 떠요.", null)));
            return page;
        }
        Control BuildSize()
        {
            var page = NewPage("SizeDeck", "탐색기 창 아래쪽에 폴더 크기를 보여 줘요");
            page.Controls.Add(ModuleCard("\uE8B7", "SizeDeck 사용", "폴더를 고르면 그 폴더의 크기를, 고르지 않으면 지금 폴더의 크기를 보여 줘요.", () => Settings.Current.SizeEnabled, v => Settings.Current.SizeEnabled = v));
            page.Controls.Add(new Card().Add(Row("큰 것부터 보기", "크기를 누르면 안에 든 항목이 큰 순서로 펼쳐져요. 폴더를 누르면 그 안으로 들어가고, 파일을 누르면 탐색기에서 골라 줘요.", null)).Add(Divider()).Add(Row("크기를 아는 방법", "FindDeck의 파일 색인을 써요. 색인하지 않는 USB 같은 디스크에서는 \"크기 세기\"를 눌렀을 때만 세요.", null))); return page;
        }
    }
}
