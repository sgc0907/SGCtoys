using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SGCtoys
{
    // MSI 그래픽카드 조명 — Mystic Light SDK로만 실제로 켜짐 (OpenRGB는 레지스터만 바뀌고 LED는 그대로 꺼져 있었음).
    // SDK는 관리자 권한이 필요해서, 관리자 작업(SGCtoys_GpuOn / SGCtoys_GpuOff)이 "SGCtoys.exe --gpu-light on|off"를 실행한다.
    // 작업은 tools\register-gpu-tasks.ps1로 한 번 등록 (UAC 한 번). 이후엔 일반 권한 SGCtoys가 schtasks /run으로 부르기만 함.
    static class MysticGpu
    {
        const string Dll = "MysticLight_SDK_x64.dll"; // MSI Mystic Light SDK 1.0.0.8 (SGCtoys.exe 옆에 둠, git에는 안 올림)

        public static bool Available { get { return File.Exists(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), Dll)); } }

        // 일반 권한 쪽: 관리자 작업 실행 요청
        public static string Request(bool on)
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/run /tn \"" + (on ? "SGCtoys_GpuOn" : "SGCtoys_GpuOff") + "\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    string err = p.StandardError.ReadToEnd(); p.StandardOutput.ReadToEnd(); p.WaitForExit(10000);
                    return p.ExitCode == 0 ? null : "schtasks " + p.ExitCode + " " + err.Trim();
                }
            }
            catch (Exception e) { return e.Message; }
        }

        // 관리자 작업 쪽: SGCtoys.exe --gpu-light on|off
        // off: Off. on: 흰색 Breathing (사용자가 정한 기본값)
        public static int Cli(string cmd)
        {
            Action<string> log = s => BrightnessModule.LightLog("gpu " + cmd, s);
            try
            {
                int rc = -1;
                for (int k = 0; k < 10 && rc != 0; k++) { rc = MLAPI_Initialize(); if (rc != 0) System.Threading.Thread.Sleep(1000); }
                if (rc != 0) { log("init " + rc); return 1; }
                IntPtr tp, cp;
                // 부팅 직후엔 Mystic Light 서비스가 늦게 준비돼 시간 초과(-2)가 남 → 100초까지 다시 시도 (작업 제한 2분 안)
                var until = DateTime.Now.AddSeconds(100);
                while (true)
                {
                    rc = MLAPI_GetDeviceInfo(out tp, out cp);
                    if (rc == 0 || DateTime.Now > until) break;
                    System.Threading.Thread.Sleep(5000);
                    MLAPI_Initialize();
                }
                if (rc != 0) { log("devinfo " + rc); return 1; }
                string[] types = Sa(tp), counts = Sa(cp);
                for (int d = 0; d < types.Length; d++)
                {
                    if (types[d].IndexOf("VGA", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int n; int.TryParse(counts[d], out n);
                    // SDK가 가끔 -101로 실패함(12/23 화면을 껐는데 조명이 남음) → 성공할 때까지 1초 간격으로 다시
                    for (int i = 0; i < n; i++) for (int t = 0; t < 10; t++)
                    {
                        if (t > 0) System.Threading.Thread.Sleep(1000);
                        if (cmd == "off")
                        {   // "Off" 효과는 성공(0)을 돌려주지만 LED가 안 꺼짐(사용자 확인) → 정지 효과 + 검정색으로 끔
                            rc = MLAPI_SetLedStyle(types[d], i, "NoAnimation");
                            int rc2 = MLAPI_SetLedColor(types[d], i, 0, 0, 0);
                            if (rc == 0) rc = rc2;
                        }
                        else
                        {   // 평소(기본값): 흰색 Breathing — 사용자 지정
                            rc = MLAPI_SetLedStyle(types[d], i, "Breathing");
                            int rc2 = MLAPI_SetLedColor(types[d], i, 255, 255, 255);
                            if (rc == 0) rc = rc2;
                        }
                        IntPtr now; int cr, cg, cb;
                        MLAPI_GetLedStyle(types[d], i, out now); MLAPI_GetLedColor(types[d], i, out cr, out cg, out cb);
                        log(types[d] + "[" + i + "] -> " + rc + " (now " + (now == IntPtr.Zero ? "?" : Marshal.PtrToStringBSTR(now)) + " " + cr + "," + cg + "," + cb + ")");
                        if (rc == 0) break;
                    }
                }
                return 0;
            }
            catch (Exception e) { log(e.Message); return 2; }
        }

        static string[] Sa(IntPtr sa)
        {
            if (sa == IntPtr.Zero) return new string[0];
            int lb, ub; SafeArrayGetLBound(sa, 1, out lb); SafeArrayGetUBound(sa, 1, out ub);
            var r = new string[Math.Max(0, ub - lb + 1)];
            for (int i = lb; i <= ub; i++) { int k = i; IntPtr bs; SafeArrayGetElement(sa, ref k, out bs); r[i - lb] = Marshal.PtrToStringBSTR(bs); }
            return r;
        }

        // SDK의 SAFEARRAY 출력은 .NET 기본 마샬링이 못 읽어서(차수 오류) IntPtr로 받아 직접 읽는다
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int MLAPI_Initialize();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int MLAPI_GetDeviceInfo(out IntPtr types, out IntPtr counts);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int MLAPI_GetLedStyle([MarshalAs(UnmanagedType.BStr)] string type, int i, out IntPtr style);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int MLAPI_GetLedColor([MarshalAs(UnmanagedType.BStr)] string type, int i, out int r, out int g, out int b);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int MLAPI_SetLedStyle([MarshalAs(UnmanagedType.BStr)] string type, int i, [MarshalAs(UnmanagedType.BStr)] string style);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int MLAPI_SetLedColor([MarshalAs(UnmanagedType.BStr)] string type, int i, int r, int g, int b);
        [DllImport("oleaut32.dll")] static extern int SafeArrayGetLBound(IntPtr sa, uint dim, out int lb);
        [DllImport("oleaut32.dll")] static extern int SafeArrayGetUBound(IntPtr sa, uint dim, out int ub);
        [DllImport("oleaut32.dll")] static extern int SafeArrayGetElement(IntPtr sa, ref int idx, out IntPtr v);
    }
}
