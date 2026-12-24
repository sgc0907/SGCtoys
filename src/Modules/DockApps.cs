// DockBar의 앱 목록: 열린 창을 앱별로 묶고, 고정한 바로가기와 짝지운다
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace SGCtoys
{
    class DockApp
    {
        public string Key, Name, Launch, Aumid = "", Exe = "", Pin; public Bitmap Icon; public readonly List<IntPtr> Windows = new List<IntPtr>(); public bool Pinned { get { return Pin != null; } } public bool Plain = true; public int Special; // 1 시작, 2 휴지통
        public readonly Spring Size = new Spring(), Slide = new Spring(); public bool Gone, Alert; public float Hop; public int HopLeft; public int LaunchedAt;
    }

    static class DockApps
    {
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IStore { void GetCount(out uint n); void GetAt(uint i, out PK k); [PreserveSig] int GetValue(ref PK k, out PV v); }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PK { public Guid g; public uint id; } [StructLayout(LayoutKind.Sequential)] struct PV { public ushort vt; public ushort a, b, c; public IntPtr p, q; }
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid id, out IStore s); [DllImport("ole32.dll")] static extern int PropVariantClear(ref PV v); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c); delegate bool EnumProc(IntPtr h, IntPtr p); [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc e, IntPtr p);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint p); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, int f, StringBuilder s, ref int n); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h, ref uint n, StringBuilder s);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r); [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr h, int i);
        static readonly Dictionary<IntPtr, string[]> ids = new Dictionary<IntPtr, string[]>(); // 창 → 앱 이름표, 실행 파일

        public static bool Lists(IntPtr h) // 작업 표시줄에 나올 창인지
        {
            if (!Wev.IsWindowVisible(h)) return false; long ex = (long)Wev.GetWindowLongPtr(h, -20); if ((ex & 0x40000) == 0 && ((ex & 0x08000080) != 0 || GetWindow(h, 4) != IntPtr.Zero)) return false; if (Wev.Cloaked(h)) return false; string c = Win.ClassName(h); if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Windows.UI.Core.CoreWindow") return false; return Win.Title(h).Length > 0;
        }
        public static List<IntPtr> Open() { var l = new List<IntPtr>(); EnumWindows((h, p) => { if (Lists(h)) l.Add(h); return true; }, IntPtr.Zero); var dead = new List<IntPtr>(); foreach (var k in ids.Keys) if (!l.Contains(k)) dead.Add(k); foreach (var k in dead) ids.Remove(k); return l; }
        static string[] Ids(IntPtr h)
        {
            string[] r; if (ids.TryGetValue(h, out r)) return r; string id = "", exe = ""; var g = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"); IStore s; if (SHGetPropertyStoreForWindow(h, ref g, out s) == 0 && s != null) { var k = new PK { g = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), id = 5 }; PV v; if (s.GetValue(ref k, out v) == 0) { if (v.vt == 31) id = Marshal.PtrToStringUni(v.p) ?? ""; PropVariantClear(ref v); } Marshal.ReleaseComObject(s); }
            uint pid; Wev.GetWindowThreadProcessId(h, out pid); var p = OpenProcess(0x1000, false, pid); if (p != IntPtr.Zero) { var b = new StringBuilder(1024); int n = b.Capacity; if (QueryFullProcessImageNameW(p, 0, b, ref n)) exe = b.ToString(); if (id == "") { uint m = 512; var t = new StringBuilder(512); if (GetApplicationUserModelId(p, ref m, t) == 0) id = t.ToString(); } CloseHandle(p); } return ids[h] = new[] { id, exe };
        }

        // 고정한 바로가기 하나를 읽는다
        public static DockApp FromPin(string pin, int px)
        {
            var a = new DockApp { Pin = pin, Launch = pin, Name = Path.GetFileNameWithoutExtension(pin) }; try
            {
                if (pin.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) { a.Aumid = pin.Substring(pin.LastIndexOf('\\') + 1); a.Name = AppName(a.Aumid) ?? a.Aumid; }
                else if (pin.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic it = sh.NameSpace(Path.GetDirectoryName(pin)).ParseName(Path.GetFileName(pin)); a.Aumid = (it.ExtendedProperty("System.AppUserModel.ID") as string) ?? ""; a.Exe = (it.ExtendedProperty("System.Link.TargetParsingPath") as string) ?? ""; a.Name = Clean((string)it.Name); string args = ""; try { args = (string)it.GetLink.Arguments; } catch (Exception) { } a.Plain = args == null || args.IndexOf("--app", StringComparison.OrdinalIgnoreCase) < 0; }
                else a.Exe = pin;
            }
            catch (Exception e) { SgcApp.StartLog("dock pin " + Path.GetFileName(pin) + ": " + e.Message); }
            if (Path.GetFileName(pin) == "File Explorer.lnk" || a.Aumid == "Microsoft.Windows.Explorer") { a.Name = "파일 탐색기"; if (!File.Exists(a.Exe)) a.Exe = Environment.ExpandEnvironmentVariables(@"%WINDIR%\explorer.exe"); } a.Key = "pin:" + pin; a.Icon = Picture(Mine(a.Exe) ? a.Exe : pin, px) ?? (a.Exe != "" ? Picture(a.Exe, px) : null); return a;
        }
        static string Clean(string n) { return n.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n; }
        static string AppName(string aumid) { foreach (var x in FindApps.All) if (x.Target != null && x.Target.EndsWith("\\" + aumid, StringComparison.OrdinalIgnoreCase)) return x.Title; return null; }
        // Windows가 갖고 있는 기본 그림 (31 빈 휴지통, 32 찬 휴지통)
        public static Bitmap Stock(int id, int px)
        {
            var i = new STOCK { size = Marshal.SizeOf(typeof(STOCK)) }; if (SHGetStockIconInfo(id, 0, ref i) != 0) return null; var h = new IntPtr[1]; uint n; if (PrivateExtractIconsW(i.path, i.index, 256, 256, h, out n, 1, 0) == 0 || h[0] == IntPtr.Zero) return null; try { using (var c = Icon.FromHandle(h[0])) return Even(c.ToBitmap(), px); } finally { DestroyIcon(h[0]); }
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct STOCK { public int size; public IntPtr icon; public int sys, index; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string path; } [DllImport("shell32.dll")] static extern int SHGetStockIconInfo(int id, uint f, ref STOCK i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIconsW(string f, int i, int w, int h, IntPtr[] icons, out uint ids, uint n, uint fl); [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        static bool Mine(string path) { return Path.GetFileName(path).Equals("SGCtoys.exe", StringComparison.OrdinalIgnoreCase); }
        public static Bitmap Picture(string path, int px) { try { if (Mine(path)) using (var i = Ui.MakeAppIcon(true, px)) return Even(i.ToBitmap(), px); /*Windows는 예전 아이콘을 오래 기억한다*/ return Even(FindIcons.Shell(path, px), px); } catch (Exception) { return null; } }
        // 아이콘마다 다른 여백을 잘라 눈에 보이는 크기를 맞춘다. 꽉 찬 네모는 조금 작게
        static Bitmap Even(Bitmap b, int px)
        {
            if (b == null) return null; int l = b.Width, t = b.Height, r = -1, d = -1, n = 0; for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (b.GetPixel(x, y).A > 40) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); d = Math.Max(d, y); n++; } if (r < 0) return b;
            int w = r - l + 1, h = d - t + 1; float k = Math.Min(3, px * (n > .9f * w * h ? .88f : .96f) / Math.Max(w, h)); var o = new Bitmap(px, px, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(o)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.DrawImage(b, new RectangleF((px - w * k) / 2, (px - h * k) / 2, w * k, h * k), new RectangleF(l, t, w, h), GraphicsUnit.Pixel); } b.Dispose(); return o;
        }

        // 창이 어느 앱의 것인지: 이름표가 같으면 그 앱, 아니면 같은 실행 파일(웹 앱 바로가기는 이름표로만)
        public static DockApp Match(List<DockApp> apps, IntPtr h, int px)
        {
            var id = Ids(h); foreach (var a in apps) if (id[0] != "" && !a.Gone && a.Aumid.Equals(id[0], StringComparison.OrdinalIgnoreCase)) return a; bool web = id[0].IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) >= 0;
            if (id[1] != "" && !web && !Host(id[1])) foreach (var a in apps) if (a.Plain && !a.Gone && a.Exe.Equals(id[1], StringComparison.OrdinalIgnoreCase)) return a;
            bool store = id[0].IndexOf('!') > 0; // 스토어 앱은 실행 파일에 아이콘이 없고, 실행 파일로 켜지지도 않는다
            var n = new DockApp { Aumid = id[0], Exe = Host(id[1]) ? "" : id[1], Plain = !web, Key = id[0] != "" ? id[0] : id[1] != "" ? id[1].ToLowerInvariant() : "w" + h }; string app = id[0] != "" ? "shell:AppsFolder\\" + id[0] : null; n.Icon = app != null && (web || store || n.Exe == "") ? Picture(app, px) : null; if (n.Icon == null && n.Exe != "") n.Icon = Picture(n.Exe, px); if (n.Icon == null) n.Icon = OfWindow(h);
            n.Launch = app != null && (web || store || n.Exe == "") ? app : n.Exe != "" ? n.Exe : null; n.Name = id[0] != "" ? AppName(id[0]) : null; if (n.Name == null && n.Exe != "") { try { n.Name = FileVersionInfo.GetVersionInfo(n.Exe).FileDescription; } catch (Exception) { } if (string.IsNullOrEmpty(n.Name)) n.Name = Path.GetFileNameWithoutExtension(n.Exe); } if (string.IsNullOrEmpty(n.Name)) n.Name = Win.Title(h); return n;
        }
        static bool Host(string exe) { return exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase); }
        static Bitmap OfWindow(IntPtr h) { IntPtr i; SendMessageTimeoutW(h, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 200, out i); if (i == IntPtr.Zero) i = GetClassLongPtr(h, -14); if (i == IntPtr.Zero) return SystemIcons.Application.ToBitmap(); try { using (var c = Icon.FromHandle(i)) return c.ToBitmap(); } catch (Exception) { return SystemIcons.Application.ToBitmap(); } }

        // Windows 작업 표시줄에 고정해 둔 앱을 같은 순서로
        public static List<string> WindowsPins()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"); var l = new List<KeyValuePair<int, string>>(); if (!Directory.Exists(dir)) return new List<string>(); string t = ""; try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband")) { var b = k == null ? null : k.GetValue("Favorites") as byte[]; if (b != null) t = Encoding.Unicode.GetString(b) + Encoding.Unicode.GetString(b, 1, b.Length - 1); int half = b == null ? 0 : b.Length / 2; foreach (var f in Directory.GetFiles(dir, "*.lnk")) { int i = t.IndexOf(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase); if (i >= 0) l.Add(new KeyValuePair<int, string>(i >= half ? i - half : i, f)); } } } catch (Exception) { }
            l.Sort((x, y) => x.Key.CompareTo(y.Key)); var r = new List<string>(); foreach (var x in l) r.Add(x.Value); return r;
        }
    }
}
