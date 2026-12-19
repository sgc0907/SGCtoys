// 앱별 음량·출력 장치 (EarTrumpet 대체)의 Core Audio 부분
// - 출력 장치 목록, 기본 출력 장치 바꾸기 (IPolicyConfig: 문서화 안 됐지만 Windows 7부터 쓰이는 방식)
// - 장치별 오디오 세션(앱) 목록, 앱별 음량·음소거·소리 크기(피크)
// - 앱별 출력 장치 (AudioPolicyConfig: Windows 설정 앱의 "앱 볼륨 및 장치 기본 설정"이 쓰는 내부 API)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SGCtoys
{
    // ---------------- COM 인터페이스 ----------------
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumeratorFull
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDeviceFull device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDeviceFull device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDeviceFull device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceFull
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPERTYKEY { public Guid fmtid; public int pid; public PROPERTYKEY(Guid g, int p) { fmtid = g; pid = p; } }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPVARIANT { public ushort vt; public ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int i, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        int NotImpl_GetAudioSessionControl();
        int NotImpl_GetSimpleAudioVolume();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        int NotImpl_SetDisplayName();
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        int NotImpl_SetIconPath();
        int NotImpl_GetGroupingParam();
        int NotImpl_SetGroupingParam();
        int NotImpl_RegisterAudioSessionNotification();
        int NotImpl_UnregisterAudioSessionNotification();
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out int pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyConfigCom { }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        int N1(); int N2(); int N3(); int N4(); int N5(); int N6(); int N7(); int N8(); int N9(); int N10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    // ---------------- 모델 ----------------
    class AudioDevice
    {
        public string Id, Name;
        public bool IsDefault;
        public override string ToString() { return Name; }
    }

    // 같은 프로그램의 세션들은 하나로 묶어서 다룬다 (Chrome 탭 여러 개 등)
    class AppAudio
    {
        public string Key;          // 프로세스 이름 (시스템 소리는 "#system")
        public string Name;
        public int Pid;
        public string ExePath;
        public bool IsSystem;
        public readonly List<ISimpleAudioVolume> Volumes = new List<ISimpleAudioVolume>();
        public readonly List<IAudioMeterInformation> Meters = new List<IAudioMeterInformation>();
        public readonly List<int> Pids = new List<int>();

        static Guid ctx = Guid.NewGuid();

        public float Volume
        {
            get { float v = 0; if (Volumes.Count > 0) Volumes[0].GetMasterVolume(out v); return v; }
            set { foreach (var s in Volumes) s.SetMasterVolume(Math.Max(0f, Math.Min(1f, value)), ref ctx); }
        }

        public bool Muted
        {
            get { bool m = false; if (Volumes.Count > 0) Volumes[0].GetMute(out m); return m; }
            set { foreach (var s in Volumes) s.SetMute(value, ref ctx); }
        }

        public float Peak
        {
            get
            {
                float max = 0;
                foreach (var m in Meters) { float p; if (m.GetPeakValue(out p) == 0 && p > max) max = p; }
                return max;
            }
        }
    }

    static class AudioMixer
    {
        const int eRender = 0, eMultimedia = 1, eConsole = 0, eCommunications = 2, DEVICE_STATE_ACTIVE = 1;
        static readonly PROPERTYKEY FriendlyName = new PROPERTYKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);

        static IMMDeviceEnumeratorFull Enumerator() { return (IMMDeviceEnumeratorFull)new MMDeviceEnumeratorCom(); }

        public static List<AudioDevice> OutputDevices()
        {
            var list = new List<AudioDevice>();
            var en = Enumerator();
            string defId = null;
            IMMDeviceFull def;
            if (en.GetDefaultAudioEndpoint(eRender, eConsole, out def) == 0) def.GetId(out defId);
            IMMDeviceCollection col;
            if (en.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out col) != 0) return list;
            int n; col.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IMMDeviceFull d;
                if (col.Item(i, out d) != 0) continue;
                string id; d.GetId(out id);
                list.Add(new AudioDevice { Id = id, Name = DeviceName(d) ?? id, IsDefault = id == defId });
            }
            return list;
        }

        static string DeviceName(IMMDeviceFull d)
        {
            IPropertyStore ps;
            if (d.OpenPropertyStore(0, out ps) != 0) return null;
            var key = FriendlyName;
            PROPVARIANT v;
            if (ps.GetValue(ref key, out v) != 0) return null;
            string s = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null;
            PropVariantClear(ref v);
            return s;
        }

        // 기본 출력 장치 바꾸기 (일반·멀티미디어·통신 모두)
        public static bool SetDefault(string id)
        {
            try
            {
                var pc = (IPolicyConfig)new PolicyConfigCom();
                bool ok = pc.SetDefaultEndpoint(id, eConsole) == 0;
                pc.SetDefaultEndpoint(id, eMultimedia);
                pc.SetDefaultEndpoint(id, eCommunications);
                return ok;
            }
            catch { return false; }
        }

        // 기본 출력 장치의 앱 목록
        public static List<AppAudio> Apps()
        {
            var result = new List<AppAudio>();
            var byKey = new Dictionary<string, AppAudio>(StringComparer.OrdinalIgnoreCase);
            IMMDeviceFull dev;
            if (Enumerator().GetDefaultAudioEndpoint(eRender, eConsole, out dev) != 0) return result;
            var iid = typeof(IAudioSessionManager2).GUID;
            object o;
            if (dev.Activate(ref iid, 1 /*CLSCTX_INPROC_SERVER*/, IntPtr.Zero, out o) != 0) return result;
            IAudioSessionEnumerator en;
            if (((IAudioSessionManager2)o).GetSessionEnumerator(out en) != 0) return result;
            int n; en.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                object so;
                if (en.GetSession(i, out so) != 0) continue;
                var c = so as IAudioSessionControl2;
                if (c == null) continue;
                int state; c.GetState(out state);
                if (state == 2 /*Expired*/) continue;
                int pid; c.GetProcessId(out pid);
                bool system = c.IsSystemSoundsSession() == 0;
                string exe = system ? null : ProcessPath(pid);
                if (!system && exe == null) continue; // 끝난 프로세스
                string key = system ? "#system" : Path.GetFileNameWithoutExtension(exe);
                AppAudio app;
                if (!byKey.TryGetValue(key, out app))
                {
                    app = new AppAudio { Key = key, Pid = pid, ExePath = exe, IsSystem = system };
                    string dn; c.GetDisplayName(out dn);
                    app.Name = system ? "시스템 소리" : AppName(exe, dn);
                    byKey[key] = app;
                    result.Add(app);
                }
                if (!app.Pids.Contains(pid)) app.Pids.Add(pid);
                app.Volumes.Add((ISimpleAudioVolume)so);
                var meter = so as IAudioMeterInformation;
                if (meter != null) app.Meters.Add(meter);
            }
            // 시스템 소리는 맨 뒤, 나머지는 이름순
            result.Sort((a, b) => a.IsSystem != b.IsSystem ? (a.IsSystem ? 1 : -1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        static string AppName(string exe, string displayName)
        {
            if (!string.IsNullOrEmpty(displayName) && !displayName.StartsWith("@")) return displayName;
            try
            {
                var d = FileVersionInfo.GetVersionInfo(exe).FileDescription;
                if (!string.IsNullOrWhiteSpace(d)) return d.Trim();
            }
            catch { }
            return Path.GetFileNameWithoutExtension(exe);
        }

        public static string ProcessPath(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int len = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref len) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        static readonly Dictionary<string, Bitmap> iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        public static Bitmap AppIcon(string exe)
        {
            if (exe == null) return null;
            Bitmap b;
            if (iconCache.TryGetValue(exe, out b)) return b;
            try { using (var ic = Icon.ExtractAssociatedIcon(exe)) b = ic.ToBitmap(); }
            catch { b = null; }
            iconCache[exe] = b;
            return b;
        }

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int len);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    }

    // 앱별 출력 장치. Windows 설정 → 소리 → 볼륨 믹서에서 앱마다 고르는 것과 같은 내부 API.
    // 문서화되지 않은 API라 vtable 위치를 직접 호출하고, 처음 한 번 Get으로 동작을 확인한 뒤에만 쓴다.
    static class AppRouting
    {
        const string DevicePrefix = @"\\?\SWD#MMDEVAPI#";
        const string RenderSuffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
        static readonly Guid IidNew = new Guid("ab3d4648-e242-459f-b02f-541c70306324"); // Windows 10 21H2 이후

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int SetFn(IntPtr self, int pid, int flow, int role, IntPtr hstring);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int GetFn(IntPtr self, int pid, int flow, int role, out IntPtr hstring);

        const int SetIndex = 25, GetIndex = 26; // IUnknown(3) + IInspectable(3) + 19번째 메서드부터

        static IntPtr factory;
        static bool tried;
        public static bool Available { get { Init(); return factory != IntPtr.Zero; } }

        static void Init()
        {
            if (tried) return;
            tried = true;
            try
            {
                IntPtr name;
                const string cls = "Windows.Media.Internal.AudioPolicyConfig";
                if (WindowsCreateString(cls, cls.Length, out name) != 0) return;
                IntPtr f;
                var iid = IidNew;
                int hr = RoGetActivationFactory(name, ref iid, out f);
                WindowsDeleteString(name);
                if (hr != 0 || f == IntPtr.Zero) return;
                factory = f;
                // 확인: 이 프로세스의 설정값 읽기가 성공해야 사용
                IntPtr hs;
                // (오디오가 없는 프로세스는 E_INVALIDARG를 돌려주므로 그것도 "메서드는 맞음"으로 본다)
                int g = Get()(factory, Process.GetCurrentProcess().Id, 0, 0, out hs);
                if (g != 0 && g != unchecked((int)0x80070057)) { factory = IntPtr.Zero; return; }
                if (hs != IntPtr.Zero) WindowsDeleteString(hs);
            }
            catch { factory = IntPtr.Zero; }
        }

        static GetFn Get() { return (GetFn)Marshal.GetDelegateForFunctionPointer(Slot(GetIndex), typeof(GetFn)); }
        static SetFn Set() { return (SetFn)Marshal.GetDelegateForFunctionPointer(Slot(SetIndex), typeof(SetFn)); }
        static IntPtr Slot(int i) { return Marshal.ReadIntPtr(Marshal.ReadIntPtr(factory), i * IntPtr.Size); }

        // 이 앱이 따로 정한 출력 장치 ID (없으면 null = 기본 장치 따름)
        public static string GetDevice(int pid)
        {
            if (!Available) return null;
            IntPtr hs;
            if (Get()(factory, pid, 0, 0, out hs) != 0 || hs == IntPtr.Zero) return null;
            int len;
            string s = Marshal.PtrToStringUni(WindowsGetStringRawBuffer(hs, out len), len);
            WindowsDeleteString(hs);
            if (string.IsNullOrEmpty(s)) return null;
            if (s.StartsWith(DevicePrefix)) s = s.Substring(DevicePrefix.Length);
            if (s.EndsWith(RenderSuffix)) s = s.Substring(0, s.Length - RenderSuffix.Length);
            return s;
        }

        // deviceId=null이면 기본 장치를 따르도록 되돌림
        public static bool SetDevice(int pid, string deviceId)
        {
            if (!Available) return false;
            IntPtr hs = IntPtr.Zero;
            if (deviceId != null)
            {
                string full = DevicePrefix + deviceId + RenderSuffix;
                if (WindowsCreateString(full, full.Length, out hs) != 0) return false;
            }
            try
            {
                var set = Set();
                bool ok = set(factory, pid, 0, 0 /*console*/, hs) == 0;
                set(factory, pid, 0, 1 /*multimedia*/, hs);
                return ok;
            }
            finally { if (hs != IntPtr.Zero) WindowsDeleteString(hs); }
        }

        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr cls, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int len, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr h, out int len);
    }
}
