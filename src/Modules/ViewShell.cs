// ViewDeck: 이미지 연결 등록과 "SGCtoys.exe --view 파일" 실행. ZipDeck처럼 트레이 앱과 별개의 프로세스로 뜬다.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SGCtoys
{
    static class ViewShell
    {
        public static readonly string[] Extensions = { "jpg", "jpeg", "jpe", "jfif", "png", "gif", "bmp", "webp", "avif", "heic", "heif", "tif", "tiff", "ico", "dng", "cr2", "cr3", "nef", "arw", "raf", "orf", "rw2" };
        const string Classes = @"Software\Classes\", Caps = @"Software\SGCtoys\ViewCapabilities", Ver = "1"; // 등록 내용을 바꾸면 Ver을 올릴 것
        static string Exe { get { return Application.ExecutablePath; } }
        static string Prog(string x) { return "SGCtoys.view." + x; }
        public static bool IsImage(string f) { return Array.IndexOf(Extensions, Path.GetExtension(f).TrimStart('.').ToLowerInvariant()) >= 0; }

        // 기본 앱은 바꾸지 않는다. Windows 설정에서 고를 수 있게 후보로만 올린다 (사용자의 선택은 사용자가 바꾼다)
        public static void Apply(bool on)
        {
            string want = on ? Ver + "|" + Exe : ""; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\SGCtoys")) if (((k == null ? null : k.GetValue("ViewMenu")) as string ?? "") == want) return;
            string icon = "\"" + Path.Combine(Path.GetDirectoryName(Exe), @"assets\view.ico") + "\"";
            foreach (var x in Extensions)
            {
                string verb = Classes + @"SystemFileAssociations\." + x + @"\shell\SGCtoys.view"; if (!on) { Del(Classes + Prog(x)); Del(verb); continue; }
                string cmd = "\"" + Exe + "\" --view \"%1\"", name = x.ToUpperInvariant() + " 이미지";
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + Prog(x))) { k.SetValue("", name); k.SetValue("FriendlyTypeName", name); }
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + Prog(x) + @"\DefaultIcon")) k.SetValue("", icon); using (var k = Registry.CurrentUser.CreateSubKey(Classes + Prog(x) + @"\shell\open\command")) k.SetValue("", cmd);
                using (var k = Registry.CurrentUser.CreateSubKey(verb)) { k.SetValue("MUIVerb", "ViewDeck으로 보기"); k.SetValue("Icon", icon); } using (var k = Registry.CurrentUser.CreateSubKey(verb + @"\command")) k.SetValue("", cmd);
            }
            if (on)
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Caps)) { k.SetValue("ApplicationName", "SGCtoys ViewDeck"); k.SetValue("ApplicationDescription", "이미지 보기"); k.SetValue("ApplicationIcon", icon); } using (var k = Registry.CurrentUser.CreateSubKey(Caps + @"\FileAssociations")) foreach (var x in Extensions) k.SetValue("." + x, Prog(x));
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications")) k.SetValue("SGCtoys ViewDeck", Caps);
            }
            else { Del(Caps); using (var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) if (k != null) k.DeleteValue("SGCtoys ViewDeck", false); }
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys")) k.SetValue("ViewMenu", want); SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        static void Del(string k) { try { Registry.CurrentUser.DeleteSubKeyTree(k, false); } catch (Exception) { } }
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int ev, int flags, IntPtr a, IntPtr b);

        public static int Run(string path)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => SgcApp.StartLog("view CRASH " + e.ExceptionObject); Application.ThreadException += (s, e) => SgcApp.StartLog("view error " + e.Exception);
            try { Directory.CreateDirectory(Settings.Dir); System.Runtime.ProfileOptimization.SetProfileRoot(Settings.Dir); System.Runtime.ProfileOptimization.StartProfile("view.jitprofile"); } catch (Exception) { }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); if (path != null) path = path.TrimEnd('"'); Application.Run(new ViewWindow(string.IsNullOrEmpty(path) ? null : path)); return 0;
        }
    }
}
