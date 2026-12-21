// 부팅 직후 느린 시작의 대부분은 .NET이 처음 실행하는 코드를 기계어로 바꾸는 시간(JIT)이다.
// 1) NGEN: SGCtoys.exe를 미리 기계어로 바꿔 둔다. 관리자 권한이 필요해서, 이미 관리자 권한으로 도는
//    그래픽카드 조명 작업(--gpu-light)이 exe가 바뀐 걸 보면 ngen을 따로 띄운다 (UAC 없음).
// 2) ProfileOptimization: 시작할 때 쓰는 메서드 목록을 기록해 두고 다음 시작 때 여러 코어에서 미리 JIT.
using System;
using System.Diagnostics;
using System.IO;

namespace SGCtoys
{
    static class NativeImage
    {
        static string Exe { get { return Process.GetCurrentProcess().MainModule.FileName; } }
        static string Stamp { get { return Path.Combine(Settings.Dir, "ngen.stamp"); } }

        public static void StartProfile()
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                System.Runtime.ProfileOptimization.SetProfileRoot(Settings.Dir);
                System.Runtime.ProfileOptimization.StartProfile("startup.jitprofile");
            }
            catch { }
        }

        // 관리자 프로세스에서만 부름. exe가 마지막 ngen 이후 바뀌었으면 ngen install을 띄우고 기다리지 않는다.
        public static void EnsureFromElevated()
        {
            try
            {
                string exe = Exe;
                string stamp = File.GetLastWriteTimeUtc(exe).Ticks.ToString();
                if (File.Exists(Stamp) && File.ReadAllText(Stamp).Trim() == stamp) return;
                string fw = Environment.Is64BitProcess ? "Framework64" : "Framework";
                string ngen = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\" + fw + @"\v4.0.30319\ngen.exe");
                if (!File.Exists(ngen)) return;
                var log = Path.Combine(Settings.Dir, "ngen.log");
                var psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + ngen + "\" install \"" + exe + "\" /nologo > \"" + log + "\" 2>&1 && echo " + stamp + "> \"" + Stamp + "\"\"")
                { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
                Process.Start(psi);
            }
            catch { }
        }
    }
}
