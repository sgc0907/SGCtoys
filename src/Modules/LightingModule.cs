// Lighting: 본체 팬(ASUS Aura)·그래픽카드(MSI) 조명 끄기/되돌리기
// OpenRGB를 SDK 서버 모드로 띄워 두고 (127.0.0.1:6742) 거기에 명령을 보낸다.
// - 끄기: 지금 상태를 OpenRGB 프로필 "SGCtoys-before"로 저장 → 모든 장치를 직접 모드로 바꾸고 LED를 검정으로
// - 되돌리기: 저장한 프로필 불러오기
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SGCtoys
{
    static class OpenRgb
    {
        const string Exe = @"C:\Program Files\OpenRGB\OpenRGB.exe";
        const int Port = 6742;
        const string Profile = "SGCtoys-before";

        const uint REQUEST_CONTROLLER_COUNT = 0, REQUEST_CONTROLLER_DATA = 1, REQUEST_PROTOCOL_VERSION = 40,
                   SET_CLIENT_NAME = 50, REQUEST_SAVE_PROFILE = 151, REQUEST_LOAD_PROFILE = 152,
                   UPDATELEDS = 1050, SETCUSTOMMODE = 1100;

        public static bool Installed { get { return File.Exists(Exe); } }

        public static bool Off { get; private set; }

        // 서버가 안 떠 있으면 띄운다 (트레이로 최소화)
        public static void EnsureServer()
        {
            if (!Installed || Process.GetProcessesByName("OpenRGB").Length > 0) return;
            try { Process.Start(new ProcessStartInfo(Exe, "--server --startminimized") { UseShellExecute = true }); } catch { }
        }

        public static string TurnOff()
        {
            try
            {
                using (var c = Connect())
                {
                    if (!Off) c.Send(0, REQUEST_SAVE_PROFILE, Str0(Profile)); // 이미 꺼 둔 상태를 덮어쓰지 않게
                    uint n = c.Count();
                    for (uint i = 0; i < n; i++)
                    {
                        int leds = c.LedCount(i);
                        if (leds <= 0) continue;
                        c.Send(i, SETCUSTOMMODE, new byte[0]);
                        var body = new MemoryStream();
                        var w = new BinaryWriter(body);
                        w.Write((uint)(4 + 2 + leds * 4)); w.Write((ushort)leds);
                        for (int k = 0; k < leds; k++) w.Write(0u); // 검정
                        c.Send(i, UPDATELEDS, body.ToArray());
                    }
                    Off = true;
                    return null;
                }
            }
            catch (Exception e) { return e.Message; }
        }

        public static string Restore()
        {
            try
            {
                using (var c = Connect()) c.Send(0, REQUEST_LOAD_PROFILE, Str0(Profile));
                Off = false;
                return null;
            }
            catch (Exception e) { return e.Message; }
        }

        public static List<string> Devices()
        {
            var list = new List<string>();
            using (var c = Connect())
            {
                uint n = c.Count();
                for (uint i = 0; i < n; i++) list.Add(c.Name(i) + " (LED " + c.LedCount(i) + ")");
            }
            return list;
        }

        static byte[] Str0(string s) { var b = Encoding.ASCII.GetBytes(s); Array.Resize(ref b, b.Length + 1); return b; }

        static Client Connect()
        {
            EnsureServer();
            Exception last = null;
            for (int i = 0; i < 20; i++) // 막 띄운 경우 장치 찾는 데 몇 초 걸림
            {
                try { return new Client(); }
                catch (Exception e) { last = e; Thread.Sleep(500); }
            }
            throw new Exception("OpenRGB 서버에 연결하지 못했어요: " + (last != null ? last.Message : ""));
        }

        // 프로토콜 버전 0으로 대화 (장치 데이터 형식이 가장 단순)
        sealed class Client : IDisposable
        {
            readonly TcpClient tcp;
            readonly NetworkStream s;

            public Client()
            {
                tcp = new TcpClient();
                tcp.ReceiveTimeout = tcp.SendTimeout = 5000;
                tcp.Connect("127.0.0.1", Port);
                s = tcp.GetStream();
                Send(0, SET_CLIENT_NAME, Str0("SGCtoys"));
            }

            public void Send(uint dev, uint id, byte[] data)
            {
                var ms = new MemoryStream();
                var w = new BinaryWriter(ms);
                w.Write(Encoding.ASCII.GetBytes("ORGB")); w.Write(dev); w.Write(id); w.Write((uint)data.Length); w.Write(data);
                var buf = ms.ToArray();
                s.Write(buf, 0, buf.Length);
            }

            byte[] Receive(uint expectId)
            {
                while (true)
                {
                    var h = ReadN(16);
                    uint id = BitConverter.ToUInt32(h, 8), size = BitConverter.ToUInt32(h, 12);
                    var data = ReadN((int)size);
                    if (id == expectId) return data;
                }
            }

            byte[] ReadN(int n)
            {
                var b = new byte[n];
                int got = 0;
                while (got < n) { int r = s.Read(b, got, n - got); if (r <= 0) throw new IOException("연결 끊김"); got += r; }
                return b;
            }

            public uint Count() { Send(0, REQUEST_CONTROLLER_COUNT, new byte[0]); return BitConverter.ToUInt32(Receive(REQUEST_CONTROLLER_COUNT), 0); }

            byte[] Data(uint i) { Send(i, REQUEST_CONTROLLER_DATA, new byte[0]); return Receive(REQUEST_CONTROLLER_DATA); }

            public string Name(uint i)
            {
                var r = new BinaryReader(new MemoryStream(Data(i)));
                r.ReadUInt32(); r.ReadInt32();
                return ReadStr(r);
            }

            // 장치 데이터(v0)를 LED 개수까지 따라 읽는다
            public int LedCount(uint i)
            {
                var r = new BinaryReader(new MemoryStream(Data(i)));
                r.ReadUInt32(); r.ReadInt32();                    // data_size, type
                for (int k = 0; k < 5; k++) ReadStr(r);           // name, description, version, serial, location
                int modes = r.ReadUInt16(); r.ReadInt32();        // num_modes, active_mode
                for (int m = 0; m < modes; m++)
                {
                    ReadStr(r);
                    r.ReadBytes(4 * 9);                           // value, flags, speed_min/max, colors_min/max, speed, direction, color_mode
                    int colors = r.ReadUInt16(); r.ReadBytes(colors * 4);
                }
                int zones = r.ReadUInt16();
                for (int z = 0; z < zones; z++)
                {
                    ReadStr(r);
                    r.ReadBytes(4 * 4);                           // type, leds_min, leds_max, leds_count
                    int matrixLen = r.ReadUInt16(); r.ReadBytes(matrixLen);
                }
                return r.ReadUInt16();                            // num_leds
            }

            static string ReadStr(BinaryReader r)
            {
                int len = r.ReadUInt16();
                var b = r.ReadBytes(len);
                return Encoding.ASCII.GetString(b, 0, Math.Max(0, len - 1));
            }

            public void Dispose() { try { tcp.Close(); } catch { } }
        }
    }
}
