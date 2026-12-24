// ZipDeck 화면: 압축 파일 보기 창, 진행 창, 압축 옵션 창
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SGCtoys
{
    // 화면이 있는 압축·풀기 작업
    static class ZipTasks
    {
        // mode: smart(내용이 하나면 여기, 여럿이면 새 폴더), here, sub. dir가 null이면 압축 파일이 있는 폴더. pick: 고른 항목만(null = 전부)
        public static bool Extract(IList<string> files, string mode, string dir, string password, string charset = null)
        {
            // 분할 압축의 조각을 여러 개 골랐으면 한 번만
            var once = new List<string>(); foreach (var f in files) { string v = f; try { v = ZipVolumes.First(f); } catch (ZipError) { } if (!once.Contains(v)) once.Add(v); }
            files = once;
            return ZipProgress.Run(null, "압축 풀기", (job, ui) =>
            {
                foreach (var f in files)
                {
                    job.Password = password; job.Charset = charset; ui.Title(Path.GetFileName(f));
                    string baseDir = dir ?? LongFile.Parent(f), dst = baseDir;
                    if (mode == "sub" || (mode == "smart" && Roots(ZipEngine.List(f, job)) > 1)) dst = LongFile.Unique(Join(baseDir, Stem(f)));
                    LongFile.CreateDirs(dst);
                    ZipEngine.Extract(f, e => Join(dst, e.Path), job);
                }
            }, 800, "다 풀었어요"); // 금방 끝나도 진행 창이 눈에 보이게
        }

        public static bool Compress(IList<string> items, string output, string format, int level, string password)
        {
            return ZipProgress.Run(null, "압축하기", (job, ui) =>
            {
                job.Password = password; ui.Title(Path.GetFileName(output));
                ZipEngine.Create(output, items, format, level, job);
            });
        }

        static int Roots(List<ZipEntry> l)
        {
            var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in l) if (e.Path.Length > 0) s.Add(e.Path.Split('\\')[0]);
            return s.Count;
        }

        public static string Join(string d, string n) { return d.TrimEnd('\\') + "\\" + n; }

        public static string Stem(string f)
        {
            string n = Path.GetFileName(ZipVolumes.Base(f));
            foreach (var x in new[] { ".tar.gz", ".tar.bz2", ".tar.xz", ".tar.zst" }) if (n.EndsWith(x, StringComparison.OrdinalIgnoreCase)) return n.Substring(0, n.Length - x.Length);
            string s = Path.GetFileNameWithoutExtension(n).TrimEnd(' ', '.');
            return s.Length > 0 && s != n ? s : n + "_풀기";
        }

        // 하나면 그 이름, 여럿이면 들어 있는 폴더 이름
        public static string DefaultName(IList<string> items, string ext)
        {
            string dir = LongFile.Parent(items[0]) ?? items[0];
            string n = items.Count > 1 ? Path.GetFileName(dir) : LongFile.IsDir(items[0]) ? Path.GetFileName(items[0]) : Path.GetFileNameWithoutExtension(items[0]);
            if (string.IsNullOrEmpty(n)) n = "압축";
            return LongFile.Unique(Join(dir, n + "." + ext));
        }

        public static string PickFolder(IWin32Window owner, string start)
        {
            using (var d = new OpenFileDialog { Title = "풀 폴더 고르기 (폴더 안으로 들어가서 '열기')", InitialDirectory = start, CheckFileExists = false, ValidateNames = false, FileName = "이 폴더에 풀기" })
                return d.ShowDialog(owner) == DialogResult.OK ? Path.GetDirectoryName(d.FileName) : null;
        }
    }

    class ZipProgress : Form
    {
        readonly Label title, file; readonly ProgressBar bar; readonly ZipJob job = new ZipJob();
        string curFile = ""; double cur; Exception error; ZipConflict? all; bool finished; volatile Stopwatch seen; // seen: 창이 뜬 뒤 지난 시간

        public void Title(string t) { try { BeginInvoke((Action)(() => title.Text = t)); } catch { } }

        // 끝까지 됐으면 true. 작업은 뒤에서 돌고, 0.3초 안에 끝나면 창을 보이지 않는다
        // show: 창을 항상 띄우고 최소 이만큼(ms) 보여 준다 (0 = 금방 끝나면 안 보임), done: 끝났을 때 보일 글
        public static bool Run(IWin32Window owner, string what, Action<ZipJob, ZipProgress> work, int show = 0, string done = "")
        {
            using (var f = new ZipProgress(what, owner != null))
            {
                var h = f.Handle;
                var t = new Thread(() => { try { work(f.job, f); if (show > 0) { f.curFile = done; f.cur = 1; while (f.seen == null) Thread.Sleep(10); int left = Math.Max(350, show - (int)f.seen.ElapsedMilliseconds); Thread.Sleep(left); } } catch (Exception e) { f.error = e; } f.finished = true; try { f.BeginInvoke((Action)f.Close); } catch { } }) { IsBackground = true };
                t.SetApartmentState(ApartmentState.STA); t.Start();
                if (!t.Join(show > 0 ? 0 : 300) || !f.finished) f.ShowDialog(owner);
                t.Join();
                if (f.error is ZipCanceled) return false;
                if (f.error != null) { MessageBox.Show(owner, f.error.Message, "ZipDeck", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
                if (f.job.Problems.Count > 0)
                {
                    var p = f.job.Problems; string s = string.Join("\n", p.GetRange(0, Math.Min(10, p.Count)).ToArray()) + (p.Count > 10 ? "\n… 외 " + (p.Count - 10) + "개" : "");
                    MessageBox.Show(owner, "나머지는 끝났지만 이 항목은 빠졌어요.\n\n" + s, "ZipDeck", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return true;
            }
        }

        ZipProgress(string what, bool owned)
        {
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Text = what + " - ZipDeck"; Font = new Font("Segoe UI", 10f); BackColor = Ui.Window; Icon = Ui.MakeAppIcon(true, 32);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; ShowInTaskbar = !owned;
            StartPosition = owned ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen; ClientSize = new Size(460, 150);
            title = new Label { Location = new Point(18, 14), Size = new Size(424, 22), AutoEllipsis = true, Font = new Font("Segoe UI Semibold", 10.5f), ForeColor = Ui.Text, UseMnemonic = false };
            bar = new ProgressBar { Location = new Point(18, 44), Size = new Size(424, 14), Maximum = 1000 };
            file = new Label { Location = new Point(18, 66), Size = new Size(424, 20), AutoEllipsis = true, Font = new Font("Segoe UI", 9f), ForeColor = Ui.SubText, UseMnemonic = false };
            var c = new Button { Text = "취소", Location = new Point(352, 104), Size = new Size(90, 30), FlatStyle = FlatStyle.System };
            c.Click += delegate { job.Cancel = true; c.Enabled = false; file.Text = "멈추는 중…"; };
            Controls.AddRange(new Control[] { title, bar, file, c }); CancelButton = c;
            job.Progress = (f, p) => { curFile = f; cur = p; };
            job.AskPassword = (f, wrong) => Ask(() => ZipPassword.Ask(this, Path.GetFileName(f), wrong));
            job.AskConflict = p => { if (all == null) { ZipConflict r = ZipConflict.Skip; bool every = false; Ask<object>(() => { r = ZipConflictDialog.Ask(this, p, out every, job); return null; }); if (!every) return r; all = r; } return all.Value; };
            var t = new System.Windows.Forms.Timer { Interval = 60 };
            t.Tick += delegate { if (job.Cancel) return; int v = (int)(Math.Max(0, Math.Min(1, cur)) * 1000); if (v != bar.Value) { if (v == 1000) { bar.Maximum = 1001; bar.Value = 1001; bar.Value = 1000; bar.Maximum = 1000; } else bar.Value = v; } /* 내려가는 값은 애니메이션 없이 바로 그려져서 끝까지 찬 막대가 보인다 */ file.Text = curFile; };
            t.Start(); Disposed += delegate { t.Dispose(); };
            FormClosing += (s, e) => { if (!finished) { e.Cancel = true; job.Cancel = true; } };
        }

        // 작업 스레드에서 화면에 묻기. 창이 아직 안 떴으면 뜰 때까지 기다렸다가
        T Ask<T>(Func<T> f) { while (!Visible) Thread.Sleep(20); return (T)Invoke(f); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); seen = Stopwatch.StartNew(); if (finished) Close(); else if (Owner == null) Activate(); }
    }

    class ZipPassword : Form
    {
        public static string Ask(IWin32Window owner, string name, bool wrong)
        {
            using (var f = new ZipPassword(name, wrong)) return f.ShowDialog(owner) == DialogResult.OK ? f.box.Text : null;
        }
        readonly TextBox box;
        ZipPassword(string name, bool wrong)
        {
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Text = "암호 입력"; Font = new Font("Segoe UI", 10f); BackColor = Ui.Window; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(380, 142);
            var l = new Label { Text = wrong ? "암호가 맞지 않아요. 다시 입력해 주세요." : name + "에 암호가 걸려 있어요.", Location = new Point(16, 14), Size = new Size(348, 22), AutoEllipsis = true, UseMnemonic = false, ForeColor = wrong ? Color.FromArgb(0xC4, 0x2B, 0x1C) : Ui.Text };
            box = new TextBox { Location = new Point(16, 42), Width = 348, UseSystemPasswordChar = true };
            var show = new CheckBox { Text = "암호 보기", Location = new Point(16, 74), AutoSize = true }; show.CheckedChanged += delegate { box.UseSystemPasswordChar = !show.Checked; };
            var ok = new Button { Text = "확인", Location = new Point(188, 100), Size = new Size(84, 30), DialogResult = DialogResult.OK, FlatStyle = FlatStyle.System };
            var no = new Button { Text = "취소", Location = new Point(280, 100), Size = new Size(84, 30), DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.System };
            Controls.AddRange(new Control[] { box, show, ok, no, l }); AcceptButton = ok; CancelButton = no;
        }
    }

    class ZipConflictDialog : Form
    {
        ZipConflict r = ZipConflict.Skip; bool chosen;
        public static ZipConflict Ask(IWin32Window owner, string path, out bool every, ZipJob job)
        {
            using (var f = new ZipConflictDialog(path)) { f.ShowDialog(owner); if (!f.chosen) job.Cancel = true; every = f.box.Checked; return f.r; }
        }
        readonly CheckBox box;
        ZipConflictDialog(string path)
        {
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Text = "같은 이름의 파일이 있어요"; Font = new Font("Segoe UI", 10f); BackColor = Ui.Window; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(440, 136);
            Controls.Add(new Label { Text = Path.GetFileName(path), Location = new Point(16, 16), Size = new Size(408, 22), AutoEllipsis = true, UseMnemonic = false });
            box = new CheckBox { Text = "나머지도 똑같이", Location = new Point(16, 46), AutoSize = true, Checked = true }; Controls.Add(box);
            int x = 16;
            foreach (var o in new[] { new { T = "둘 다 보관", R = ZipConflict.KeepBoth }, new { T = "덮어쓰기", R = ZipConflict.Overwrite }, new { T = "건너뛰기", R = ZipConflict.Skip } })
            {
                var v = o.R; var b = new Button { Text = o.T, Location = new Point(x, 88), Size = new Size(96, 30), FlatStyle = FlatStyle.System };
                b.Click += delegate { r = v; chosen = true; Close(); }; Controls.Add(b); x += 104; if (v == ZipConflict.KeepBoth) AcceptButton = b;
            }
            var c = new Button { Text = "취소", Location = new Point(x, 88), Size = new Size(96, 30), FlatStyle = FlatStyle.System, DialogResult = DialogResult.Cancel }; Controls.Add(c); CancelButton = c;
        }
    }

    class ZipCreateDialog : EditDialog
    {
        readonly TextBox name, pw; readonly ComboBox format, level; readonly string dir;
        public string Output { get; private set; }
        public string Format { get { return (string)format.SelectedItem; } }
        public int Level { get { return new[] { 1, 6, 9 }[level.SelectedIndex]; } }
        public string Password { get { return Format == "zip" && pw.Text.Length > 0 ? pw.Text : null; } }

        public ZipCreateDialog(IList<string> items) : base("압축하기 - ZipDeck")
        {
            string first = ZipTasks.DefaultName(items, "zip"); dir = LongFile.Parent(first);
            ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen; Icon = Ui.MakeAppIcon(true, 32);
            name = AddRow("파일 이름", new TextBox { Width = 320, Text = Path.GetFileNameWithoutExtension(first) }, "저장 위치: " + dir);
            format = AddRow("형식", new ComboBox { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList }); format.Items.AddRange(new object[] { "zip", "7z", "tar.gz" }); format.SelectedIndex = 0;
            level = AddRow("압축 정도", new ComboBox { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList }); level.Items.AddRange(new object[] { "빠르게", "보통", "작게" }); level.SelectedIndex = 1;
            pw = AddRow("암호 (선택)", new TextBox { Width = 320, UseSystemPasswordChar = true }, "zip만 가능, AES-256. Windows 탐색기로는 못 풀고 반디집·7-Zip·ZipDeck으로 풀 수 있어요.");
            var show = AddRow("", new CheckBox { Text = "암호 보기", AutoSize = true }); show.CheckedChanged += delegate { pw.UseSystemPasswordChar = !show.Checked; };
            format.SelectedIndexChanged += delegate { pw.Enabled = Format == "zip"; };
            ((Button)AcceptButton).Text = "압축";
        }

        protected override string Validate2()
        {
            string n = name.Text.Trim();
            if (n.Length == 0) return "파일 이름을 적어 주세요.";
            if (n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "파일 이름에 쓸 수 없는 글자가 있어요.";
            Output = LongFile.Unique(ZipTasks.Join(dir, n + "." + Format)); return null;
        }
    }

    // 압축 파일 보기: 폴더처럼 둘러보고, 더블클릭해 열고, 밖으로 끌어내 푼다
    class ZipWindow : Form
    {
        class Node { public string Name; public ZipEntry E; public bool Dir = true; public Node Up; public long Size; public readonly Dictionary<string, Node> Kids = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase); }

        readonly string file; readonly ListView list; readonly Label where, status; readonly ImageList icons = new ImageList { ColorDepth = ColorDepth.Depth32Bit };
        readonly List<Control> actions = new List<Control>();
        Node root = new Node(), cur; string password, charset; int sortCol; bool sortDesc; string temp;

        public ZipWindow(string file)
        {
            this.file = file;
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Text = Path.GetFileName(file) + " - ZipDeck"; try { string x = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(); string ic = ZipShell.IconFile(x); Icon = new Icon(File.Exists(ic) ? ic : ZipShell.IconFile("zip")); } catch { Icon = Ui.MakeAppIcon(true, 32); } Font = new Font("Segoe UI", 10f); BackColor = Ui.Window;
            ClientSize = new Size(860, 540); MinimumSize = new Size(520, 320); StartPosition = FormStartPosition.CenterScreen; KeyPreview = true;
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(10, 8, 10, 4), WrapContents = false };
            Act(top, "알아서 풀기", () => { if (ZipTasks.Extract(new[] { file }, "smart", null, password, charset)) Close(); });
            Act(top, "위치 골라서 풀기…", () => { string d = ZipTasks.PickFolder(this, LongFile.Parent(file)); if (d != null) ZipTasks.Extract(new[] { file }, "here", d, password, charset); });
            Act(top, "고른 것만 풀기…", () => { var s = Selected(); if (s.Count == 0) { status.Text = "먼저 아래에서 파일을 골라 주세요."; return; } string d = ZipTasks.PickFolder(this, LongFile.Parent(file)); if (d != null) ExtractTo(s, d); });
            var lang = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210, Margin = new Padding(8, 3, 0, 0), DropDownHeight = 260 };
            lang.Items.Add("파일 이름 언어: 자동"); foreach (var l in ZipNames.Languages) lang.Items.Add(l[1]); lang.SelectedIndex = 0; top.Controls.Add(lang); actions.Add(lang); lang.Enabled = false;
            lang.SelectedIndexChanged += delegate { charset = lang.SelectedIndex == 0 ? null : ZipNames.Languages[lang.SelectedIndex - 1][0]; Load2(); }; // 바꾸면 바로 이름을 다시 읽어 보여 준다
            where = new Label { Dock = DockStyle.Top, Height = 28, Padding = new Padding(14, 4, 14, 0), ForeColor = Ui.SubText, AutoEllipsis = true, UseMnemonic = false };
            status = new Label { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(14, 6, 14, 0), ForeColor = Ui.SubText, AutoEllipsis = true, UseMnemonic = false };
            list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, BorderStyle = BorderStyle.None, SmallImageList = icons, HideSelection = false, AllowDrop = true };
            list.Columns.Add("이름", 430); list.Columns.Add("크기", 110, HorizontalAlignment.Right); list.Columns.Add("수정한 날짜", 170); list.Columns.Add("종류", 110);
            icons.ImageSize = SystemInformation.SmallIconSize;
            Controls.Add(list); Controls.Add(where); Controls.Add(top); Controls.Add(status);
            list.DoubleClick += delegate { OpenSelected(); };
            list.ItemDrag += delegate { DragOut(); };
            list.ColumnClick += (s, e) => { if (sortCol == e.Column) sortDesc = !sortDesc; else { sortCol = e.Column; sortDesc = false; } Fill(); };
            list.SelectedIndexChanged += delegate { ShowStatus(); };
            list.DragEnter += (s, e) => { if (!dragging && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            list.DragDrop += (s, e) => { foreach (var p in (string[])e.Data.GetData(DataFormats.FileDrop)) if (!LongFile.IsDir(p)) Process.Start(Application.ExecutablePath, "--zip open \"" + p + "\""); };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.KeyCode == Keys.Enter && list.Focused) OpenSelected();
                else if (e.KeyCode == Keys.Back || (e.Alt && e.KeyCode == Keys.Up)) { if (cur != null && cur.Up != null) Go(cur.Up); }
                else if (e.Control && e.KeyCode == Keys.A) foreach (ListViewItem i in list.Items) i.Selected = i.Tag != null && i.Text != "..";
                else return;
                e.Handled = e.SuppressKeyPress = true;
            };
            FormClosed += delegate { if (temp != null) try { Directory.Delete(temp, true); } catch { } }; // 아직 열려 있는 파일은 남고, 하루 뒤 정리
            Shown += delegate { Activate(); CleanOld(); Load2(); };
        }

        void Act(Control bar, string text, Action a)
        {
            var b = new Button { Text = text, AutoSize = true, Height = 30, FlatStyle = FlatStyle.System, Enabled = false, Margin = new Padding(0, 0, 8, 0) };
            b.Click += delegate { a(); }; bar.Controls.Add(b); actions.Add(b);
        }

        void Load2()
        {
            status.Text = "여는 중…"; List<ZipEntry> l = null; string pw = null;
            if (!ZipProgress.Run(this, "여는 중", (job, ui) => { ui.Title(Path.GetFileName(file)); job.Password = password; job.Charset = charset; l = ZipEngine.List(file, job); pw = job.Password; })) { Close(); return; }
            password = pw; root = new Node(); cur = null;
            foreach (var e in l)
            {
                if (e.Path.Length == 0) continue;
                var n = root; string[] p = e.Path.Split('\\');
                for (int i = 0; i < p.Length; i++)
                {
                    Node k; bool leaf = i == p.Length - 1;
                    if (!n.Kids.TryGetValue(p[i], out k)) n.Kids[p[i]] = k = new Node { Name = p[i], Up = n };
                    if (leaf) { k.E = e; k.Dir = e.IsDir || k.Kids.Count > 0; if (!e.IsDir && e.Size > 0) for (var u = k; u != null; u = u.Up) u.Size += e.Size; }
                    n = k; if (!leaf) n.Dir = true;
                }
            }
            foreach (var a in actions) a.Enabled = true;
            Go(root); list.Focus();
        }

        void Go(Node n)
        {
            var from = cur; cur = n; Fill();
            foreach (ListViewItem i in list.Items) if (i.Tag == from && from != null && i.Text != "..") { i.Selected = i.Focused = true; i.EnsureVisible(); }
        }

        void Fill()
        {
            if (cur == null) return;
            string p = ""; for (var u = cur; u.Up != null; u = u.Up) p = "\\" + u.Name + p;
            where.Text = Path.GetFileName(file) + p;
            var k = new List<Node>(cur.Kids.Values);
            k.Sort((a, b) =>
            {
                if (a.Dir != b.Dir) return a.Dir ? -1 : 1;
                int c = sortCol == 1 ? a.Size.CompareTo(b.Size) : sortCol == 2 ? Nullable.Compare(T(a), T(b)) : sortCol == 3 ? string.Compare(Kind(a), Kind(b), StringComparison.CurrentCultureIgnoreCase) : 0;
                if (c == 0) c = StrCmpLogicalW(a.Name, b.Name);
                return sortDesc ? -c : c;
            });
            var items = new List<ListViewItem>();
            if (cur.Up != null) items.Add(new ListViewItem(new[] { "..", "", "", "" }, IconKey(null)) { Tag = cur.Up });
            foreach (var n in k)
                items.Add(new ListViewItem(new[] { n.Name + (n.E != null && n.E.Encrypted ? " *" : ""), n.Dir ? "" : n.E.Size < 0 ? "?" : Bytes(n.Size), T(n) == null ? "" : T(n).Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), Kind(n) }, IconKey(n)) { Tag = n });
            list.BeginUpdate(); list.Items.Clear(); list.Items.AddRange(items.ToArray()); list.EndUpdate();
            ShowStatus();
        }
        static DateTime? T(Node n) { return n.E == null ? null : n.E.Time; }
        static string Kind(Node n) { string x = Path.GetExtension(n.Name); return n.Dir ? "폴더" : x.Length > 1 ? x.Substring(1).ToUpperInvariant() + " 파일" : "파일"; }
        static string Bytes(long b) { return b < 1024 ? b + " B" : b < 1 << 20 ? (b / 1024.0).ToString("0.#") + " KB" : b < 1 << 30 ? (b / 1048576.0).ToString("0.#") + " MB" : (b / 1073741824.0).ToString("0.##") + " GB"; }

        void ShowStatus()
        {
            var s = Selected(); long sz = 0; foreach (var n in s) sz += n.Size;
            status.Text = s.Count > 0 ? s.Count + "개 고름 · " + Bytes(sz) : cur == null ? "" : cur.Kids.Count + "개 항목 · 전체 " + Bytes(root.Size);
        }

        string IconKey(Node n)
        {
            string x = n == null || n.Dir ? "<dir>" : Path.GetExtension(n.Name).ToLowerInvariant();
            if (!icons.Images.ContainsKey(x))
            {
                var i = new SHFILEINFO(); SHGetFileInfoW("a" + (x == "<dir>" ? "" : x), x == "<dir>" ? 16u : 128u, ref i, Marshal.SizeOf(typeof(SHFILEINFO)), 0x111 /*ICON|SMALL|USEFILEATTRIBUTES*/);
                if (i.icon == IntPtr.Zero) return null;
                using (var ic = Icon.FromHandle(i.icon)) icons.Images.Add(x, ic.ToBitmap()); DestroyIcon(i.icon);
            }
            return x;
        }

        List<Node> Selected() { var l = new List<Node>(); foreach (ListViewItem i in list.SelectedItems) if (i.Text != ".." && i.Tag != null) l.Add((Node)i.Tag); return l; }

        void OpenSelected()
        {
            if (list.SelectedItems.Count == 0) return;
            var n = (Node)list.SelectedItems[0].Tag;
            if (n.Dir) { Go(n); return; }
            string d = Temp();
            if (ExtractTo(new List<Node> { n }, d))
                try { Process.Start(new ProcessStartInfo(ZipTasks.Join(d, n.Name)) { UseShellExecute = true, WorkingDirectory = d }); } catch (Exception e) { status.Text = "열 수 없어요: " + e.Message; }
        }

        bool dragging;
        void DragOut()
        {
            var s = Selected(); if (s.Count == 0) return;
            string d = Path.Combine(TempRoot, "drag-" + Guid.NewGuid().ToString("N")); // 탐색기가 창을 닫은 뒤에도 복사 중일 수 있어 하루 뒤에 정리
            Directory.CreateDirectory(d);
            if (!ExtractTo(s, d)) return;
            var p = new List<string>(); foreach (var n in s) if (LongFile.Exists(ZipTasks.Join(d, n.Name))) p.Add(ZipTasks.Join(d, n.Name));
            dragging = true; try { DoDragDrop(new DataObject(DataFormats.FileDrop, p.ToArray()), DragDropEffects.Copy); } finally { dragging = false; }
        }

        // 고른 항목(폴더면 안의 것까지)을 지금 보는 폴더 기준 경로로 푼다
        bool ExtractTo(List<Node> sel, string dir)
        {
            string pre = ""; for (var u = cur; u.Up != null; u = u.Up) pre = u.Name + "\\" + pre;
            var want = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var n in sel) want.Add(n.Name);
            string pw = password;
            bool ok = ZipProgress.Run(this, "압축 풀기", (job, ui) =>
            {
                ui.Title(Path.GetFileName(file)); job.Password = pw; job.Charset = charset;
                ZipEngine.Extract(file, e =>
                {
                    if (!e.Path.StartsWith(pre, StringComparison.OrdinalIgnoreCase) || e.Path.Length <= pre.Length) return null;
                    string rel = e.Path.Substring(pre.Length);
                    return want.Contains(rel.Split('\\')[0]) ? ZipTasks.Join(dir, rel) : null;
                }, job);
                pw = job.Password;
            });
            if (ok) { password = pw; status.Text = sel.Count + "개를 풀었어요"; }
            return ok;
        }

        static string TempRoot { get { return Path.Combine(Path.GetTempPath(), "SGCtoys-zip-view"); } }
        string Temp() { if (temp == null) temp = Path.Combine(TempRoot, "open-" + Guid.NewGuid().ToString("N")); string d = Path.Combine(temp, Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(d); return d; }
        static void CleanOld()
        {
            ThreadPool.QueueUserWorkItem(_ => { try { foreach (var d in Directory.GetDirectories(TempRoot)) if (Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddDays(-1)) try { Directory.Delete(d, true); } catch { } } catch { } });
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SHFILEINFO { public IntPtr icon; public int idx; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(string p, uint attr, ref SHFILEINFO i, int size, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
    }
}
