// 대시보드 페이지: ZipDeck
using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildZip()
        {
            var page = NewPage("ZipDeck", "탐색기 우클릭으로 압축하고 풀어요. 압축 파일 안을 폴더처럼 볼 수도 있어요");
            page.Controls.Add(ModuleCard("\uF012", "ZipDeck 사용", "끄면 우클릭 메뉴가 사라져요.", () => Settings.Current.ZipEnabled, v => Settings.Current.ZipEnabled = v));
            var def = new Button { Text = "기본 앱 설정 열기", AutoSize = true, FlatStyle = FlatStyle.System };
            def.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=SGCtoys%20ZipDeck") { UseShellExecute = true }); } catch { } };
            page.Controls.Add(new Card().Add(Row("더블클릭으로 열기", "zip을 더블클릭했을 때 ZipDeck이 열리게 하려면 Windows 설정에서 SGCtoys ZipDeck을 골라 주세요. Windows는 이 선택을 사용자만 바꿀 수 있게 막아 둬요.", def)));
            page.Controls.Add(Section("우클릭 메뉴"));
            page.Controls.Add(new Card()
                .Add(Row("알아서 풀기", "안에 든 게 하나면 그 자리에, 여러 개면 새 폴더를 만들어 풀어요.", null)).Add(Divider())
                .Add(Row("바로 zip으로 압축", "고른 파일·폴더를 같은 자리에 zip으로 만들어요.", null)).Add(Divider())
                .Add(Row("옵션 정해서 압축", "zip·7z·tar.gz 형식, 압축 정도, 암호(zip, AES-256)를 정해요.", null)));
            page.Controls.Add(Section("지원 형식"));
            page.Controls.Add(new Card()
                .Add(Row("풀기", "zip, 7z, rar, tar, gz, bz2, xz, zst, cab, lzh, iso. 한글 이름(CP949)도 알아서 읽어요.", null)).Add(Divider())
                .Add(Row("아직 안 되는 것", "alz, egg, 여러 조각으로 나뉜 압축 파일, 암호 걸린 7z·rar", null)));
            return page;
        }
    }
}
