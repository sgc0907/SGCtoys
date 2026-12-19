// VPN: VPN Gate(츠쿠바대 공개 VPN) 일본 서버 목록을 받아 OpenVPN으로 연결/해제한다.
// 연결은 설치된 OpenVPN의 대화형 서비스(\\.\pipe\openvpn\service)로 시작하므로 관리자 권한 확인 창이 뜨지 않는다.
// 제어는 OpenVPN 관리 인터페이스(127.0.0.1, 비밀번호는 stdin으로 전달)로 한다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace SGCtoys
{
    class VpnServer
    {
        public string HostName, Ip, CountryShort;
        public long Score;
        public int Ping, Sessions;
        public double SpeedMbps;
        public string Config;
        public override string ToString() { return HostName + " (" + Ip + ")"; }
    }

    enum VpnState { Disconnected, Connecting, Connected, Disconnecting, Error }

    class VpnModule : IModule
    {
        public string Id { get { return "Vpn"; } }
        public string Name { get { return "JapanGate"; } }
        public bool Enabled { get; private set; }

        const string ApiUrl = "http://www.vpngate.net/api/iphone/";
        // OpenVPN GUI와 같은 사용자 폴더. %APPDATA%는 패키지 앱(예: Claude)에서 실행되면 가상화되어
        // OpenVPN 서비스가 볼 수 없으므로 쓰지 않는다.
        static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static readonly string Dir = Path.Combine(Home, @"OpenVPN\config\SGCtoys");
        public static readonly string LogPath = Path.Combine(Home, @"OpenVPN\log\SGCtoys-vpngate.log");

        readonly Control ui;
        public VpnState State { get; private set; }
        public string StatusText { get; private set; }
        public VpnServer Current { get; private set; }
        public List<VpnServer> Servers { get; private set; }
        public event Action Changed; // 항상 UI 스레드에서 발생

        TcpClient mgmt;
        StreamWriter mgmtOut;
        IntPtr pipe = IntPtr.Zero;
        bool userDisconnect;

        public VpnModule(Control ui)
        {
            this.ui = ui;
            Servers = new List<VpnServer>();
            StatusText = "연결 안 됨";
        }

        public void SetEnabled(bool on)
        {
            Enabled = on;
            if (!on && (State == VpnState.Connected || State == VpnState.Connecting)) Disconnect();
        }

        void Set(VpnState s, string text)
        {
            Action a = () =>
            {
                State = s; StatusText = text;
                var h = Changed; if (h != null) h();
            };
            if (ui.InvokeRequired) ui.BeginInvoke(a); else a();
        }

        // ---------------------------------------------------------------
        // 서버 목록
        // ---------------------------------------------------------------
        // 백그라운드에서 받아 UI 스레드에서 Servers를 바꾸고 done(오류 문자열 또는 null) 호출
        public void RefreshServers(Action<string> done)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = null;
                List<VpnServer> list = null;
                try { list = FetchJapan(); }
                catch (Exception ex) { err = ex.Message; }
                ui.BeginInvoke((Action)(() =>
                {
                    if (list != null) Servers = list;
                    var h = Changed; if (h != null) h();
                    if (done != null) done(err);
                }));
            });
        }

        static List<VpnServer> FetchJapan()
        {
            var req = (HttpWebRequest)WebRequest.Create(ApiUrl);
            req.Timeout = 30000;
            req.UserAgent = "SGCtoys";
            string csv;
            using (var resp = req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                csv = r.ReadToEnd();

            var list = new List<VpnServer>();
            foreach (var raw in csv.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '*' || line[0] == '#') continue;
                var f = line.Split(',');
                if (f.Length < 15 || f[6] != "JP") continue;
                string cfg;
                try { cfg = Encoding.UTF8.GetString(Convert.FromBase64String(f[14])); }
                catch { continue; }
                long score; int ping, sessions; long speed;
                long.TryParse(f[2], out score);
                int.TryParse(f[3], out ping);
                long.TryParse(f[4], out speed);
                int.TryParse(f[7], out sessions);
                list.Add(new VpnServer
                {
                    HostName = f[0], Ip = f[1], Score = score, Ping = ping, SpeedMbps = speed / 1e6,
                    CountryShort = f[6], Sessions = sessions, Config = cfg
                });
            }
            list.Sort((a, b) => b.Score.CompareTo(a.Score));
            return list;
        }

        // ---------------------------------------------------------------
        // 연결 / 해제
        // ---------------------------------------------------------------
        public void Connect(VpnServer server)
        {
            if (State == VpnState.Connecting || State == VpnState.Connected) return;
            Current = server;
            userDisconnect = false;
            Set(VpnState.Connecting, server.HostName + " 연결 중…");
            var t = new Thread(() =>
            {
                try { Run(server); }
                catch (Exception ex) { Cleanup(); Set(VpnState.Error, "연결 실패: " + ex.Message); }
            });
            t.IsBackground = true; t.Name = "SGCtoysVpn";
            t.Start();
        }

        public void Disconnect()
        {
            userDisconnect = true;
            if (mgmtOut == null) { Cleanup(); Set(VpnState.Disconnected, "연결 안 됨"); return; }
            Set(VpnState.Disconnecting, "연결 끊는 중…");
            try { lock (this) { mgmtOut.WriteLine("signal SIGTERM"); mgmtOut.Flush(); } } catch { }
        }

        void Run(VpnServer server)
        {
            Directory.CreateDirectory(Dir);
            string cfgPath = Path.Combine(Dir, "vpngate-jp.ovpn");
            string logPath = LogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(logPath));
            File.WriteAllText(cfgPath, server.Config, new UTF8Encoding(false));

            int port = FreePort();
            string password = Guid.NewGuid().ToString("N");
            // VPN Gate 설정은 AES-128-CBC를 쓰므로 OpenVPN 2.6+에서 허용 목록에 넣어 준다
            string options =
                "--config \"" + cfgPath + "\" --log \"" + logPath + "\"" +
                " --management 127.0.0.1 " + port + " stdin --management-hold --management-query-passwords" +
                " --auth-retry interact --data-ciphers AES-256-GCM:AES-128-GCM:CHACHA20-POLY1305:AES-128-CBC" +
                " --data-ciphers-fallback AES-128-CBC --setenv IV_GUI_VER SGCtoys";
            StartViaService(Dir, options, password + "\n");

            // 관리 인터페이스에 붙기 (openvpn이 포트를 열 때까지 잠시 재시도)
            TcpClient c = null;
            for (int i = 0; i < 50 && c == null; i++)
            {
                try { c = new TcpClient("127.0.0.1", port); }
                catch { Thread.Sleep(200); }
            }
            if (c == null) throw new Exception("OpenVPN 관리 포트에 연결하지 못했어요");
            mgmt = c;
            var stream = c.GetStream();
            var reader = new StreamReader(stream, Encoding.UTF8);
            mgmtOut = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n" };

            Send(password);
            Send("state on");
            Send("hold release");

            string line;
            while ((line = reader.ReadLine()) != null)
            {
                Trace("< " + line);
                if (line.StartsWith(">STATE:"))
                {
                    // >STATE:time,STATE,desc,local_ip,remote_ip,...
                    var p = line.Substring(7).Split(',');
                    string st = p.Length > 1 ? p[1] : "";
                    if (st == "CONNECTED")
                        Set(VpnState.Connected, server.HostName + " 연결됨" + (p.Length > 3 && p[3].Length > 0 ? " · 내 VPN 주소 " + p[3] : ""));
                    else if (st == "RECONNECTING")
                        Set(VpnState.Connecting, server.HostName + " 다시 연결 중…");
                    else if (st == "EXITING")
                        break;
                    else if (State != VpnState.Disconnecting)
                        Set(VpnState.Connecting, server.HostName + " 연결 중… (" + StateKo(st) + ")");
                }
                else if (line.StartsWith(">PASSWORD:Need 'Auth'"))
                {
                    // VPN Gate 공용 계정
                    Send("username \"Auth\" vpn");
                    Send("password \"Auth\" vpn");
                }
                else if (line.StartsWith(">PASSWORD:Verification Failed"))
                {
                    Set(VpnState.Error, "서버가 인증을 거부했어요");
                }
                else if (line.StartsWith(">FATAL:"))
                {
                    Set(VpnState.Error, "오류: " + line.Substring(7));
                }
            }
            bool wasError = State == VpnState.Error;
            Cleanup();
            if (!wasError || userDisconnect) Set(VpnState.Disconnected, "연결 안 됨");
        }

        void Send(string s)
        {
            Trace("> " + (s.StartsWith("password") || s.Length == 32 ? "(비밀번호)" : s));
            lock (this) { mgmtOut.WriteLine(s); mgmtOut.Flush(); }
        }

        // 관리 인터페이스 대화 기록 (문제 확인용)
        static void Trace(string s)
        {
            try { File.AppendAllText(Path.ChangeExtension(LogPath, ".mgmt.log"), DateTime.Now.ToString("HH:mm:ss ") + s + Environment.NewLine); }
            catch { }
        }

        static string StateKo(string st)
        {
            switch (st)
            {
                case "CONNECTING": return "접속 시도";
                case "WAIT": return "응답 대기";
                case "AUTH": return "인증";
                case "GET_CONFIG": return "설정 받기";
                case "ASSIGN_IP": return "주소 받기";
                case "ADD_ROUTES": return "경로 설정";
                case "RESOLVE": return "주소 확인";
                case "TCP_CONNECT": return "TCP 접속";
                default: return st;
            }
        }

        void Cleanup()
        {
            try { if (mgmt != null) mgmt.Close(); } catch { }
            mgmt = null; mgmtOut = null;
            if (pipe != IntPtr.Zero) { CloseHandle(pipe); pipe = IntPtr.Zero; }
        }

        // 앱 종료 시 호출: 연결돼 있으면 끊는다
        public void Shutdown()
        {
            if (mgmtOut != null)
            {
                userDisconnect = true;
                try { Send("signal SIGTERM"); } catch { }
                Thread.Sleep(300);
            }
            Cleanup();
        }

        static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int p = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return p;
        }

        // ---------------------------------------------------------------
        // OpenVPN 대화형 서비스로 openvpn.exe 시작 (OpenVPN GUI와 같은 방식)
        // 보내는 형식: 작업폴더\0옵션\0stdin\0 (UTF-16)
        // 받는 형식: "0x오류코드\n0x프로세스ID\n메시지"
        // ---------------------------------------------------------------
        void StartViaService(string workdir, string options, string stdin)
        {
            IntPtr h = CreateFile(@"\\.\pipe\openvpn\service", 0xC0000000 /*GENERIC_READ|WRITE*/, 0, IntPtr.Zero, 3 /*OPEN_EXISTING*/, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) throw new Exception("OpenVPN 서비스에 연결할 수 없어요 (OpenVPNServiceInteractive가 실행 중인지 확인)");
            pipe = h;
            uint mode = 2; // PIPE_READMODE_MESSAGE
            SetNamedPipeHandleState(h, ref mode, IntPtr.Zero, IntPtr.Zero);

            byte[] data = Encoding.Unicode.GetBytes(workdir + "\0" + options + "\0" + stdin + "\0");
            uint written;
            if (!WriteFile(h, data, (uint)data.Length, out written, IntPtr.Zero))
                throw new Exception("OpenVPN 서비스에 요청을 보내지 못했어요");

            var buf = new byte[4096];
            uint read;
            if (!ReadFile(h, buf, (uint)buf.Length, out read, IntPtr.Zero))
                throw new Exception("OpenVPN 서비스 응답을 받지 못했어요");
            string resp = Encoding.Unicode.GetString(buf, 0, (int)read);
            var parts = resp.Split('\n');
            uint code = parts.Length > 0 ? ParseHex(parts[0]) : 1;
            if (code != 0)
                throw new Exception((parts.Length > 2 ? parts[2].Trim('\0', ' ') : resp) + " (0x" + code.ToString("x") + ")");
            // 파이프는 연결이 끝날 때까지 열어 둔다
        }

        static uint ParseHex(string s)
        {
            s = s.Trim('\0', ' ');
            if (s.StartsWith("0x")) s = s.Substring(2);
            uint v;
            return uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? v : 1;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetNamedPipeHandleState(IntPtr h, ref uint mode, IntPtr maxCollection, IntPtr timeout);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, byte[] buf, uint n, out uint written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, byte[] buf, uint n, out uint read, IntPtr ov);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);
    }
}
