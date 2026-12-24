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
        const string Old = "SGCtoys.Archive"; // 처음에 모든 형식이 같이 쓰던 이름. 이걸 기본 앱으로 골라 둔 확장자가 있어 그대로 둔다 (아이콘은 ZIP)
        const string Ver = "6";               // 메뉴·아이콘을 바꾸면 올릴 것 (다시 등록)
        static string Exe { get { return Application.ExecutablePath; } }
        static string Assets { get { return Path.Combine(Path.GetDirectoryName(Exe), "assets"); } }
        public static string IconFile(string ext) { return Path.Combine(Assets, @"zip\" + ext + ".ico"); }
        static string Prog(string ext) { return "SGCtoys." + ext; }

        // ---- 등록 (현재 사용자만, 관리자 필요 없음) ----
        public static void Apply(bool on)
        {
            string want = on ? Ver + "|" + Exe : "";
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\SGCtoys"))
                if (((k == null ? null : k.GetValue("ZipMenu")) as string ?? "") == want) { if (on) Retry(); return; }
            if (!on) Remove(); // 다시 등록할 땐 지우지 않고 덮어쓴다 (잠깐이라도 없어지면 Windows가 사용자의 기본 앱 선택을 되돌릴 수 있음)
            else
            {
                Type(Old, "압축 파일", "zip");
                foreach (var x in ZipEngine.Extensions)
                {
                    Type(Prog(x), x == "001" ? "분할 압축 파일" : x.ToUpperInvariant() + " 압축 파일", x);
                    string b = @"SystemFileAssociations\." + x + @"\shell\SGCtoys.";
                    Verb(b + "1", "알아서 풀기 (ZipDeck)", "smart");
                    Verb(b + "2", "여기에 풀기", "here");
                    Verb(b + "3", "새 폴더에 풀기", "sub");
                    Verb(b + "4", "위치 골라서 풀기…", "to");
                    using (var k = Registry.CurrentUser.CreateSubKey(Classes + b + "5")) { k.SetValue("MUIVerb", "다른 언어로 풀기 (이름이 깨질 때)"); k.SetValue("Icon", IconRef); k.SetValue("SubCommands", ""); k.SetValue("MultiSelectModel", "Player"); }
                    int n = 0; foreach (var l in ZipNames.Languages) Verb(b + @"5\shell\" + (n++).ToString("00"), l[1], "lang-" + l[0], false);
                    Verb(b + @"5\shell\99", "미리 보고 고르기…", "open", false);
                    Verb(b + "6", "안에 든 파일 보기", "open");
                }
                foreach (var t in new[] { "*", "Directory" })
                {
                    Verb(t + @"\shell\SGCtoys.zip1", "바로 zip으로 압축 (ZipDeck)", "add");
                    Verb(t + @"\shell\SGCtoys.zip2", "옵션 정해서 압축…", "addto");
                }
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys\Capabilities")) { k.SetValue("ApplicationName", "SGCtoys ZipDeck"); k.SetValue("ApplicationDescription", "압축 파일 열기·풀기·압축하기"); k.SetValue("ApplicationIcon", IconRef); }
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys\Capabilities\FileAssociations")) foreach (var x in ZipEngine.Extensions) k.SetValue("." + x, Prog(x));
                foreach (var x in ZipEngine.Extensions) TakeDefault(x);
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications")) k.SetValue("SGCtoys ZipDeck", @"Software\SGCtoys\Capabilities");
            }
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys")) k.SetValue("ZipMenu", want);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        static void Type(string prog, string name, string ext)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + prog)) { k.SetValue("", name); k.SetValue("FriendlyTypeName", name); }
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + prog + @"\DefaultIcon")) k.SetValue("", "\"" + IconFile(ext) + "\"");
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + prog + @"\shell\open")) k.SetValue("MultiSelectModel", "Player");
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + prog + @"\shell\open\command")) k.SetValue("", "\"" + Exe + "\" --zip dbl \"%1\"");
        }

        // 더블클릭 기본값: 반디집 것이거나 비어 있는 확장자만 가져온다. 사용자가 Windows 설정에서 직접 고른 것(UserChoice)이 있으면 Windows가 그쪽을 쓴다.
        // 예전에 다른 앱으로 열어 본 확장자는 기본값이 바뀌면 Windows가 "무엇으로 열까요?"를 묻고 그동안 아이콘이 빈다 → 그러면 원래대로 되돌린다.
        // OpenWithProgids도 우리가 기본일 때만 등록한다 (남의 확장자에 넣으면 cbz·iso처럼 멀쩡하던 것까지 다시 묻게 됨, 12/24 확인)
        static void TakeDefault(string x)
        {
            string now; using (var k = Registry.ClassesRoot.OpenSubKey("." + x)) now = (k == null ? null : k.GetValue("")) as string ?? "";
            if (now.Length > 0 && now != Prog(x) && !now.StartsWith("Bandizip.", StringComparison.OrdinalIgnoreCase)) { Seen(x, false); return; }
            bool asked = Asks(x); // 우리가 건드리기 전부터 묻던 확장자(gz 등)는 되돌려도 그대로라 ZipDeck을 후보로 남겨 둔다
            if (now != Prog(x))
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + "." + x))
                {
                    var mine = k.GetValue("") as string; if (!string.IsNullOrEmpty(mine)) using (var p = Registry.CurrentUser.CreateSubKey(@"Software\SGCtoys\ZipPrevious")) p.SetValue(x, mine); // 끌 때 되돌릴 값
                    k.SetValue("", Prog(x));
                }
            Seen(x, true);
            SHChangeNotify(0x08000000, 0x1000 /*FLUSH*/, IntPtr.Zero, IntPtr.Zero);
            if (!asked && Asks(x)) { Seen(x, false); GiveBack(x); }
        }
        // 반디집이 지워졌으면 되돌려 줬던 확장자를 다시 가져온다
        static void Retry()
        {
            bool any = false;
            foreach (var x in ZipEngine.Extensions)
            {
                string now; using (var k = Registry.ClassesRoot.OpenSubKey("." + x)) now = (k == null ? null : k.GetValue("")) as string ?? "";
                if (!now.StartsWith("Bandizip.", StringComparison.OrdinalIgnoreCase)) continue;
                using (var k = Registry.ClassesRoot.OpenSubKey(now + @"\shell\open\command")) if (k != null) continue;
                TakeDefault(x); any = true;
            }
            if (any) SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        static void Seen(string x, bool on)
        {
            if (on) using (var k = Registry.CurrentUser.CreateSubKey(Classes + "." + x + @"\OpenWithProgids")) { k.DeleteValue(Old, false); k.SetValue(Prog(x), new byte[0], RegistryValueKind.None); }
            else using (var k = Registry.CurrentUser.OpenSubKey(Classes + "." + x + @"\OpenWithProgids", true)) if (k != null) { k.DeleteValue(Old, false); k.DeleteValue(Prog(x), false); }
        }
        static void GiveBack(string x)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Classes + "." + x, true))
                if (k != null && (k.GetValue("") as string) == Prog(x))
                {
                    string prev; using (var p = Registry.CurrentUser.OpenSubKey(@"Software\SGCtoys\ZipPrevious")) prev = p == null ? null : p.GetValue(x) as string;
                    if (prev != null) using (var c = Registry.ClassesRoot.OpenSubKey(prev)) if (c == null) prev = null; // 그새 지워진 프로그램(반디집 등)
                    if (prev == null) k.DeleteValue("", false); else k.SetValue("", prev);
                }
        }
        static bool Asks(string x) { return Command("." + x).IndexOf("OpenWith.exe", StringComparison.OrdinalIgnoreCase) >= 0; }
        static string Command(string ext) { int n = 1000; var b = new System.Text.StringBuilder(n); return AssocQueryStringW(0, 1, ext, null, b, ref n) == 0 ? b.ToString() : ""; }
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryStringW(int f, int s, string a, string e, System.Text.StringBuilder o, ref int n);

        static string IconRef { get { return "\"" + IconFile("zip") + "\""; } }

        static void Verb(string key, string text, string op, bool icon = true)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Classes + key))
            {
                k.SetValue("MUIVerb", text); if (icon) k.SetValue("Icon", IconRef);
                k.SetValue("MultiSelectModel", "Player"); // 여러 개를 골라도 메뉴가 보이게 (고른 파일은 Gather가 모음)
                using (var c = k.CreateSubKey("command")) c.SetValue("", "\"" + Exe + "\" --zip " + op + " \"%1\"");
            }
        }

        // 우리가 만든 키만 지운다
        static void Remove()
        {
            foreach (var x in ZipEngine.Extensions)
            {
                for (int i = 1; i <= 6; i++) Del(Classes + @"SystemFileAssociations\." + x + @"\shell\SGCtoys." + i);
                Seen(x, false); GiveBack(x);
                Del(Classes + Prog(x));
            }
            foreach (var t in new[] { "*", "Directory" }) for (int i = 1; i <= 2; i++) Del(Classes + t + @"\shell\SGCtoys.zip" + i);
            Del(Classes + Old); Del(@"Software\SGCtoys\Capabilities"); Del(@"Software\SGCtoys\ZipPrevious");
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
                if (op.StartsWith("lang-")) return ZipTasks.Extract(paths, "smart", null, null, op.Substring(5)) ? 0 : 1;
                switch (op)
                {
                    case "dbl": return ZipTasks.Extract(paths, "smart", null, null) ? 0 : 1; // 더블클릭: 바로 풀기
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
