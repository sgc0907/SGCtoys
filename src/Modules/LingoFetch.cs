// 번역 모델 내려받기 (설치 파일에는 너무 커서 안 넣음). 받은 뒤 내용이 이 PC에서 시험한 것과 같은지 확인하고 쓴다
using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace SGCtoys
{
    static class LingoFetch
    {
        const string Url = "https://huggingface.co/mradermacher/translategemma-4b-it-GGUF/resolve/main/translategemma-4b-it.Q8_0.gguf", Hash = "f5006ddf207becaace1668113a61b31cf8b2e03f0f0baa0d1ca37eb8371d4bc1"; public const long Size = 4130417920;
        static volatile bool running, stop; public static bool Running { get { return running; } } public static void Cancel() { stop = true; }
        public static volatile string Status = "";
        public static void Start(Action done)
        {
            if (running) return; running = true; stop = false; Status = "연결하는 중…";
            new Thread(() =>
            {
                string dir = Path.Combine(LingoEngine.Root, "translate"), to = Path.Combine(dir, "translategemma-4b-it.Q8_0.gguf"), tmp = to + ".part";
                try
                {
                    Directory.CreateDirectory(dir); long have = File.Exists(tmp) ? new FileInfo(tmp).Length : 0; if (have > Size) { File.Delete(tmp); have = 0; } if (new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace < Size - have + (500L << 20)) throw new IOException("디스크 공간이 4.5GB쯤 필요해요");
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var buf = new byte[1 << 20];
                    if (have < Size)
                    {
                        var q = (HttpWebRequest)WebRequest.Create(Url); q.UserAgent = "Mozilla/5.0"; q.ReadWriteTimeout = q.Timeout = 30000; if (have > 0) q.AddRange(have); // 끊겼으면 이어받기
                        using (var r = (HttpWebResponse)q.GetResponse()) { if (r.StatusCode != HttpStatusCode.PartialContent) have = 0; using (var i = r.GetResponseStream()) using (var o = new FileStream(tmp, have > 0 ? FileMode.Append : FileMode.Create)) { int n; while ((n = i.Read(buf, 0, buf.Length)) > 0) { if (stop) throw new OperationCanceledException(); o.Write(buf, 0, n); have += n; Status = "받는 중 " + have * 100 / Size + "% (" + (have >> 20).ToString("N0") + " / " + (Size >> 20).ToString("N0") + "MB)"; } } }
                    }
                    Status = "확인하는 중…"; string h; using (var f = File.OpenRead(tmp)) using (var s = SHA256.Create()) h = BitConverter.ToString(s.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); if (h != Hash) { if (have >= Size) File.Delete(tmp); throw new IOException("받은 파일이 온전하지 않아요. 다시 눌러 주세요"); }
                    File.Move(tmp, to); Status = "다 받았어요";
                }
                catch (OperationCanceledException) { Status = "멈췄어요. 다시 누르면 이어서 받아요"; }
                catch (Exception e) { Status = "받지 못했어요: " + e.Message; SgcApp.StartLog("lingo fetch: " + e.Message); }
                running = false; done();
            }) { IsBackground = true }.Start();
        }
    }
}
