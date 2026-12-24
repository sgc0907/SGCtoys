// ZipDeck: 탐색기 우클릭 메뉴 등록과 "SGCtoys.exe --zip 동작 경로" 실행.
// 트레이 앱과 별개의 프로세스로 떠서 끝나면 사라진다 (큰 압축이 돌아도 키보드 훅 등에 영향 없음).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SGCtoys
{
    static class ZipShell
    {
        const string Classes = @"Software\Classes\";
        const string ProgId = "SGCtoys.Archive";
        const string Ver = "2"; // 메뉴 내용을 바꾸면 올릴 것 (다시 등록)
        static string Exe { get { return Application.ExecutablePath; } }
        public static string IconFile { get { return Path.Combine(Path.GetDirectoryName(Exe), @"assets\zipdeck.ico"); } } // tools\make-zip-icon.py로 만듦
        static string IconRef { get { return File.Exists(IconFile) ? "\"" + IconFile + "\"" : Environment.SystemDirectory + @"\zipfldr.dll,0"; } }

        // ---- 등록 (현재 사용자만, 관리자 필요 없음) ----
        public static void Apply(bool on)
        {
            string want = on ? Ver + "|" + Exe : "";
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\SGCtoys"))
                if (((k == null ? null : k.GetValue("ZipMenu")) as string ?? "") == want) return;
            if (!on) Remove(); // 다시 등록할 땐 지우지 않고 덮어쓴다 (잠깐이라도 없어지면 Windows가 사용자의 기본 앱 선택을 되돌릴 수 있음)
            if (on)
            {
                foreach (var x in ZipEngine.Extensions)
                {
                    string b = @"SystemFileAssociations\." + x + @"\shell\SGCtoys.";
                    Verb(b + "1", "알아서 풀기 (ZipDeck)", "smart");
                    Verb(b + "2", "여기에 풀기", "here");
                    Verb(b + "3", "새 폴더에 풀기", "sub");
                    Verb(b + "4", "위치 골라서 풀기…", "to");
                    using (var k = Registry.CurrentUser.CreateSubKey(Classes + "." + x + @"\OpenWithProgids")) k.SetValue(ProgId, new byte[0], RegistryValueKind.None);
                }
                foreach (var t in new[] { "*", "Directory" })
                {
                    Verb(t + @"\shell\SGCtoys.zip1", "바로 zip으로 압축 (ZipDeck)", "add");
                    Verb(t + @"\shell\SGCtoys.zip2", "옵션 정해서 압축…", "addto");
                }
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + ProgId)) { k.SetValue("", "압축 파일"); k.SetValue("FriendlyTypeName", "압축 파일"); }
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + ProgId + @"\DefaultIcon")) k.SetValue("", IconRef);
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + ProgId + @"\shell\open\command")) k.SetValue("", "\"" + Exe + "\" --zip open \"%1\"");
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys\Capabilities")) { k.SetValue("ApplicationName", "SGCtoys ZipDeck"); k.SetValue("ApplicationDescription", "압축 파일 열기·풀기·압축하기"); }
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys\Capabilities\FileAssociations")) foreach (var x in ZipEngine.Extensions) k.SetValue("." + x, ProgId);
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications")) k.SetValue("SGCtoys ZipDeck", @"Software\SGCtoys\Capabilities");
            }
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys")) k.SetValue("ZipMenu", want);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        static void Verb(string key, string text, string op)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + key))
            {
                k.SetValue("MUIVerb", text); k.SetValue("Icon", IconRef);
                k.SetValue("MultiSelectModel", "Player"); // 여러 개를 골라도 메뉴가 보이게 (고른 파일은 Gather가 모음)
                using (var c = k.CreateSubKey("command")) c.SetValue("", "\"" + Exe + "\" --zip " + op + " \"%1\"");
            }
        }

        // 우리가 만든 키만 지운다
        static void Remove()
        {
            foreach (var x in ZipEngine.Extensions)
            {
                for (int i = 1; i <= 4; i++) Del(Classes + @"SystemFileAssociations\." + x + @"\shell\SGCtoys." + i);
                using (var k = Registry.CurrentUser.OpenSubKey(Classes + "." + x + @"\OpenWithProgids", true)) if (k != null) k.DeleteValue(ProgId, false);
            }
            foreach (var t in new[] { "*", "Directory" }) for (int i = 1; i <= 2; i++) Del(Classes + t + @"\shell\SGCtoys.zip" + i);
            Del(Classes + ProgId); Del(@"Software\SGCtoys\Capabilities");
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) if (k != null) k.DeleteValue("SGCtoys ZipDeck", false);
        }
        static void Del(string k) { try { Registry.CurrentUser.DeleteSubKeyTree(k, false); } catch { } }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int ev, int flags, IntPtr a, IntPtr b);

        // ---- 실행 ----
        public static int Run(string op, string path)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (string.IsNullOrEmpty(path)) return 1;
                path = path.TrimEnd('"');
                if (path.Length > 3) path = path.TrimEnd('\\');
                if (!Path.IsPathRooted(path)) path = Path.GetFullPath(path);
                if (op == "open") { Application.Run(new ZipWindow(path)); return 0; }
                var paths = Gather(op, path);
                if (paths == null) return 0; // 먼저 뜬 프로세스가 대신 처리
                switch (op)
                {
                    case "smart": case "here": case "sub": return ZipTasks.Extract(paths, op, null, null) ? 0 : 1;
                    case "to":
                        string dir = ZipTasks.PickFolder(null, LongFile.Parent(paths[0]));
                        return dir != null && ZipTasks.Extract(paths, paths.Count > 1 ? "sub" : "here", dir, null) ? 0 : 1;
                    case "add": return ZipTasks.Compress(paths, ZipTasks.DefaultName(paths, "zip"), "zip", 6, null) ? 0 : 1;
                    case "addto":
                        using (var d = new ZipCreateDialog(paths))
                        {
                            return d.ShowDialog() == DialogResult.OK && ZipTasks.Compress(paths, d.Output, d.Format, d.Level, d.Password) ? 0 : 1;
                        }
                }
                return 1;
            }
            catch (Exception e) { MessageBox.Show(e.Message, "ZipDeck", MessageBoxButtons.OK, MessageBoxIcon.Warning); return 2; }
        }

        // 여러 개를 고르면 탐색기가 파일마다 프로세스를 하나씩 띄운다 → 첫 번째가 나머지 경로를 모아 한 번에 처리
        static List<string> Gather(string op, string path)
        {
            string dir = Path.Combine(Path.GetTempPath(), "SGCtoys-zip-queue", op); Directory.CreateDirectory(dir);
            string tmp = Path.Combine(dir, Guid.NewGuid().ToString("N"));
            File.WriteAllText(tmp + ".tmp", path); File.Move(tmp + ".tmp", tmp + ".txt");
            using (var m = new Mutex(false, @"Local\SGCtoys_Zip_" + op))
            {
                bool own; try { own = m.WaitOne(0); } catch (AbandonedMutexException) { own = true; }
                if (!own)
                {   // 모으는 쪽이 가져가면 끝. 모으기가 막 끝난 순간이면 내가 이어받는다
                    var w = Stopwatch.StartNew();
                    while (File.Exists(tmp + ".txt") && !own) { if (w.ElapsedMilliseconds > 10000) break; try { own = m.WaitOne(40); } catch (AbandonedMutexException) { own = true; } }
                    if (!own) return null;
                }
                try
                {
                    var got = new List<string>(); var quiet = Stopwatch.StartNew();
                    while (quiet.ElapsedMilliseconds < 300)
                    {
                        foreach (var f in Directory.GetFiles(dir, "*.txt"))
                        {
                            try
                            {
                                string p = File.ReadAllText(f); bool old = DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromSeconds(20); // 예전에 끊긴 찌꺼기
                                File.Delete(f); if (!old && !got.Contains(p)) { got.Add(p); quiet.Restart(); }
                            }
                            catch (IOException) { }
                        }
                        Thread.Sleep(15);
                    }
                    got.Sort(StringComparer.CurrentCultureIgnoreCase);
                    return got.Count > 0 ? got : null;
                }
                finally { m.ReleaseMutex(); }
            }
        }
    }
}
