// 관리자 권한 창이 앞에 있을 때의 단축키: Windows가 우리 훅에 키를 주지 않으므로 색인 도우미(find/Keys.cs)가 대신 받아 알려 준다.
// 도우미가 없으면(파일 검색을 켜지 않았으면) 조용히 아무 일도 하지 않는다
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace SGCtoys
{
    static class FarKeys
    {
        static readonly object gate = new object(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static byte[] config = new byte[0]; static Action[] acts; static NamedPipeClientStream pipe; static bool started; public static volatile int Fired = Environment.TickCount - 100000;
        public const byte Close = 255;
        // step: 단축키 글자(null이면 뺌), act: 할 일
        public static void Reload(IList<KeyValuePair<string, Action>> keys, bool closeKey, IList<string> skip)
        {
            var m = new MemoryStream(); var w = new BinaryWriter(m, Encoding.UTF8); var hot = new List<byte[]>(); var a = new List<Action>();
            foreach (var k in keys) { var h = string.IsNullOrEmpty(k.Key) ? null : OtpHotkeyModule.Parse(k.Key); if (h == null) continue; hot.Add(new[] { (byte)a.Count, (byte)h.Key, (byte)((h.Mods.Contains(VK.LCONTROL) ? 1 : 0) | (h.Mods.Contains(VK.LMENU) ? 2 : 0) | (h.Mods.Contains(VK.LSHIFT) ? 4 : 0)) }); a.Add(k.Value); }
            if (closeKey) hot.Add(new[] { Close, (byte)'Q', (byte)1 }); w.Write((byte)hot.Count); foreach (var h in hot) w.Write(h); int n = Math.Min(200, skip.Count); w.Write((byte)n); for (int i = 0; i < n; i++) w.Write(skip[i]); var c = m.ToArray();
            lock (gate) { acts = a.ToArray(); if (started && Convert.ToBase64String(c) == Convert.ToBase64String(config)) return; config = c; if (pipe != null) pipe.Dispose(); if (!started) { started = true; new Thread(Loop) { IsBackground = true, Name = "SGCtoys far keys" }.Start(); } } wake.Set();
        }
        static void Loop()
        {
            while (true)
            {
                try
                {
                    using (var p = new NamedPipeClientStream(".", "SGCtoys.Keys", PipeDirection.InOut, PipeOptions.Asynchronous))
                    {
                        p.Connect(50); lock (gate) { pipe = p; p.Write(config, 0, config.Length); p.Flush(); }
                        int b; while ((b = p.ReadByte()) >= 0) { Fired = Environment.TickCount; var a = acts; if (b < a.Length) a[b](); }
                    }
                }
                catch (Exception) { } lock (gate) pipe = null; wake.WaitOne(3000);
            }
        }
    }

    // Ctrl+W로 SGCtoys의 창 닫기 (다른 프로그램에는 영향 없음)
    class CloseKey : System.Windows.Forms.IMessageFilter
    {
        public bool PreFilterMessage(ref System.Windows.Forms.Message m)
        {
            if (m.Msg != 0x100 || (int)m.WParam != 'W' || System.Windows.Forms.Control.ModifierKeys != System.Windows.Forms.Keys.Control) return false; var f = System.Windows.Forms.Form.ActiveForm; if (f == null || f is CaptureOverlay || f is RecordBar) return false;
            var find = f as FindWindow; if (find != null) find.Hide(); else f.Close(); return true;
        }
    }
}
