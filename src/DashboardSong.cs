// 대시보드 페이지: SongDeck
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildSong()
        {
            var page = NewPage("SongDeck", "Spotify, 유튜브 등에서 재생 중인 곡을 보여 주고 조작해요");
            page.Controls.Add(ModuleCard("\uE8D6", "SongDeck 사용", "독이나 작업 표시줄의 곡 정보와 큰 창을 함께 켜고 꺼요.", () => Settings.Current.SongEnabled, v => Settings.Current.SongEnabled = v));
            page.Controls.Add(new Card()
                .Add(Row("작업 표시줄 위젯", "시작 버튼 옆에 앨범 그림, 곡 제목, 이전·재생·다음 버튼을 보여 줘요. 누르면 큰 창이 떠요.", BoundToggle(() => Settings.Current.SongWidget, v => Settings.Current.SongWidget = v))).Add(Divider())
                .Add(Row("곡이 바뀌면 창 띄우기", "독 옆의 곡 정보가 잠깐 커졌다가 돌아가요. 독을 쓰지 않으면 화면 위쪽 가운데에 떠요.", BoundToggle(() => Settings.Current.SongOnChange, v => Settings.Current.SongOnChange = v))).Add(Divider())
                .Add(Row("볼륨 키를 누를 때도 창 띄우기", "재생 중일 때만 떠요. 재생·이전·다음 키를 누르면 항상 떠요.", BoundToggle(() => Settings.Current.SongOnVolume, v => Settings.Current.SongOnVolume = v))));
            page.Controls.Add(Section("마우스로 조작"));
            page.Controls.Add(new Card().Add(Row("독 옆 곡 정보에서 휠로 곡 넘기기", "휠을 아래로 굴리면 다음 곡, 위로 굴리면 이전 곡, 휠 버튼을 누르면 재생하거나 멈춰요. 화면 왼쪽 아래 구석에서도 돼요. CD를 눌러도 재생하거나 멈춰요. 재생 중인 곡이 없어 비어 있을 때 휠 버튼을 두 번 누르면 Spotify를 켜고 바로 재생해요.", BoundToggle(() => Settings.Current.SongMouse, v => Settings.Current.SongMouse = v))));
            page.Controls.Add(Section("Spotify 좋아요"));
            var tie = new PushButton { Text = "연결하기", AutoSize = true }; var tieRow = Row("Spotify와 연결", " ", tie); var tell = (Label)((TableLayoutPanel)tieRow).GetControlFromPosition(0, 0).Controls[1]; var watch = new Timer { Interval = 700 }; string wrong = null; bool work = false; tie.Disposed += delegate { watch.Dispose(); };
            System.Action show = () =>
            {
                bool has = SpotifyLike.HasTool, live = SpotifyLike.Connected, added = has && SpotifyLike.Added;
                string t = work ? "Spicetify로 적용하는 중이에요. 1분쯤 걸릴 수 있어요." : wrong != null ? "연결하지 못했어요. " + wrong : live ? "연결됐어요. Spotify 곡이 나올 때 하트 버튼이 보여요." : added ? "Spotify를 껐다 켜면 연결돼요. 그래도 안 되면 다시 연결해 보세요." : has ? "Spicetify로 작은 확장 하나를 Spotify에 넣어요. 음악은 끊기지 않고, Spotify를 다음에 켤 때부터 돼요." : "Spicetify가 설치된 PC에서만 쓸 수 있어요.";
                if (tell.Text != t) tell.Text = t; string b = work ? "적용 중" : added ? (live ? "연결 끊기" : "다시 연결") : "연결하기"; if (tie.Text != b) tie.Text = b; if (tie.Enabled != (has && !work)) tie.Enabled = has && !work;
            };
            tie.Click += delegate { bool on = !(SpotifyLike.Added && SpotifyLike.Connected); work = true; wrong = null; show(); System.Threading.ThreadPool.QueueUserWorkItem(delegate { wrong = SpotifyLike.Add(on); work = false; }); };
            watch.Tick += delegate { if (page.Visible) show(); }; show(); watch.Start();
            page.Controls.Add(new Card().Add(Row("좋아요 버튼", "Spotify 곡에 하트 버튼을 보여 줘요. 누르면 좋아요 표시한 곡에 넣고, 다시 누르면 빼요.", BoundToggle(() => Settings.Current.SongLike, v => Settings.Current.SongLike = v))).Add(Divider()).Add(tieRow));
            page.Controls.Add(Section("위젯 추가 기능"));
            page.Controls.Add(new Card()
                .Add(Row("소리 막대", "재생 중에 소리에 맞춰 움직이는 막대 15개를 위젯 옆에 보여 줘요. 켜면 CPU를 조금 써요.", BoundToggle(() => Settings.Current.SongBars, v => Settings.Current.SongBars = v))).Add(Divider())
                .Add(Row("소리 막대를 가운데에서 위아래로", "끄면 바닥에서 위로 올라와요.", BoundToggle(() => Settings.Current.SongBarsCentered, v => Settings.Current.SongBarsCentered = v))).Add(Divider())
                .Add(Row("위젯에 재생 막대", "곡이 어디까지 나왔는지 제목 아래에 가는 줄로 보여 줘요.", BoundToggle(() => Settings.Current.SongWidgetProgress, v => Settings.Current.SongWidgetProgress = v))).Add(Divider())
                .Add(Row("긴 제목 흐르기", "제목이 잘리면 곡이 바뀔 때나 마우스를 올렸을 때 한 번 흘려서 끝까지 보여 줘요.", BoundToggle(() => Settings.Current.SongWidgetScroll, v => Settings.Current.SongWidgetScroll = v))).Add(Divider())
                .Add(Row("멈추면 위젯 숨기기", "일시정지하고 10초가 지나면 숨기고, 다시 재생하면 나와요.", BoundToggle(() => Settings.Current.SongHidePaused, v => Settings.Current.SongHidePaused = v))));
            page.Controls.Add(Section("곡 창 추가 기능"));
            page.Controls.Add(new Card()
                .Add(Row("작은 창", "앨범 그림, 제목, 이전·재생·다음만 있는 낮은 창으로 바꿔요.", BoundToggle(() => Settings.Current.SongCompact, v => Settings.Current.SongCompact = v))).Add(Divider())
                .Add(Row("계속 띄우기", "곡이 있는 동안 창을 닫지 않아요. 위젯을 누르면 다음 곡까지 닫혀요.", BoundToggle(() => Settings.Current.SongAlwaysShow, v => Settings.Current.SongAlwaysShow = v))));
            page.Controls.Add(Section("재생하는 앱"));
            var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Font = BodyFont }; mode.Items.AddRange(new object[] { "적은 앱은 빼고", "적은 앱만" });
            mode.SelectedIndex = Settings.Current.SongFilterOnly ? 1 : 0; mode.SelectedIndexChanged += delegate { if (syncing) return; Settings.Current.SongFilterOnly = mode.SelectedIndex == 1; Save(); }; syncers.Add(() => mode.SelectedIndex = Settings.Current.SongFilterOnly ? 1 : 0);
            var apps = new TextBox { Width = 200, Font = BodyFont, Text = Settings.Current.SongFilterApps }; apps.Leave += delegate { if (apps.Text != Settings.Current.SongFilterApps) { Settings.Current.SongFilterApps = apps.Text; Save(); } };
            page.Controls.Add(new Card()
                .Add(Row("다른 앱 자동으로 멈추기", "새로 재생을 시작하면 원래 재생 중이던 앱을 멈춰요. 같은 브라우저의 탭끼리는 구분하지 못해요.", BoundToggle(() => Settings.Current.SongPauseOthers, v => Settings.Current.SongPauseOthers = v))).Add(Divider())
                .Add(Row("앱 골라 보기", "어떤 앱의 곡을 보여 줄지 정해요.", BoundToggle(() => Settings.Current.SongFilter, v => Settings.Current.SongFilter = v))).Add(Divider())
                .Add(Row("방식", "아래에 적은 앱을 뺄지, 그 앱만 볼지", mode)).Add(Divider())
                .Add(Row("앱 이름", "쉼표로 나눠 적어요. 예: chrome, spotify", apps)));
            page.Controls.Add(new Card().Add(Row("알아 둘 점", "전체 화면이나 제외 프로그램에서는 창이 저절로 뜨지 않아요. FluentFlyout이 켜져 있으면 겹치지 않게 숨어 있어요.", null)));
            return page;
        }
    }
}
