// 대시보드 페이지: LingoDeck
using System;
using System.IO;
using System.Windows.Forms;

namespace SGCtoys
{
    partial class Dashboard
    {
        Control BuildLingo()
        {
            var page = NewPage("LingoDeck", "글을 고르고 Ctrl+C를 두 번 누르면 번역해요. 글은 PC 밖으로 나가지 않아요");
            page.Controls.Add(ModuleCard("\uE8C1", "LingoDeck 사용", "끄면 Ctrl+C 두 번에 반응하지 않고, 번역 모델도 메모리에서 내려가요.", () => Settings.Current.LingoEnabled, v => Settings.Current.LingoEnabled = v));
            var open = new PushButton { Text = "번역 창 열기", AutoSize = true }; open.Click += delegate { app.Lingo.Show(""); };
            var ko = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 }; foreach (var l in Lingo.Langs) if (l[0] != "ko") ko.Items.Add(l[1]);
            ko.SelectedIndex = Math.Max(0, Lingo.Index(Settings.Current.LingoKoreanTo) - 1); ko.SelectionChangeCommitted += delegate { Settings.Current.LingoKoreanTo = Lingo.Langs[ko.SelectedIndex + 1][0]; Settings.Save(); };
            var min = new NumericUpDown { Minimum = 1, Maximum = 60, Width = 70, Value = Math.Max(1, Math.Min(60, Settings.Current.LingoIdleMinutes)) }; min.ValueChanged += delegate { Settings.Current.LingoIdleMinutes = (int)min.Value; Settings.Save(); }; min.Enabled = !Settings.Current.LingoHot;
            string m = LingoEngine.Model; Button get = null; // 모델이 없는 PC(새로 설치한 PC)에서만 받기 버튼
            if (m == null)
            {
                get = new PushButton { Text = "모델 받기 (4GB)", AutoSize = true }; var b = get; var t = new Timer { Interval = 300 }; b.Disposed += delegate { t.Dispose(); };
                t.Tick += delegate { b.Text = LingoFetch.Status; if (!LingoFetch.Running) t.Stop(); }; b.Click += delegate { if (LingoFetch.Running) { LingoFetch.Cancel(); return; } if (LingoEngine.Ready) return; LingoFetch.Start(delegate { }); t.Start(); }; if (LingoFetch.Running) t.Start();
            }
            page.Controls.Add(new Card()
                .Add(Row("직접 입력해서 번역", "창에 글을 쓰면 바로 번역돼요.", open)).Add(Divider())
                .Add(Row("한국어를 번역할 언어", "다른 언어는 항상 한국어로 옮겨요. 창에서도 바꿀 수 있어요.", ko)).Add(Divider())
                .Add(Row("늘 켜 두기", "SGCtoys가 켜질 때 번역 모델도 같이 띄워서 바로 번역해요. 그래픽 메모리를 계속 4.3GB쯤 써요.", BoundToggle(() => Settings.Current.LingoHot, v => { Settings.Current.LingoHot = v; min.Enabled = !v; app.Lingo.Hot(); }))).Add(Divider())
                .Add(Row("안 쓰면 메모리에서 내리기 (분)", "늘 켜 두기를 껐을 때만 써요. 다시 쓸 때 켜는 데 5~8초 걸려요.", min)).Add(Divider())
                .Add(Row("번역 모델", LingoEngine.Ready ? Path.GetFileName(m) + " (Google, Gemma 이용 약관 적용)" : "모델 파일이 없어서 번역할 수 없어요. 받으면 바로 쓸 수 있어요 (Hugging Face에서, Gemma 이용 약관 적용). 받는 중에 누르면 멈춰요.", get)));
            return page;
        }
    }
}
