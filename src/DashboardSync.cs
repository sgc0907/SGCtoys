// 대시보드 페이지: SyncDeck
using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildSync()
        {
            var page = NewPage("SyncDeck", "Syncthing을 켜 두고, 동기화 상태를 트레이에서 보여 줘요");
            page.Controls.Add(ModuleCard("\uE895", "SyncDeck 사용", "트레이의 구름 아이콘을 누르면 폴더와 기기 상태가 나와요.", () => Settings.Current.SyncEnabled, v => Settings.Current.SyncEnabled = v));
            var st = new Label { AutoSize = true, Font = SmallFont, ForeColor = Ui.SubText, Margin = new Padding(3, 0, 0, 6) }; var sync = app == null ? null : app.Sync;
            Action show = () => { if (!page.IsDisposed) st.Text = !Settings.Current.SyncEnabled ? "꺼져 있어요." : sync == null || sync.Now.Text.Length == 0 ? "상태를 읽는 중이에요." : sync.Now.Text; };
            if (sync != null) { sync.Changed += show; page.Disposed += delegate { sync.Changed -= show; }; } syncers.Add(show); show();
            page.Controls.Add(Section("지금 상태")); page.Controls.Add(new Card().Add(Row("동기화", null, null)).Add(st).Add(ButtonBar("Syncthing 설정 열기", (Action)(() => { if (sync != null) sync.OpenWeb(); }), "지금 다시 확인", (Action)(() => { if (sync != null) sync.Rescan(); }))));
            page.Controls.Add(Section("동작 방식")); page.Controls.Add(new Card()
                .Add(Row("Syncthing 켜기", SyncModule.Other ? "지금은 SyncTrayzor가 켜고 있어서, SyncDeck은 상태만 보여 줘요. SyncTrayzor를 끄고 시작 프로그램에서 빼면 SyncDeck이 이어받아요." : "SGCtoys가 시작할 때 함께 켜고, 꺼지면 다시 켜요.", null)).Add(Divider())
                .Add(Row("설정 폴더", SyncModule.Home, null)).Add(Divider())
                .Add(Row("폴더와 기기 추가", "Syncthing 설정 화면에서 해요. 지금 쓰던 폴더와 기기는 그대로예요.", null)));
            return page;
        }
    }
}
