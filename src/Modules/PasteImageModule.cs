// 이미지 붙여넣기: 탐색기/바탕화면에서 Ctrl+V 시, 클립보드에 이미지가 있으면 현재 폴더에 PNG로 저장.
// 키보드 훅을 쓰지 않는다. 탐색기/바탕화면이 앞에 있을 때만 Ctrl+V 핫키를 등록하고,
// 다른 창(게임 등)으로 가면 해제한다.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SGCtoys
{
    class PasteImageModule : NativeWindow, IModule
    {
        public string Id { get { return "PasteImage"; } }
        public string Name { get { return "PasteDrop"; } }
        public bool Enabled { get; private set; }

        const int HOTKEY_ID = 1;
        const int WM_HOTKEY = 0x0312;
        const uint MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;
        const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;

        readonly Native.WinEventProc winEventProc; // GC 방지
        IntPtr winEventHook;
        bool registered;

        // UI 스레드에서 생성
        public PasteImageModule()
        {
            var cp = new CreateParams { Caption = "SGCtoys.PasteImage", Parent = new IntPtr(-3) /*HWND_MESSAGE*/ };
            CreateHandle(cp);
            winEventProc = (hook, ev, hwnd, idObj, idChild, thread, time) => UpdateHotkey(Native.GetForegroundWindow()); // 알림이 늦게 오면 hwnd는 이미 지나간 창일 수 있다
        }

        public void SetEnabled(bool on)
        {
            if (on == Enabled) return;
            Enabled = on;
            if (on)
            {
                winEventHook = Native.SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
                    winEventProc, 0, 0, WINEVENT_OUTOFCONTEXT);
                UpdateHotkey(Native.GetForegroundWindow());
            }
            else
            {
                if (winEventHook != IntPtr.Zero) Native.UnhookWinEvent(winEventHook);
                winEventHook = IntPtr.Zero;
                SetRegistered(false);
            }
        }

        void UpdateHotkey(IntPtr fg)
        {
            string cls = Win.ClassName(fg);
            SetRegistered(Enabled && (cls == "CabinetWClass" || cls == "Progman" || cls == "WorkerW"));
        }

        void SetRegistered(bool on)
        {
            if (on == registered) return;
            if (on) registered = Native.RegisterHotKey(Handle, HOTKEY_ID, MOD_CONTROL | MOD_NOREPEAT, (uint)Keys.V);
            else { Native.UnregisterHotKey(Handle, HOTKEY_ID); registered = false; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && (int)m.WParam == HOTKEY_ID)
            {
                if (!TryPasteImage()) PassThrough();
                return;
            }
            base.WndProc(ref m);
        }

        bool TryPasteImage()
        {
            try
            {
                if (!Clipboard.ContainsImage() || Clipboard.ContainsFileDropList()) return false;

                IntPtr fg = Native.GetForegroundWindow();
                string focusCls = Win.ClassName(FocusedWindow(fg));
                if (focusCls.Contains("Edit") || focusCls.Contains("InputSite")) return false;  // 이름 바꾸기/주소창/검색창

                string cls = Win.ClassName(fg);
                string dir = cls == "CabinetWClass" ? ExplorerPath(fg) : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;

                using (Image img = Clipboard.GetImage())
                {
                    if (img == null) return false;
                    string baseName = Path.Combine(dir, Settings.Current.PasteFilePrefix + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                    string path = baseName + ".png";
                    for (int n = 1; File.Exists(path); n++) path = baseName + "_" + n + ".png";
                    img.Save(path, ImageFormat.Png);
                }
                return true;
            }
            catch { return false; }
        }

        // 핫키를 잠시 풀고 V를 다시 보내 원래 Ctrl+V가 동작하게 함 (Ctrl은 사용자가 누르고 있는 상태)
        void PassThrough()
        {
            SetRegistered(false);
            Out.Tap('V');
            Application.DoEvents();
            UpdateHotkey(Native.GetForegroundWindow());
        }

        static IntPtr FocusedWindow(IntPtr fg)
        {
            var info = new Native.GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(Native.GUITHREADINFO)) };
            uint pid;
            uint tid = Native.GetWindowThreadProcessId(fg, out pid);
            return Native.GetGUIThreadInfo(tid, ref info) ? info.hwndFocus : IntPtr.Zero;
        }

        static string ExplorerPath(IntPtr hwnd)
        {
            try { dynamic w = ExplorerTab.Of(hwnd); return w == null ? null : (string)w.Document.Folder.Self.Path; } catch { return null; }
        }
    }

    // 탐색기 창에서 지금 보이는 탭 (IWebBrowser2). PasteDrop과 SizeDeck이 쓴다
    static class ExplorerTab
    {
        public static object Of(IntPtr hwnd)
        {
            IntPtr activeTab = Native.FindWindowEx(hwnd, IntPtr.Zero, "ShellTabWindowClass", null);
            Type shellType = Type.GetTypeFromProgID("Shell.Application");
            dynamic shell = Activator.CreateInstance(shellType);
            try
            {
                foreach (dynamic w in shell.Windows())
                {
                    try
                    {
                        if ((long)w.HWND != hwnd.ToInt64()) continue;
                        if (activeTab != IntPtr.Zero && TabOf(w) != activeTab) continue;  // Windows 11 탭: 활성 탭만
                        return w;
                    }
                    catch { }
                }
            }
            finally { Marshal.ReleaseComObject(shell); }
            return null;
        }

        public static IntPtr TabOf(object window)
        {
            Guid sid = typeof(IShellBrowser).GUID, iid = sid;
            IntPtr p;
            if (((IServiceProvider)window).QueryService(ref sid, ref iid, out p) != 0 || p == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                var sb = (IShellBrowser)Marshal.GetObjectForIUnknown(p);
                IntPtr tab;
                return sb.GetWindow(out tab) == 0 ? tab : IntPtr.Zero;
            }
            finally { Marshal.Release(p); }
        }

        [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider { [PreserveSig] int QueryService(ref Guid sid, ref Guid iid, out IntPtr ppv); }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser { [PreserveSig] int GetWindow(out IntPtr hwnd); }
    }
}
