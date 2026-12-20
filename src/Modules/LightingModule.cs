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
        static int Port = 6743; // 사용자 권한으로 띄운 OpenRGB (6742는 SYSTEM 서비스, 멈추면 관리자 없이 못 되살림)
        const string Profile = "SGCtoys-before";

        const uint REQUEST_CONTROLLER_COUNT = 0, REQUEST_CONTROLLER_DATA = 1, REQUEST_PROTOCOL_VERSION = 40,
                   SET_CLIENT_NAME = 50, REQUEST_SAVE_PROFILE = 151, REQUEST_LOAD_PROFILE = 152,
                   UPDATELEDS = 1050, SETCUSTOMMODE = 1100, RESIZEZONE = 1000, UPDATEMODE = 1101, SAVEMODE = 1102, REQUEST_RESCAN_DEVICES = 140;
        // 끄기 전 장치별 효과(모드) 원본 바이트 — 되돌릴 때 그대로 다시 보냄 (팬은 프로필에 안 남아서)
        // 끄기 전 상태 (장치 이름 기준 — ASUS 장치가 사라졌다 나타나면 번호가 바뀜)
        sealed class Saved { public byte[] Mode; public List<uint> Colors; public bool WasOff; }
        static readonly Dictionary<string, Saved> saved = new Dictionary<string, Saved>();
        const int ArgbLeds = 120; // ARGB 헤더 크기 (OpenRGB 기본 0이라 팬에 명령이 안 감 → 팬 여러 개 연결돼도 덮도록 넉넉히)

        public static bool Installed { get { return File.Exists(Exe); } }

        public static bool Off { get; private set; }

        // 서버가 안 떠 있으면 띄운다 (트레이로 최소화)
        public static void EnsureServer()
        {
            if (!Installed) return;
            try { using (var t = new TcpClient()) { t.Connect("127.0.0.1", Port); return; } } catch { } // 이미 떠 있음
            try { Process.Start(new ProcessStartInfo(Exe, "--server --server-port " + Port + " --startminimized") { UseShellExecute = true }); } catch { }
        }

        // 모든 장치를 한 색으로 (검정 = 끄기)
        public static string SetAll(uint rgb)
        {
            try
            {
                using (var c = Connect())
                {
                    uint n = c.Count();
                    for (uint i = 0; i < n; i++) if (!Skip(c, i)) c.Fill(i, rgb);
                }
                return null;
            }
            catch (Exception e) { return e.Message; }
        }

        // 확인용: 장치별 "이름: 첫 LED 색" (0x00BBGGRR)
        public static List<string> State()
        {
            var list = new List<string>();
            using (var c = Connect())
            {
                uint n = c.Count();
                for (uint i = 0; i < n; i++)
                {
                    var cols = c.Colors(i);
                    bool allBlack = cols.TrueForAll(x => (x & 0xFFFFFF) == 0);
                    list.Add(c.Name(i) + ": " + (allBlack ? "꺼짐" : "켜짐 #" + string.Join(",", cols.ConvertAll(x => ((x & 0xFF) << 16 | (x & 0xFF00) | (x >> 16 & 0xFF)).ToString("X6")).ToArray())));
                }
            }
            return list;
        }

        public static string TurnOff()
        {
            try
            {
                using (var c = Connect())
                {
                    uint n = c.Count();
                    if (!Off)
                    {
                        saved.Clear();
                        for (uint i = 0; i < n; i++)
                        {
                            if (Skip(c, i)) continue;
                            var m = c.ActiveMode(i);
                            saved[c.Name(i)] = new Saved { Mode = m, Colors = c.Colors(i), WasOff = LooksOff(c, i, m) };
                        }
                    }
                    for (uint i = 0; i < n; i++) { if (Skip(c, i)) continue; c.Fill(i, 0); c.SetNamedMode(i, "Off"); }
                    Off = true;
                    return null;
                }
            }
            catch (Exception e) { return e.Message; }
        }

        // 모니터 끄기에서 돌아올 때: 꺼 두기 전 효과로. 그때도 꺼져 있었으면 평소 켜짐 효과로 켬
        public static string Restore()
        {
            try
            {
                using (var c = Connect())
                {
                    uint n = c.Count();
                    for (uint i = 0; i < n; i++)
                    {
                        if (Skip(c, i)) continue;
                        Saved sv;
                        if (saved.TryGetValue(c.Name(i), out sv) && !sv.WasOff && sv.Mode != null)
                        {
                            if (IsDirect(ModeName(sv.Mode)))
                            {   // 직접 색 모드: MSI 그래픽카드는 UPDATEMODE로는 안 바뀌고 SETCUSTOMMODE + 색으로만 켜짐
                                c.Send(i, SETCUSTOMMODE, new byte[0]);
                                c.MaxBrightness(i, "Direct");
                                c.SetColors(i, sv.Colors);
                            }
                            else
                            {
                                var b = new MemoryStream(); var w = new BinaryWriter(b);
                                w.Write((uint)(4 + sv.Mode.Length)); w.Write(sv.Mode); // data_size + (mode_idx + mode 데이터)
                                c.Send(i, UPDATEMODE, b.ToArray());
                            }
                        }
                        else TurnOnDevice(c, i);
                    }
                }
                Off = false;
                return null;
            }
            catch (Exception e) { return e.Message; }
        }

        // 평소에는 켜 둠: 꺼진 장치만 켜짐 효과로 (켜져 있는 건 건드리지 않음)
        public static string EnsureOn()
        {
            try
            {
                var done = new List<string>();
                using (var c = Connect())
                {
                    uint n = c.Count();
                    for (uint i = 0; i < n; i++)
                        if (!Skip(c, i) && LooksOff(c, i, c.ActiveMode(i))) done.Add(c.Name(i) + " -> " + TurnOnDevice(c, i));
                }
                Off = false;
                return done.Count == 0 ? null : "켬: " + string.Join(", ", done.ToArray());
            }
            catch (Exception e) { return e.Message; }
        }

        // Mystic Light로 제어하는 그래픽카드는 OpenRGB가 건드리지 않음 (OpenRGB로는 LED가 실제로 안 켜졌음)
        static bool Skip(Client c, uint i)
        {
            if (!MysticGpu.Available) return false;
            string n = c.Name(i);
            return n.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // 평소 켜짐 효과: 장치가 가진 것 중 앞쪽 우선
        static readonly string[] OnModes = { "Rainbow", "Spectrum Cycle", "Color Cycle", "Rainbow Wave", "Breathing", "Static" };

        static string TurnOnDevice(Client c, uint i)
        {
            var names = c.ModeNames(i);
            foreach (var want in OnModes)
                foreach (var have in names)
                    if (string.Equals(want, have, StringComparison.OrdinalIgnoreCase) && have != "Static" && c.SetNamedMode(i, have))
                    {
                        System.Threading.Thread.Sleep(300);
                        if (string.Equals(ModeName(c.ActiveMode(i) ?? new byte[6]), have, StringComparison.OrdinalIgnoreCase)) return have;
                        goto white; // 효과 바꾸기를 안 받는 장치 (MSI 그래픽카드)
                    }
            white:
            c.Fill(i, 0xFFFFFF); // 흰색 직접 (SETCUSTOMMODE + 색)
            return "white";
        }

        // "Off" 효과이거나, 직접 색 모드인데 전부 검정이면 꺼진 것
        static bool LooksOff(Client c, uint i, byte[] mode)
        {
            if (mode == null) return true;
            string name = ModeName(mode);
            if (string.Equals(name, "Off", StringComparison.OrdinalIgnoreCase)) return true;
            if (IsDirect(name) || string.Equals(name, "Static", StringComparison.OrdinalIgnoreCase))
            {
                var cols = c.Colors(i);
                return cols.Count > 0 && cols.TrueForAll(x => (x & 0xFFFFFF) == 0);
            }
            return false;
        }

        static bool IsDirect(string name) { return string.Equals(name, "Direct", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "Custom", StringComparison.OrdinalIgnoreCase); }

        static string ModeName(byte[] mode) // mode = int idx + (ushort len + 이름\0) ...
        {
            int len = BitConverter.ToUInt16(mode, 4);
            return Encoding.ASCII.GetString(mode, 6, Math.Max(0, len - 1));
        }

        public static List<string> GpuTry()
        {
            var list = new List<string>();
            using (var c = Connect())
            {
                uint g = uint.MaxValue; uint n = c.Count();
                for (uint i = 0; i < n; i++) if (c.Name(i).Contains("GeForce")) g = i;
                if (g == uint.MaxValue) { list.Add("no gpu"); return list; }
                Func<string> st = () => { var m = c.ActiveMode(g); return ModeName(m) + " cols=" + string.Join(",", c.Colors(g).ConvertAll(x => x.ToString("X6")).ToArray()); };
                list.Add("start " + st());
            }
            return list;
        }

        public static List<string> ModeReport()
        {
            var list = new List<string>();
            using (var c = Connect())
            {
                uint n = c.Count();
                for (uint i = 0; i < n; i++)
                {
                    var m = c.ActiveMode(i);
                    list.Add(c.Name(i) + " | 현재 " + (m == null ? "?" : ModeName(m)) + (LooksOff(c, i, m) ? " (꺼짐)" : " (켜짐)") + " | " + string.Join(",", c.ModeNames(i).ToArray()));
                }
            }
            return list;
        }

        public static List<string> Diag(bool rescan)
        {
            var list = new List<string>();
            using (var c = Connect())
            {
                if (rescan) { c.Rescan(); Thread.Sleep(8000); }
            }
            using (var c = Connect())
            {
                uint n = c.Count();
                for (uint i = 0; i < n; i++) list.Add(c.Name(i) + " modes: " + string.Join(", ", c.ModeNames(i).ToArray()));
                for (uint i = 0; i < n; i++) { c.Fill(i, 0); list.Add(c.Name(i) + " Off mode: " + c.SetNamedMode(i, "Off")); }
            }
            return list;
        }

        public static List<string> ZoneInfo()
        {
            var list = new List<string>();
            using (var c = Connect()) { uint n = c.Count(); for (uint i = 0; i < n; i++) foreach (var z in c.Zones(i)) list.Add(c.Name(i) + " | " + z); }
            return list;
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

        // 프로토콜 버전 3으로 대화: v3부터 효과마다 밝기 값이 있어 밝기 0으로 꺼진 장치(MSI 그래픽카드)를 다시 켤 수 있음
        sealed class Client : IDisposable
        {
            readonly TcpClient tcp;
            readonly NetworkStream s;
            uint proto;                              // 서버와 합의한 버전 (0~3)
            int StrN { get { return proto >= 1 ? 6 : 5; } }   // v1부터 vendor 문자열 추가
            int ModeN { get { return proto >= 3 ? 48 : 36; } } // v3부터 brightness_min/max/brightness 추가

            public Client()
            {
                tcp = new TcpClient();
                tcp.ReceiveTimeout = tcp.SendTimeout = 5000;
                tcp.Connect("127.0.0.1", Port);
                s = tcp.GetStream();
                Send(0, REQUEST_PROTOCOL_VERSION, BitConverter.GetBytes((uint)3));
                proto = Math.Min(3u, BitConverter.ToUInt32(Receive(REQUEST_PROTOCOL_VERSION), 0));
                Send(0, SET_CLIENT_NAME, Str0("SGCtoys"));
            }

            public static string LastModeInfo;
            // 효과의 밝기를 최대로 (v3 이상). 반환: 바꾸기 전 밝기 (-1 = 지원 안 함)
            public int MaxBrightness(uint i, string modeName)
            {
                if (proto < 3) return -1;
                var data = Data(i);
                var r = new BinaryReader(new MemoryStream(data));
                r.ReadUInt32(); r.ReadInt32();
                for (int k = 0; k < StrN; k++) ReadStr(r);
                int modes = r.ReadUInt16(); r.ReadInt32();
                for (int m = 0; m < modes; m++)
                {
                    long start = r.BaseStream.Position;
                    string n = ReadStr(r);
                    long fixedAt = r.BaseStream.Position;
                    r.ReadBytes(ModeN); int cc = r.ReadUInt16(); r.ReadBytes(cc * 4);
                    if (!string.Equals(n, modeName, StringComparison.OrdinalIgnoreCase)) continue;
                    int len = (int)(r.BaseStream.Position - start);
                    var mode = new byte[len];
                    Array.Copy(data, start, mode, 0, len);
                    int off = (int)(fixedAt - start);
                    uint bmax = BitConverter.ToUInt32(mode, off + 20);
                    int before = (int)BitConverter.ToUInt32(mode, off + 36);
                    LastModeInfo = n + " flags=" + BitConverter.ToUInt32(mode, off + 4).ToString("X") + " bmin=" + BitConverter.ToUInt32(mode, off + 16) + " bmax=" + bmax + " b=" + before + " speed=" + BitConverter.ToUInt32(mode, off + 32) + " (" + BitConverter.ToUInt32(mode, off + 8) + "~" + BitConverter.ToUInt32(mode, off + 12) + ") colormode=" + BitConverter.ToUInt32(mode, off + 44);
                    BitConverter.GetBytes(bmax).CopyTo(mode, off + 36);
                    var b = new MemoryStream(); var w = new BinaryWriter(b);
                    w.Write((uint)(4 + 4 + len)); w.Write(m); w.Write(mode);
                    Send(i, UPDATEMODE, b.ToArray());
                    return before;
                }
                return -1;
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

            // 크기가 0인 ARGB 헤더를 넉넉한 크기로 (팬 조명이 여기에 연결됨)
            public void SizeArgbZones(uint i)
            {
                var r = new BinaryReader(new MemoryStream(Data(i)));
                r.ReadUInt32(); r.ReadInt32();
                for (int k = 0; k < StrN; k++) ReadStr(r);
                int modes = r.ReadUInt16(); r.ReadInt32();
                for (int m = 0; m < modes; m++) { ReadStr(r); r.ReadBytes(ModeN); int cc = r.ReadUInt16(); r.ReadBytes(cc * 4); }
                int zones = r.ReadUInt16();
                for (int z = 0; z < zones; z++)
                {
                    ReadStr(r); r.ReadInt32(); r.ReadUInt32(); uint max = r.ReadUInt32(), cnt = r.ReadUInt32();
                    int ml = r.ReadUInt16(); r.ReadBytes(ml);
                    if (cnt == 0 && max > 0)
                    {
                        var b = new MemoryStream(); var w = new BinaryWriter(b);
                        w.Write(z); w.Write((int)Math.Min(ArgbLeds, max));
                        Send(i, RESIZEZONE, b.ToArray());
                    }
                }
            }

            // 지금 켜진 효과: mode_idx(int) + 모드 데이터 원본
            public byte[] ActiveMode(uint i)
            {
                var data = Data(i);
                var r = new BinaryReader(new MemoryStream(data));
                r.ReadUInt32(); r.ReadInt32();
                for (int k = 0; k < StrN; k++) ReadStr(r);
                int modes = r.ReadUInt16(); int active = r.ReadInt32();
                for (int m = 0; m < modes; m++)
                {
                    long start = r.BaseStream.Position;
                    ReadStr(r); r.ReadBytes(ModeN); int cc = r.ReadUInt16(); r.ReadBytes(cc * 4);
                    if (m == active)
                    {
                        int len = (int)(r.BaseStream.Position - start);
                        var o = new byte[4 + len];
                        BitConverter.GetBytes(active).CopyTo(o, 0);
                        Array.Copy(data, start, o, 4, len);
                        return o;
                    }
                }
                return null;
            }

            public List<string> ModeNames(uint i)
            {
                var r = new BinaryReader(new MemoryStream(Data(i)));
                r.ReadUInt32(); r.ReadInt32();
                for (int k = 0; k < StrN; k++) ReadStr(r);
                int modes = r.ReadUInt16(); r.ReadInt32();
                var list = new List<string>();
                for (int m = 0; m < modes; m++) { list.Add(ReadStr(r)); r.ReadBytes(ModeN); int cc = r.ReadUInt16(); r.ReadBytes(cc * 4); }
                return list;
            }

            // 이름이 "Off"인 효과가 있으면 그걸로 (하드웨어 끄기 — 직접 색 보내기보다 확실)
            public bool SetNamedMode(uint i, string name) { return SetNamedMode(i, name, false); }

            // save = true: 장치 자체에 저장 (MSI 그래픽카드는 "수동 저장" 플래그가 있는 효과)
            public bool SetNamedMode(uint i, string name, bool save)
            {
                var data = Data(i);
                var r = new BinaryReader(new MemoryStream(data));
                r.ReadUInt32(); r.ReadInt32();
                for (int k = 0; k < StrN; k++) ReadStr(r);
                int modes = r.ReadUInt16(); r.ReadInt32();
                for (int m = 0; m < modes; m++)
                {
                    long start = r.BaseStream.Position;
                    string n = ReadStr(r); r.ReadBytes(ModeN); int cc = r.ReadUInt16(); r.ReadBytes(cc * 4);
                    if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
                    {
                        int len = (int)(r.BaseStream.Position - start);
                        var b = new MemoryStream(); var w = new BinaryWriter(b);
                        w.Write((uint)(4 + 4 + len)); w.Write(m); w.Write(data, (int)start, len);
                        Send(i, UPDATEMODE, b.ToArray()); if (save) Send(i, SAVEMODE, b.ToArray());
                        return true;
                    }
                }
                return false;
            }

            public void Rescan() { Send(0, REQUEST_RESCAN_DEVICES, new byte[0]); }

            public void Fill(uint i, uint rgb)
            {
                SizeArgbZones(i);
                int leds = LedCount(i);
                if (leds <= 0) return;
                uint bgr = (rgb >> 16 & 0xFF) | (rgb & 0xFF00) | ((rgb & 0xFF) << 16); // OpenRGB 색 = 0x00BBGGRR
                Send(i, SETCUSTOMMODE, new byte[0]);
                MaxBrightness(i, "Direct"); // MSI 그래픽카드: 밝기가 낮게(5) 남아 있으면 색을 보내도 안 보임
                var body = new MemoryStream();
                var w = new BinaryWriter(body);
                w.Write((uint)(4 + 2 + leds * 4)); w.Write((ushort)leds);
                for (int k = 0; k < leds; k++) w.Write(bgr);
                Send(i, UPDATELEDS, body.ToArray());
            }

            // 저장해 둔 LED별 색(0x00BBGGRR 그대로) 다시 보내기
            public void SetColors(uint i, List<uint> cols)
            {
                if (cols == null || cols.Count == 0) return;
                var body = new MemoryStream();
                var w = new BinaryWriter(body);
                w.Write((uint)(4 + 2 + cols.Count * 4)); w.Write((ushort)cols.Count);
                foreach (var x in cols) w.Write(x);
                Send(i, UPDATELEDS, body.ToArray());
            }

            public List<uint> Colors(uint i)
            {
                var r = Reader(i);
                int leds = r.ReadUInt16();
                for (int k = 0; k < leds; k++) { ReadStr(r); r.ReadUInt32(); }
                int n = r.ReadUInt16();
                var list = new List<uint>();
                for (int k = 0; k < n; k++) list.Add(r.ReadUInt32());
                return list;
            }

            public List<string> Zones(uint i)
            {
                var list = new List<string>();
                var r = new BinaryReader(new MemoryStream(Data(i)));
                r.ReadUInt32(); r.ReadInt32();
                for (int k = 0; k < StrN; k++) ReadStr(r);
                int modes = r.ReadUInt16(); r.ReadInt32();
                for (int m = 0; m < modes; m++) { ReadStr(r); r.ReadBytes(ModeN); int cc = r.ReadUInt16(); r.ReadBytes(cc * 4); }
                int zones = r.ReadUInt16();
                for (int z = 0; z < zones; z++)
                {
                    string name = ReadStr(r);
                    int type = r.ReadInt32(); uint min = r.ReadUInt32(), max = r.ReadUInt32(), cnt = r.ReadUInt32();
                    int ml = r.ReadUInt16(); r.ReadBytes(ml);
                    list.Add(z + ":" + name + " type" + type + " min" + min + " max" + max + " count" + cnt);
                }
                return list;
            }

            public uint Count() { Send(0, REQUEST_CONTROLLER_COUNT, new byte[0]); return BitConverter.ToUInt32(Receive(REQUEST_CONTROLLER_COUNT), 0); }

            byte[] Data(uint i) { Send(i, REQUEST_CONTROLLER_DATA, proto > 0 ? BitConverter.GetBytes(proto) : new byte[0]); return Receive(REQUEST_CONTROLLER_DATA); }

            public string Name(uint i)
            {
                var r = new BinaryReader(new MemoryStream(Data(i)));
                r.ReadUInt32(); r.ReadInt32();
                return ReadStr(r);
            }

            // 장치 데이터(v0)를 LED 개수까지 따라 읽는다
            public int LedCount(uint i) { return Reader(i).ReadUInt16(); }

            // 장치 데이터를 num_leds 바로 앞까지 읽은 reader
            BinaryReader Reader(uint i)
            {
                var r = new BinaryReader(new MemoryStream(Data(i)));
                r.ReadUInt32(); r.ReadInt32();                    // data_size, type
                for (int k = 0; k < StrN; k++) ReadStr(r);           // name, description, version, serial, location
                int modes = r.ReadUInt16(); r.ReadInt32();        // num_modes, active_mode
                for (int m = 0; m < modes; m++)
                {
                    ReadStr(r);
                    r.ReadBytes(ModeN);                           // value, flags, speed_min/max, (v3: brightness_min/max), colors_min/max, speed, (v3: brightness), direction, color_mode
                    int colors = r.ReadUInt16(); r.ReadBytes(colors * 4);
                }
                int zones = r.ReadUInt16();
                for (int z = 0; z < zones; z++)
                {
                    ReadStr(r);
                    r.ReadBytes(4 * 4);                           // type, leds_min, leds_max, leds_count
                    int matrixLen = r.ReadUInt16(); r.ReadBytes(matrixLen);
                }
                return r;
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
