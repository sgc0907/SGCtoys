// 볼륨 표시: 볼륨 키를 가로채 Windows 기본 볼륨 표시(화면 하단 중앙) 대신
// 원하는 모서리에 작은 표시창을 띄운다.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SGCtoys
{
    class VolumeOsdModule : IKeyModule
    {
        public string Id { get { return "VolumeOsd"; } }
        public string Name { get { return "VolumeFlyout"; } }
        public bool Enabled { get; private set; }

        readonly OsdForm osd;
        public OsdForm Osd { get { return osd; } }
        readonly AudioWatcher watcher;

        // UI 스레드에서 생성
        public VolumeOsdModule()
        {
            osd = new OsdForm();
            osd.CreateControl();
            var h = osd.Handle; // BeginInvoke용 핸들 생성
            // 볼륨 키 말고 다른 경로(Windhawk 휠, Stream Deck, 작업 표시줄 등)로 바뀐 음량도 표시
            watcher = new AudioWatcher(osd, (vol, mute) => osd.BeginInvoke((Action)(() => OnExternalChange(vol, mute))));
        }

        public void SetEnabled(bool on)
        {
            Enabled = on;
            osd.BeginInvoke((Action)(() => watcher.SetActive(on)));
        }

        void OnExternalChange(int vol, bool mute)
        {
            if (!Enabled || !Settings.Current.VolumeShowOnAnyChange) return;
            if (Settings.Current.VolumeFollowsExclusion && KeyboardHook.IsExcludedForeground()) return;
            osd.ShowLevel(vol, mute);
        }

        public bool OnKey(int vk, bool up, bool excluded)
        {
            if (vk != VK.VOLUME_UP && vk != VK.VOLUME_DOWN && vk != VK.VOLUME_MUTE) return false;
            if (excluded && Settings.Current.VolumeFollowsExclusion) return false;
            if (!up) osd.BeginInvoke((Action)(() => Apply(vk)));
            return true; // Windows로 넘기지 않음 → 기본 표시 안 뜸
        }

        void Apply(int vk)
        {
            try
            {
                int step = Settings.Current.VolumeStep;
                int v; bool m;
                if (vk == VK.VOLUME_UP) Audio.Change(+step, out v, out m);
                else if (vk == VK.VOLUME_DOWN) Audio.Change(-step, out v, out m);
                else Audio.ToggleMute(out v, out m);
                osd.ShowLevel(v, m);
            }
            catch { }
        }

        // 작업 표시줄 휠 등에서: steps칸만큼 올리고(+)/내리고(-) 표시창 띄우기
        public void Step(int steps)
        {
            osd.BeginInvoke((Action)(() =>
            {
                try
                {
                    int v; bool m;
                    Audio.Change(steps * Settings.Current.VolumeStep, out v, out m);
                    if (Enabled) osd.ShowLevel(v, m);
                }
                catch { }
            }));
        }

        // 대시보드의 미리보기 버튼용
        public void Preview()
        {
            try
            {
                int v; bool m;
                Audio.Change(0, out v, out m);
                osd.ShowLevel(v, m);
            }
            catch { }
        }
    }

    // ---------------- Core Audio ----------------
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int NotImpl_EnumAudioEndpoints();
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        int NotImpl_GetDevice();
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
        [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolumeCallback
    {
        [PreserveSig] int OnNotify(IntPtr data);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback cb);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback cb);
        int NotImpl_GetChannelCount();
        int NotImpl_SetMasterVolumeLevel();
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        int NotImpl_SetChannelVolumeLevel();
        int NotImpl_SetChannelVolumeLevelScalar();
        int NotImpl_GetChannelVolumeLevel();
        int NotImpl_GetChannelVolumeLevelScalar();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        int NotImpl_GetVolumeStepInfo();
        int NotImpl_VolumeStepUp();
        int NotImpl_VolumeStepDown();
        [PreserveSig] int QueryHardwareSupport(out int mask); // 1 = 음량을 장치가 직접 조절
    }

    // 기본 출력 장치의 음량/음소거 변경 알림을 받는다. 기본 장치가 바뀌면 새 장치로 다시 등록.
    // 알림은 COM 스레드에서 오므로 콜백 쪽에서 UI 스레드로 넘겨야 한다.
    class AudioWatcher : IAudioEndpointVolumeCallback, IMMNotificationClient
    {
        readonly Control ui;
        readonly Action<int, bool> onChange; // COM 스레드에서 불림
        IMMDeviceEnumerator enumerator;
        IAudioEndpointVolume endpoint;
        bool active;
        int lastVol = -1; bool lastMute;

        public AudioWatcher(Control ui, Action<int, bool> onChange) { this.ui = ui; this.onChange = onChange; }

        // UI 스레드에서 호출
        public void SetActive(bool on)
        {
            if (on == active) return;
            active = on;
            try
            {
                if (on)
                {
                    enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                    enumerator.RegisterEndpointNotificationCallback(this);
                    Attach();
                }
                else
                {
                    Detach();
                    if (enumerator != null) enumerator.UnregisterEndpointNotificationCallback(this);
                    enumerator = null;
                }
            }
            catch { }
        }

        void Attach()
        {
            Detach();
            try
            {
                endpoint = Audio.Endpoint();
                float v; bool m;
                endpoint.GetMasterVolumeLevelScalar(out v);
                endpoint.GetMute(out m);
                lastVol = (int)Math.Round(v * 100); lastMute = m;
                endpoint.RegisterControlChangeNotify(this);
            }
            catch { endpoint = null; }
        }

        void Detach()
        {
            if (endpoint == null) return;
            try { endpoint.UnregisterControlChangeNotify(this); } catch { }
            endpoint = null;
        }

        int IAudioEndpointVolumeCallback.OnNotify(IntPtr data)
        {
            // AUDIO_VOLUME_NOTIFICATION_DATA: GUID(16) + BOOL bMuted(4) + float fMasterVolume(4) + ...
            bool mute = Marshal.ReadInt32(data, 16) != 0;
            float level = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(data, 20)), 0);
            int vol = (int)Math.Round(level * 100);
            if (vol == lastVol && mute == lastMute) return 0; // 채널 밸런스 등 표시와 무관한 변경
            lastVol = vol; lastMute = mute;
            onChange(vol, mute);
            return 0;
        }

        // 기본 장치 변경 알림도 COM 스레드에서 오므로 UI 스레드에서 다시 붙인다
        int IMMNotificationClient.OnDefaultDeviceChanged(int flow, int role, string id)
        {
            if (flow == 0 /*eRender*/ && role == 0 /*eConsole*/)
                try { ui.BeginInvoke((Action)(() => { if (active) Attach(); })); } catch { }
            return 0;
        }

        int IMMNotificationClient.OnDeviceStateChanged(string id, int state) { return 0; }
        int IMMNotificationClient.OnDeviceAdded(string id) { return 0; }
        int IMMNotificationClient.OnDeviceRemoved(string id) { return 0; }
        int IMMNotificationClient.OnPropertyValueChanged(string id, IntPtr key) { return 0; }
    }

    static class Audio
    {
        public static IAudioEndpointVolume Endpoint()
        {
            // 기본 장치는 바뀔 수 있으니 매번 새로 가져온다.
            // 다 쓴 COM 객체는 바로 해제 (AppMixer 아이콘이 1초마다 불러 핸들이 계속 늘던 문제)
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice dev = null;
            try
            {
                Marshal.ThrowExceptionForHR(en.GetDefaultAudioEndpoint(0 /*eRender*/, 0 /*eConsole*/, out dev));
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object o;
                Marshal.ThrowExceptionForHR(dev.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out o));
                return (IAudioEndpointVolume)o;
            }
            finally { if (dev != null) Marshal.ReleaseComObject(dev); Marshal.ReleaseComObject(en); }
        }

        public static void Release(object com) { try { if (com != null) Marshal.ReleaseComObject(com); } catch { } }

        public static void Change(int delta, out int volume, out bool muted)
        {
            var ep = Endpoint();
            try {
            float cur;
            ep.GetMasterVolumeLevelScalar(out cur);
            int v = (int)Math.Round(cur * 100);
            if (delta != 0)
            {
                int step = Math.Abs(delta);
                // Windows처럼 조절 단위의 배수로 맞춘다
                v = (int)Math.Round((v + delta) / (double)step) * step;
                v = Math.Max(0, Math.Min(100, v));
                ep.SetMasterVolumeLevelScalar(v / 100f, IntPtr.Zero);
                if (delta > 0) ep.SetMute(false, IntPtr.Zero);
            }
            ep.GetMute(out muted);
            volume = v;
            } finally { Release(ep); }
        }

        public static void ToggleMute(out int volume, out bool muted)
        {
            var ep = Endpoint();
            try { bool m; ep.GetMute(out m); ep.SetMute(!m, IntPtr.Zero); } finally { Release(ep); }
            Change(0, out volume, out muted);
        }
    }

    // ---------------- 표시창 ----------------
    class OsdForm : Form
    {
        const int W = 194, H = 48, Margin_ = 14; // 96DPI 기준, Windows 11 기본 표시와 같은 크기
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

        int volume; bool muted;
        readonly Timer hold = new Timer();
        readonly Timer fade = new Timer();
        Font iconFont, textFont;
        float fontScale;
        OsdTheme theme = OsdTheme.Current();

        public OsdForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = theme.Background;
            DoubleBuffered = true;

            hold.Tick += delegate { hold.Stop(); fade.Start(); };
            fade.Interval = 15;
            fade.Tick += delegate
            {
                double o = Opacity - 0.1;
                if (o <= 0) { fade.Stop(); Hide(); Opacity = 1; } else Opacity = o;
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // TOOLWINDOW | TOPMOST | TRANSPARENT(클릭 통과) | NOACTIVATE
                cp.ExStyle |= 0x80 | 0x8 | 0x20 | 0x08000000;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2; // DWMWCP_ROUND (Windows 11)
            Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
            ApplyTheme();
        }

        // 시스템 테마/강조색이 바뀌었을 수 있으니 띄울 때마다 다시 읽는다
        void ApplyTheme()
        {
            theme = OsdTheme.Current();
            BackColor = theme.Background;
            int border = ColorTranslator.ToWin32(theme.Border);
            Native.DwmSetWindowAttribute(Handle, 34 /*DWMWA_BORDER_COLOR*/, ref border, 4);
        }

        void EnsureFonts(float s)
        {
            if (iconFont != null && fontScale == s) return;
            fontScale = s;
            iconFont = new Font(Ui.IconFontName, 16f * s, GraphicsUnit.Pixel);
            textFont = new Font(OsdTheme.TextFontName, 14f * s, GraphicsUnit.Pixel);
        }

        public void ShowLevel(int vol, bool mute)
        {
            volume = vol; muted = mute; note = null;
            Popup();
        }

        // 음량 대신 짧은 글 (LockFlyout). on이 아니면 아이콘을 흐리게
        string note, noteIcon; bool noteOn, noteGlyph;
        public void ShowNote(string icon, string text, bool on, bool glyph) { noteIcon = icon; note = text; noteOn = on; noteGlyph = glyph; Popup(); }

        void Popup()
        {
            ApplyTheme();
            float s = DeviceDpi / 96f;
            int w = (int)(W * s), h = (int)(H * s), m = (int)(Margin_ * s);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            string pos = Settings.Current.OsdPosition;
            int x = pos.EndsWith("Left") ? wa.Left + m : wa.Right - w - m;
            int y = pos.StartsWith("Top") ? wa.Top + m : wa.Bottom - h - m;

            fade.Stop(); hold.Stop();
            hold.Interval = Settings.Current.OsdShowMs;
            Opacity = 1;
            Bounds = new Rectangle(x, y, w, h);
            Native.SetWindowPos(Handle, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            Visible = true;
            Invalidate();
            hold.Start();
        }

        // Windows 11 기본 볼륨 표시(194×48)를 실측해서 맞춘 배치
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = DeviceDpi / 96f;
            EnsureFonts(s);
            g.Clear(theme.Background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cy = ClientSize.Height / 2f;

            if (note != null)
            {
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g, noteIcon, noteGlyph ? iconFont : textFont, new Rectangle((int)(12 * s), (int)(cy - 12 * s), (int)(26 * s), (int)(24 * s)), noteOn ? theme.Fill : theme.Track, flags | TextFormatFlags.HorizontalCenter);
                TextRenderer.DrawText(g, note, textFont, new Rectangle((int)(47 * s), (int)(cy - 12 * s), (int)(140 * s), (int)(24 * s)), theme.Text, flags | TextFormatFlags.EndEllipsis);
                return;
            }

            // 스피커 아이콘: 음량에 따라 물결 수가 바뀜
            string glyph = muted ? "\uE74F" : volume == 0 ? "\uE992" : volume < 34 ? "\uE993" : volume < 67 ? "\uE994" : "\uE995";
            TextRenderer.DrawText(g, glyph, iconFont, new Rectangle((int)(8 * s), (int)(cy - 12 * s), (int)(26 * s), (int)(24 * s)),
                theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);

            // 막대: 길이 110, 두께 4
            var track = new RectangleF(43 * s, cy - 2 * s, 110 * s, 4 * s);
            using (var b = new SolidBrush(theme.Track)) Ui.FillPill(g, b, track);
            float fill = muted ? 0 : track.Width * volume / 100f;
            if (fill > 0)
                using (var b = new SolidBrush(theme.Fill))
                    Ui.FillPill(g, b, new RectangleF(track.X, track.Y, Math.Max(fill, track.Height), track.Height));

            // 숫자: 오른쪽 끝에서 14px 안쪽에 오른쪽 정렬
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            TextRenderer.DrawText(g, volume.ToString(), textFont,
                new Rectangle((int)(150 * s), (int)(cy - 12 * s), (int)(30 * s), (int)(24 * s)), theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);
        }
    }

    // 시스템 라이트/다크 테마와 강조색 팔레트 (Windows 기본 볼륨 표시와 같은 색)
    class OsdTheme
    {
        public Color Background, Border, Text, Track, Fill;

        public static string TextFontName { get { return Ui.FontName; } }
        // Windows 강조색에서 테마에 맞는 단계
        public static Color AccentFor(bool light)
        {
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent")) { var p = k == null ? null : k.GetValue("AccentPalette") as byte[]; int i = light ? 4 : 1; if (p != null && p.Length >= (i + 1) * 4) return Color.FromArgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]); } } catch (Exception) { }
            return light ? Color.FromArgb(0x00, 0x5F, 0xB8) : Color.FromArgb(0x4C, 0xC2, 0xFF);
        }

        public static OsdTheme Current()
        {
            bool light = true;
            byte[] palette = null;
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    if (k != null) { object v = k.GetValue("SystemUsesLightTheme"); if (v is int) light = (int)v != 0; }
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                    if (k != null) palette = k.GetValue("AccentPalette") as byte[];
            }
            catch { }

            // AccentPalette: Light3, Light2, Light1, Accent, Dark1, Dark2, Dark3 (각 RGBA 4바이트)
            Func<int, Color, Color> pick = (i, fallback) =>
                palette != null && palette.Length >= (i + 1) * 4
                    ? Color.FromArgb(palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2]) : fallback;

            if (light)
                return new OsdTheme
                {
                    Background = Color.FromArgb(0xF9, 0xF9, 0xF9),
                    Border = Color.FromArgb(0xE1, 0xE1, 0xE1),
                    Text = Color.FromArgb(0x1A, 0x1A, 0x1A),
                    Track = Color.FromArgb(0x8A, 0x8A, 0x8A),
                    Fill = pick(4, Color.FromArgb(0x00, 0x5F, 0xB8)),
                };
            return new OsdTheme
            {
                Background = Color.FromArgb(0x2C, 0x2C, 0x2C),
                Border = Color.FromArgb(0x40, 0x40, 0x40),
                Text = Color.White,
                Track = Color.FromArgb(0x9E, 0x9E, 0x9E),
                Fill = pick(1, Color.FromArgb(0x4C, 0xC2, 0xFF)),
            };
        }
    }
}
