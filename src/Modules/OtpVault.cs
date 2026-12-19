// OTPVault: Authenticator (Ente Auth 대체)
// - otpauth://totp/... 목록을 가져와 6자리(또는 8자리) 코드를 계산해 보여 준다 (RFC 6238 TOTP)
// - 비밀키는 DPAPI(현재 Windows 계정)로 암호화해서 %APPDATA%\SGCtoys\otp.dat 에 저장
//   → 이 PC의 이 Windows 계정에서만 풀 수 있음. PC를 바꾸면 다시 가져와야 함
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace SGCtoys
{
    [DataContract]
    class OtpEntry
    {
        [DataMember] public string Issuer;
        [DataMember] public string Account;
        [DataMember] public string Secret;     // base32
        [DataMember] public string Algorithm;  // SHA1, SHA256, SHA512
        [DataMember] public int Digits;
        [DataMember] public int Period;
        [DataMember] public bool Favorite;     // 트레이 자물쇠를 누르면 바로 복사할 항목 (하나만)

        public string Label { get { return string.IsNullOrEmpty(Issuer) ? Account : Issuer; } }

        public string Code(DateTime utc)
        {
            long counter = (long)Math.Floor((utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds) / Math.Max(1, Period);
            return Totp.Compute(Base32.Decode(Secret), counter, Digits, Algorithm);
        }

        public int SecondsLeft(DateTime utc)
        {
            long t = (long)Math.Floor((utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds);
            int p = Math.Max(1, Period);
            return p - (int)(t % p);
        }

        // otpauth://totp/Issuer:account?secret=...&issuer=...&algorithm=SHA1&digits=6&period=30
        public static OtpEntry Parse(string uri)
        {
            uri = uri.Trim();
            if (!uri.StartsWith("otpauth://totp/", StringComparison.OrdinalIgnoreCase)) return null;
            string rest = uri.Substring("otpauth://totp/".Length);
            string path = rest, query = "";
            int q = rest.IndexOf('?');
            if (q >= 0) { path = rest.Substring(0, q); query = rest.Substring(q + 1); }
            path = Uri.UnescapeDataString(path);
            var e = new OtpEntry { Algorithm = "SHA1", Digits = 6, Period = 30 };
            int colon = path.IndexOf(':');
            if (colon >= 0) { e.Issuer = path.Substring(0, colon).Trim(); e.Account = path.Substring(colon + 1).Trim(); }
            else e.Account = path.Trim();
            foreach (var kv in query.Split('&'))
            {
                int eq = kv.IndexOf('=');
                if (eq <= 0) continue;
                string k = kv.Substring(0, eq).ToLowerInvariant(), v = Uri.UnescapeDataString(kv.Substring(eq + 1).Replace('+', ' '));
                int n;
                switch (k)
                {
                    case "secret": e.Secret = v.Replace(" ", "").ToUpperInvariant().TrimEnd('='); break;
                    case "issuer": if (v.Length > 0) e.Issuer = v; break;
                    case "algorithm": e.Algorithm = v.ToUpperInvariant(); break;
                    case "digits": if (int.TryParse(v, out n) && n >= 6 && n <= 10) e.Digits = n; break;
                    case "period": if (int.TryParse(v, out n) && n > 0) e.Period = n; break;
                }
            }
            if (string.IsNullOrEmpty(e.Secret)) return null;
            try { Base32.Decode(e.Secret); } catch { return null; }
            return e;
        }
    }

    static class Totp
    {
        public static string Compute(byte[] key, long counter, int digits, string algorithm)
        {
            var msg = BitConverter.GetBytes(counter);
            if (BitConverter.IsLittleEndian) Array.Reverse(msg);
            HMAC h = algorithm == "SHA256" ? (HMAC)new HMACSHA256(key) : algorithm == "SHA512" ? (HMAC)new HMACSHA512(key) : new HMACSHA1(key);
            byte[] hash;
            using (h) hash = h.ComputeHash(msg);
            int o = hash[hash.Length - 1] & 0x0F;
            int bin = ((hash[o] & 0x7F) << 24) | (hash[o + 1] << 16) | (hash[o + 2] << 8) | hash[o + 3];
            long mod = 1; for (int i = 0; i < digits; i++) mod *= 10;
            return (bin % mod).ToString().PadLeft(digits, '0');
        }
    }

    static class Base32
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        public static byte[] Decode(string s)
        {
            s = s.TrimEnd('=').ToUpperInvariant();
            var bytes = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (char c in s)
            {
                int v = Alphabet.IndexOf(c);
                if (v < 0) throw new FormatException("base32");
                buffer = (buffer << 5) | v; bits += 5;
                if (bits >= 8) { bits -= 8; bytes.Add((byte)(buffer >> bits)); buffer &= (1 << bits) - 1; }
            }
            return bytes.ToArray();
        }
    }

    // 트레이 자물쇠: 누르면 즐겨찾기 OTP 코드를 바로 복사
    class OtpTray
    {
        System.Windows.Forms.NotifyIcon tray;

        public void Refresh()
        {
            var fav = OtpStore.Load().FirstOrDefault(e => e.Favorite);
            if (fav == null) { Hide(); return; }
            if (tray == null)
            {
                var menu = new System.Windows.Forms.ContextMenuStrip();
                menu.Items.Add("OTPVault 열기", null, delegate { SgcApp.Instance.ShowDashboard(); });
                tray = new System.Windows.Forms.NotifyIcon { ContextMenuStrip = menu };
                tray.MouseClick += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) CopyFavorite(); };
            }
            bool light = Ui.TaskbarIsLight();
            var old = tray.Icon;
            tray.Icon = Ui.MakeGlyphIcon("\uE72E", Ui.TrayIconSize,
                light ? System.Drawing.Color.FromArgb(0x1A, 0x1A, 0x1A) : System.Drawing.Color.White);
            if (old != null) old.Dispose();
            tray.Text = "OTP 복사: " + (fav.Label.Length > 50 ? fav.Label.Substring(0, 50) : fav.Label);
            tray.Visible = true;
        }

        // Ente Auth 내보내기 파일(ente-auth-codes*.txt, 평문 otpauth 목록)이 다운로드/문서/바탕화면에 생기면
        // 자동으로 가져오고 원본은 휴지통으로 (비밀키 평문이 디스크에 남지 않게)
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        public void WatchEnteExports()
        {
            if (watchers.Count > 0) return;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var dir in new[] { Path.Combine(home, "Downloads"), Path.Combine(home, "Documents"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir, "ente*.txt")) ImportEnteFile(f);
                var w = new FileSystemWatcher(dir, "ente*.txt") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
                FileSystemEventHandler h = (s, e) => SgcApp.Instance.RunOnUi((Action)(() => ImportEnteFile(e.FullPath)));
                w.Created += h; w.Changed += h; w.Renamed += (s, e) => h(s, e);
                w.EnableRaisingEvents = true;
                watchers.Add(w);
            }
        }

        void ImportEnteFile(string path)
        {
            string text = null;
            for (int i = 0; i < 20 && text == null; i++) // 쓰는 중이면 잠시 기다림
            {
                try { text = File.ReadAllText(path); } catch (IOException) { System.Threading.Thread.Sleep(250); } catch { return; }
            }
            if (text == null || text.IndexOf("otpauth://", StringComparison.OrdinalIgnoreCase) < 0) return;
            var list = OtpStore.Load();
            int bad;
            int added = OtpStore.Import(list, text, out bad);
            if (!list.Exists(e => e.Favorite) && list.Count > 0) list[0].Favorite = true; // 자물쇠가 바로 뜨도록 첫 항목을 즐겨찾기
            OtpStore.Save(list);
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { }
            Refresh();
            if (tray != null) tray.ShowBalloonTip(4000, "OTPVault", "Ente에서 " + added + "개를 가져왔어요" + (bad > 0 ? " (읽지 못한 줄 " + bad + "개)" : "") + ". 내보낸 파일은 휴지통으로 보냈어요.", System.Windows.Forms.ToolTipIcon.Info);
        }

        public void Hide() { if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } }

        public bool HasFavorite { get { return tray != null; } }

        public void CopyFavorite()
        {
            var fav = OtpStore.Load().FirstOrDefault(e => e.Favorite);
            if (fav == null) { Refresh(); return; }
            try
            {
                string code = fav.Code(DateTime.UtcNow);
                System.Windows.Forms.Clipboard.SetText(code);
                tray.ShowBalloonTip(1500, fav.Label, "코드를 복사했어요 (" + fav.SecondsLeft(DateTime.UtcNow) + "초 남음). 30초 뒤 지워요.", System.Windows.Forms.ToolTipIcon.None);
                var clear = new System.Windows.Forms.Timer { Interval = 30000 };
                clear.Tick += delegate { clear.Dispose(); try { if (System.Windows.Forms.Clipboard.ContainsText() && System.Windows.Forms.Clipboard.GetText() == code) System.Windows.Forms.Clipboard.Clear(); } catch { } };
                clear.Start();
            }
            catch { }
        }
    }

    static class OtpStore
    {
        public static readonly string FilePath = Path.Combine(Settings.Dir, "otp.dat");
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SGCtoys.OTPVault.v1");

        public static List<OtpEntry> Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new List<OtpEntry>();
                var plain = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
                using (var ms = new MemoryStream(plain))
                    return (List<OtpEntry>)new DataContractJsonSerializer(typeof(List<OtpEntry>)).ReadObject(ms) ?? new List<OtpEntry>();
            }
            catch { return new List<OtpEntry>(); }
        }

        public static event EventHandler Changed;

        public static void Save(List<OtpEntry> list)
        {
            try { SaveCore(list); } finally { var h = Changed; if (h != null) h(null, EventArgs.Empty); }
        }

        static void SaveCore(List<OtpEntry> list)
        {
            Directory.CreateDirectory(Settings.Dir);
            byte[] plain;
            using (var ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(List<OtpEntry>)).WriteObject(ms, list);
                plain = ms.ToArray();
            }
            var enc = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
            Array.Clear(plain, 0, plain.Length);
            string tmp = FilePath + ".tmp";
            File.WriteAllBytes(tmp, enc);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }

        // 텍스트에서 otpauth:// 줄을 모두 찾아 추가 (이미 있는 것은 건너뜀). 추가한 개수, 못 읽은 줄 수
        public static int Import(List<OtpEntry> list, string text, out int bad)
        {
            bad = 0; int added = 0;
            foreach (var raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Trim();
                int i = line.IndexOf("otpauth://", StringComparison.OrdinalIgnoreCase);
                if (i < 0) continue;
                var e = OtpEntry.Parse(line.Substring(i));
                if (e == null) { bad++; continue; }
                if (list.Any(x => x.Secret == e.Secret && x.Account == e.Account)) continue;
                list.Add(e); added++;
            }
            return added;
        }
    }
}
