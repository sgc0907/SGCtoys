// SongDeck의 곡 정보 부분: Windows 미디어 세션(Spotify, 브라우저 등이 Windows에 알려 주는 재생 정보)을 읽고 조작한다.
// WinRT 객체는 만든 스레드에서만 써야 해서(다른 스레드에서 쓰면 RPC_E_WRONG_THREAD) 전용 MTA 스레드 하나가 전부 맡는다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace SGCtoys
{
    class Song
    {
        public string App = "", Title = "", Artist = ""; public bool Playing, CanNext, CanPrev, CanShuffle, CanRepeat, CanSeek, Shuffle; public int Repeat; // 0 없음, 1 한 곡, 2 전체
        public TimeSpan Position, Length; public DateTime At; // At 시각의 Position
        public Bitmap Art; // 바뀔 때만 새로 만든다. 화면 쪽이 갖고 정리한다
        public string Key { get { return App + "\n" + Title + "\n" + Artist; } }
        public TimeSpan Now { get { var p = Playing ? Position + (DateTime.UtcNow - At) : Position; return p < TimeSpan.Zero ? TimeSpan.Zero : Length > TimeSpan.Zero && p > Length ? Length : p; } }
    }

    class SongReader
    {
        readonly Action<Song> changed; readonly AutoResetEvent wake = new AutoResetEvent(false); readonly Queue<Action<GlobalSystemMediaTransportControlsSession>> todo = new Queue<Action<GlobalSystemMediaTransportControlsSession>>();
        volatile bool stop; string artKey; long artSize;
        public SongReader(Action<Song> changed) // changed(null) = 재생 중인 앱 없음. 전용 스레드에서 불린다
        {
            this.changed = changed; var t = new Thread(Run) { IsBackground = true, Name = "SongDeck reader" }; t.SetApartmentState(ApartmentState.MTA); t.Start();
        }
        public void Refresh() { wake.Set(); }
        public void Stop() { stop = true; wake.Set(); }
        void Do(Action<GlobalSystemMediaTransportControlsSession> a) { lock (todo) todo.Enqueue(a); wake.Set(); }
        public void PlayPause() { Do(s => Get(s.TryTogglePlayPauseAsync())); }
        public void Next() { Do(s => Get(s.TrySkipNextAsync())); }
        public void Prev() { Do(s => Get(s.TrySkipPreviousAsync())); }
        public void SetShuffle(bool on) { Do(s => Get(s.TryChangeShuffleActiveAsync(on))); }
        public void SetRepeat(int m) { Do(s => Get(s.TryChangeAutoRepeatModeAsync((Windows.Media.MediaPlaybackAutoRepeatMode)m))); }
        public void Seek(TimeSpan t) { Do(s => Get(s.TryChangePlaybackPositionAsync(t.Ticks))); }

        // 끝날 때까지 이 스레드에서 기다린다. 응답 없는 앱 때문에 멈추지 않게 3초까지만
        static T Get<T>(IAsyncOperation<T> op)
        {
            using (var e = new ManualResetEvent(false))
            {
                op.Completed = (o, s) => { try { e.Set(); } catch (ObjectDisposedException) { } };
                if (!e.WaitOne(3000)) { op.Cancel(); throw new TimeoutException(); }
                return op.GetResults();
            }
        }

        void Run()
        {
            GlobalSystemMediaTransportControlsSessionManager m = null; GlobalSystemMediaTransportControlsSession cur = null; int fails = 0;
            TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> onProps = delegate { wake.Set(); };
            TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> onPlay = delegate { wake.Set(); };
            while (!stop)
            {
                try
                {
                    if (m == null) { m = Get(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); m.CurrentSessionChanged += delegate { wake.Set(); }; m.SessionsChanged += delegate { wake.Set(); }; }
                    if (Settings.Current.SongPauseOthers) PauseOthers(m); else playing = null;
                    var s = Pick(m);
                    if (!ReferenceEquals(s, cur))
                    {
                        if (cur != null) try { cur.MediaPropertiesChanged -= onProps; cur.PlaybackInfoChanged -= onPlay; } catch { }
                        cur = s; if (s != null) { s.MediaPropertiesChanged += onProps; s.PlaybackInfoChanged += onPlay; }
                    }
                    for (; ; ) { Action<GlobalSystemMediaTransportControlsSession> a; lock (todo) { if (todo.Count == 0) break; a = todo.Dequeue(); } if (s != null) a(s); }
                    if (s == null) { artKey = null; changed(null); } else { var x = Read(s); if (x != null) changed(x); }
                    fails = 0;
                }
                catch (Exception e)
                {   // 앱이 막 꺼지는 중이면 흔히 난다. 계속되면 처음부터 다시 연결
                    if (fails++ == 3) { SgcApp.StartLog("song: " + e.Message); m = null; cur = null; changed(null); }
                }
                wake.WaitOne(fails > 0 ? Math.Min(30000, 400 * fails)   : Settings.Current.SongPauseOthers ? 1000 : 5000); // 알림이 빠지는 앱이 있어 5초마다 한 번은 다시 본다
                if (!stop) Thread.Sleep(60); // 곡이 바뀔 때 알림이 여러 번 몰려 온다
            }
        }

        static bool Playing(GlobalSystemMediaTransportControlsSession s) { return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        // 앱 골라 보기. 적은 이름이 앱 이름에 들어 있는지로 본다 (chrome → Chrome, spotify → Spotify.exe)
        public static bool Allowed(string app)
        {
            var c = Settings.Current; if (!c.SongFilter || c.SongFilterApps.Trim(' ', ',').Length == 0) return true;
            foreach (var x in c.SongFilterApps.Split(',')) if (x.Trim().Length > 0 && (app ?? "").IndexOf(x.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) return c.SongFilterOnly;
            return !c.SongFilterOnly;
        }
        static GlobalSystemMediaTransportControlsSession Pick(GlobalSystemMediaTransportControlsSessionManager m)
        {
            var s = m.GetCurrentSession(); if (s == null || Allowed(s.SourceAppUserModelId)) return s; GlobalSystemMediaTransportControlsSession any = null;
            foreach (var x in m.GetSessions()) if (Allowed(x.SourceAppUserModelId)) { if (Playing(x)) return x; if (any == null) any = x; } return any;
        }
        // 방금 재생을 시작한 앱이 있으면 원래 재생 중이던 앱을 멈춘다. 켠 순간 이미 둘 다 재생 중이면 그대로 둔다
        HashSet<string> playing;
        void PauseOthers(GlobalSystemMediaTransportControlsSessionManager m)
        {
            var now = new HashSet<string>(); string fresh = null; var list = m.GetSessions(); foreach (var x in list) if (Playing(x)) now.Add(x.SourceAppUserModelId);
            if (playing != null) foreach (var a in now) if (!playing.Contains(a)) fresh = a;
            if (fresh != null) foreach (var x in list) if (x.SourceAppUserModelId != fresh && now.Contains(x.SourceAppUserModelId)) { Get(x.TryPauseAsync()); now.Remove(x.SourceAppUserModelId); } playing = now;
        }

        Song Read(GlobalSystemMediaTransportControlsSession s)
        {
            var p = Get(s.TryGetMediaPropertiesAsync()); var b = s.GetPlaybackInfo(); var c = b.Controls; var t = s.GetTimelineProperties();
            var x = new Song { App = s.SourceAppUserModelId ?? "", Title = p.Title ?? "", Artist = string.IsNullOrEmpty(p.Artist) ? p.AlbumArtist ?? "" : p.Artist };
            if (x.Title.Length == 0) return null; // 곡이 바뀌는 순간에는 비어 있을 때가 있다
            x.Playing = b.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            x.CanNext = c.IsNextEnabled; x.CanPrev = c.IsPreviousEnabled; x.CanShuffle = c.IsShuffleEnabled; x.CanRepeat = c.IsRepeatEnabled; x.CanSeek = c.IsPlaybackPositionEnabled;
            x.Shuffle = b.IsShuffleActive == true; x.Repeat = b.AutoRepeatMode.HasValue ? (int)b.AutoRepeatMode.Value : 0;
            x.Length = t.EndTime - t.StartTime; x.Position = t.Position - t.StartTime; x.At = t.LastUpdatedTime.Year > 2000 ? t.LastUpdatedTime.UtcDateTime : DateTime.UtcNow;
            if (p.Thumbnail != null) try { ReadArt(x, p.Thumbnail); } catch (Exception) { } // 그림이 없어도 곡은 보여 준다
            return x;
        }
        void ReadArt(Song x, IRandomAccessStreamReference r)
        {
            using (var st = Get(r.OpenReadAsync()))
            {
                long n = (long)st.Size; if (n <= 0 || n > 20 << 20 || (artKey == x.Key && artSize == n)) return;
                using (var dr = new DataReader(st))
                {
                    var op = dr.LoadAsync((uint)n); using (var e = new ManualResetEvent(false)) { op.Completed = (o, q) => { try { e.Set(); } catch (ObjectDisposedException) { } }; if (!e.WaitOne(3000)) return; }
                    var b = new byte[op.GetResults()]; dr.ReadBytes(b);
                    using (var im = Image.FromStream(new MemoryStream(b)))
                    {   // 가운데를 정사각형으로 잘라 둔다 (유튜브 등은 가로로 긴 그림)
                        int z = Math.Min(im.Width, im.Height); var o = new Bitmap(256, 256);
                        using (var g = Graphics.FromImage(o)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.DrawImage(im, new Rectangle(0, 0, 256, 256), (im.Width - z) / 2, (im.Height - z) / 2, z, z, GraphicsUnit.Pixel); }
                        x.Art = o; artKey = x.Key; artSize = n;
                    }
                }
            }
        }
    }
}
