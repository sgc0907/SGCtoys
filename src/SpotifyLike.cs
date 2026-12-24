// SongDeck의 좋아요: Spotify 안에 넣은 작은 Spicetify 확장(assets\spotify\sgctoys-like.js)과 이 PC 안에서만 이야기한다.
// Spotify 웹 API는 Premium과 개발자 앱 등록이 필요해서 쓰지 않는다. 계정 정보는 받지도 보내지도 않는다.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SGCtoys
{
    static class SpotifyLike
    {
        const int Port = 47813; const string File1 = "sgctoys-like.js";
        [DataContract] class State { [DataMember] public string uri = null, title = null; [DataMember] public bool can = false, liked = false; }
        static readonly object gate = new object(); static TcpListener ear; static TcpClient peer; static State now; public static event Action Changed;

        public static bool Connected { get { lock (gate) return peer != null; } }
        public static bool Can(string title) { lock (gate) return peer != null && now != null && now.can && string.Equals((now.title ?? "").Trim(), (title ?? "").Trim(), StringComparison.Ordinal); }
        public static bool Liked { get { lock (gate) return now != null && now.liked; } }
        // 누르면 바로 채워 보이고, Spotify가 알려 주는 실제 결과로 맞춘다
        public static void Toggle()
        {
            lock (gate)
            {
                if (peer == null || now == null || !now.can) return; now.liked = !now.liked; var c = peer; var b = Encoding.UTF8.GetBytes("{\"uri\":\"" + now.uri.Replace("\\", "").Replace("\"", "") + "\",\"like\":" + (now.liked ? "true" : "false") + "}");
                ThreadPool.QueueUserWorkItem(delegate { try { Send(c, 1, b); } catch (Exception) { c.Close(); } });
            }
            Tell();
        }
        static void Tell() { var c = Changed; if (c != null) c(); }

        public static void Set(bool on)
        {
            lock (gate)
            {
                if (on == (ear != null)) return; if (!on) { ear.Stop(); ear = null; if (peer != null) peer.Close(); return; }
                var l = new TcpListener(IPAddress.Loopback, Port); try { l.Start(4); } catch (SocketException e) { SgcApp.StartLog("spotify like: " + e.Message); return; } ear = l;
                new Thread(() => { while (true) try { var c = l.AcceptTcpClient(); new Thread(() => Talk(c)) { IsBackground = true, Name = "Spotify like" }.Start(); } catch (Exception) { return; } }) { IsBackground = true, Name = "Spotify like listen" }.Start();
            }
        }
        static void Talk(TcpClient c)
        {
            try
            {
                c.NoDelay = true; c.ReceiveTimeout = 5000; var s = c.GetStream(); string key = null, from = null, line; bool first = true, path = false; int n = 0;
                while ((line = ReadLine(s)).Length > 0) { if (++n > 60) return; if (first) { path = line.StartsWith("GET /like ", StringComparison.Ordinal); first = false; continue; } int i = line.IndexOf(':'); if (i < 0) continue; string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim(); if (k.Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase)) key = v; else if (k.Equals("Origin", StringComparison.OrdinalIgnoreCase)) from = v; }
                Uri o; if (!path || key == null || !Uri.TryCreate(from, UriKind.Absolute, out o) || o.Scheme != "https" || !o.Host.EndsWith(".app.spotify.com", StringComparison.OrdinalIgnoreCase)) return; // 웹사이트가 이 통로로 들어오지 못하게 Spotify 앱 화면만 받는다
                string ok; using (var h = SHA1.Create()) ok = Convert.ToBase64String(h.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"))); var r = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + ok + "\r\n\r\n"); s.Write(r, 0, r.Length); c.ReceiveTimeout = 0;
                lock (gate) { if (ear == null) return; if (peer != null) peer.Close(); peer = c; now = null; }
                while (true)
                {
                    int a = Byte1(s), b = Byte1(s), len = b & 127; if (len == 126) len = Byte1(s) << 8 | Byte1(s); if (len == 127 || (b & 128) == 0 || (a & 128) == 0) return; var mask = Take(s, 4); var d = Take(s, len); for (int i = 0; i < len; i++) d[i] ^= mask[i & 3]; int op = a & 15;
                    if (op == 8) return; if (op == 9) { Send(c, 10, d); continue; } if (op != 1) continue; var x = (State)new DataContractJsonSerializer(typeof(State)).ReadObject(new MemoryStream(d)); lock (gate) { if (peer != c) return; now = x; } Tell();
                }
            }
            catch (Exception) { } // 연결이 끊긴 것. 확장이 5초마다 다시 건다
            finally { c.Close(); bool mine; lock (gate) { mine = peer == c; if (mine) { peer = null; now = null; } } if (mine) Tell(); }
        }
        static int Byte1(Stream s) { int b = s.ReadByte(); if (b < 0) throw new EndOfStreamException(); return b; }
        static byte[] Take(Stream s, int n) { var b = new byte[n]; for (int i = 0; i < n; ) { int k = s.Read(b, i, n - i); if (k <= 0) throw new EndOfStreamException(); i += k; } return b; }
        static string ReadLine(Stream s) { var b = new StringBuilder(); int c; while ((c = Byte1(s)) != '\n') { if (b.Length > 4096) throw new InvalidDataException(); if (c != '\r') b.Append((char)c); } return b.ToString(); }
        static void Send(TcpClient c, int op, byte[] d) { var f = new MemoryStream(); f.WriteByte((byte)(128 | op)); if (d.Length < 126) f.WriteByte((byte)d.Length); else { f.WriteByte(126); f.WriteByte((byte)(d.Length >> 8)); f.WriteByte((byte)d.Length); } f.Write(d, 0, d.Length); var b = f.ToArray(); lock (c) c.GetStream().Write(b, 0, b.Length); }

        // ---- Spicetify에 확장 넣고 빼기 ----
        static string Tool { get { foreach (var p in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"spicetify\spicetify.exe"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"spicetify-cli\spicetify.exe") }) if (File.Exists(p)) return p; return null; } }
        static string Home { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "spicetify"); } }
        public static bool HasTool { get { return Tool != null; } }
        public static bool Added { get { try { foreach (var l in File.ReadAllLines(Path.Combine(Home, "config-xpui.ini"))) if (l.TrimStart().StartsWith("extensions", StringComparison.Ordinal)) return l.Contains(File1); } catch (IOException) { } catch (UnauthorizedAccessException) { } return false; } }
        // 성공하면 null, 아니면 이유. 듣고 있는 음악이 끊기지 않게 Spotify를 다시 켜지는 않는다
        public static string Add(bool on)
        {
            try
            {
                if (Tool == null) return "Spicetify가 없어요"; string to = Path.Combine(Home, "Extensions", File1);
                if (on) { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"assets\spotify", File1), to, true); }
                string e = on == Added ? null : Run("config extensions " + File1 + (on ? "" : "-")); if (e == null) e = Run("apply -n"); if (e == null && !on) File.Delete(to); if (e != null) SgcApp.StartLog("spicetify: " + e); return e;
            }
            catch (Exception e) { SgcApp.StartLog("spicetify: " + e.Message); return e.Message; }
        }
        static string Run(string args)
        {
            var all = new StringBuilder(); using (var p = new Process { StartInfo = new ProcessStartInfo(Tool, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 } })
            {
                DataReceivedEventHandler h = (o, a) => { if (a.Data != null) lock (all) all.AppendLine(a.Data); }; p.OutputDataReceived += h; p.ErrorDataReceived += h; p.Start(); p.StandardInput.Close(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(90000)) { p.Kill(); return "Spicetify가 끝나지 않았어요"; } p.WaitForExit(); if (p.ExitCode == 0) return null;
            }
            string t; lock (all) t = System.Text.RegularExpressions.Regex.Replace(all.ToString(), @"\x1B\[[0-9;]*m", "").Trim(); return t.Length > 160 ? t.Substring(t.Length - 160) : t.Length == 0 ? "Spicetify 오류" : t;
        }
    }
}
