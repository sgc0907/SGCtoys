// RecDeck의 소리 부분: PC에서 나는 소리(WASAPI 루프백)와 마이크를 시각에 맞춰 섞어 FFmpeg로 보낸다.
// 루프백은 조용할 때 아무 데이터도 주지 않으므로, 패킷에 찍힌 시각으로 제자리에 놓고 빈 곳은 0으로 채운다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace SGCtoys
{
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int share, uint flags, long duration, long period, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out int frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out int frames);
        [PreserveSig] int IsFormatSupported(int share, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long def, out long min);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long devicePos, out long qpc);
        [PreserveSig] int ReleaseBuffer(int frames);
        [PreserveSig] int GetNextPacketSize(out int frames);
    }

    // 장치 하나. 48kHz 스테레오 float로 받아 녹화 시작 시각 기준 위치에 쌓는다 (같은 스레드에서만 사용)
    class AudioTap
    {
        public const int Rate = 48000;
        readonly bool loopback; IAudioClient client; IAudioCaptureClient cap; string id; DateTime nextCheck; IAudioEndpointVolume vol; float gain = 1;
        readonly List<float> q = new List<float>(); long start, end; // q가 담은 구간 [start, end) (프레임)
        public AudioTap(bool loopback) { this.loopback = loopback; }
        public bool Open { get { return cap != null; } }

        static IMMDeviceFull Default(bool render)
        {
            IMMDeviceFull d; return ((IMMDeviceEnumeratorFull)new MMDeviceEnumeratorCom()).GetDefaultAudioEndpoint(render ? 0 : 1, 0, out d) == 0 ? d : null;
        }

        // 기본 장치가 바뀌거나(헤드폰 연결 등) 사라지면 새 장치로 옮겨 잡는다
        void Ensure()
        {
            if (DateTime.UtcNow < nextCheck) return; nextCheck = DateTime.UtcNow.AddSeconds(1);
            var d = Default(loopback); string now = null; if (d != null) d.GetId(out now);
            if (cap != null && now == id) return;
            Close(); if (d == null) return;
            var iid = typeof(IAudioClient).GUID; object o; if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return;
            var c = (IAudioClient)o; var f = Marshal.AllocHGlobal(18);
            try
            {
                Marshal.WriteInt16(f, 0, 3 /*IEEE_FLOAT*/); Marshal.WriteInt16(f, 2, 2); Marshal.WriteInt32(f, 4, Rate); Marshal.WriteInt32(f, 8, Rate * 8); Marshal.WriteInt16(f, 12, 8); Marshal.WriteInt16(f, 14, 32); Marshal.WriteInt16(f, 16, 0);
                // AUTOCONVERTPCM | SRC_DEFAULT_QUALITY (+LOOPBACK): 장치 형식이 무엇이든 48kHz 스테레오로
                if (c.Initialize(0, 0x88000000u | (loopback ? 0x20000u : 0u), 10000000, 0, f, IntPtr.Zero) != 0) return;
            }
            finally { Marshal.FreeHGlobal(f); }
            var iid2 = typeof(IAudioCaptureClient).GUID; object s; if (c.GetService(ref iid2, out s) != 0 || c.Start() != 0) return;
            vol = null; gain = 1;
            // 음량을 Windows가 조절하는 장치는 루프백에 이미 줄어든 소리가 온다(12/24 측정: 볼륨 18%면 -26dB) → 줄인 만큼 되돌린다
            if (loopback) { var iv = typeof(IAudioEndpointVolume).GUID; object v; int hw; if (d.Activate(ref iv, 23, IntPtr.Zero, out v) == 0) { var e = (IAudioEndpointVolume)v; if (e.QueryHardwareSupport(out hw) == 0 && (hw & 1) == 0) vol = e; } }
            client = c; cap = (IAudioCaptureClient)s; id = now;
        }
        public void Close() { try { if (client != null) client.Stop(); } catch { } client = null; cap = null; vol = null; }

        // t0: 녹화 시작 시각(QPC, 100ns). 음수면 아직 시작 전이라 받은 소리를 버린다
        public void Poll(long t0)
        {
            Ensure(); if (cap == null) return;
            float db; if (vol != null && vol.GetMasterVolumeLevel(out db) == 0) gain = (float)Math.Min(1000, Math.Pow(10, -db / 20));
            int n; int hr;
            while ((hr = cap.GetNextPacketSize(out n)) == 0 && n > 0)
            {
                IntPtr p; int flags; long dev, qpc; if ((hr = cap.GetBuffer(out p, out n, out flags, out dev, out qpc)) != 0) break;
                if (t0 >= 0 && n > 0)
                {
                    long pos = (flags & 4) != 0 ? end : (qpc - t0) * Rate / 10000000; int skip = 0;
                    if (pos > end + 960) Pad(pos);                       // 20ms 넘게 비었으면 그만큼 조용했던 것
                    else if (pos < end - 960) skip = (int)Math.Min(n, end - pos);
                    if (skip < n)
                    {
                        var b = new float[(n - skip) * 2]; if ((flags & 2) == 0) Marshal.Copy(new IntPtr(p.ToInt64() + skip * 8L), b, 0, b.Length);
                        if (gain != 1) for (int i = 0; i < b.Length; i++) b[i] *= gain;
                        q.AddRange(b); end += n - skip;
                    }
                }
                cap.ReleaseBuffer(n);
            }
            if (hr < 0) { Close(); nextCheck = DateTime.UtcNow.AddMilliseconds(200); }
        }
        void Pad(long to) { if (to > end) { q.AddRange(new float[(to - end) * 2]); end = to; } }

        // [from, from+n) 구간을 out에 더한다
        public void Mix(long from, int n, float[] into)
        {
            Pad(from + n);
            int off = (int)(from - start) * 2; for (int i = 0; i < n * 2; i++) into[i] += q[off + i];
            q.RemoveRange(0, off + n * 2); start = from + n;
        }
    }

    // 소리를 섞어 파이프로 쓰는 스레드
    class AudioFeeder
    {
        readonly Stream pipe; readonly List<AudioTap> taps = new List<AudioTap>(); readonly Thread th; volatile bool stop; long t0 = -1;
        public AudioFeeder(Stream pipe, bool sound, bool mic)
        {
            this.pipe = pipe; if (sound) taps.Add(new AudioTap(true)); if (mic) taps.Add(new AudioTap(false));
            th = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "RecDeck audio" }; th.SetApartmentState(ApartmentState.MTA); th.Start();
        }
        public static long Now { get { return (long)(Stopwatch.GetTimestamp() * (10000000.0 / Stopwatch.Frequency)); } }
        public void Begin(long qpc) { Interlocked.Exchange(ref t0, qpc); }
        public void Stop() { stop = true; th.Join(1500); }

        void Run()
        {
            try
            {
                const int Head = 480; long written = Head; pipe.Write(new byte[Head * 8], 0, Head * 8); // FFmpeg가 입력을 열 수 있게 10ms 먼저
                while (!stop)
                {
                    long z = Interlocked.Read(ref t0); foreach (var t in taps) t.Poll(z);
                    if (z >= 0)
                    {
                        long target = (Now - z) * AudioTap.Rate / 10000000 - 4800; // 늦게 오는 패킷을 0.1초 기다렸다가 쓴다
                        while (!stop && target > written)
                        {
                            int n = (int)Math.Min(target - written, 4800); var mix = new float[n * 2]; foreach (var t in taps) t.Mix(written, n, mix);
                            for (int i = 0; i < mix.Length; i++) mix[i] = Math.Max(-1f, Math.Min(1f, mix[i]));
                            var b = new byte[n * 8]; Buffer.BlockCopy(mix, 0, b, 0, b.Length); pipe.Write(b, 0, b.Length); written += n;
                        }
                    }
                    Thread.Sleep(10);
                }
            }
            catch (IOException) { } catch (ObjectDisposedException) { } // FFmpeg가 끝나 파이프가 닫힘
            catch (Exception e) { SgcApp.StartLog("rec audio: " + e.Message); }
            foreach (var t in taps) t.Close();
        }
    }
}
