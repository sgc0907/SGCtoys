// ViewDeck의 창: 그림 보기, 폴더 안에서 넘기기, 확대·이동, 90도 돌려 저장
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    class ViewWindow : Form
    {
        static readonly Color Back = Color.FromArgb(0x20, 0x20, 0x20), BarColor = Color.FromArgb(0x2B, 0x2B, 0x2B), Fg = Color.FromArgb(0xF0, 0xF0, 0xF0), Dim = Color.FromArgb(0xA0, 0xA0, 0xA0);
        List<string> files = new List<string>(); int at = -1; string path, dir; DateTime dirTime; Pic pic; readonly ViewLoader loader; readonly float s;
        double zoom = 1; bool fit = true; PointF center; // center: 화면 가운데에 놓인 그림 좌표
        Bitmap shown; Rectangle shownCrop; double shownZoom; // 화면용으로 줄여 둔 것
        readonly System.Windows.Forms.Timer sharpen = new System.Windows.Forms.Timer { Interval = 90 }, anim = new System.Windows.Forms.Timer(), toastTimer = new System.Windows.Forms.Timer { Interval = 1800 }, saveTimer = new System.Windows.Forms.Timer { Interval = 600 }, slide = new System.Windows.Forms.Timer { Interval = 3000 };
        string toast; bool full, info = true, barOn = true; FormWindowState before; int hot = -1; Point drag; PointF dragCenter; bool dragging;
        readonly ToolTip tip = new ToolTip(); readonly Font icon, text, small;

        public ViewWindow(string file)
        {
            using (var g = CreateGraphics()) s = g.DpiX / 96f; icon = new Font(Ui.IconFontName, 16 * s, GraphicsUnit.Pixel); text = new Font(Ui.FontName, 13 * s, GraphicsUnit.Pixel); small = new Font(Ui.FontName, 12 * s, GraphicsUnit.Pixel);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = Back; Text = "ViewDeck"; Icon = Ui.MakeAppIcon(true, 32); KeyPreview = true; AllowDrop = true; MinimumSize = new Size((int)(460 * s), (int)(300 * s)); StartPosition = FormStartPosition.Manual;
            Place(); int dark = 1; Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4); loader = new ViewLoader(p => { try { BeginInvoke((Action)(() => { if (string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase) && pic == null) Shown2(p); })); } catch (InvalidOperationException) { } }); loader.Before = saver.WaitFor;
            sharpen.Tick += delegate { sharpen.Stop(); Invalidate(); }; anim.Tick += delegate { if (pic != null && pic.Anim != null) { pic.Anim.Next(); anim.Interval = pic.Anim.Delay; Invalidate(View); } }; toastTimer.Tick += delegate { toastTimer.Stop(); toast = null; Invalidate(); }; saveTimer.Tick += delegate { Flush(); }; slide.Tick += delegate { if (pic != null) Go(1); };
            DragEnter += (o, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; }; DragDrop += (o, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) Open(f[0]); };
            Activated += delegate { if (dir != null && Directory.Exists(dir) && Directory.GetLastWriteTimeUtc(dir) != dirTime) { ScanDir(); if (path != null && File.Exists(path) && pic != null && pic.Src != null && turns == 0 && !saver.Busy && File.GetLastWriteTimeUtc(path) != pic.Stamp) Reload(); Invalidate(); } };
            if (file != null) Open(file);
        }

        // ---------------- 창 자리: 마지막 자리를 기억하고, 처음에는 꿀뷰 창이 있던 자리 ----------------
        static string Saved { get { return Path.Combine(Settings.Dir, "view.txt"); } }
        void Place()
        {
            var r = Rectangle.Empty; bool max = false;
            try { var p = File.ReadAllText(Saved).Split(','); r = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3])); max = p[4] == "1"; info = p[5] == "1"; }
            catch (Exception)
            {
                try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Honeyview")) if (k != null) r = Rectangle.FromLTRB((int)k.GetValue("wnd_l"), (int)k.GetValue("wnd_t"), (int)k.GetValue("wnd_r"), (int)k.GetValue("wnd_b")); } catch (Exception) { }
            }
            bool ok = false; foreach (var sc in Screen.AllScreens) { var x = Rectangle.Intersect(sc.WorkingArea, r); if (x.Width > 200 && x.Height > 150 && r.Top >= sc.WorkingArea.Top - 8) ok = true; }
            if (!ok) { var a = Screen.PrimaryScreen.WorkingArea; r = new Rectangle(a.X + a.Width / 8, a.Y + a.Height / 12, a.Width * 3 / 4, a.Height * 5 / 6); }
            Bounds = r; if (max) WindowState = FormWindowState.Maximized;
        }
        void SavePlace() { try { var r = full ? restore : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds; Directory.CreateDirectory(Settings.Dir); File.WriteAllText(Saved, string.Join(",", new[] { r.X, r.Y, r.Width, r.Height, (full ? before : WindowState) == FormWindowState.Maximized ? 1 : 0, info ? 1 : 0 })); } catch (Exception) { } }

        // ---------------- 파일 ----------------
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b); // 탐색기와 같은 이름순
        void ScanDir()
        {
            try { dirTime = Directory.GetLastWriteTimeUtc(dir); var l = new List<string>(); foreach (var f in Directory.GetFiles(dir)) if (ViewShell.IsImage(f) && (!Path.GetFileName(f).StartsWith("~"))) l.Add(f); l.Sort((a, b) => StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b))); files = l; }
            catch (Exception) { files = new List<string>(); }
            at = files.FindIndex(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)); if (at < 0 && path != null && File.Exists(path)) { files.Insert(0, path); at = 0; }
        }
        public void Open(string f)
        {
            Flush(); try { f = Path.GetFullPath(f); } catch (Exception) { return; }
            if (Directory.Exists(f)) { dir = f; path = null; ScanDir(); if (files.Count == 0) { pic = null; Toast("이 폴더에는 그림이 없어요"); Invalidate(); return; } at = 0; Show2(files[0]); return; }
            dir = Path.GetDirectoryName(f); path = f; Show2(f); ThreadPool.QueueUserWorkItem(delegate { try { BeginInvoke((Action)(() => { ScanDir(); Ask(); Title(); Invalidate(); })); } catch (InvalidOperationException) { } }); // 그림을 먼저 띄우고 폴더는 그다음에
        }
        void Go(int d)
        {
            if (files.Count == 0) return; if (files.Count == 1) { Toast("이 폴더의 그림은 하나예요"); return; } int n = at + d; if (n < 0) { n = files.Count - 1; Toast("마지막 그림이에요"); } else if (n >= files.Count) { n = 0; Toast("처음 그림이에요"); } step = d < 0 ? -1 : 1; at = n; Show2(files[n]);
        }
        int step = 1;
        Pic Ask() // 지금 것, 가던 방향 둘, 반대쪽 하나
        {
            var l = new List<string> { path }; if (at >= 0 && files.Count > 1) foreach (int d in new[] { step, 2 * step, -step }) { string f = files[((at + d) % files.Count + files.Count) % files.Count]; if (!l.Contains(f)) l.Add(f); } return loader.Ask(l, View.Size);
        }
        void Show2(string f) { Flush(); path = f; anim.Stop(); fit = true; hold = pic; pic = null; var p = Ask(); if (p != null) Shown2(p); else Title(); }
        Pic hold; // 새 그림을 읽는 동안 앞 그림을 그대로 보여 준다 (깜박임 방지)
        void Shown2(Pic p)
        {
            pic = p; hold = null; shown = null; center = new PointF(p.W / 2f, p.H / 2f); if (p.Anim != null) { anim.Interval = p.Anim.Delay; anim.Start(); } Fit(); Title(); Invalidate(); if (slide.Enabled) { slide.Stop(); slide.Start(); }
        }
        void Reload() { loader.Forget(path); var keep = pic; Show2(path); if (pic == null) hold = keep; }
        void Title() { string n = path == null ? "" : Path.GetFileName(path) + (at >= 0 && files.Count > 0 ? "  (" + (at + 1) + "/" + files.Count + ")" : "") + " - "; Text = n + "ViewDeck"; }
        void Toast(string t) { toast = t; toastTimer.Stop(); toastTimer.Interval = Math.Max(1500, t.Length * 90); toastTimer.Start(); Invalidate(); }

        // ---------------- 돌려서 저장 ----------------
        int turns; string turnPath; readonly Saver saver = new Saver();
        void Turn(int t)
        {
            if (pic == null || pic.Error != null) return; pic.Turn(t); shown = null; center = new PointF(pic.W / 2f, pic.H / 2f); if (fit) Fit(); turnPath = path; turns = (turns + t) % 4; saveTimer.Stop(); saveTimer.Start(); Invalidate(); // 잇달아 누르면 모아서 한 번만 저장
        }
        void Flush()
        {
            saveTimer.Stop(); if (turns == 0 || turnPath == null) { turns = 0; return; } int t = turns; string f = turnPath; turns = 0; var p = pic; loader.Forget(f);
            saver.Add(f, () =>
            {
                string m; bool ok = false; try { ViewRotate.Save(f, t); m = "돌려서 저장했어요"; ok = true; } catch (RotateError e) { m = e.Message; } catch (IOException) { m = "다른 프로그램이 쓰고 있어서 저장하지 못했어요"; } catch (Exception e) { m = "저장하지 못했어요"; SgcApp.StartLog("view rotate: " + e.Message); }
                loader.Forget(f); if (ok && p != null) try { p.Stamp = File.GetLastWriteTimeUtc(f); } catch (Exception) { } try { BeginInvoke((Action)(() => { if (ok) try { dirTime = Directory.GetLastWriteTimeUtc(dir); } catch (Exception) { } if (path == f || !ok) Toast(m); })); } catch (InvalidOperationException) { }
            });
        }
        public class Saver // 순서대로 하나씩. 창을 닫아도 끝까지 저장한다
        {
            readonly Queue<KeyValuePair<string, Action>> q = new Queue<KeyValuePair<string, Action>>(); readonly List<string> pending = new List<string>(); bool run; public bool Busy { get { lock (q) return run; } }
            public void Add(string f, Action a) { lock (q) { q.Enqueue(new KeyValuePair<string, Action>(f, a)); pending.Add(f); if (run) return; run = true; } new Thread(() => { while (true) { KeyValuePair<string, Action> x; lock (q) { if (q.Count == 0) { run = false; Monitor.PulseAll(q); return; } x = q.Dequeue(); } x.Value(); lock (q) { pending.Remove(x.Key); Monitor.PulseAll(q); } } }) { IsBackground = false, Name = "ViewDeck save" }.Start(); }
            public void WaitFor(string f) { lock (q) while (pending.Exists(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase))) Monitor.Wait(q); }
            public void Wait() { lock (q) while (run) Monitor.Wait(q); }
        }

        // ---------------- 자리 계산 ----------------
        int BarH { get { return (int)(44 * s); } }
        Rectangle View { get { return new Rectangle(0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height - (full ? 0 : BarH))); } }
        double FitZoom { get { var v = View; return pic == null || pic.W == 0 ? 1 : Math.Min(v.Width / (double)pic.W, v.Height / (double)pic.H); } }
        void Fit() { fit = true; if (pic != null && pic.W > 0) { zoom = FitZoom; center = new PointF(pic.W / 2f, pic.H / 2f); } }
        void ZoomTo(double z, Point p) // p 아래의 점이 그 자리에 있게
        {
            if (pic == null || pic.W == 0) return; var v = View; z = Math.Max(Math.Min(0.05, FitZoom), Math.Min(32, z)); double ix = center.X + (p.X - v.Width / 2.0) / zoom, iy = center.Y + (p.Y - v.Height / 2.0) / zoom; zoom = z; fit = false; center = new PointF((float)(ix - (p.X - v.Width / 2.0) / z), (float)(iy - (p.Y - v.Height / 2.0) / z)); Clamp(); sharpen.Stop(); sharpen.Start(); quick = true; Invalidate();
        }
        bool quick; // 확대하는 동안은 있던 것을 늘려 보여 주고, 멈추면 선명하게 다시 만든다
        void Clamp() { var v = View; double hw = v.Width / 2.0 / zoom, hh = v.Height / 2.0 / zoom; center.X = pic.W <= hw * 2 ? pic.W / 2f : (float)Math.Max(hw, Math.Min(pic.W - hw, center.X)); center.Y = pic.H <= hh * 2 ? pic.H / 2f : (float)Math.Max(hh, Math.Min(pic.H - hh, center.Y)); }
        Rectangle Where(Pic p, double z, PointF c) { var v = View; int w = Math.Max(1, (int)Math.Round(p.W * z)), h = Math.Max(1, (int)Math.Round(p.H * z)); return new Rectangle((int)Math.Round(v.Width / 2.0 - c.X * z), (int)Math.Round(v.Height / 2.0 - c.Y * z), w, h); }
        bool Bigger { get { if (pic == null) return false; var r = Where(pic, zoom, center); var v = View; return r.Width > v.Width + 1 || r.Height > v.Height + 1; } }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (loader == null || pic == null || WindowState == FormWindowState.Minimized) return; if (fit) { Fit(); quick = shown != null; sharpen.Stop(); sharpen.Start(); } else Clamp(); Invalidate(); }

        // ---------------- 그리기 ----------------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var v = View; g.Clear(Back); var p = pic ?? hold;
            if (p != null && p.Error != null) TextRenderer.DrawText(g, p.Error, text, v, Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            else if (p != null)
            {
                bool now = p == pic; var r = now ? Where(p, zoom, center) : heldAt; if (now) heldAt = r; g.SetClip(v); if (p.Alpha) Checker(g, Rectangle.Intersect(r, v));
                if (p.Anim != null) { g.InterpolationMode = zoom > 4 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half; p.Anim.Draw(g, r); }
                else { if (now) Ready(r, v); if (shown != null) DrawShown(g, r, p); }
                g.ResetClip();
            }
            else if (path == null) TextRenderer.DrawText(g, "그림을 여기에 끌어다 놓거나 Ctrl+O로 열어 주세요", text, v, Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (info && pic != null && pic.Info.Count > 0) { int y = (int)(12 * s); foreach (var l in pic.Info) { TextRenderer.DrawText(g, l, small, new Point((int)(13 * s), y + 1), Color.Black); TextRenderer.DrawText(g, l, small, new Point((int)(12 * s), y), Fg); y += (int)(19 * s); } }
            if (toast != null) { var z = TextRenderer.MeasureText(toast, text); var r = new RectangleF((v.Width - z.Width - 32 * s) / 2, v.Height - 58 * s - (full && barOn ? BarH : 0), z.Width + 32 * s, 36 * s); g.SmoothingMode = SmoothingMode.AntiAlias; using (var q = Ui.RoundRect(r, 8 * s)) using (var b = new SolidBrush(Color.FromArgb(225, 0x10, 0x10, 0x10))) g.FillPath(b, q); TextRenderer.DrawText(g, toast, text, Rectangle.Round(r), Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
            if (!full || barOn) Bar(g);
        }
        Rectangle heldAt;
        // 지금 배율에 맞는 화면용 비트맵을 준비한다. 크게 확대했으면 보이는 부분만
        void Ready(Rectangle r, Rectangle v)
        {
            if (quick && shown != null) { quick = false; return; } quick = false; var all = new Rectangle(0, 0, pic.W, pic.H); if (zoom >= 4) { if (shown == null || shownZoom != 1 || shownCrop != Need(v)) { shownCrop = Need(v); shown = pic.Scale(shownCrop, shownCrop.Width, shownCrop.Height); shownZoom = 1; } return; } // 많이 확대하면 화소가 네모로 보이게
            if (shown != null && shownZoom == zoom && (shownCrop == all || shownCrop.Contains(Need(v)))) return;
            if (pic.Fit != null && pic.FitFor.Size == r.Size) { shown = pic.Fit; shownCrop = all; shownZoom = zoom; return; }
            if ((long)r.Width * r.Height <= 24000000) { shown = pic.Scale(all, r.Width, r.Height); shownCrop = all; }
            else { var c = Need(v); c.Inflate(c.Width / 4, c.Height / 4); c.Intersect(all); shownCrop = c; shown = pic.Scale(c, Math.Max(1, (int)Math.Round(c.Width * zoom)), Math.Max(1, (int)Math.Round(c.Height * zoom))); }
            shownZoom = zoom;
        }
        Rectangle Need(Rectangle v) { double x = center.X - v.Width / 2.0 / zoom, y = center.Y - v.Height / 2.0 / zoom; var c = Rectangle.FromLTRB((int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Ceiling(x + v.Width / zoom) + 1, (int)Math.Ceiling(y + v.Height / zoom) + 1); c.Intersect(new Rectangle(0, 0, pic.W, pic.H)); return c.Width < 1 || c.Height < 1 ? new Rectangle(0, 0, 1, 1) : c; }
        void DrawShown(Graphics g, Rectangle r, Pic p)
        {
            double kx = r.Width / (double)p.W, ky = r.Height / (double)p.H; int x = r.X + (int)Math.Round(shownCrop.X * kx), y = r.Y + (int)Math.Round(shownCrop.Y * ky), w = shownCrop.Width == p.W ? r.Width : (int)Math.Round(shownCrop.Width * kx), h = shownCrop.Height == p.H ? r.Height : (int)Math.Round(shownCrop.Height * ky);
            g.CompositingMode = p.Alpha ? CompositingMode.SourceOver : CompositingMode.SourceCopy;
            if (Math.Abs(w - shown.Width) <= 1 && Math.Abs(h - shown.Height) <= 1) g.DrawImageUnscaled(shown, x, y); else { g.InterpolationMode = kx >= 4 ? InterpolationMode.NearestNeighbor : InterpolationMode.Low; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(shown, new Rectangle(x, y, w, h), 0, 0, shown.Width, shown.Height, GraphicsUnit.Pixel); }
            g.CompositingMode = CompositingMode.SourceOver;
        }
        static TextureBrush checker;
        static void Checker(Graphics g, Rectangle r) { if (r.Width < 1 || r.Height < 1) return; if (checker == null) { var b = new Bitmap(16, 16); using (var q = Graphics.FromImage(b)) { q.Clear(Color.FromArgb(0xFF, 0xFF, 0xFF)); using (var c = new SolidBrush(Color.FromArgb(0xE4, 0xE4, 0xE4))) { q.FillRectangle(c, 0, 0, 8, 8); q.FillRectangle(c, 8, 8, 8, 8); } } checker = new TextureBrush(b); } g.FillRectangle(checker, r); }

        // ---------------- 아래 막대 ----------------
        class Btn { public string Glyph, Tip; public Action Do; public bool Gap; }
        Btn[] btns; Btn[] Btns { get { return btns ?? (btns = new[] {
            new Btn { Glyph = "\uE76B", Tip = "이전 (←)", Do = () => Go(-1) }, new Btn { Glyph = "\uE76C", Tip = "다음 (→)", Do = () => Go(1) },
            new Btn { Glyph = "\uE7A7", Tip = "왼쪽으로 90도 돌려 저장 (L)", Do = () => Turn(3), Gap = true }, new Btn { Glyph = "\uE7A6", Tip = "오른쪽으로 90도 돌려 저장 (R)", Do = () => Turn(1) },
            new Btn { Glyph = "\uE71F", Tip = "축소 (-)", Do = () => ZoomTo(zoom / 1.25, Mid), Gap = true }, new Btn { Glyph = "\uE8A3", Tip = "확대 (+)", Do = () => ZoomTo(zoom * 1.25, Mid) }, new Btn { Glyph = "\uE9A6", Tip = "창에 맞춤 / 원래 크기 (F)", Do = ToggleFit },
            new Btn { Glyph = "\uE74D", Tip = "휴지통으로 (Delete)", Do = Trash, Gap = true }, new Btn { Glyph = "\uE740", Tip = "전체 화면 (Enter)", Do = Full } }); } }
        Point Mid { get { return new Point(View.Width / 2, View.Height / 2); } }
        Rectangle BtnAt(int i) { int z = (int)(36 * s), total = 0, x = 0; for (int k = 0; k < Btns.Length; k++) { if (Btns[k].Gap) total += (int)(14 * s); if (k == i) x = total; total += z; } return new Rectangle((ClientSize.Width - total) / 2 + x, ClientSize.Height - BarH + (BarH - z) / 2, z, z); }
        Pressing touch; Pressing Touch { get { return touch ?? (touch = new Pressing(this, () => Invalidate(new Rectangle(0, ClientSize.Height - BarH, ClientSize.Width, BarH)))); } }
        void Bar(Graphics g)
        {
            var r = new Rectangle(0, ClientSize.Height - BarH, ClientSize.Width, BarH); using (var b = new SolidBrush(BarColor)) g.FillRectangle(b, r); g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < Btns.Length; i++) { var q = BtnAt(i); float px = Touch.At(i); if (hot == i || px > 0) using (var pth = Ui.RoundRect(Pressing.Shrink(q, px, s), 6 * s)) using (var b = new SolidBrush(Ui.Mix(Color.FromArgb(0x42, 0x42, 0x42), Color.FromArgb(0x5C, 0x5C, 0x5C), px))) g.FillPath(b, pth); TextRenderer.DrawText(g, Btns[i].Glyph, icon, q, Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }
            int side = BtnAt(0).X - (int)(20 * s); if (side < 80 * s || pic == null || pic.W == 0) return; var f = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, (at >= 0 ? at + 1 + " / " + files.Count + "   " : "") + Math.Round(zoom * 100) + "%", small, new Rectangle((int)(14 * s), r.Y, side, BarH), Dim, f);
            string sz = pic.Size < 1 << 20 ? pic.Size / 1024 + "KB" : (pic.Size / 1048576.0).ToString("0.0") + "MB"; TextRenderer.DrawText(g, pic.W + " × " + pic.H + "   " + sz + "   " + pic.Format, small, new Rectangle(ClientSize.Width - side - (int)(14 * s), r.Y, side, BarH), Dim, f | TextFormatFlags.Right);
        }
        int Hit(Point p) { if (full && !barOn) return -1; for (int i = 0; i < Btns.Length; i++) if (BtnAt(i).Contains(p)) return i; return -1; }
        bool OnBar(Point p) { return (!full || barOn) && p.Y >= ClientSize.Height - BarH; }

        // ---------------- 동작 ----------------
        void ToggleFit() { if (pic == null) return; if (fit && Math.Abs(zoom - 1) > 0.001) { ZoomTo(1, Mid); fit = false; } else { Fit(); shown = null; Invalidate(); } }
        void Full() { full = !full; if (full) { before = WindowState; WindowState = FormWindowState.Normal; restore = Bounds; FormBorderStyle = FormBorderStyle.None; Bounds = Screen.FromControl(this).Bounds; barOn = false; } else { FormBorderStyle = FormBorderStyle.Sizable; Bounds = restore; WindowState = before; barOn = true; Cursor = Cursors.Default; } if (fit) Fit(); Invalidate(); }
        Rectangle restore;
        void Trash()
        {
            if (path == null || !File.Exists(path)) return; string f = path; if (MessageBox.Show(this, Path.GetFileName(f) + "\n\n이 그림을 휴지통으로 보낼까요?", "ViewDeck", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            turns = 0; saveTimer.Stop(); saver.Wait(); // 지울 그림은 저장할 필요가 없다
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch (OperationCanceledException) { return; } catch (Exception) { Toast("지우지 못했어요"); return; }
            loader.Forget(f); int i = at; files.RemoveAll(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase)); if (files.Count == 0) { path = null; pic = hold = null; shown = null; at = -1; anim.Stop(); Title(); Toast("휴지통으로 보냈어요"); return; } at = Math.Min(Math.Max(0, i), files.Count - 1); Show2(files[at]); Toast("휴지통으로 보냈어요");
        }
        void CopyIt() { if (pic == null || path == null) return; try { var d = new DataObject(); d.SetFileDropList(new System.Collections.Specialized.StringCollection { path }); if (pic.Src != null) { bool al = pic.Alpha; var b = pic.Scale(new Rectangle(0, 0, pic.W, pic.H), pic.W, pic.H); var o = new Bitmap(b.Width, b.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(o)) { g.Clear(Color.White); g.DrawImageUnscaled(b, 0, 0); } d.SetImage(o); } Clipboard.SetDataObject(d, true); Toast("복사했어요"); } catch (Exception) { Toast("복사하지 못했어요"); } }
        void OpenDialog() { using (var d = new OpenFileDialog { Filter = "그림|*." + string.Join(";*.", ViewShell.Extensions) + "|모든 파일|*.*", InitialDirectory = dir ?? "" }) if (d.ShowDialog(this) == DialogResult.OK) Open(d.FileName); }
        void Folder() { if (path != null) try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch (Exception) { } }
        void Slide() { if (slide.Enabled) { slide.Stop(); Toast("슬라이드 쇼를 멈췄어요"); } else { slide.Start(); Toast("3초마다 넘겨요. S를 누르면 멈춰요"); } }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            switch (k)
            {
                case Keys.Right: case Keys.PageDown: case Keys.Space: case Keys.Down: Go(1); return true; case Keys.Left: case Keys.PageUp: case Keys.Back: case Keys.Up: Go(-1); return true;
                case Keys.Home: if (files.Count > 0) { at = 0; step = 1; Show2(files[0]); } return true; case Keys.End: if (files.Count > 0) { at = files.Count - 1; step = -1; Show2(files[at]); } return true;
                case Keys.R: Turn(1); return true; case Keys.L: case Keys.R | Keys.Shift: Turn(3); return true;
                case Keys.Oemplus: case Keys.Add: case Keys.Oemplus | Keys.Shift: case Keys.Oemplus | Keys.Control: case Keys.Add | Keys.Control: ZoomTo(zoom * 1.25, Mid); return true; case Keys.OemMinus: case Keys.Subtract: case Keys.OemMinus | Keys.Control: case Keys.Subtract | Keys.Control: ZoomTo(zoom / 1.25, Mid); return true;
                case Keys.F: ToggleFit(); return true; case Keys.D0: case Keys.D0 | Keys.Control: Fit(); shown = null; Invalidate(); return true; case Keys.D1: ZoomTo(1, Mid); return true;
                case Keys.Enter: case Keys.F11: Full(); return true; case Keys.Escape: if (full) Full(); else Close(); return true;
                case Keys.Delete: Trash(); return true; case Keys.C | Keys.Control: CopyIt(); return true; case Keys.O | Keys.Control: OpenDialog(); return true; case Keys.E | Keys.Control: Folder(); return true; case Keys.S: Slide(); return true;
                case Keys.I: info = !info; Invalidate(); return true;
            }
            return base.ProcessCmdKey(ref m, k);
        }
        int wheel;
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            wheel += e.Delta; int n = wheel / 120; if (n == 0) return; wheel -= n * 120; if ((ModifierKeys & Keys.Control) != 0) ZoomTo(zoom * Math.Pow(1.2, n), e.Location); else Go(n > 0 ? -1 : 1);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.XButton1) { Go(-1); return; } if (e.Button == MouseButtons.XButton2) { Go(1); return; } if (e.Button == MouseButtons.Right && !OnBar(e.Location)) { Menu2(e.Location); return; } if (e.Button != MouseButtons.Left) return;
            int h = Hit(e.Location); if (h >= 0) { Touch.Down(h); return; } if (OnBar(e.Location) || !Bigger) return; dragging = true; drag = e.Location; dragCenter = center; Cursor = Cursors.SizeAll;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging) { center = new PointF((float)(dragCenter.X - (e.X - drag.X) / zoom), (float)(dragCenter.Y - (e.Y - drag.Y) / zoom)); Clamp(); Invalidate(View); return; }
            if (full) { bool b = e.Y >= ClientSize.Height - BarH * 2; if (b != barOn) { barOn = b; Invalidate(); } }
            int h = Hit(e.Location); Touch.Move(h); if (h != hot) { hot = h; tip.SetToolTip(this, h < 0 ? null : Btns[h].Tip); Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(new Rectangle(0, ClientSize.Height - BarH, ClientSize.Width, BarH)); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { if (dragging) { dragging = false; Cursor = Cursors.Default; } int h = Hit(e.Location); if (e.Button == MouseButtons.Left && Touch.Up(h) && h >= 0) Btns[h].Do(); }
        protected override void OnMouseLeave(EventArgs e) { if (hot >= 0) { hot = -1; Invalidate(); } }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (e.Button != MouseButtons.Left || OnBar(e.Location)) return; dragging = false; if (full) Full(); else WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }
        void Menu2(Point p)
        {
            var m = new SoftMenu(); Action<string, string, Action> a = (t, k, d) => { var i = new ToolStripMenuItem(t, null, delegate { d(); }) { ShortcutKeyDisplayString = k }; m.Items.Add(i); };
            a("오른쪽으로 90도 돌려 저장", "R", () => Turn(1)); a("왼쪽으로 90도 돌려 저장", "L", () => Turn(3)); m.Items.Add("-"); a("창에 맞춤", "0", () => { Fit(); shown = null; Invalidate(); }); a("원래 크기", "1", () => ZoomTo(1, Mid)); a("전체 화면", "Enter", Full); a(slide.Enabled ? "슬라이드 쇼 멈추기" : "슬라이드 쇼", "S", Slide); a(info ? "사진 정보 숨기기" : "사진 정보 보이기", "I", () => { info = !info; Invalidate(); });
            m.Items.Add("-"); a("복사", "Ctrl+C", CopyIt); a("폴더 열기", "Ctrl+E", Folder); a("다른 그림 열기…", "Ctrl+O", OpenDialog); m.Items.Add("-"); a("휴지통으로", "Delete", Trash); m.Closed += delegate { BeginInvoke((Action)(() => m.Dispose())); }; m.Show(this, p);
        }
        protected override void OnFormClosing(FormClosingEventArgs e) { Flush(); SavePlace(); base.OnFormClosing(e); }
        protected override void OnFormClosed(FormClosedEventArgs e) { Hide(); saver.Wait(); loader.Stop(); base.OnFormClosed(e); }
    }
}
