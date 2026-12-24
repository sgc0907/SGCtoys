// SGCtoys: 개인용 Windows 도구 모음 (KeyLayer, 볼륨 표시, 이미지 붙여넣기, 화면 캡처, VPN)
// 빌드: build.cmd (Windows 기본 .NET Framework 4 컴파일러, 추가 설치 불필요)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SGCtoys
{
    static class Program
    {
        public const string AppName = "SGCtoys";
        public static readonly uint ShowDashboardMsg = RegisterWindowMessage("SGCtoys_ShowDashboard");
        public static readonly uint VpnToggleMsg = RegisterWindowMessage("SGCtoys_VpnToggle");
        public static readonly uint BrightnessMsg = RegisterWindowMessage("SGCtoys_Brightness");
        public static readonly uint MixerToggleMsg = RegisterWindowMessage("SGCtoys_MixerToggle");
        public static readonly uint MonitorsOffMsg = RegisterWindowMessage("SGCtoys_MonitorsOff");
        public static readonly uint TestBrightnessMsg = RegisterWindowMessage("SGCtoys_TestBrightness");
        public static readonly uint ExitMsg = RegisterWindowMessage("SGCtoys_Exit");
        public static readonly uint TestUnhookMsg = RegisterWindowMessage("SGCtoys_TestUnhook"); // 시험용: 훅이 떼였을 때 되살아나는지

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

        [STAThread]
        static void Main(string[] args)
        {
            // 관리자 작업이 부르는 그래픽카드 조명 켜기/끄기 (따로 떠서 바로 끝남, 트레이 앱과 별개)
            int gi = Array.IndexOf(args, "--gpu-light");
            if (gi >= 0 && gi + 1 < args.Length) { NativeImage.EnsureFromElevated(); Environment.Exit(MysticGpu.Cli(args[gi + 1])); return; }
            // 탐색기 메뉴가 부르는 압축·풀기 (따로 떠서 끝나면 사라짐)
            int zi = Array.IndexOf(args, "--zip");
            if (zi >= 0) { Environment.ExitCode = ZipShell.Run(zi + 1 < args.Length ? args[zi + 1] : "", zi + 2 < args.Length ? args[zi + 2] : null); return; }
            int wi = Array.IndexOf(args, "--view");
            if (wi >= 0) { Environment.ExitCode = ViewShell.Run(wi + 1 < args.Length ? args[wi + 1] : null); return; }
            int si = Array.IndexOf(args, "--spotify-like"); if (si >= 0) { string e = SpotifyLike.Add(si + 1 >= args.Length || args[si + 1] != "remove"); Environment.ExitCode = e == null ? 0 : 1; return; } // Spicetify 확장 넣기·빼기
            // 설치 파일이 부르는 등록, Windows 설정의 "제거"
            int di = Array.IndexOf(args, "--dock-guard");
            if (di >= 0 && di + 1 < args.Length) { NativeBar.Guard(int.Parse(args[di + 1])); return; }
            int ii = Array.IndexOf(args, "--install");
            if (ii >= 0) { Environment.ExitCode = Bundle.Install(ii + 1 < args.Length ? args[ii + 1] : "1", ii + 2 < args.Length ? args[ii + 2] : null); return; }
            if (Array.IndexOf(args, "--uninstall") >= 0) { Environment.ExitCode = Bundle.Uninstall(Array.IndexOf(args, "/quiet") >= 0); return; }
            int pi = Array.IndexOf(args, "--play");
            if (pi >= 0) { Environment.ExitCode = PlayShell.Run(pi + 1 < args.Length ? args[pi + 1] : null); return; }
            bool fromStartup = Array.IndexOf(args, "--startup") >= 0;
            // --vpn-toggle: 실행 중인 SGCtoys의 VPN을 켜고 끈다 (Stream Deck 등에서 호출용)
            bool vpnToggle = Array.IndexOf(args, "--vpn-toggle") >= 0;
            bool mixer = Array.IndexOf(args, "--mixer") >= 0; // AppMixer 창 열기/닫기
            bool bright = Array.IndexOf(args, "--brightness") >= 0;
            bool monOff = Array.IndexOf(args, "--monitors-off") >= 0;
            if (Array.IndexOf(args, "--test-brightness") >= 0) { PostMessage((IntPtr)0xFFFF, TestBrightnessMsg, IntPtr.Zero, IntPtr.Zero); return; }
            if (Array.IndexOf(args, "--test-unhook") >= 0) { PostMessage((IntPtr)0xFFFF, TestUnhookMsg, IntPtr.Zero, IntPtr.Zero); return; } // 모니터 모두 끄기 (+조명), Stream Deck·시험용
            if (Array.IndexOf(args, "--exit") >= 0) { PostMessage((IntPtr)0xFFFF, ExitMsg, IntPtr.Zero, IntPtr.Zero); return; } // 트레이 "종료"와 같음
            bool created;
            using (var mutex = new Mutex(true, @"Local\SGCtoys_SingleInstance", out created))
            {
                if (!created)
                {
                    // 이미 실행 중이면 그쪽에 요청을 넘긴다 (기본: 대시보드 열기)
                    if (monOff) PostMessage((IntPtr)0xFFFF, MonitorsOffMsg, IntPtr.Zero, IntPtr.Zero);
                    else if (bright) PostMessage((IntPtr)0xFFFF, BrightnessMsg, IntPtr.Zero, IntPtr.Zero);
                    else if (mixer) PostMessage((IntPtr)0xFFFF, MixerToggleMsg, IntPtr.Zero, IntPtr.Zero);
                    else if (vpnToggle) PostMessage((IntPtr)0xFFFF /*HWND_BROADCAST*/, VpnToggleMsg, IntPtr.Zero, IntPtr.Zero);
                    else if (!fromStartup) PostMessage((IntPtr)0xFFFF, ShowDashboardMsg, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                // 1분마다 도는 되살리기 작업이 켠 경우: 사용자가 이번 로그온에서 직접 종료했으면 켜지 않는다
                if (fromStartup && Startup.UserExited()) return;
                Startup.ClearUserExit();
                AppDomain.CurrentDomain.UnhandledException += (s, e) => SgcApp.StartLog("CRASH " + e.ExceptionObject);
                Application.ThreadException += (s, e) => SgcApp.StartLog("ui error " + e.Exception); // 창 하나의 오류로 전체가 죽거나 오류 창이 뜨지 않게
                NativeImage.StartProfile();
                if (vpnToggle || mixer || bright) fromStartup = true; // 처음 실행이면 대시보드 없이 켜고 바로 연결
                // 부팅 직후 다른 시작 프로그램들과 경쟁해도 먼저 돌도록 높은 우선순위
                try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.High; } catch { }
                Application.AddMessageFilter(new CloseKey()); Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Settings.Load();
                int sinceProc = 0; try { sinceProc = (int)(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds; } catch { }
                SgcApp.StartLog("main start" + (fromStartup ? " (logon)" : "") + ", process started " + sinceProc + "ms ago");
                new Thread(Startup.Migrate) { IsBackground = true }.Start();
                var app = new SgcApp(!fromStartup);
                if (vpnToggle) app.ToggleVpn();
                if (mixer && Settings.Current.MixerEnabled) app.Mixer.Toggle();
                Application.Run(app);
                SgcApp.StartLog("exit");
                GC.KeepAlive(mutex);
            }
        }
    }

    class SgcApp : ApplicationContext
    {
        public static SgcApp Instance { get; private set; }

        public readonly KeyLayerModule KeyLayer;
        public readonly VolumeOsdModule VolumeOsd;
        public readonly PasteImageModule PasteImage;
        public readonly VpnModule Vpn;
        public readonly CaptureModule Capture;
        public readonly MixerModule Mixer;
        public readonly BrightnessModule Brightness;
        public readonly TaskbarTweaksModule Taskbar;
        public readonly OtpTray OtpTray = new OtpTray();
        public readonly OtpHotkeyModule OtpHotkey;
        public readonly LingoModule Lingo;
        public readonly RecordModule Record;
        public readonly FindModule Find;
        public readonly SongModule Song = new SongModule();
        public readonly LockKeysModule LockKeys;
        public readonly CatMeterModule CatMeter = new CatMeterModule();
        public SyncModule Sync { get; private set; }
        public readonly TalkModule Talk = new TalkModule(); public readonly NoticeSpotModule Notice = new NoticeSpotModule(); public readonly SnapGlideModule Glide = new SnapGlideModule(); public readonly DockModule Dock = new DockModule(); public readonly SizeModule Sizes = new SizeModule();
        // 시작 단계 시간 기록 (%APPDATA%\SGCtoys\startup.log) — 부팅 직후 늦게 뜨는지 확인용
        public static readonly System.Diagnostics.Stopwatch Since = System.Diagnostics.Stopwatch.StartNew();
        public static void StartLog(string what)
        {
            try
            {
                var up = TimeSpan.FromMilliseconds(Environment.TickCount & int.MaxValue);
                File.AppendAllText(Path.Combine(Settings.Dir, "startup.log"), DateTime.Now.ToString("MM-dd HH:mm:ss.fff") + " +" + Since.ElapsedMilliseconds + "ms (부팅 후 " + (int)up.TotalSeconds + "s) " + what + Environment.NewLine);
            }
            catch { }
        }

        public void RunOnUi(Action a) { try { invoker.BeginInvoke(a); } catch { } }

        readonly Control invoker; // 다른 스레드 → UI 스레드 전달용
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem keyLayerItem, volumeItem, pasteItem, captureItem, startupItem, vpnItem, recordItem;
        readonly ToolStripSeparator vpnSep;
        Icon iconOn, iconOff;
        readonly MessageWindow msgWindow;
        Dashboard dashboard;

        public SgcApp(bool showDashboard)
        {
            Instance = this;
            Worker.Start();

            KeyLayer = new KeyLayerModule();
            VolumeOsd = new VolumeOsdModule();
            PasteImage = new PasteImageModule();
            invoker = new Control();
            invoker.CreateControl();
            var ih = invoker.Handle;
            Vpn = new VpnModule(invoker);
            Vpn.Changed += UpdateVpnItem;
            Capture = new CaptureModule(invoker);
            Mixer = new MixerModule();
            Brightness = new BrightnessModule();
            Taskbar = new TaskbarTweaksModule(VolumeOsd);
            Application.Idle += FirstIdle;
            Worker.Enqueue(OpenRgb.EnsureServer); // 조명 제어용 OpenRGB 서버
            Worker.Enqueue(() => { System.Threading.Thread.Sleep(8000); if (MysticGpu.Available) BrightnessModule.LightLog("startup gpu on request", MysticGpu.Request(true)); }); // 평소엔 그래픽카드 조명 켜 둠 (흰색 Breathing). 메인보드·팬 조명은 켜지 않음 (사용자: "팬 다시 꺼")
            Lingo = new LingoModule(RunOnUi);
            KeyboardHook.Register(Song);
            KeyboardHook.Register(LockKeys = new LockKeysModule(VolumeOsd)); // KeyLayer가 CapsLock을 삼키기 전에
            KeyboardHook.Register(Lingo);     // 보기만 하고 삼키지 않으므로 맨 앞
            KeyboardHook.Register(KeyLayer);  // 등록 순서 = 키를 받는 순서
            KeyboardHook.Register(VolumeOsd);
            KeyboardHook.Register(Capture);
            OtpHotkey = new OtpHotkeyModule(() => OtpTray.HasFavorite, () => RunOnUi(OtpTray.CopyFavorite));
            KeyboardHook.Register(OtpHotkey);
            Sync = new SyncModule(RunOnUi); Record = new RecordModule(RunOnUi);
            KeyboardHook.Register(Record);
            KeyboardHook.Register(Find = new FindModule(RunOnUi));
            bool hooked = KeyboardHook.Install();
            StartLog("keyboard hook " + (hooked ? "ok" : "FAILED"));
            if (!hooked)
                MessageBox.Show("키보드 훅을 설치하지 못했어요. KeyLayer와 볼륨 표시가 동작하지 않습니다.", Program.AppName);

            MakeTrayIcons();

            var menu = new SoftMenu();
            var open = new ToolStripMenuItem("대시보드 열기", null, delegate { ShowDashboard(); });
            open.Font = new Font(open.Font, FontStyle.Bold);
            keyLayerItem = new ToolStripMenuItem("KeyLayer", null, delegate { Toggle(() => Settings.Current.KeyLayerEnabled = !Settings.Current.KeyLayerEnabled); });
            volumeItem = new ToolStripMenuItem("VolumeFlyout", null, delegate { Toggle(() => Settings.Current.VolumeOsdEnabled = !Settings.Current.VolumeOsdEnabled); });
            pasteItem = new ToolStripMenuItem("PasteDrop", null, delegate { Toggle(() => Settings.Current.PasteImageEnabled = !Settings.Current.PasteImageEnabled); });
            captureItem = new ToolStripMenuItem("SnapClip (F1)", null, delegate { Toggle(() => Settings.Current.CaptureEnabled = !Settings.Current.CaptureEnabled); });
            startupItem = new ToolStripMenuItem("Windows 시작 시 실행", null, delegate { Startup.Set(!Startup.IsEnabled()); Settings.Save(); });
            vpnItem = new ToolStripMenuItem("JapanGate 연결", null, delegate { ToggleVpn(); });
            vpnSep = new ToolStripSeparator();
            recordItem = new ToolStripMenuItem("화면 녹화", null, delegate { var t = new System.Windows.Forms.Timer { Interval = 250 }; t.Tick += delegate { t.Dispose(); Record.Toggle(); }; t.Start(); }); // 메뉴가 사라진 뒤에 화면을 잡는다
            menu.Items.AddRange(new ToolStripItem[] {
                open, new ToolStripSeparator(),
                recordItem, vpnItem, vpnSep,
                keyLayerItem, volumeItem, pasteItem, captureItem, new ToolStripSeparator(),
                startupItem,
                new ToolStripMenuItem("종료", null, delegate { UserExit(); }),
            });

            tray = Ui.NewTray(1); tray.Icon = iconOn; tray.Text = Program.AppName; tray.ContextMenuStrip = menu; tray.Visible = true;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowDashboard(); };
            var up = new ToolStripMenuItem("", null, delegate { if (!Updater.Busy) Updater.Install(); ShowDashboard(); }) { Visible = false }; menu.Items.Insert(1, up); menu.Opening += delegate { var v = Updater.Newer; up.Visible = v != null; up.Text = Updater.Busy ? Updater.Status : v + " 버전으로 업데이트"; };
            bool news = false; tray.BalloonTipClicked += delegate { if (news) ShowDashboard(); }; tray.BalloonTipClosed += delegate { news = false; };
            Updater.Start((v, fresh) => RunOnUi(() => { if (!fresh) return; news = true; tray.ShowBalloonTip(5000, "SGCtoys", v + " 버전이 나왔어요. 원할 때 S 아이콘 메뉴나 대시보드에서 업데이트하세요.", ToolTipIcon.None); }));
            string after = Updater.After(); if (after != null) tray.ShowBalloonTip(4000, "SGCtoys", after, ToolTipIcon.None);

            msgWindow = new MessageWindow(this);
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            Settings.Changed += Apply;
            Apply();

            if (showDashboard) ShowDashboard();
        }

        void Toggle(Action change) { change(); Settings.Save(); }

        // 트레이 아이콘은 작업 표시줄 테마(밝음/어두움)와 DPI에 맞춰 그린다
        void MakeTrayIcons()
        {
            var old1 = iconOn; var old2 = iconOff;
            int size = Ui.TrayIconSize;
            iconOn = Ui.MakeTrayIcon(true, size);
            iconOff = Ui.MakeTrayIcon(false, size);
            if (old1 != null) old1.Dispose();
            if (old2 != null) old2.Dispose();
        }

        void OnUserPreferenceChanged(object s, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.VisualStyle) return;
            invoker.BeginInvoke((Action)(() => { MakeTrayIcons(); Apply(); if (Ui.LoadTheme() && dashboard != null && !dashboard.IsDisposed) dashboard = dashboard.Remake(); }));
        }

        string look; public void Restyle() { var s = Settings.Current; string k = GlassLook.Key + "|" + s.DockPad + "," + s.DockEdge + "," + s.DockTop + "|" + s.DockClockEnabled + s.DockClockSize + s.DockClockSeconds + s.DockClockDate; if (k == look) return; look = k; Dock.Restyle(); Sizes.Restyle(); } // 유리와 시계 모양

        // 설정을 모듈과 트레이에 반영
        void FirstIdle(object sender, EventArgs e) { Application.Idle -= FirstIdle; StartLog("ready (tray + hooks)"); }

        void Apply()
        {
            var s = Settings.Current;
            KeyLayer.Reload();
            KeyLayer.SetEnabled(s.KeyLayerEnabled);
            VolumeOsd.SetEnabled(s.VolumeOsdEnabled);
            PasteImage.SetEnabled(s.PasteImageEnabled);
            Vpn.SetEnabled(s.VpnEnabled);
            Capture.SetEnabled(s.CaptureEnabled);
            Mixer.SetEnabled(s.MixerEnabled);
            if (s.MixerEnabled) Mixer.UpdateIcon(true);
            Brightness.SetEnabled(s.BrightnessEnabled);
            Taskbar.SetEnabled(s.TaskbarWheelVolume || s.TaskbarMiddleClose || (s.SongEnabled && s.SongMouse));
            OtpTray.Refresh();
            OtpTray.WatchEnteExports();
            OtpHotkey.Reload(s.OtpHotkey);
            OtpHotkey.SetEnabled(true);
            Lingo.SetEnabled(s.LingoEnabled);
            CatMeter.SetEnabled(s.CatMeterEnabled); Sync.SetEnabled(s.SyncEnabled); Talk.SetEnabled(s.TalkEnabled); Notice.SetEnabled(s.NoticeSpotEnabled); Glide.SetEnabled(s.SnapGlideEnabled); Dock.SetEnabled(s.DockEnabled); Dock.Recheck(); Sizes.SetEnabled(s.SizeEnabled); Restyle();
            Song.SetEnabled(s.SongEnabled);
            LockKeys.SetEnabled(s.LockKeysEnabled);
            Record.Reload(s.RecordHotkey);
            Record.SetEnabled(s.RecordEnabled);
            Find.Reload(s.FindHotkey); Find.SetEnabled(s.FindEnabled);
            FarKeys.Reload(new[] { new KeyValuePair<string, Action>(s.FindEnabled ? s.FindHotkey : null, () => RunOnUi(Find.Toggle)), new KeyValuePair<string, Action>(s.CaptureEnabled ? "F1" : null, () => RunOnUi(Capture.Start)), new KeyValuePair<string, Action>(s.RecordEnabled ? s.RecordHotkey : null, () => RunOnUi(Record.Toggle)) }, s.KeyLayerEnabled, s.ExcludedProcesses);
            recordItem.Visible = s.RecordEnabled;
            recordItem.ShortcutKeyDisplayString = s.RecordHotkey;
            bool view = s.ViewEnabled; ThreadPool.QueueUserWorkItem(_ => { try { lock (typeof(ViewShell)) ViewShell.Apply(view); } catch (Exception e) { StartLog("view menu: " + e.Message); } });
            bool play = s.PlayEnabled; ThreadPool.QueueUserWorkItem(_ => { try { lock (typeof(PlayShell)) PlayShell.Apply(play); } catch (Exception e) { StartLog("play menu: " + e.Message); } });
            bool zip = s.ZipEnabled; ThreadPool.QueueUserWorkItem(_ => { try { lock (typeof(ZipShell)) ZipShell.Apply(zip); } catch (Exception e) { StartLog("zip menu: " + e.Message); } });
            if (s.BrightnessEnabled) Brightness.UpdateIcon();
            vpnItem.Visible = vpnSep.Visible = s.VpnEnabled;
            KeyboardHook.InvalidateExclusion();

            keyLayerItem.Checked = s.KeyLayerEnabled;
            volumeItem.Checked = s.VolumeOsdEnabled;
            pasteItem.Checked = s.PasteImageEnabled;
            captureItem.Checked = s.CaptureEnabled;
            startupItem.Checked = Startup.IsEnabled();
            bool any = s.KeyLayerEnabled || s.VolumeOsdEnabled || s.PasteImageEnabled || s.CaptureEnabled;
            tray.Icon = any ? iconOn : iconOff;
            tray.Text = any ? Program.AppName : Program.AppName + " (모두 꺼짐)";
        }

        void OnSessionSwitch(object s, SessionSwitchEventArgs e) { KeyLayer.ResetState(); }

        // 트레이: 연결돼 있으면 끊고, 아니면 일본 서버 목록을 받아 점수가 가장 높은 곳에 연결
        public void ToggleVpn()
        {
            if (Vpn.State == VpnState.Connected || Vpn.State == VpnState.Connecting) { Vpn.Disconnect(); return; }
            if (Vpn.State == VpnState.Disconnecting) return;
            vpnItem.Text = "VPN 서버 목록 받는 중…";
            vpnItem.Enabled = false;
            Vpn.RefreshServers(err =>
            {
                vpnItem.Enabled = true;
                if (err != null || Vpn.Servers.Count == 0)
                {
                    UpdateVpnItem();
                    tray.ShowBalloonTip(4000, "JapanGate", err != null ? "서버 목록을 받지 못했어요: " + err : "지금 열려 있는 일본 서버가 없어요.", ToolTipIcon.Warning);
                    return;
                }
                Vpn.Connect(Vpn.Servers[0]);
            });
        }

        void UpdateVpnItem()
        {
            switch (Vpn.State)
            {
                case VpnState.Connected: vpnItem.Text = "VPN 끊기 (" + Vpn.Current.HostName + ")"; vpnItem.Checked = true; break;
                case VpnState.Connecting: vpnItem.Text = "JapanGate 연결 취소 (연결 중…)"; vpnItem.Checked = false; break;
                case VpnState.Disconnecting: vpnItem.Text = "VPN 끊는 중…"; vpnItem.Checked = false; break;
                default: vpnItem.Text = "JapanGate 연결"; vpnItem.Checked = false; break;
            }
            if (Vpn.State == VpnState.Error)
                tray.ShowBalloonTip(4000, "JapanGate", Vpn.StatusText, ToolTipIcon.Warning);
            tray.Text = Vpn.State == VpnState.Connected ? Program.AppName + " · VPN 연결됨" : Program.AppName;
        }

        public void ShowDashboard()
        {
            if (dashboard == null || dashboard.IsDisposed)
            {
                dashboard = new Dashboard(this);
                dashboard.Show();
            }
            else
            {
                if (dashboard.WindowState == FormWindowState.Minimized) dashboard.WindowState = FormWindowState.Normal;
                dashboard.Show();
            }
            dashboard.Activate();
            Win.Activate(dashboard.Handle);
        }

        void UserExit() { Startup.MarkUserExit(); StartLog("user exit"); ExitThread(); }

        protected override void ExitThreadCore()
        {
            KeyboardHook.Uninstall();
            KeyLayer.ResetState();
            PasteImage.SetEnabled(false);
            Vpn.Shutdown();
            Mixer.SetEnabled(false);
            Brightness.SetEnabled(false);
            Taskbar.SetEnabled(false);
            OtpTray.Hide();
            LingoEngine.Stop();
            Record.Shutdown();
            CatMeter.SetEnabled(false); Sync.Shutdown(); Talk.SetEnabled(false); Notice.SetEnabled(false); Glide.SetEnabled(false); Dock.SetEnabled(false);
            Song.SetEnabled(false);
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            Settings.Changed -= Apply;
            if (dashboard != null && !dashboard.IsDisposed) dashboard.Close();
            msgWindow.DestroyHandle();
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }

        // 두 번째 실행 시 대시보드 열기 요청을 받는 숨은 최상위 창 (브로드캐스트 수신용)
        class MessageWindow : NativeWindow
        {
            readonly SgcApp app;
            public MessageWindow(SgcApp app)
            {
                this.app = app;
                CreateHandle(new CreateParams { Caption = "SGCtoys.Message" });
                var g = DisplayStateGuid;
                RegisterPowerSettingNotification(Handle, ref g, 0 /*DEVICE_NOTIFY_WINDOW_HANDLE*/); // 화면 꺼짐/켜짐 알림
            }

            static Guid DisplayStateGuid = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47"); // GUID_CONSOLE_DISPLAY_STATE
            [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int flags);

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0218 /*WM_POWERBROADCAST*/ && (int)m.WParam == 0x8013 /*PBT_POWERSETTINGCHANGE*/)
                {   // POWERBROADCAST_SETTING { GUID, DWORD DataLength, DWORD Data }
                    var g = (Guid)Marshal.PtrToStructure(m.LParam, typeof(Guid));
                    if (g == DisplayStateGuid) BrightnessModule.OnDisplayState(Marshal.ReadInt32(m.LParam, 20));
                    m.Result = (IntPtr)1; return;
                }
                if (m.Msg == (int)Program.ShowDashboardMsg) { app.ShowDashboard(); return; }
                if (m.Msg == (int)Program.MonitorsOffMsg) { BrightnessModule.TurnOffDisplays(); return; }
                if (m.Msg == (int)Program.TestBrightnessMsg) { BrightnessModule.TestToggle(); return; }
                if (m.Msg == (int)Program.ExitMsg) { app.UserExit(); return; }
                if (m.Msg == (int)Program.TestUnhookMsg) { KeyboardHook.SimulateDrop(); return; }
                if (m.Msg == (int)Program.BrightnessMsg) { if (Settings.Current.BrightnessEnabled) app.Brightness.Toggle(); return; }
                if (m.Msg == (int)Program.MixerToggleMsg) { if (Settings.Current.MixerEnabled) app.Mixer.Toggle(); return; }
                if (m.Msg == (int)Program.VpnToggleMsg) { if (Settings.Current.VpnEnabled) app.ToggleVpn(); return; }
                base.WndProc(ref m);
            }
        }
    }

    // 로그온 작업(작업 스케줄러) 방식.
    // 시작프로그램 폴더·레지스트리 Run은 탐색기가 하나씩 최대 30초씩 기다리며 켜서, 항목이 많은 이 PC에선 로그온 후 몇 분 뒤에야 켜졌음.
    // 로그온 작업은 그 줄과 상관없이 로그온 즉시 실행된다 (관리자 권한 불필요, 현재 사용자로만).
    static class Startup
    {
        const string TaskName = "SGCtoys";
        static bool? cached;

        static string LinkPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Program.AppName + ".lnk"); }
        }

        static int Schtasks(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit(10000); return p.ExitCode; }
            }
            catch { return -1; }
        }

        static bool HasRevive()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/query /tn \"" + TaskName + "\" /xml") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
                using (var p = Process.Start(psi)) { string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(10000); return p.ExitCode != 0 || o.IndexOf("PT1M") >= 0; }
            }
            catch { return true; }
        }

        // 트레이 "종료"로 직접 끈 표시: 이번 로그온 동안만 유효 (다시 로그온·재부팅하면 켜짐)
        static string ExitFlag { get { return Path.Combine(Settings.Dir, "user-exit.flag"); } }
        public static void MarkUserExit() { try { File.WriteAllText(ExitFlag, LogonId()); } catch { } }
        public static void ClearUserExit() { try { File.Delete(ExitFlag); } catch { } }
        public static bool UserExited()
        {
            try
            {
                if (!File.Exists(ExitFlag)) return false;
                var boot = DateTime.Now.AddSeconds(-(double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);
                return File.GetLastWriteTime(ExitFlag) > boot && File.ReadAllText(ExitFlag) == LogonId();
            }
            catch { return false; }
        }
        [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int cls, byte[] buf, int len, out int ret);
        static string LogonId()
        {
            var b = new byte[56]; int n;
            using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
                return GetTokenInformation(id.Token, 10 /*TokenStatistics*/, b, b.Length, out n) ? BitConverter.ToInt64(b, 8).ToString("x") : "?";
        }

        public static bool IsEnabled()
        {
            if (cached == null) cached = Schtasks("/query /tn \"" + TaskName + "\"") == 0;
            return cached.Value;
        }

        // 예전 바로가기로 등록돼 있으면 로그온 작업으로 옮긴다 (실행 중 한 번)
        public static void Migrate()
        {
            if (File.Exists(LinkPath)) { Set(true); return; }
            // 되살리기 트리거가 없던 예전 작업은 새 내용으로 바꾼다 (작업이 없으면 사용자가 끈 것 → 그대로 둠)
            if (IsEnabled() && !HasRevive()) Set(true);
        }

        public static void Set(bool on)
        {
            try { if (File.Exists(LinkPath)) File.Delete(LinkPath); } catch { }
            if (!on) { Schtasks("/delete /f /tn \"" + TaskName + "\""); cached = false; return; }
            string user = Environment.UserDomainName + "\\" + Environment.UserName;
            string exe = Application.ExecutablePath;
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<RegistrationInfo><Description>SGCtoys 로그온 시 실행</Description></RegistrationInfo>" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + Esc(user) + "</UserId></LogonTrigger>" +
                // 되살리기: 1분마다 확인해 꺼져 있으면 다시 켠다 (켜져 있으면 IgnoreNew라 아무 일도 안 함)
                "<TimeTrigger><Repetition><Interval>PT1M</Interval></Repetition><StartBoundary>2026-01-01T00:00:00</StartBoundary><Enabled>true</Enabled></TimeTrigger></Triggers>" +
                "<Principals><Principal id=\"Author\"><UserId>" + Esc(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority><StartWhenAvailable>true</StartWhenAvailable></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + Esc(exe) + "</Command><Arguments>--startup</Arguments><WorkingDirectory>" + Esc(Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions>" +
                "</Task>";
            string tmp = Path.Combine(Path.GetTempPath(), "SGCtoys_task.xml");
            try
            {
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                int rc = Schtasks("/create /f /tn \"" + TaskName + "\" /xml \"" + tmp + "\"");
                cached = rc == 0;
                if (rc != 0) MessageBox.Show("시작프로그램 등록 실패 (schtasks " + rc + ")", Program.AppName);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        static string Esc(string v) { return System.Security.SecurityElement.Escape(v); }
    }
}
