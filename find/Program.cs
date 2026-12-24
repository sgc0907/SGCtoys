// SGCfind.exe: FindDeck의 색인 도우미. 디스크 목록을 읽으려면 관리자 권한이 필요해서 트레이 앱과 따로 돈다.
// 이름 검색에만 답하고 파일 내용은 내주지 않는다. 고칠 수 없는 자리(Program Files)에 복사해 두고 거기 것만 관리자로 켠다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SGCfind
{
    static class Program
    {
        const string Pipe = @"\\.\pipe\SGCtoys.Find", Task = "SGCtoys_Find"; static readonly Index ix = new Index(); static readonly DateTime born = DateTime.UtcNow; static volatile string state = "준비하는 중"; static StreamWriter log;
        static string Home { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SGCtoys"); } }
        static void Log(string s) { try { if (log != null) lock (log) { log.WriteLine(DateTime.Now.ToString("MM-dd HH:mm:ss.fff") + " " + s); log.Flush(); } } catch (Exception) { } }

        static int Main(string[] a)
        {
            try
            {
                if (a.Length > 0 && a[0] == "--install") return Install(a[1]); if (a.Length > 0 && a[0] == "--remove") return Remove();
                if (a.Length > 2 && a[0] == "--keys") { Keys.Run(a[1], int.Parse(a[2])); return 0; } if (a.Length > 1 && a[0] == "--serve") { Serve(a[1]); return 0; }
            }
            catch (Exception e) { Log("" + e); Console.Error.WriteLine(e); return 1; } return 2;
        }

        // ---------------- 설치 (관리자, 한 번) ----------------
        static int Install(string user) // user: SID
        {
            var sid = new SecurityIdentifier(user); string to = Path.Combine(Home, "SGCfind.exe"), me = Process.GetCurrentProcess().MainModule.FileName; Run("schtasks.exe", "/end /tn " + Task); Thread.Sleep(500); Directory.CreateDirectory(Home); for (int i = 0; ; i++) try { File.Copy(me, to, true); break; } catch (IOException) { if (i > 20) throw; Thread.Sleep(250); }
            string who = System.Security.SecurityElement.Escape(sid.Value); string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><RegistrationInfo><Description>SGCtoys FindDeck 파일 색인</Description></RegistrationInfo><Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + who + "</UserId></LogonTrigger></Triggers><Principals><Principal id=\"A\"><UserId>" + who + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>6</Priority></Settings><Actions Context=\"A\"><Exec><Command>" + System.Security.SecurityElement.Escape(to) + "</Command><Arguments>--serve " + who + "</Arguments></Exec></Actions></Task>";
            string f = Path.Combine(Home, "task.xml"); File.WriteAllText(f, xml, Encoding.Unicode); int rc = Run("schtasks.exe", "/create /f /tn " + Task + " /xml \"" + f + "\""); File.Delete(f); if (rc != 0) return 10; return Run("schtasks.exe", "/run /tn " + Task) == 0 ? 0 : 11;
        }
        static int Remove() { Run("schtasks.exe", "/end /tn " + Task); Run("schtasks.exe", "/delete /f /tn " + Task); Thread.Sleep(700); foreach (var f in new[] { "SGCfind.exe", "find.log" }) try { File.Delete(Path.Combine(Home, f)); } catch (Exception) { } try { Directory.Delete(Home, false); } catch (Exception) { } return 0; }
        static int Run(string f, string a) { using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, f), a) { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); return p.ExitCode; } }

        // ---------------- 답하기 ----------------
        static void Serve(string user)
        {
            bool mine; var mx = new Mutex(true, @"Global\SGCtoys.Find", out mine); if (!mine) return; try { log = new StreamWriter(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "find.log"), false, Encoding.UTF8); } catch (Exception) { } AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("CRASH " + e.ExceptionObject);
            new Thread(Load) { IsBackground = true }.Start(); string sid = new SecurityIdentifier(user).Value; Keys.Keep(sid); bool first = true;
            while (true) { var p = Open(Pipe, sid, first); first = false; p.WaitForConnection(); new Thread(() => Talk(p)) { IsBackground = true }.Start(); }
        }
        public static NamedPipeServerStream Open(string name, string sid, bool first) // 이 사용자만, 보통 권한 프로그램도 물을 수 있게
        {
            var sa = new SA(); sa.n = Marshal.SizeOf(sa); if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("D:P(A;;GA;;;SY)(A;;GRGW;;;" + sid + ")S:(ML;;NW;;;ME)", 1, out sa.sd, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception(); var h = CreateNamedPipeW(name, 0x40000003u | (first ? 0x00080000u : 0), 8 /*다른 PC에서는 못 들어온다*/, 255, 1 << 16, 1 << 16, 0, ref sa); LocalFree(sa.sd); if (h.IsInvalid) throw new System.ComponentModel.Win32Exception(); return new NamedPipeServerStream(PipeDirection.InOut, true, false, h);
        }
        static void Load()
        {
            GCSettings.LatencyMode = GCLatencyMode.Interactive; var sw = Stopwatch.StartNew(); var bad = new List<string>();
            foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady && d.DriveFormat == "NTFS") ix.Add(d.Name.TrimEnd('\\')); } catch (Exception e) { Log(d.Name + " " + e.Message); }
            var follow = new List<Volume>(); foreach (var v in ix.Vols) try { v.Open(); v.Scan(); Log(v.Root + " " + v.Live + " items (" + v.Dirs + " folders) in " + v.ScanMs + "ms, names " + (ix.Names.Used >> 20) + "MB " + v.Error); follow.Add(v); } catch (Exception e) { bad.Add(v.Root + " " + e.Message); Log(v.Root + " " + e); }
            foreach (var x in follow) { var v = x; new Thread(() => { try { v.Follow(); } catch (Exception e) { Log(v.Root + " follow: " + e); Environment.Exit(3); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start(); } // 모두 읽은 뒤에 따라가기 시작
            state = bad.Count == 0 ? "" : string.Join(", ", bad.ToArray()); Trim(); new Thread(() => { while (true) { Thread.Sleep(Rest); try { ix.Tidy(); if (Heavy) { Heavy = false; Trim(); } } catch (Exception e) { Log("tidy: " + e); } } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start(); Log("ready " + sw.ElapsedMilliseconds + "ms");
        }
        public static volatile bool Heavy; const int Rest = 30000; // 아주 많은 결과를 정렬한 뒤에는 쓰던 메모리를 돌려준다
        public static void Trim() { GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(); }

        // 물음: 1 검색(글, 정렬, 거꾸로) → 개수·걸린 시간 / 2 줄(처음, 개수) / 3 상태 / 4 폴더 바로 아래의 크기
        static void Talk(NamedPipeServerStream p)
        {
            int[] res = new int[0];
            try
            {
                using (p) using (var r = new BinaryReader(p, Encoding.UTF8)) while (true)
                    {
                        byte op = r.ReadByte(); var m = new MemoryStream(); var w = new BinaryWriter(m, Encoding.UTF8);
                        if (op == 1) { string q = r.ReadString(); var by = (By)r.ReadByte(); bool desc = r.ReadBoolean(); if (q.Length > 1000 || by > By.Rank) break; var sw = Stopwatch.StartNew(); res = null; int all; res = ix.Search(q, by, desc, out all); w.Write(all); w.Write(sw.Elapsed.TotalMilliseconds); }
                        else if (op == 2) { int a = r.ReadInt32(), n = Math.Min(r.ReadInt32(), 100000); n = Math.Max(0, Math.Min(n, res.Length - a)); if (a < 0) break; ix.Lock.EnterReadLock(); try { w.Write(n); for (int i = a; i < a + n; i++) { bool ok = ix.Alive(res[i]); w.Write(ok ? ix.NameStr(res[i]) : ""); w.Write(ok ? ix.Folder(res[i]) : ""); w.Write(ok ? ix.SizeOf(res[i]) : 0L); w.Write(ok ? Index.ToTicks(ix.TimeOf(res[i])) : 0L); w.Write(ok && ix.IsDir(res[i])); } } finally { ix.Lock.ExitReadLock(); } }
                        else if (op == 3) { w.Write(state); w.Write(ix.Total); long c = 0; foreach (var v in ix.Vols.ToArray()) c += v.Changes; w.Write(c); w.Write(Process.GetCurrentProcess().PrivateMemorySize64); w.Write((DateTime.UtcNow - born).TotalSeconds); }
                        else if (op == 4) { string d = r.ReadString(); int n = r.ReadInt32(); if (d.Length < 2 || d.Length > 32000) break; if (!ix.Children(d, Math.Min(n, 2000), w)) w.Write(false); }
                        else if (op == 9) res = new int[0]; else break;
                        var b = m.ToArray(); p.Write(BitConverter.GetBytes(b.Length), 0, 4); p.Write(b, 0, b.Length); p.Flush();
                    }
            }
            catch (IOException) { } catch (Exception e) { Log("talk: " + e); }
        }
        [StructLayout(LayoutKind.Sequential)] struct SA { public int n; public IntPtr sd; public int inherit; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafePipeHandle CreateNamedPipeW(string n, uint open, uint mode, uint max, uint o, uint i, uint t, ref SA sa);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string s, int rev, out IntPtr sd, IntPtr len);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    }
}
