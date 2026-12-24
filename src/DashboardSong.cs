// 대시보드 페이지: SongDeck
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildSong()
        {
            var page = NewPage("SongDeck", "Spotify, 유튜브 등에서 재생 중인 곡을 보여 주고 조작해요");
            page.Controls.Add(ModuleCard("\uE8D6", "SongDeck 사용", "작업 표시줄 위젯과 화면 위쪽 창을 함께 켜고 꺼요.", () => Settings.Current.SongEnabled, v => Settings.Current.SongEnabled = v));
            page.Controls.Add(new Card()
                .Add(Row("작업 표시줄 위젯", "시작 버튼 옆에 앨범 그림, 곡 제목, 이전·재생·다음 버튼을 보여 줘요. 누르면 큰 창이 떠요.", BoundToggle(() => Settings.Current.SongWidget, v => Settings.Current.SongWidget = v))).Add(Divider())
                .Add(Row("곡이 바뀌면 창 띄우기", "화면 위쪽 가운데에 2초 동안 보여 줘요.", BoundToggle(() => Settings.Current.SongOnChange, v => Settings.Current.SongOnChange = v))).Add(Divider())
                .Add(Row("볼륨 키를 누를 때도 창 띄우기", "재생 중일 때만 떠요. 재생·이전·다음 키를 누르면 항상 떠요.", BoundToggle(() => Settings.Current.SongOnVolume, v => Settings.Current.SongOnVolume = v))));
            page.Controls.Add(new Card().Add(Row("알아 둘 점", "전체 화면이나 제외 프로그램에서는 창이 저절로 뜨지 않아요. FluentFlyout이 켜져 있으면 겹치지 않게 숨어 있어요.", null)));
            return page;
        }
    }
}
