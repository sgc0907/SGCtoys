// PlayDeck: 동영상 연결 등록과 "SGCtoys.exe --play 파일" 실행. ZipDeck처럼 트레이 앱과 별개의 프로세스로 뜬다.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SGCtoys
{
    static class PlayShell
    {
        public static readonly string[] Extensions = { "mp4", "m4v", "mkv", "webm", "avi", "mov", "wmv", "flv", "ts", "m2ts", "mts", "mpg", "mpeg", "3gp", "ogv", "vob", "asf", "rmvb" };
        const string Classes = @"Software\Classes\", Caps = @"Software\SGCtoys\PlayCapabilities", Ver = "1"; // 등록 내용을 바꾸면 Ver을 올릴 것
        static string Exe { get { return Application.ExecutablePath; } }
        static string Prog(string x) { return "SGCtoys.play." + x; }
        public static bool IsVideo(string f) { return Array.IndexOf(Extensions, Path.GetExtension(f).TrimStart('.').ToLowerInvariant()) >= 0; }

        // 기본 앱은 바꾸지 않는다. Windows 설정에서 고를 수 있게 후보로만 올린다 (사용자의 선택은 사용자가 바꾼다)
        public static void Apply(bool on)
        {
            string want = on ? Ver + "|" + Exe : ""; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\SGCtoys")) if (((k == null ? null : k.GetValue("PlayMenu")) as string ?? "") == want) return;
            string icon = "\"" + Path.Combine(Path.GetDirectoryName(Exe), @"assets\play.ico") + "\"";
            foreach (var x in Extensions)
            {
                string verb = Classes + @"SystemFileAssociations\." + x + @"\shell\SGCtoys.play"; if (!on) { Del(Classes + Prog(x)); Del(verb); continue; }
                string cmd = "\"" + Exe + "\" --play \"%1\"", name = x.ToUpperInvariant() + " 동영상";
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + Prog(x))) { k.SetValue("", name); k.SetValue("FriendlyTypeName", name); }
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + Prog(x) + @"\DefaultIcon")) k.SetValue("", icon); using (var k = Registry.CurrentUser.CreateSubKey(Classes + Prog(x) + @"\shell\open\command")) k.SetValue("", cmd);
                using (var k = Registry.CurrentUser.CreateSubKey(verb)) { k.SetValue("MUIVerb", "PlayDeck으로 보기"); k.SetValue("Icon", icon); } using (var k = Registry.CurrentUser.CreateSubKey(verb + @"\command")) k.SetValue("", cmd);
            }
            if (on)
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Caps)) { k.SetValue("ApplicationName", "SGCtoys PlayDeck"); k.SetValue("ApplicationDescription", "동영상 재생"); k.SetValue("ApplicationIcon", icon); } using (var k = Registry.CurrentUser.CreateSubKey(Caps + @"\FileAssociations")) foreach (var x in Extensions) k.SetValue("." + x, Prog(x));
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications")) k.SetValue("SGCtoys PlayDeck", Caps);
            }
            else { Del(Caps); using (var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) if (k != null) k.DeleteValue("SGCtoys PlayDeck", false); }
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys")) k.SetValue("PlayMenu", want); SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        static void Del(string k) { try { Registry.CurrentUser.DeleteSubKeyTree(k, false); } catch (Exception) { } }
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int ev, int flags, IntPtr a, IntPtr b);

        public static int Run(string path)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => SgcApp.StartLog("play CRASH " + e.ExceptionObject); Application.ThreadException += (s, e) => SgcApp.StartLog("play error " + e.Exception);
            try { Directory.CreateDirectory(Settings.Dir); System.Runtime.ProfileOptimization.SetProfileRoot(Settings.Dir); System.Runtime.ProfileOptimization.StartProfile("play.jitprofile"); } catch (Exception) { }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Settings.Load(); if (path != null) path = path.TrimEnd('"'); Application.Run(new PlayWindow(string.IsNullOrEmpty(path) ? null : path)); return 0;
        }
    }
}
