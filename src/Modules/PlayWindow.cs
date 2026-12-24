// PlayDeck의 창: 동영상 재생, 찍은 지점으로 정확히 이동, 화살표 이동, 90도 돌려 저장
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    [DataContract] class PlayTrack { [DataMember] public int id; [DataMember] public string type, lang, title, codec; [DataMember] public bool selected, external; [DataMember(Name = "external-filename")] public string file; }

    class PlayWindow : Form
    {
        static readonly CultureInfo I = CultureInfo.InvariantCulture; static string N(double v) { return v.ToString("0.######", I); }
        readonly Panel video = new Panel { BackColor = Color.Black, Dock = DockStyle.Fill }; readonly PlayBar bar; readonly Mpv mpv; readonly float s; Form over;
        List<string> files = new List<string>(); int at = -1; string path; bool closing, gone, full; FormWindowState before; Rectangle restore; DateTime moved = DateTime.UtcNow; Point lastMouse; bool cursorOff;
        public double Pos, Len, Fps = 30, Volume = 100, Speed = 1; public bool Paused, Ended, Mute, Has, LoopA, LoopB; List<PlayTrack> tracks = new List<PlayTrack>(); string codec, hw; int w, h; double subDelay;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 200 }, saveTimer = new System.Windows.Forms.Timer { Interval = 600 };

        public PlayWindow(string file)
        {
            using (var g = CreateGraphics()) s = g.DpiX / 96f; Text = "PlayDeck"; Icon = Ui.MakeAppIcon(true, 32); BackColor = Color.Black; KeyPreview = true; AllowDrop = true; MinimumSize = new Size((int)(480 * s), (int)(320 * s)); StartPosition = FormStartPosition.Manual; Memory.Load();
            bar = new PlayBar(this, s) { Dock = DockStyle.Bottom, Height = (int)(74 * s) }; Controls.Add(video); Controls.Add(bar); Place(); int dark = 1; Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4); var need = video.Handle; Volume = Memory.Volume;
            mpv = new Mpv(video.Handle, new[] { "config=no", "load-scripts=no", "ytdl=no", "terminal=no", "input-default-bindings=no", "input-vo-keyboard=no", "input-cursor=no", "osc=no", "osd-bar=no", "osd-font=Malgun Gothic", "osd-font-size=26", "osd-border-size=1.5", "osd-duration=1500", "force-window=yes", "idle=yes", "keep-open=yes", "hwdec=auto-safe",
                "hr-seek=yes", /* 언제나 찍은 지점 그대로 */ "sub-auto=fuzzy", "sub-codepage=cp949", /* UTF-8이 아니면 옛 한글 자막으로 본다 */ "sub-font=Malgun Gothic", "slang=ko,kor,en,eng", "alang=ja,jpn,ko,kor,en,eng", "volume-max=130", "volume=" + N(Volume), "screenshot-format=png" });
            mpv.Changed = (k, v) => Ui2(() => Change(k, v)); mpv.Loaded = () => Ui2(OnLoaded); mpv.Restarted = () => Ui2(SeekDone); mpv.Failed = m => Ui2(() => { Has = false; if (!closing) { Say(m); bar.Note = m; bar.Invalidate(); } }); mpv.Gone = () => Ui2(() => { gone = true; if (closing) Close(); });
            video.MouseDown += (o, e) => { video.Focus(); if (e.Button == MouseButtons.Right) Menu2(video, e.Location); else if (e.Button == MouseButtons.XButton1) Skip(-1); else if (e.Button == MouseButtons.XButton2) Skip(1); }; video.MouseDoubleClick += (o, e) => { if (e.Button == MouseButtons.Left) Full(); };
            video.MouseMove += (o, e) => Moved(); tick.Tick += delegate { Tick(); }; tick.Start(); saveTimer.Tick += delegate { Flush(); };
            DragEnter += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; }; DragDrop += (o, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f == null || f.Length == 0) return; if (Has && IsSub(f[0])) { mpv.Do("sub-add", f[0], "select"); Say("자막을 넣었어요"); } else Open(f[0]); };
            if (file != null) Open(file); else bar.Note = "동영상을 여기에 끌어다 놓거나 Ctrl+O로 열어 주세요";
        }
        void Ui2(Action a) { try { if (IsHandleCreated) BeginInvoke(a); } catch (InvalidOperationException) { } }
        static bool IsSub(string f) { return Array.IndexOf(new[] { ".smi", ".srt", ".ass", ".ssa", ".vtt", ".sub", ".sup" }, Path.GetExtension(f).ToLowerInvariant()) >= 0; }
        public void Say(string t) { mpv.Do("show-text", t, Math.Max(1200, t.Length * 80).ToString()); }

        // ---------------- 엔진 상태 ----------------
        static double D(string v, double none) { double d; return v != null && double.TryParse(v, NumberStyles.Float, I, out d) ? d : none; }
        void Change(string k, string v)
        {
            switch (k)
            {
                case "time-pos": Pos = D(v, Pos); bar.Invalidate(); return; case "duration": Len = D(v, 0); break; case "pause": Paused = v == "yes"; break; case "eof-reached": bool e = v == "yes"; if (e && !Ended && Has) { Ended = true; AtEnd(); } Ended = e; break;
                case "volume": Volume = D(v, Volume); break; case "mute": Mute = v == "yes"; break; case "speed": Speed = D(v, 1); break; case "container-fps": Fps = D(v, 30); break; case "dwidth": w = (int)D(v, 0); break; case "dheight": h = (int)D(v, 0); break; case "sub-delay": subDelay = D(v, 0); break;
                case "ab-loop-a": LoopA = v != null && v != "no"; break; case "ab-loop-b": LoopB = v != null && v != "no"; break; case "video-codec": codec = v; break; case "hwdec-current": hw = v; break;
                case "track-list": try { using (var m = new MemoryStream(Encoding.UTF8.GetBytes(v ?? "[]"))) tracks = (List<PlayTrack>)new DataContractJsonSerializer(typeof(List<PlayTrack>)).ReadObject(m); } catch (Exception) { tracks = new List<PlayTrack>(); } break;
            }
            bar.Invalidate();
        }
        void OnLoaded() { Has = true; Ended = false; bar.Note = null; busy = false; target = null; double r = Memory.Resume(path); if (r > 0) { SeekTo(r); Say("보던 곳부터 이어서 봐요. 처음부터 보려면 Home"); } mpv.Set("pause", "no"); bar.Invalidate(); }
        void AtEnd() { Memory.Forget(path); if (Settings.Current.PlayNext && !(LoopA && LoopB) && at >= 0 && at + 1 < files.Count) Skip(1); }

        // ---------------- 이동: 한 번에 하나씩만 맡기고, 그동안 바뀐 목표는 마지막 것만 ----------------
        double? target; double sent; bool busy; DateTime sentAt;
        public double ShownPos { get { return target ?? Pos; } }
        public void SeekTo(double t)
        {
            if (!Has) return; if (Len > 0) t = Math.Min(t, Math.Max(0, Len - 1.0 / Math.Max(1, Fps))); target = Math.Max(0, t); bar.Invalidate(); if (!busy || DateTime.UtcNow > sentAt.AddSeconds(5)) SendSeek();
        }
        void SendSeek() { busy = true; sent = target.Value; sentAt = DateTime.UtcNow; mpv.Do("seek", N(sent), "absolute+exact"); }
        void SeekDone() { if (!busy) return; if (target.HasValue && target.Value != sent) { SendSeek(); return; } busy = false; if (target.HasValue) Pos = target.Value; target = null; bar.Invalidate(); }
        public void Step(double d) { SeekTo(ShownPos + d); }
        public void Frame(int d) { if (!Has) return; mpv.Do(d > 0 ? "frame-step" : "frame-back-step"); }
        public void PlayPause() { if (!Has) return; if (Ended) { SeekTo(0); mpv.Set("pause", "no"); } else mpv.Do("cycle", "pause"); }
        bool dragPaused; public void DragStart() { dragPaused = Paused; if (!Paused) mpv.Set("pause", "yes"); } public void DragEnd() { if (!dragPaused) mpv.Set("pause", "no"); }
        public void SetVolume(double v) { v = Math.Max(0, Math.Min(130, v)); Volume = v; mpv.Set("volume", N(v)); if (Mute) mpv.Set("mute", "no"); Say("음량 " + Math.Round(v) + "%"); }
        void SetSpeed(double v) { v = Math.Max(0.25, Math.Min(4, Math.Round(v, 2))); mpv.Set("speed", N(v)); Say("속도 " + v.ToString("0.##") + "배"); }

        // ---------------- 파일 ----------------
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
        public void Open(string f)
        {
            try { f = Path.GetFullPath(f); } catch (Exception) { return; } Stash(); string dir = Directory.Exists(f) ? f : Path.GetDirectoryName(f); var l = new List<string>();
            try { foreach (var x in Directory.GetFiles(dir)) if (PlayShell.IsVideo(x) && !Path.GetFileName(x).StartsWith("~")) l.Add(x); l.Sort((a, b) => StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b))); } catch (Exception) { }
            if (dir == f) { if (l.Count == 0) { Say("이 폴더에는 동영상이 없어요"); return; } f = l[0]; } files = l; at = files.FindIndex(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase)); if (at < 0) { files.Insert(0, f); at = 0; } Play(f);
        }
        void Play(string f) { path = f; Has = false; Pos = 0; Len = 0; target = null; busy = false; turn = 0; bar.Note = null; mpv.Set("video-rotate", "0"); mpv.Set("ab-loop-a", "no"); mpv.Set("ab-loop-b", "no"); mpv.Do("loadfile", f, "replace"); Text = Path.GetFileName(f) + (files.Count > 1 ? "  (" + (at + 1) + "/" + files.Count + ")" : "") + " - PlayDeck"; bar.Invalidate(); }
        public void Skip(int d) { if (files.Count < 2) { Say("이 폴더의 동영상은 하나예요"); return; } int n = at + d; if (n < 0 || n >= files.Count) { Say(d < 0 ? "첫 번째 동영상이에요" : "마지막 동영상이에요"); return; } Stash(); at = n; Play(files[n]); }
        void Stash() { Flush(); if (Has) Memory.Keep(path, Ended ? 0 : ShownPos, Len); }

        // ---------------- 돌려서 저장 ----------------
        int turn, turns; string turnPath; readonly ViewWindow.Saver saver = new ViewWindow.Saver();
        public void Turn(int t) { if (!Has || w == 0) return; turn = (turn + t) % 4; mpv.Set("video-rotate", (turn * 90).ToString()); turnPath = path; turns = (turns + t) % 4; saveTimer.Stop(); saveTimer.Start(); }
        void Flush()
        {
            saveTimer.Stop(); if (turns == 0 || turnPath == null) { turns = 0; return; } int t = turns; string f = turnPath; turns = 0; if (new FileInfo(f).Exists && new FileInfo(f).Length > 300L << 20 && !Path.GetExtension(f).StartsWith(".m", StringComparison.OrdinalIgnoreCase) | Path.GetExtension(f).Equals(".mkv", StringComparison.OrdinalIgnoreCase)) Say("돌려서 저장하는 중이에요…");
            saver.Add(f, () => { string m; try { PlayRotate.Save(f, t); m = "돌려서 저장했어요"; } catch (RotateError e) { m = e.Message; } catch (IOException e) { m = "다른 프로그램이 쓰고 있어서 저장하지 못했어요"; SgcApp.StartLog("play rotate: " + e.Message); } catch (Exception e) { m = "저장하지 못했어요"; SgcApp.StartLog("play rotate: " + e.Message); } Ui2(() => Say(m)); });
        }

        // ---------------- 보던 곳·음량 기억 (파일 이름 대신 알아볼 수 없는 값으로 적는다) ----------------
        static class Memory
        {
            public static double Volume = 100; public static string Win = ""; static readonly List<KeyValuePair<string, double>> pos = new List<KeyValuePair<string, double>>(); static string F { get { return Path.Combine(Settings.Dir, "play.txt"); } }
            static string Id(string p) { using (var h = System.Security.Cryptography.SHA1.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(p.ToLowerInvariant()))).Replace("-", "").Substring(0, 20); }
            public static void Load() { try { pos.Clear(); foreach (var l in File.ReadAllLines(F)) { var x = l.Split('='); if (x.Length != 2) continue; if (x[0] == "volume") Volume = Math.Max(0, Math.Min(130, D(x[1], 100))); else if (x[0] == "win") Win = x[1]; else pos.Add(new KeyValuePair<string, double>(x[0], D(x[1], 0))); } } catch (Exception) { } }
            public static double Resume(string p) { string id = Id(p); foreach (var x in pos) if (x.Key == id) return x.Value; return 0; }
            public static void Forget(string p) { string id = Id(p); pos.RemoveAll(x => x.Key == id); }
            public static void Keep(string p, double t, double len) { Forget(p); if (len >= 300 && t > 15 && t < len * 0.97) pos.Insert(0, new KeyValuePair<string, double>(Id(p), Math.Round(t, 2))); if (pos.Count > 300) pos.RemoveRange(300, pos.Count - 300); } // 5분 넘는 것만
            public static void Save() { try { Directory.CreateDirectory(Settings.Dir); var l = new List<string> { "volume=" + N(Volume), "win=" + Win }; foreach (var x in pos) l.Add(x.Key + "=" + N(x.Value)); File.WriteAllLines(F, l.ToArray()); } catch (Exception) { } }
        }
        void Place()
        {
            var r = Rectangle.Empty; bool max = false; try { var p = Memory.Win.Split(','); r = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3])); max = p[4] == "1"; } catch (Exception) { }
            bool ok = false; foreach (var sc in Screen.AllScreens) { var x = Rectangle.Intersect(sc.WorkingArea, r); if (x.Width > 200 && x.Height > 150 && r.Top >= sc.WorkingArea.Top - 8) ok = true; } if (!ok) { var a = Screen.FromPoint(Cursor.Position).WorkingArea; int ww = Math.Min((int)(1280 * s), a.Width * 4 / 5), hh = Math.Min((int)(830 * s), a.Height * 9 / 10); r = new Rectangle(a.X + (a.Width - ww) / 2, a.Y + (a.Height - hh) / 2, ww, hh); } Bounds = r; if (max) WindowState = FormWindowState.Maximized;
        }

        // ---------------- 전체 화면: 막대는 마우스를 움직이면 위에 떠오른다 ----------------
        public void Full()
        {
            full = !full; SuspendLayout();
            if (full)
            {
                before = WindowState; WindowState = FormWindowState.Normal; restore = Bounds; FormBorderStyle = FormBorderStyle.None; Controls.Remove(bar); Bounds = Screen.FromControl(this).Bounds;
                over = new Overlay { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, BackColor = Color.Black, Owner = this, Opacity = 0.94 }; over.Controls.Add(bar); over.Bounds = new Rectangle(Left, Bottom - bar.Height, Width, bar.Height);
            }
            else { over.Controls.Remove(bar); over.Close(); over.Dispose(); over = null; Controls.Add(bar); bar.SendToBack(); FormBorderStyle = FormBorderStyle.Sizable; Bounds = restore; WindowState = before; ShowCursor(true); }
            ResumeLayout(); Activate(); video.Focus(); moved = DateTime.UtcNow;
        }
        class Overlay : Form { protected override bool ShowWithoutActivation { get { return true; } } protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000080; return c; } } }
        void ShowCursor(bool on) { if (on == !cursorOff) return; cursorOff = !on; if (on) Cursor.Show(); else Cursor.Hide(); }
        public void Moved() { var p = Cursor.Position; if (p == lastMouse) return; lastMouse = p; moved = DateTime.UtcNow; if (!full) return; ShowCursor(true); if (over != null && !over.Visible) over.Show(); }
        void Tick() { if (!full || over == null) return; if (over.Visible && DateTime.UtcNow > moved.AddSeconds(2) && !bar.Dragging && !over.Bounds.Contains(Cursor.Position)) { over.Hide(); if (Bounds.Contains(Cursor.Position) && ContainsFocus) ShowCursor(false); } }

        // ---------------- 키와 메뉴 ----------------
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            double one = Settings.Current.PlayStep;
            switch (k)
            {
                case Keys.Right: Step(one); return true; case Keys.Left: Step(-one); return true; case Keys.Right | Keys.Control: Step(5); return true; case Keys.Left | Keys.Control: Step(-5); return true; case Keys.Right | Keys.Shift: Step(30); return true; case Keys.Left | Keys.Shift: Step(-30); return true;
                case Keys.OemPeriod: Frame(1); return true; case Keys.Oemcomma: Frame(-1); return true; case Keys.Up: SetVolume(Volume + 5); return true; case Keys.Down: SetVolume(Volume - 5); return true; case Keys.M: mpv.Do("cycle", "mute"); return true;
                case Keys.Space: PlayPause(); return true; case Keys.Home: SeekTo(0); return true; case Keys.End: SeekTo(Len); return true; case Keys.PageDown: Skip(1); return true; case Keys.PageUp: Skip(-1); return true;
                case Keys.R: Turn(1); return true; case Keys.L: case Keys.R | Keys.Shift: Turn(3); return true; case Keys.OemOpenBrackets: SetSpeed(Speed - 0.25); return true; case Keys.OemCloseBrackets: SetSpeed(Speed + 0.25); return true; case Keys.Back: SetSpeed(1); return true;
                case Keys.B: Loop(); return true; case Keys.Z: Sub(-0.5); return true; case Keys.X: Sub(0.5); return true; case Keys.V: mpv.Do("cycle", "sub-visibility"); Say("자막 켜기·끄기"); return true; case Keys.Up | Keys.Alt: mpv.Do("add", "sub-scale", "0.1"); return true; case Keys.Down | Keys.Alt: mpv.Do("add", "sub-scale", "-0.1"); return true;
                case Keys.S | Keys.Control: Shot(); return true; case Keys.O | Keys.Control: OpenDialog(); return true; case Keys.E | Keys.Control: if (path != null) try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch (Exception) { } return true;
                case Keys.Enter: case Keys.F11: Full(); return true; case Keys.Escape: if (full) Full(); else Close(); return true; case Keys.I: if (Has) Say(Path.GetFileName(path) + "\n" + w + " × " + h + "  " + Fps.ToString("0.##") + "fps\n" + codec + (string.IsNullOrEmpty(hw) || hw == "no" ? "" : "\n그래픽카드로 재생")); return true;
            }
            return base.ProcessCmdKey(ref m, k);
        }
        protected override void OnMouseWheel(MouseEventArgs e) { SetVolume(Volume + (e.Delta > 0 ? 5 : -5)); }
        void Loop() { if (!Has) return; Say(!LoopA ? "구간 반복: 시작점을 찍었어요. 끝에서 B를 한 번 더" : !LoopB ? "이 구간을 반복해요. B를 누르면 풀려요" : "구간 반복을 풀었어요"); mpv.Do("ab-loop"); }
        void Sub(double d) { mpv.Do("add", "sub-delay", N(d)); Say("자막 싱크 " + (subDelay + d).ToString("+0.0;-0.0;0") + "초"); }
        void Shot() { if (!Has || w == 0) return; string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Play_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png"); mpv.Do("screenshot-to-file", f, "subtitles"); Say("바탕화면에 장면을 저장했어요"); }
        void OpenDialog() { using (var d = new OpenFileDialog { Filter = "동영상|*." + string.Join(";*.", PlayShell.Extensions) + "|모든 파일|*.*", InitialDirectory = path == null ? "" : Path.GetDirectoryName(path) }) if (d.ShowDialog(this) == DialogResult.OK) Open(d.FileName); }
        public void Menu2(Control c, Point p)
        {
            var m = new SoftMenu(); Action<string, string, Action> a = (t, k, d) => m.Items.Add(new ToolStripMenuItem(t, null, delegate { d(); }) { ShortcutKeyDisplayString = k });
            a("오른쪽으로 90도 돌려 저장", "R", () => Turn(1)); a("왼쪽으로 90도 돌려 저장", "L", () => Turn(3)); m.Items.Add("-");
            foreach (var ty in new[] { "audio", "sub" }) { string id = ty == "audio" ? "aid" : "sid"; var top = new ToolStripMenuItem(ty == "audio" ? "음성" : "자막"); bool any = false; foreach (var t in tracks) if (t.type == ty) { var x = t; any |= x.selected; top.DropDownItems.Add(new ToolStripMenuItem(Label(x), null, delegate { mpv.Set(id, x.id.ToString()); }) { Checked = x.selected }); } top.DropDownItems.Add(new ToolStripMenuItem("끄기", null, delegate { mpv.Set(id, "no"); }) { Checked = !any }); if (ty == "sub") { top.DropDownItems.Add("-"); top.DropDownItems.Add(new ToolStripMenuItem("자막 파일 열기…", null, delegate { using (var d = new OpenFileDialog { Filter = "자막|*.smi;*.srt;*.ass;*.ssa;*.vtt;*.sub;*.sup" }) if (d.ShowDialog(this) == DialogResult.OK) mpv.Do("sub-add", d.FileName, "select"); })); top.DropDownItems.Add(new ToolStripMenuItem("싱크 0.5초 빠르게", null, delegate { Sub(-0.5); }) { ShortcutKeyDisplayString = "Z" }); top.DropDownItems.Add(new ToolStripMenuItem("싱크 0.5초 느리게", null, delegate { Sub(0.5); }) { ShortcutKeyDisplayString = "X" }); } m.Items.Add(top); }
            var sp = new ToolStripMenuItem("속도"); foreach (double v in new[] { 0.5, 0.75, 1, 1.25, 1.5, 2 }) { double x = v; sp.DropDownItems.Add(new ToolStripMenuItem(x.ToString("0.##") + "배", null, delegate { SetSpeed(x); }) { Checked = Math.Abs(Speed - x) < 0.01 }); } m.Items.Add(sp);
            a("구간 반복", "B", Loop); a("장면을 바탕화면에 저장", "Ctrl+S", Shot); m.Items.Add("-"); a("이전 동영상", "PgUp", () => Skip(-1)); a("다음 동영상", "PgDn", () => Skip(1)); a("전체 화면", "Enter", Full); a("다른 동영상 열기…", "Ctrl+O", OpenDialog); m.Closed += delegate { BeginInvoke((Action)(() => m.Dispose())); }; ShowCursor(true); m.Show(c, p);
        }
        static string Label(PlayTrack t) { var l = new List<string>(); if (!string.IsNullOrEmpty(t.title)) l.Add(t.title.Replace("&", "&&")); if (!string.IsNullOrEmpty(t.lang)) l.Add(t.lang); l.Add((t.codec ?? "").ToUpperInvariant()); return t.id + ". " + string.Join(" · ", l.ToArray()); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e); if (gone) return; e.Cancel = true; if (closing) return; closing = true; Stash(); Memory.Volume = Volume; var r = full ? restore : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds; Memory.Win = string.Join(",", new[] { r.X, r.Y, r.Width, r.Height, (full ? before : WindowState) == FormWindowState.Maximized ? 1 : 0 }); Memory.Save(); tick.Stop(); ShowCursor(true); if (over != null) over.Hide(); Hide(); mpv.Do("quit"); // 엔진이 창을 정리한 뒤에 진짜로 닫는다
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { saver.Wait(); base.OnFormClosed(e); }
    }

    // 아래 막대: 시간 줄과 버튼
    class PlayBar : Control
    {
        static readonly Color Back = Color.FromArgb(0x20, 0x20, 0x20), Fg = Color.FromArgb(0xF0, 0xF0, 0xF0), Dim = Color.FromArgb(0xA0, 0xA0, 0xA0); readonly PlayWindow p; readonly float s; readonly Font icon, text; public string Note; public bool Dragging; bool volDrag; int hot = -1; float hover = -1; readonly ToolTip tip = new ToolTip();
        class Btn { public string Tip; public Func<string> Glyph; public Action Do; public bool Gap; } readonly Btn[] btns; readonly Pressing touch;
        public PlayBar(PlayWindow p, float s)
        {
            touch = new Pressing(this, Invalidate);
            this.p = p; this.s = s; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); icon = new Font(Ui.IconFontName, 16 * s, GraphicsUnit.Pixel); text = new Font(Ui.FontName, 12.5f * s, GraphicsUnit.Pixel); double one = Settings.Current.PlayStep; string o = one.ToString("0.##");
            btns = new[] { new Btn { Glyph = () => "\uE892", Tip = "이전 동영상 (PgUp)", Do = () => p.Skip(-1) }, new Btn { Glyph = () => "\uE76B", Tip = o + "초 전 (←)", Do = () => p.Step(-one) }, new Btn { Glyph = () => p.Paused || p.Ended || !p.Has ? "\uE768" : "\uE769", Tip = "재생·일시정지 (Space)", Do = p.PlayPause }, new Btn { Glyph = () => "\uE76C", Tip = o + "초 뒤 (→)", Do = () => p.Step(one) }, new Btn { Glyph = () => "\uE893", Tip = "다음 동영상 (PgDn)", Do = () => p.Skip(1) },
                new Btn { Glyph = () => "\uE7A7", Tip = "왼쪽으로 90도 돌려 저장 (L)", Do = () => p.Turn(3), Gap = true }, new Btn { Glyph = () => "\uE7A6", Tip = "오른쪽으로 90도 돌려 저장 (R)", Do = () => p.Turn(1) }, new Btn { Glyph = () => "\uE740", Tip = "전체 화면 (Enter)", Do = p.Full, Gap = true } };
        }
        public RectangleF Line { get { return new RectangleF(14 * s, 14 * s, Width - 28 * s, 4 * s); } }
        RectangleF Vol { get { return new RectangleF(Width - 104 * s, 51 * s, 90 * s, 4 * s); } }
        Rectangle At(int i) { int z = (int)(36 * s), total = 0, x = 0; for (int k = 0; k < btns.Length; k++) { if (btns[k].Gap) total += (int)(14 * s); if (k == i) x = total; total += z; } return new Rectangle((Width - total) / 2 + x, (int)(34 * s), z, z); }
        string T(double t) { bool fine = p.Len < 600; t = fine ? Math.Floor(t * 10 + 1e-6) / 10 : Math.Floor(t); int h = (int)(t / 3600), m = (int)(t / 60) % 60; double x = t - h * 3600 - m * 60; string sec = fine ? x.ToString("00.0", CultureInfo.InvariantCulture) : ((int)x).ToString("00"); return h > 0 ? h + ":" + m.ToString("00") + ":" + sec : m + ":" + sec; } // 10분보다 짧으면 0.1초까지
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Back); g.SmoothingMode = SmoothingMode.AntiAlias; var l = Line; using (var b = new SolidBrush(Color.FromArgb(0x55, 0x55, 0x55))) Ui.FillPill(g, b, l); double now = p.ShownPos; float v = p.Len > 0 ? (float)Math.Max(0, Math.Min(1, now / p.Len)) : 0;
            if (p.Has) using (var b = new SolidBrush(Ui.AccentOnDark)) { if (v > 0) Ui.FillPill(g, b, new RectangleF(l.X, l.Y, Math.Max(l.Height, l.Width * v), l.Height)); float r = Dragging || hover >= 0 ? 7 * s : 5 * s; g.FillEllipse(b, l.X + l.Width * v - r, l.Y + l.Height / 2 - r, r * 2, r * 2); }
            for (int i = 0; i < btns.Length; i++) { var q = At(i); float px = touch.At(i); if (hot == i || px > 0) using (var pth = Ui.RoundRect(Pressing.Shrink(q, px, s), 6 * s)) using (var b = new SolidBrush(Ui.Mix(Color.FromArgb(0x42, 0x42, 0x42), Color.FromArgb(0x5C, 0x5C, 0x5C), px))) g.FillPath(b, pth); TextRenderer.DrawText(g, btns[i].Glyph(), icon, q, p.Has || i == 7 ? Fg : Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }
            int side = At(0).X - (int)(20 * s); string left = Note ?? (p.Has ? T(now) + " / " + T(p.Len) + (p.Speed != 1 ? "   " + (p.Speed + 0).ToString("0.##") + "배" : "") + (p.LoopA ? p.LoopB ? "   구간 반복" : "   구간 시작" : "") : ""); TextRenderer.DrawText(g, left, text, new Rectangle((int)(14 * s), (int)(34 * s), side, (int)(36 * s)), Note != null ? Dim : Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            var vo = Vol; TextRenderer.DrawText(g, p.Mute || p.Volume == 0 ? "\uE74F" : "\uE767", icon, Rectangle.Round(new RectangleF(vo.X - 32 * s, 34 * s, 26 * s, 36 * s)), Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); using (var b = new SolidBrush(Color.FromArgb(0x55, 0x55, 0x55))) Ui.FillPill(g, b, vo); if (!p.Mute && p.Volume > 0) using (var b = new SolidBrush(p.Volume > 100 ? Color.Orange : Fg)) Ui.FillPill(g, b, new RectangleF(vo.X, vo.Y, Math.Max(vo.Height, vo.Width * (float)Math.Min(1, p.Volume / 100)), vo.Height));
            if (hover >= 0 && p.Has && p.Len > 0) { string t = T((hover - l.X) / l.Width * p.Len); var z = TextRenderer.MeasureText(t, text); var r = new RectangleF(Math.Max(2, Math.Min(Width - z.Width - 10 * s, hover - z.Width / 2f - 4 * s)), 21 * s, z.Width + 8 * s, 19 * s); using (var q = Ui.RoundRect(r, 4 * s)) using (var b = new SolidBrush(Color.FromArgb(0x10, 0x10, 0x10))) g.FillPath(b, q); TextRenderer.DrawText(g, t, text, Rectangle.Round(r), Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
        }
        bool OnLine(Point q) { return q.Y < 30 * s; } bool OnVol(Point q) { var v = Vol; v.Inflate(6 * s, 14 * s); return v.Contains(q); }
        void Drag(int x) { var l = Line; hover = Math.Max(l.X, Math.Min(l.Right, x)); if (p.Len > 0) p.SeekTo((hover - l.X) / l.Width * p.Len); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { p.Menu2(this, e.Location); return; } if (e.Button != MouseButtons.Left) return; if (OnLine(e.Location)) { if (p.Has) { Dragging = true; p.DragStart(); Drag(e.X); } return; } if (OnVol(e.Location)) { volDrag = true; VolAt(e.X); return; } int h = Hit(e.Location); if (h >= 0) touch.Down(h);
        }
        void VolAt(int x) { var v = Vol; p.SetVolume(Math.Round(Math.Max(0, Math.Min(1, (x - v.X) / v.Width)) * 100)); }
        int Hit(Point q) { for (int i = 0; i < btns.Length; i++) if (At(i).Contains(q)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { p.Moved(); if (Dragging) { Drag(e.X); return; } if (volDrag) { VolAt(e.X); return; } var l = Line; hover = OnLine(e.Location) && e.X >= l.X && e.X <= l.Right ? e.X : -1; int h = Hit(e.Location); touch.Move(h); if (h != hot) { hot = h; tip.SetToolTip(this, h < 0 ? null : btns[h].Tip); } Cursor = h >= 0 || hover >= 0 || OnVol(e.Location) ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { if (Dragging) { Dragging = false; p.DragEnd(); } volDrag = false; int h = Hit(e.Location); if (e.Button == MouseButtons.Left && touch.Up(h) && h >= 0) btns[h].Do(); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; if (!Dragging) hover = -1; Invalidate(); }
    }
}
