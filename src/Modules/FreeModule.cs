// FreeDeck: "사용 중인 폴더/파일" 창이 뜨면 바로 아래에 무엇이 잡고 있는지 보여 주고, 그 자리에서 끝내고 다시 시도하게 한다.
// - 찾기: 파일마다 NtQueryInformationFile(FileProcessIdsUsingFileInformation). 폴더(현재 폴더로 쓰는 것)도 나오고 관리자 권한이 필요 없다
//   한 번 묻는 데 몇십 ms가 걸려서, 먼저 혼자 열어 보기로 쓰이는 파일만 추린다
// - 어느 파일인지: Windows 창에는 이름만 나와서, 열린 탐색기 창에서 고른 항목과 맞춰 전체 경로를 찾는다
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace SGCtoys
{
    // 잡고 있는 프로그램 하나 (같은 exe는 한 줄로 묶는다)
    class Holder
    {
        public string Exe = "", Name = "", What = ""; public string File; public bool Shell, Fixed;
        public readonly List<int> Pids = new List<int>(); public readonly List<DateTime> Born = new List<DateTime>(); public readonly List<string> Paths = new List<string>();
        public string Key { get { return Exe + "|" + string.Join(",", Pids) + "|" + What; } }
    }

    static class HolderFinder
    {
        // Windows가 돌아가는 데 꼭 필요해서 끝내면 안 되는 것
        static readonly HashSet<string> Vital = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "System", "Registry", "Memory Compression", "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe", "lsass.exe", "svchost.exe", "dwm.exe", "fontdrvhost.exe", "sihost.exe" };
        static readonly int me = Process.GetCurrentProcess().Id;

        // cut: 파일이 너무 많아 다 보지 못함, blind: 이 드라이브에서는 알아낼 수 없음
        public static List<Holder> Find(string path, Func<bool> stop, out bool cut, out bool blind, Action<List<Holder>> sofar = null, bool deep = true)
        {
            var hits = new ConcurrentDictionary<int, ConcurrentBag<string>>(); int good = 0, bad = 0; var w = Stopwatch.StartNew(); bool late = false; Func<bool> over = () => { if (w.ElapsedMilliseconds > 6000) late = true; return late || stop(); };
            var wide = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }; var rest = new ConcurrentQueue<string>();
            Action<string> ask = p =>
            {
                var ids = Using(p); if (ids == null) { Interlocked.Increment(ref bad); return; } Interlocked.Increment(ref good);
                foreach (int id in ids) if (id != me && id != 0) hits.GetOrAdd(id, _ => new ConcurrentBag<string>()).Add(p);
            };
            int told = 0; using (sofar == null ? null : new System.Threading.Timer(delegate { int n = hits.Count; if (n == told) return; told = n; sofar(Group(hits, path)); }, null, 700, 700)) // 큰 폴더는 찾은 것부터 보여 준다
            {
            Parallel.ForEach(Partitioner.Create(Walk(path, over), EnumerablePartitionerOptions.NoBuffering), wide, p => { if (p == path || Busy(p)) ask(p); else rest.Enqueue(p); });
            if (deep && hits.IsEmpty) Parallel.ForEach(Partitioner.Create(rest, EnumerablePartitionerOptions.NoBuffering), wide, (p, st) => { if (over() || !hits.IsEmpty) st.Stop(); else ask(p); }); // 메모리에 올려만 둔 파일처럼 추리기에 안 걸리는 것
            }
            cut = late; blind = good == 0 && bad > 0; return Group(hits, path);
        }
        static List<Holder> Group(ConcurrentDictionary<int, ConcurrentBag<string>> hits, string path)
        {
            var all = new Dictionary<string, Holder>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in hits.OrderBy(k => k.Key))
            {
                string file = Image(kv.Key), exe = file == null ? null : Path.GetFileName(file); DateTime born = DateTime.MinValue;
                try { using (var p = Process.GetProcessById(kv.Key)) { if (exe == null) exe = p.ProcessName; try { born = p.StartTime; } catch { } } } catch (ArgumentException) { continue; } // 그새 끝났다
                Holder h; if (!all.TryGetValue(file ?? exe, out h)) all[file ?? exe] = h = new Holder { Exe = exe, File = file, Name = Describe(file) ?? exe, Shell = exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase), Fixed = kv.Key == 4 || Vital.Contains(exe) };
                h.Pids.Add(kv.Key); h.Born.Add(born); h.Paths.AddRange(kv.Value);
            }
            foreach (var h in all.Values) h.What = Say(h, path);
            return all.Values.OrderBy(h => h.Fixed).ThenBy(h => h.Shell).ThenBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        static string Say(Holder h, string root)
        {
            var l = h.Paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => Directory.Exists(p)).ThenBy(p => p.Length).ToList(); string f = l[0], n = f.Length > root.Length ? f.Substring(root.Length).TrimStart('\\') : Path.GetFileName(root);
            return h.Exe + (h.Pids.Count > 1 ? " " + h.Pids.Count + "개" : "") + " · " + n + (l.Count > 1 ? " 외 " + (l.Count - 1) + "개" : Directory.Exists(f) ? " 폴더" : "");
        }
        // 폴더는 안을 다 읽은 뒤에 내준다. 읽는 중에 Busy가 혼자 열어 보면 서로 막혀서 그 안을 통째로 빠뜨린다
        // 위쪽 폴더부터. 바로 가기 폴더(정션)는 다른 곳이라 들어가지 않는다
        static IEnumerable<string> Walk(string root, Func<bool> over)
        {
            yield return root; if (!Directory.Exists(root)) yield break; var q = new Queue<string>(); q.Enqueue(root);
            while (q.Count > 0 && !over())
            {
                FileSystemInfo[] all = new FileSystemInfo[0]; string d = q.Dequeue(); try { all = new DirectoryInfo(d).GetFileSystemInfos(); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)) throw; }
                foreach (var i in all) { if (over()) yield break; if ((i.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory) q.Enqueue(i.FullName); else yield return i.FullName; }
                if (d != root) yield return d;
            }
        }
        static string Long(string p) { return p.StartsWith(@"\\") ? p : @"\\?\" + p; }
        // 남이 쓰는 중이면 혼자 열기가 막힌다 (32). 실행 중인 exe와 dll은 쓰기로 열어야 막힌다. 열기만 하고 바로 닫아서 내용과 날짜는 그대로다
        static bool Busy(string p)
        {
            for (uint access = 3; ; access = 1) using (var h = CreateFile(Long(p), access, 0, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) { if (!h.IsInvalid) return false; int e = Marshal.GetLastWin32Error(); if (e == 5 && access == 3) continue; return e == 32 || e == 1224; }
        }
        static int[] Using(string p)
        {
            using (var h = CreateFile(Long(p), 0x80, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                for (int n = 1024; n <= 1 << 20; n *= 8)
                {
                    IntPtr b = Marshal.AllocHGlobal(n); try { var io = new IntPtr[2]; int r = NtQueryInformationFile(h, io, b, n, 47); if (r == unchecked((int)0xC0000004) || r == unchecked((int)0x80000005)) continue; if (r != 0) return null; var ids = new int[Marshal.ReadInt32(b)]; for (int i = 0; i < ids.Length; i++) ids[i] = (int)Marshal.ReadIntPtr(b, 8 + 8 * i).ToInt64(); return ids; }
                    finally { Marshal.FreeHGlobal(b); }
                }
                return null;
            }
        }
        static string Image(int pid)
        {
            IntPtr p = Native.OpenProcess(0x1000, false, (uint)pid); if (p == IntPtr.Zero) return null;
            try { var s = new System.Text.StringBuilder(1024); int n = s.Capacity; return Native.QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : null; } finally { Native.CloseHandle(p); }
        }
        static string Describe(string file) { if (file == null) return null; try { string d = FileVersionInfo.GetVersionInfo(file).FileDescription; return string.IsNullOrWhiteSpace(d) ? null : d.Trim(); } catch (IOException) { return null; } }

        // 끝내기. 못 끝냈으면 이유를 돌려준다. 권한이 모자라면 관리자 승인 창을 띄운다
        public static string Kill(Holder h)
        {
            if (h.Fixed) return "Windows가 쓰는 프로그램이라 끝내지 않았어요."; var denied = new List<int>(); string why = null;
            for (int i = 0; i < h.Pids.Count; i++)
            {
                try { using (var p = Process.GetProcessById(h.Pids[i])) { if (h.Born[i] != DateTime.MinValue && p.StartTime != h.Born[i]) continue; /* 번호를 물려받은 다른 프로그램 */ p.Kill(); if (!p.WaitForExit(3000)) why = h.Exe + "이(가) 아직 끝나지 않았어요."; } }
                catch (ArgumentException) { } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode == 5) denied.Add(h.Pids[i]); else why = e.Message; }
            }
            if (denied.Count == 0) return why;
            try { using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/f " + string.Join(" ", denied.Select(d => "/pid " + d))) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) { p.WaitForExit(10000); return p.HasExited && p.ExitCode == 0 ? why : h.Exe + "은(는) 관리자 권한으로도 끝낼 수 없었어요."; } }
            catch (System.ComponentModel.Win32Exception) { return "관리자 승인을 취소해서 그대로 뒀어요."; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string p, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationFile(SafeFileHandle h, [Out] IntPtr[] io, IntPtr b, int n, int cls);
    }

    // 탐색기에서 고른 항목들로 전체 경로를 찾는다 (STA 스레드에서)
    static class HeldPath
    {
        class Tab { public long Hwnd; public string Folder; public object Window; public readonly List<string> Picked = new List<string>(); }
        static List<Tab> Tabs()
        {
            var l = new List<Tab>(); dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            try { foreach (dynamic w in shell.Windows()) try { var t = new Tab { Hwnd = (long)w.HWND, Folder = (string)w.Document.Folder.Self.Path, Window = w }; foreach (dynamic i in w.Document.SelectedItems()) t.Picked.Add((string)i.Path); l.Add(t); } catch { } }
            finally { Marshal.ReleaseComObject(shell); }
            return l;
        }
        static bool Same(string path, string name) { return Path.GetFileName(path).Equals(name, StringComparison.OrdinalIgnoreCase) || Path.GetFileNameWithoutExtension(path).Equals(name, StringComparison.OrdinalIgnoreCase); } // 확장자를 숨긴 PC에서는 이름만 나온다
        static bool There(string p) { return File.Exists(p) || Directory.Exists(p); }

        public static string Of(string name, bool folder, IntPtr last)
        {
            name = name.Trim().Trim('\u200e', '\u200f'); if (name.Length == 0) return null; var tabs = Tabs().OrderBy(t => t.Hwnd == last.ToInt64() ? 0 : 1).ToList();
            foreach (var t in tabs) foreach (var p in t.Picked) if (Same(p, name) && There(p) && Directory.Exists(p) == folder) return p;
            foreach (var t in tabs) foreach (var p in t.Picked) { var f = Under(p, name, folder); if (f != null) return f; }
            var places = tabs.Select(t => t.Folder).Concat(new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) });
            foreach (var d in places) try { if (!Directory.Exists(d)) continue; foreach (var p in Directory.EnumerateFileSystemEntries(d)) if (Same(p, name) && Directory.Exists(p) == folder) return p; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return null;
        }
        static string Under(string root, string name, bool folder)
        {
            if (!Directory.Exists(root)) return null; var w = Stopwatch.StartNew(); var q = new Queue<string>(); q.Enqueue(root);
            while (q.Count > 0 && w.ElapsedMilliseconds < 3000)
                try { foreach (var i in new DirectoryInfo(q.Dequeue()).EnumerateFileSystemInfos()) { bool d = (i.Attributes & FileAttributes.Directory) != 0; if (d == folder && Same(i.FullName, name)) return i.FullName; if (d && (i.Attributes & FileAttributes.ReparsePoint) == 0) q.Enqueue(i.FullName); } }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            return null;
        }
        // 그 폴더 안을 보고 있는 탐색기 창을 닫는다. 닫은 개수
        public static int CloseInside(string root) { int n = 0; foreach (var t in Tabs()) if (Inside(t.Folder, root)) try { ((dynamic)t.Window).Quit(); n++; } catch { } return n; }
        static bool Inside(string f, string root) { return f != null && (f.Equals(root, StringComparison.OrdinalIgnoreCase) || f.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)); }
    }

    class FreeState { public string Item = "", Note = ""; public bool Busy, Many; public List<Holder> List = new List<Holder>(); }

    class FreeModule
    {
        public bool Enabled { get; private set; }
        readonly Wev.Proc ev; readonly Action<Action> ui; IntPtr hook, lastExplorer; readonly HashSet<IntPtr> watching = new HashSet<IntPtr>();
        public FreeModule(Action<Action> ui) { this.ui = ui; ev = Event; }
        public void SetEnabled(bool on)
        {
            if (on == Enabled) return; Enabled = on;
            if (on) { hook = Wev.SetWinEventHook(3, 3, IntPtr.Zero, ev, 0, 0, 0); Look(Native.GetForegroundWindow()); } else { Wev.UnhookWinEvent(hook); hook = IntPtr.Zero; }
        }
        void Event(IntPtr h, uint e, IntPtr w, int obj, int child, uint thread, uint time) { if (Enabled && obj == 0) Look(w); }
        void Look(IntPtr w) // UI 스레드
        {
            string c = Win.ClassName(w); if (c == "CabinetWClass") { lastExplorer = w; return; }
            if (c != "OperationStatusWindow" || !watching.Add(w)) return; var last = lastExplorer;
            var t = new Thread(() => { try { new FreeWatch(w, last, ui, () => Enabled).Run(); } catch (Exception x) { SgcApp.StartLog("free: " + x.GetType().Name + " " + x.Message); } ui(() => watching.Remove(w)); }) { IsBackground = true, Name = "FreeDeck" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
    }

    // 파일 작업 창 하나를 닫힐 때까지 지켜본다. 찾기, 끝내기, 다시 시도를 모두 이 스레드가 차례로 한다
    class FreeWatch
    {
        readonly IntPtr w, last; readonly Action<Action> ui; readonly Func<bool> on; readonly BlockingCollection<List<Holder>> asked = new BlockingCollection<List<Holder>>(); FreePanel panel;
        public FreeWatch(IntPtr w, IntPtr last, Action<Action> ui, Func<bool> on) { this.w = w; this.last = last; this.ui = ui; this.on = on; }
        bool Alive { get { return on() && Wev.IsWindowVisible(w); } }
        // 진행 창이 "사용 중" 물음으로 바뀌면 제목도 바뀐다. 2 폴더, 1 파일, 3 작업이 여러 개라 안을 봐야 앎
        static int Kind(string t) { if (t.Contains("중단된 작업") || t.Contains("개 작업") || t.IndexOf("interrupted action", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("running action", StringComparison.OrdinalIgnoreCase) >= 0) return 3; return t == "사용 중인 폴더" || t.Equals("Folder In Use", StringComparison.OrdinalIgnoreCase) ? 2 : t == "사용 중인 파일" || t.Equals("File In Use", StringComparison.OrdinalIgnoreCase) ? 1 : 0; }
        static AutomationElement Part(AutomationElement r, string id) { return r.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id)); }

        // 작업이 여러 개면 칸이 여러 개다. "사용 중"이라 멈춘 첫 칸. 창 제목으로 이미 알면(1, 2) 칸은 하나다
        AutomationElement tile;
        AutomationElement Blocked(ref int kind)
        {
            foreach (AutomationElement t in AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "OperationTileDialog")))
            {
                if (Part(t, "eltInterruptRetryBtn") == null) continue; if (kind != 3) return t;
                var d = Part(t, "eltInterruptDescription"); string s = d == null ? "" : d.Current.Name; if (!s.Contains("열려 있") && s.IndexOf("open in", StringComparison.OrdinalIgnoreCase) < 0) continue;
                kind = s.StartsWith("폴더") || s.IndexOf("folder", StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 1; return t;
            }
            return null;
        }

        public void Run()
        {
            string key = null, path = null; var since = Stopwatch.StartNew(); List<Holder> list = null; DateTime due = DateTime.MinValue; string note = "";
            try
            {
                List<Holder> kill = null; var gone = Stopwatch.StartNew(); // 탐색기는 이 창을 숨겼다가 다시 쓴다. 뜨기 직전에 알림이 먼저 오기도 한다
                while (on() && gone.ElapsedMilliseconds < 2000)
                {
                    if (!Alive) { kill = null; if (key != null) { key = null; Hide(); } Thread.Sleep(60); continue; } gone.Restart();
                    List<Holder> more1; if (asked.TryTake(out more1, key == null ? 250 : 200)) kill = more1; // 창이 잠깐 답하지 않아도 누른 것은 잊지 않는다
                    int kind = Kind(Win.Title(w)); if (!Alive) continue;
                    if (kind == 0) { kill = null; if (key != null) { key = null; Hide(); } continue; }
                    string name; bool many = kind == 3; try { tile = Blocked(ref kind); var n = tile == null ? null : Part(tile, "eltItemName"); if (n == null) { if (key != null) { key = null; Hide(); } if (many) Thread.Sleep(500); continue; } var more = Part(tile, "eltItemProps"); name = n.Current.Name; string k = kind + name + (more == null ? "" : more.Current.Name); if (k != key) { key = k; list = null; path = null; note = ""; due = DateTime.MinValue; Show(new FreeState { Item = name, Many = many, Busy = true }); path = HeldPath.Of(name, kind == 2, last); } }
                    catch (ElementNotAvailableException) { continue; }
                    if (path == null) { if (list == null) { list = new List<Holder>(); Show(new FreeState { Item = name, Many = many, Note = "이 항목이 있는 폴더를 찾지 못했어요. 탐색기에서 그 폴더를 열어 둔 채 다시 지워 보세요." }); } continue; }
                    bool ended = kill != null; if (ended)
                    {
                        Show(new FreeState { Item = name, Many = many, Busy = true, List = list }); note = ""; foreach (var h in kill) note = (h.Shell ? Explorer(path) : HolderFinder.Kill(h)) ?? note;
                        SgcApp.StartLog("free: ended " + string.Join(", ", kill.Select(h => h.Exe)) + (note.Length > 0 ? ", " + note : "")); kill = null; due = DateTime.MinValue; if (!Alive) continue;
                    }
                    if (DateTime.UtcNow < due) continue;
                    bool cut, blind; var sw = Stopwatch.StartNew(); bool first = list == null; var now = HolderFinder.Find(path, () => !Alive || asked.Count > 0, out cut, out blind, first ? l => Show(new FreeState { Item = name, Many = many, List = l, Note = "더 있는지 찾는 중이에요. 저장하지 않은 내용은 사라져요." }) : (Action<List<Holder>>)null, !ended); /* 끝낸 직후에는 오래 걸리는 확인을 건너뛰고 바로 다시 시도한다 */ if (!Alive || asked.Count > 0) continue; if (list == null) SgcApp.StartLog("free: " + now.Count + " holders in " + sw.ElapsedMilliseconds + "ms, " + since.ElapsedMilliseconds + "ms after the window" + (cut ? ", cut" : ""));
                    if (ended && now.Count > 0 && note.Length == 0) { Thread.Sleep(300); now = HolderFinder.Find(path, () => !Alive, out cut, out blind, null, false); } // 끝난 뒤 파일을 놓기까지 잠깐
                    due = DateTime.UtcNow.AddMilliseconds(Math.Max(1500, sw.ElapsedMilliseconds * 8)); // 큰 폴더일수록 드물게
                    if (ended && now.Count == 0 && Retry()) { SgcApp.StartLog("free: released, retried"); key = null; Hide(); Thread.Sleep(400); continue; }
                    list = now; if (now.Count == 0) note = ""; Show(new FreeState { Item = name, Many = many, List = now, Note = note.Length > 0 ? note : now.Count > 0 ? "" : blind ? "이 드라이브에서는 어떤 프로그램인지 알아낼 수 없어요." : cut ? "파일이 많아 일부만 봤어요. 그 안에서는 잡고 있는 프로그램이 없어요." : "지금은 잡고 있는 프로그램이 없어요. 다시 시도하면 될 거예요." });
                }
            }
            finally { ui(() => { if (panel != null && !panel.IsDisposed) panel.Close(); }); }
        }
        // 탐색기는 먼저 그 폴더를 보는 창만 닫고, 그래도 잡고 있으면 다시 켠다 (Windows가 알아서 다시 띄운다)
        string Explorer(string path)
        {
            if (HeldPath.CloseInside(path) > 0) { Thread.Sleep(500); bool a, b; if (!HolderFinder.Find(path, () => !Alive, out a, out b).Any(h => h.Shell)) return null; return "그 폴더를 보던 탐색기 창은 닫았어요. 그래도 안 되면 한 번 더 눌러 탐색기를 다시 켜세요."; }
            bool c, d; foreach (var h in HolderFinder.Find(path, () => false, out c, out d)) if (h.Shell) HolderFinder.Kill(h);
            for (int i = 0; i < 40; i++) { Thread.Sleep(100); if (Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null) != IntPtr.Zero) return null; }
            Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")); return null;
        }
        bool Retry()
        {
            try { var b = Part(tile, "eltInterruptRetryBtn"); if (b == null) return false; ((InvokePattern)b.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); return true; }
            catch (ElementNotAvailableException) { return false; } catch (InvalidOperationException) { return false; }
        }
        void Show(FreeState s) { ui(() => { if (panel == null || panel.IsDisposed) { if (!Wev.IsWindowVisible(w)) return; panel = new FreePanel(w, l => { try { asked.Add(l); } catch (InvalidOperationException) { } }); } panel.Put(s); }); }
        void Hide() { ui(() => { if (panel != null && !panel.IsDisposed) panel.Close(); }); }
    }

    // Windows 창 바로 아래에 붙어 다니는 판. 창이 가려지면 같이 가려진다
    class FreePanel : Form
    {
        const int Rows = 5; readonly IntPtr to; readonly Action<List<Holder>> kill; readonly Wev.Proc ev; readonly IntPtr hook; readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 150 }; readonly float s;
        string shown; bool front; IntPtr seen; readonly List<Icon> icons = new List<Icon>();
        public FreePanel(IntPtr to, Action<List<Holder>> kill)
        {
            this.to = to; this.kill = kill; using (var g = CreateGraphics()) s = g.DpiX / 96f;
            Text = "FreeDeck"; Font = Ui.F(10f); BackColor = Ui.Window; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; KeyPreview = true;
            uint pid; uint th = Wev.GetWindowThreadProcessId(to, out pid); ev = delegate(IntPtr h, uint e, IntPtr x, int o, int c, uint t, uint m) { if (x == to && o == 0) Place(); }; hook = Wev.SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, ev, pid, th, 0);
            tick.Tick += delegate { Follow(); }; tick.Start();
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80; c.ClassStyle |= 0x20000; return c; } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int r = 2, b = ColorTranslator.ToWin32(Ui.Border); Native.DwmSetWindowAttribute(Handle, 33, ref r, 4); Native.DwmSetWindowAttribute(Handle, 34, ref b, 4); }
        protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); tick.Dispose(); Wev.UnhookWinEvent(hook); Drop(); }
        void Drop() { foreach (var i in icons) i.Dispose(); icons.Clear(); }
        int S(float v) { return (int)Math.Round(v * s); }

        void Follow()
        {
            var f = Native.GetForegroundWindow(); if (f == seen || !Visible) return; seen = f; bool up = f == to || f == Handle; if (up == front) return; front = up;
            Wev.SetWindowPos(Handle, up ? (IntPtr)(-1) : (IntPtr)(-2), 0, 0, 0, 0, 0x4013); if (!up) Wev.SetWindowPos(Handle, to, 0, 0, 0, 0, 0x4013);
        }
        void Place()
        {
            if (IsDisposed || Wev.IsIconic(to)) return; var r = Wev.Frame(to); if (r.W <= 0) return; var a = Screen.FromRectangle(new Rectangle(r.L, r.T, r.W, r.H)).WorkingArea; int gap = S(8), y = r.B + gap; if (y + Height > a.Bottom) y = r.T - gap - Height; if (y < a.Top) y = Math.Max(a.Top, a.Bottom - Height);
            int x = Math.Max(a.Left, Math.Min(r.L, a.Right - Width)); if (y < r.B && y + Height > r.T) x = r.Rt + gap + Width <= a.Right ? r.Rt + gap : Math.Max(a.Left, r.L - gap - Width); var p = new Point(x, y); if (Location != p) Location = p;
        }

        public void Put(FreeState f)
        {
            string k = f.Item + "\n" + f.Busy + f.Many + f.Note + "\n" + string.Join("\n", f.List.Select(h => h.Key)); if (k == shown) return; shown = k; // 달라졌을 때만 다시 그린다
            SuspendLayout(); var old = Controls.Cast<Control>().ToList(); Controls.Clear(); foreach (var c in old) c.Dispose(); Drop();
            var fr = Wev.Frame(to); int w = Math.Max(S(420), Math.Min(S(520), fr.W)), pad = S(16), y = S(14); var can = f.List.Where(h => !h.Fixed && !h.Shell).ToList();
            Text2((f.Many ? f.Item + ": " : "") + (f.List.Count == 0 ? (f.Busy ? "누가 잡고 있는지 찾는 중이에요" : "잡고 있는 프로그램") : f.List.Count == 1 ? "이 프로그램이 잡고 있어요" : "프로그램 " + f.List.Count + "개가 잡고 있어요"), Ui.F(11f, true), Ui.Text, pad, y, w - 2 * pad, S(24)); y += S(30);
            foreach (var h in f.List.Take(Rows))
            {
                var me = h; Icon ic = null; try { if (h.File != null) ic = Icon.ExtractAssociatedIcon(h.File); } catch (Exception) { } if (ic == null) ic = Ui.MakeGlyphIcon("\uE756", S(32), Ui.SubText); icons.Add(ic);
                Controls.Add(new PictureBox { Image = ic.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(pad, y + S(8), S(28), S(28)) });
                int right = w - pad; bool one = f.List.Count == 1 && !h.Shell;
                if (!h.Fixed) { var b = new PushButton { Text = f.Busy ? "끝내는 중" : h.Shell ? "탐색기 닫기" : one ? "끝내고 다시 시도" : "끝내기", Primary = one, Enabled = !f.Busy, Font = Ui.F(10f) }; var z = b.GetPreferredSize(Size.Empty); b.Bounds = new Rectangle(right - z.Width, y + S(6), z.Width, S(32)); right = b.Left - S(12); b.Click += delegate { kill(new List<Holder> { me }); }; Controls.Add(b); }
                int x = pad + S(40); Text2(h.Name, Ui.F(10f), Ui.Text, x, y + S(2), right - x, S(20)); Text2(h.Fixed ? h.What + " · Windows가 써서 끝낼 수 없어요" : h.What, Ui.F(9f), Ui.SubText, x, y + S(23), right - x, S(18)); y += S(50);
            }
            if (f.List.Count > Rows) { Text2("외 " + (f.List.Count - Rows) + "개", Ui.F(9f), Ui.SubText, pad + S(40), y, w - 2 * pad, S(18)); y += S(24); }
            string say = f.Note.Length > 0 ? f.Note : can.Count > 0 ? "저장하지 않은 내용은 사라져요." : f.List.Any(h => h.Shell) ? "그 폴더를 보는 탐색기 창부터 닫아요." : ""; bool every = can.Count > 1; int bw = 0;
            if (every) { var b = new PushButton { Text = "모두 끝내고 다시 시도", Primary = true, Enabled = !f.Busy, Font = Ui.F(10f) }; var z = b.GetPreferredSize(Size.Empty); bw = z.Width + S(12); b.Bounds = new Rectangle(w - pad - z.Width, y + S(4), z.Width, S(32)); b.Click += delegate { kill(can); }; Controls.Add(b); }
            if (say.Length > 0) { var z = TextRenderer.MeasureText(say, Ui.F(9f), new Size(w - 2 * pad - bw, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix); int hh = every ? Math.Max(S(40), z.Height) : z.Height + S(2); Text2(say, Ui.F(9f), Ui.SubText, pad, y, w - 2 * pad - bw, hh, true, every); y += hh; } else if (every) y += S(40);
            y += S(14); ClientSize = new Size(w, y); Ui.Dress(this); ResumeLayout(); Place(); if (!Visible) { Ghost.Rise(this, 8 * s); Show(); Place(); }
        }
        void Text2(string t, Font f, Color c, int x, int y, int w, int h, bool wrap = false, bool mid = false) { Controls.Add(new Label { Text = t, Font = f, ForeColor = c, BackColor = BackColor, UseMnemonic = false, AutoEllipsis = !wrap, Bounds = new Rectangle(x - S(3), y, w + S(3), h) /* Label이 왼쪽에 두는 빈칸만큼 */, TextAlign = wrap && !mid ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft, Margin = Padding.Empty }); }
    }
}
