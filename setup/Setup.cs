// SGCtoys-Setup.exe: 파일 하나로 설치. 관리자 권한이 필요 없고 내 계정 폴더에만 깔린다 (%LOCALAPPDATA%\Programs\SGCtoys)
// 옆에 SGCtoys-settings.json이 있으면 그 설정으로 시작한다. /quiet: 묻지 않고 설치
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Setup
{
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\SGCtoys"); static string Exe { get { return Path.Combine(Dir, "SGCtoys.exe"); } }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] a)
    {
        string set = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "SGCtoys-settings.json"); if (!File.Exists(set)) set = null; if (Array.IndexOf(a, "/quiet") >= 0) { bool had = File.Exists(Exe); try { Install(had ? 2 : 1, set, p => { }); Process.Start(Exe, "--startup"); return 0; } catch (Exception e) { Console.Error.WriteLine(e); File.WriteAllText(Path.Combine(Path.GetTempPath(), "SGCtoys-setup.log"), e.ToString()); if (had) try { Process.Start(Exe); } catch (Exception) { } /* 업데이트에 실패해도 쓰던 것은 다시 켠다 */ return 1; } }
        SetProcessDPIAware(); Application.EnableVisualStyles(); float s; using (var g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f; Func<double, int> d = v => (int)(v * s); bool again = File.Exists(Exe);
        var f = new Form { Text = "SGCtoys 설치", ClientSize = new Size(d(440), d(230)), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen, BackColor = Color.White, Font = new Font("Malgun Gothic", 9.5f), Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) };
        var title = new Label { Text = "SGCtoys", Font = new Font("Segoe UI", 20, FontStyle.Bold), AutoSize = true, Location = new Point(d(24), d(18)) }; var note = new Label { Text = (again ? "이미 설치돼 있어요. 새 버전으로 바꾸고 설정은 그대로 둬요." : "이 PC의 내 계정에 설치해요. 관리자 권한은 필요 없어요.") + (set != null ? "\n옆에 있는 설정 파일도 함께 가져와요." : ""), Location = new Point(d(27), d(66)), Size = new Size(d(390), d(46)) };
        var start = new CheckBox { Text = "Windows를 켤 때 같이 시작", Checked = true, Visible = !again, AutoSize = true, Location = new Point(d(28), d(122)) }; var bar = new ProgressBar { Location = new Point(d(28), d(156)), Size = new Size(d(384), d(8)), Visible = false }; var go = new Button { Text = again ? "업데이트" : "설치", Location = new Point(d(302), d(180)), Size = new Size(d(110), d(32)), FlatStyle = FlatStyle.System }; f.Controls.AddRange(new Control[] { title, note, start, bar, go }); f.AcceptButton = go; bool busy = false, done = false; f.FormClosing += (o, e) => { if (busy) e.Cancel = true; };
        go.Click += delegate
        {
            if (done) { f.Close(); return; } int on = again ? 2 : start.Checked ? 1 : 0; busy = true; go.Enabled = start.Enabled = false; bar.Visible = true; note.Text = "설치하는 중이에요…";
            new Thread(() =>
            {
                string err = null; try { Install(on, set, p => f.BeginInvoke((Action)(() => bar.Value = p))); Process.Start(Exe); } catch (Exception e) { err = e.Message; }
                f.BeginInvoke((Action)(() => { busy = false; done = err == null; go.Enabled = true; go.Text = err == null ? "닫기" : "다시 시도"; bar.Visible = false; note.Text = err == null ? "설치했어요. 작업 표시줄 오른쪽에 S 아이콘이 떠 있어요." : "설치하지 못했어요. " + err; }));
            }) { IsBackground = true }.Start();
        };
        Application.Run(f); return 0;
    }

    static void Install(int startup, string settings, Action<int> progress)
    {
        Directory.CreateDirectory(Dir); Stop();
        using (var z = new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")))
        {
            long all = 1, done = 0; foreach (var e in z.Entries) all += e.Length; var buf = new byte[1 << 20]; if (new DriveInfo(Path.GetPathRoot(Dir)).AvailableFreeSpace < all + (200L << 20)) throw new IOException("디스크 공간이 " + (all / 1048576 + 200) + "MB 넘게 필요해요.");
            foreach (var e in z.Entries)
            {
                string to = Path.GetFullPath(Path.Combine(Dir, e.FullName)); if (!to.StartsWith(Dir + "\\", StringComparison.OrdinalIgnoreCase)) throw new IOException("설치 파일이 이상해요."); if (e.FullName.EndsWith("/")) continue; Directory.CreateDirectory(Path.GetDirectoryName(to)); string tmp = to + ".new"; // 도중에 멈춰도 쓰던 파일이 깨지지 않게
                using (var i = e.Open()) using (var o = File.Create(tmp)) { int n; while ((n = i.Read(buf, 0, buf.Length)) > 0) { o.Write(buf, 0, n); done += n; progress((int)(done * 100 / all)); } }
                for (int k = 0; ; k++) try { if (File.Exists(to)) File.Delete(to); File.Move(tmp, to); break; } catch (Exception) { if (k > 20) throw new IOException(Path.GetFileName(to) + " 파일을 다른 프로그램이 쓰고 있어요. SGCtoys 창을 모두 닫고 다시 눌러 주세요."); Thread.Sleep(250); }
            }
        }
        using (var p = Process.Start(new ProcessStartInfo(Exe, "--install " + startup + (settings == null ? "" : " \"" + settings + "\"")) { UseShellExecute = false })) { p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("등록하지 못했어요."); }
    }
    // 켜져 있는 SGCtoys를 끈다 (어느 폴더에서 켰든 하나만 돌 수 있음)
    static void Stop()
    {
        foreach (var p in Process.GetProcessesByName("SGCtoys")) try { using (var c = Process.Start(new ProcessStartInfo(p.MainModule.FileName, "--exit") { UseShellExecute = false })) c.WaitForExit(5000); if (!p.WaitForExit(4000) && string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); } } catch (Exception) { }
    }
}
