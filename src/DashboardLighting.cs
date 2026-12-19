// Lighting 페이지: 본체 팬(ASUS ARGB 헤더)·그래픽카드(MSI) 조명 끄기/색 바꾸기 (OpenRGB SDK)
using System;
using System.Drawing;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildLighting()
        {
            var page = NewPage("Lighting", "본체 팬·그래픽카드 조명을 끄거나 색을 바꿔요 (OpenRGB를 통해 제어)");
            page.Controls.Add(ModuleCard("\uE781", "모니터 끌 때 조명도 끄기", "Brightness의 \"모니터 모두 끄기\"를 누르면 조명도 끄고, 키보드·마우스 입력이 있으면 되돌려요.",
                () => Settings.Current.LightingWithMonitorOff, v => Settings.Current.LightingWithMonitorOff = v));

            var note = new Label { AutoSize = true, ForeColor = Ui.SubText, Font = BodyFont, MaximumSize = new Size(620, 0), Margin = new Padding(0, 6, 0, 0) };
            Action<string, string> done = (err, ok) => BeginInvoke((Action)(() => note.Text = err == null ? ok : "실패: " + err));
            Action<uint, string> color = (rgb, label) => Worker.Enqueue(() => done(OpenRgb.SetAll(rgb), label));

            var flow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Ui.Card };
            flow.Controls.Add(new Label { Text = "모든 장치 (팬 + 그래픽카드)", Font = BodyFont, ForeColor = Ui.Text, AutoSize = true });
            flow.Controls.Add(ButtonBar(
                "끄기", (Action)(() => color(0, "조명을 껐어요.")),
                "흰색", (Action)(() => color(0xFFFFFF, "흰색으로 바꿨어요.")),
                "빨강", (Action)(() => color(0xFF0000, "빨강으로 바꿨어요.")),
                "파랑", (Action)(() => color(0x0040FF, "파랑으로 바꿨어요.")),
                "색 고르기…", (Action)(() =>
                {
                    using (var d = new ColorDialog { FullOpen = true })
                        if (d.ShowDialog(this) == DialogResult.OK)
                            color((uint)(d.Color.R << 16 | d.Color.G << 8 | d.Color.B), "고른 색으로 바꿨어요.");
                })));
            flow.Controls.Add(note);
            if (!OpenRgb.Installed) note.Text = "OpenRGB가 설치돼 있지 않아요.";
            page.Controls.Add(new Card().Add(flow));
            return page;
        }
    }
}
