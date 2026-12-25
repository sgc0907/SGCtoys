// 대시보드 페이지: TitlePick (유튜브 제목 드래그). 동작은 chrome\youtube-title 확장이 하고, 여기서는 설치만 거든다
using System;
using System.IO;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        static string PickFolder { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "chrome", "youtube-title"); } }

        // 누르면 복사하고 잠깐 결과를 보여 준다
        static PushButton CopyButton(string text, string value)
        {
            var b = new PushButton { Text = text, AutoSize = true }; var t = new Timer { Interval = 1600 }; b.Disposed += delegate { t.Dispose(); };
            t.Tick += delegate { t.Stop(); b.Text = text; }; b.Click += delegate { try { Clipboard.SetText(value); b.Text = "복사했어요"; } catch (Exception) { b.Text = "다시 눌러 주세요"; } t.Stop(); t.Start(); }; return b;
        }

        Control PickLink() { var b = new PushButton { Text = "넣는 방법", AutoSize = true }; b.Click += delegate { BeginInvoke((Action)(() => ShowPage("pick"))); }; return b; }

        Control BuildPick()
        {
            var page = NewPage("TitlePick", "유튜브 제목을 드래그하면 글자만 골라지고, 클릭하면 그대로 영상이 열려요");
            if (!File.Exists(Path.Combine(PickFolder, "manifest.json"))) { page.Controls.Add(new Card().Add(Row("확장 파일이 없어요", "SGCtoys를 다시 설치하면 돌아와요.", null))); return page; }
            page.Controls.Add(Section("Chrome에 한 번만 넣기"));
            page.Controls.Add(new Card()
                .Add(Row("1. 확장 화면 열기", "주소를 복사해서 Chrome 주소창에 붙여넣고 Enter를 누르세요.", CopyButton("주소 복사", "chrome://extensions"))).Add(Divider())
                .Add(Row("2. 개발자 모드 켜기", "확장 화면 오른쪽 위에 있어요. 켜면 왼쪽 위에 버튼이 나와요.", null)).Add(Divider())
                .Add(Row("3. 폴더 고르기", "\"압축해제된 확장 프로그램을 로드합니다\"를 누르세요. 폴더 칸에 경로를 붙여넣고 \"폴더 선택\"을 누르면 돼요.", CopyButton("경로 복사", PickFolder))).Add(Divider())
                .Add(Row("4. 유튜브 새로고침", "이미 열려 있던 유튜브 탭은 새로고침해야 바뀌어요.", null)));
            page.Controls.Add(new Card().Add(Row("알아 둘 점", "Chrome이 SGCtoys 폴더에서 바로 읽으니 폴더를 옮기면 다시 넣어야 해요. 쓰지 않으려면 Chrome 확장 화면에서 꺼요.", null))); return page;
        }
    }
}
