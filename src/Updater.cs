// GitHub 릴리즈에 새 버전이 있는지 가끔 조용히 보고, 사용자가 누르면 설치 파일을 받아 바꾼다.
// 누르기 전에는 아무것도 받지 않는다. 알림은 새 버전마다 한 번만 띄운다.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;

namespace SGCtoys
{
    static class Updater
    {
        const string Api = "https://api.github.com/repos/sgc0907/SGCtoys/releases/latest", Files = "https://github.com/sgc0907/SGCtoys/releases/download/", SetupName = "SGCtoys-Setup.exe"; public const string Page = "https://github.com/sgc0907/SGCtoys/releases/latest";
        [DataContract] class Release { [DataMember] public string tag_name = null; [DataMember] public Asset[] assets = null; }
        [DataContract] class Asset { [DataMember] public string name = null, browser_download_url = null, digest = null; [DataMember] public long size = 0; }

        public static readonly Version Mine = Assembly.GetExecutingAssembly().GetName().Version;
        static readonly object gate = new object(); static Version latest; static Asset file; static volatile bool busy, stop; static volatile string status = ""; static Timer timer; static Action<Version, bool> told;
        public static bool Busy { get { return busy; } } public static string Status { get { return status; } } public static void Cancel() { stop = true; }
        public static Version Newer { get { lock (gate) return latest != null && latest > Mine ? latest : null; } }
        static string Root { get { return AppDomain.CurrentDomain.BaseDirectory; } } static string Temp { get { return Path.Combine(Path.GetTempPath(), "SGCtoys-update"); } } static string Mark { get { return Path.Combine(Settings.Dir, "update.txt"); } } static string Seen { get { return Path.Combine(Settings.Dir, "update-seen.txt"); } }
        public static bool Installed { get { return File.Exists(Path.Combine(Root, "installed.txt")); } } // 직접 빌드해 쓰는 폴더는 바꾸지 않는다

        // tell(버전, 처음 알리는지)은 아무 스레드에서나 불린다
        public static void Start(Action<Version, bool> tell) { told = tell; timer = new Timer(delegate { if (Settings.Current.UpdateCheck) Check(null); }, null, 60000, 6 * 3600 * 1000); }

        // 업데이트 직후 처음 켜졌을 때 결과를 알려 준다. 해당 없으면 null
        public static string After()
        {
            try
            {
                if (!File.Exists(Mark)) return null; Version v; bool ok = Version.TryParse(File.ReadAllText(Mark).Trim(), out v) && Mine >= v; File.Delete(Mark); Environment.CurrentDirectory = Root; /*설치 파일에게서 물려받은 작업 폴더가 임시 폴더라 그대로면 지울 수 없다*/ string old = Temp; ThreadPool.QueueUserWorkItem(delegate { for (int i = 0; i < 10; i++) try { Thread.Sleep(3000); if (busy) return; if (Directory.Exists(old)) Directory.Delete(old, true); return; } catch (Exception) { } }); // 설치 파일이 아직 끝나는 중일 수 있다
                return ok ? Mine + " 버전으로 업데이트했어요." : "업데이트하지 못해서 쓰던 버전을 다시 켰어요. 대시보드에서 다시 해 볼 수 있어요.";
            }
            catch (Exception) { return null; }
        }

        public static void Check(Action done)
        {
            if (busy) return; busy = true; status = "확인하는 중이에요…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Release r; using (var a = Get(Api, 15000)) using (var i = a.GetResponseStream()) r = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(i);
                    Version v; if (r == null || !Version.TryParse((r.tag_name ?? "").TrimStart('v'), out v)) throw new InvalidDataException("버전을 읽지 못했어요");
                    var f = r.assets == null ? null : Array.Find(r.assets, x => x.name == SetupName); lock (gate) { latest = v; file = f; } status = "";
                    if (v > Mine) { string s = ""; try { s = File.ReadAllText(Seen); } catch (IOException) { } bool fresh = s != v.ToString(); if (fresh) File.WriteAllText(Seen, v.ToString()); if (told != null) told(v, fresh); } else status = "최신 버전이에요.";
                }
                catch (Exception e) { status = "확인하지 못했어요. 인터넷 연결을 살펴봐 주세요."; SgcApp.StartLog("update check: " + e.Message); }
                busy = false; if (done != null) done();
            });
        }

        static HttpWebResponse Get(string url, int ms) { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "SGCtoys"; q.Timeout = q.ReadWriteTimeout = ms; return (HttpWebResponse)q.GetResponse(); }
        // GitHub가 알려 준 크기와 SHA-256이 모두 맞아야 실행한다
        static bool Same(string path, long size, string digest)
        {
            if (digest == null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) || new FileInfo(path).Length != size) return false; using (var f = File.OpenRead(path)) using (var s = SHA256.Create()) return string.Equals(BitConverter.ToString(s.ComputeHash(f)).Replace("-", ""), digest.Substring(7), StringComparison.OrdinalIgnoreCase);
        }

        public static void Install()
        {
            var v = Newer; Asset f; lock (gate) f = file; if (v == null || busy) return; if (!Installed || f == null) { Process.Start(new ProcessStartInfo(Page) { UseShellExecute = true }); return; }
            busy = true; stop = false; status = "받는 중이에요…";
            new Thread(() =>
            {
                try
                {
                    if (f.browser_download_url == null || !f.browser_download_url.StartsWith(Files, StringComparison.Ordinal)) throw new InvalidDataException("받을 주소가 이상해요");
                    Directory.CreateDirectory(Temp); string to = Path.Combine(Temp, SetupName); if (new DriveInfo(Path.GetPathRoot(to)).AvailableFreeSpace < f.size + (200L << 20)) throw new IOException("디스크 공간이 모자라요");
                    using (var r = Get(f.browser_download_url, 30000)) using (var i = r.GetResponseStream()) using (var o = File.Create(to)) { var buf = new byte[1 << 20]; long have = 0; int n; while ((n = i.Read(buf, 0, buf.Length)) > 0) { if (stop) throw new OperationCanceledException(); o.Write(buf, 0, n); have += n; if (have > f.size) break; status = "받는 중이에요 " + have * 100 / Math.Max(1, f.size) + "%"; } }
                    status = "받은 파일을 확인하는 중이에요…"; if (!Same(to, f.size, f.digest)) { File.Delete(to); throw new InvalidDataException("받은 파일이 온전하지 않아요"); }
                    while (SgcApp.Instance != null && SgcApp.Instance.Record != null && SgcApp.Instance.Record.Recording) { status = "녹화가 끝나면 설치해요."; if (stop) throw new OperationCanceledException(); Thread.Sleep(1000); }
                    status = "설치하는 중이에요. 잠깐 꺼졌다 켜져요."; File.WriteAllText(Mark, v.ToString()); SgcApp.StartLog("update to " + v); using (Process.Start(new ProcessStartInfo(to, "/quiet") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() })) { }
                    Thread.Sleep(60000); status = "설치가 끝나지 않았어요. 다시 눌러 주세요."; // 여기까지 오면 설치 파일이 우리를 끄지 못한 것
                }
                catch (OperationCanceledException) { status = "멈췄어요."; }
                catch (InvalidDataException e) { lock (gate) { latest = null; file = null; } status = e.Message + ". 다시 확인해 주세요."; SgcApp.StartLog("update: " + e.Message); } // 릴리즈가 막 바뀌었을 수 있으니 버전부터 다시 읽게
                catch (WebException e) { status = "받지 못했어요. 인터넷 연결을 살펴보고 다시 눌러 주세요."; SgcApp.StartLog("update: " + e.Message); }
                catch (Exception e) { status = "업데이트하지 못했어요. " + e.Message; SgcApp.StartLog("update: " + e.Message); }
                busy = false;
            }) { IsBackground = true, Name = "update" }.Start();
        }
    }
}
