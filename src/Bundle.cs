// 다른 PC로 옮기기: 설정 내보내기·가져오기, 설치 파일(setup\)이 부르는 등록(--install)과 제거(--uninstall)
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SGCtoys
{
    static class Bundle
    {
        const string Home = "%USERPROFILE%", Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SGCtoys";
        static string Root { get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); } }
        static string Link { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "SGCtoys.lnk"); } }
        static string Mine { get { return Json(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); } }
        static string Json(string p) { return p.Replace("\\", "\\\\"); }

        // 사용자 폴더 이름은 PC마다 다르므로 표시로 바꿔 담는다. OTP 비밀키는 이 PC에서만 풀리게 잠겨 있어 여기 들어가지 않는다
        public static void Export(string file) { Settings.Save(); File.WriteAllText(file, Swap(File.ReadAllText(Settings.FilePath, Encoding.UTF8), Mine, Home), new UTF8Encoding(false)); }
        public static void Import(string file)
        {
            string s = File.ReadAllText(file, Encoding.UTF8).Replace(Home, Mine); object o; using (var m = new MemoryStream(Encoding.UTF8.GetBytes(s))) o = new DataContractJsonSerializer(typeof(Settings)).ReadObject(m); if (o == null) throw new InvalidDataException();
            Directory.CreateDirectory(Settings.Dir); if (File.Exists(Settings.FilePath)) File.Copy(Settings.FilePath, Settings.FilePath + ".bak", true); File.WriteAllText(Settings.FilePath, s, new UTF8Encoding(false)); Settings.Load();
        }
        static string Swap(string s, string a, string b)
        {
            // JSON은 / 도 \/ 로 적을 수 있지만 경로에는 \\ 만 쓰인다
            int i; while ((i = s.IndexOf(a, StringComparison.OrdinalIgnoreCase)) >= 0) s = s.Substring(0, i) + b + s.Substring(i + a.Length); return s;
        }

        // 설치 파일이 파일을 다 푼 뒤 한 번 부른다
        public static int Install(string startup, string settings) // startup: 0 끔, 1 켬, 2 쓰던 대로
        {
            try
            {
                if (settings != null && File.Exists(settings) && !File.Exists(Settings.FilePath)) try { Import(settings); } catch (Exception e) { SgcApp.StartLog("import: " + e.Message); }
                Directory.CreateDirectory(Settings.Dir); File.WriteAllText(Path.Combine(Root, "installed.txt"), "SGCtoys 설치 폴더"); string exe = Application.ExecutablePath;
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(Link); l.TargetPath = exe; l.WorkingDirectory = Root; l.Save();
                using (var k = Registry.CurrentUser.CreateSubKey(Key)) { k.SetValue("DisplayName", "SGCtoys"); k.SetValue("DisplayIcon", exe); k.SetValue("DisplayVersion", Updater.Mine.ToString()); k.SetValue("InstallLocation", Root); k.SetValue("UninstallString", "\"" + exe + "\" --uninstall"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); }
                if (startup != "2") Startup.Set(startup != "0"); else if (Startup.IsEnabled()) Startup.Set(true); Startup.ClearUserExit(); return 0; // 설치 파일이 끈 것을 사용자가 끈 것으로 보지 않게
            }
            catch (Exception e) { SgcApp.StartLog("install: " + e); return 1; }
        }
        public static int Uninstall(bool quiet)
        {
            if (!File.Exists(Path.Combine(Root, "installed.txt")) || !string.Equals(Path.GetFileName(Root), "SGCtoys", StringComparison.OrdinalIgnoreCase)) { MessageBox.Show("설치 파일로 설치한 SGCtoys만 여기서 지울 수 있어요.", "SGCtoys"); return 1; }
            if (!quiet && MessageBox.Show("SGCtoys를 이 PC에서 지울까요?\n설정과 OTP는 남겨 둬서 다시 설치하면 그대로 쓸 수 있어요.", "SGCtoys 제거", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 2;
            try { Startup.Set(false); if (!quiet && FindClient.HasEngine) FindClient.Remove(); ZipShell.Apply(false); ViewShell.Apply(false); PlayShell.Apply(false); } catch (Exception e) { SgcApp.StartLog("uninstall: " + e.Message); }
            Startup.MarkUserExit(); foreach (var p in Process.GetProcessesByName("SGCtoys")) try { if (p.Id != Process.GetCurrentProcess().Id && string.Equals(p.MainModule.FileName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); } } catch (Exception) { }
            try { File.Delete(Link); Registry.CurrentUser.DeleteSubKeyTree(Key, false); } catch (Exception) { }
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + Root + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
            if (!quiet) MessageBox.Show("지웠어요.", "SGCtoys"); return 0;
        }
    }
}
