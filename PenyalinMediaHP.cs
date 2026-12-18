using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItem { }

// Urutan metode harus sama dengan vtable Windows.
[ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IFileOperation {
    uint Advise(IntPtr sink);
    void Unadvise(uint cookie);
    void SetOperationFlags(uint flags);
    void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string m);
    void SetProgressDialog(IntPtr d);
    void SetProperties(IntPtr p);
    void SetOwnerWindow(IntPtr h);
    void ApplyPropertiesToItem(IShellItem i);
    void ApplyPropertiesToItems(IntPtr items);
    void RenameItem(IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
    void RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string name);
    void MoveItem(IShellItem i, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
    void MoveItems(IntPtr items, IShellItem dest);
    void CopyItem(IShellItem i, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
    void CopyItems(IntPtr items, IShellItem dest);
    void DeleteItem(IShellItem i, IntPtr sink);
    void DeleteItems(IntPtr items);
    void NewItem(IShellItem dest, uint attr, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IntPtr sink);
    void PerformOperations();
    [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
}

class Media {
    public object Item; public string Remote; public string Name; public string Folder; public bool Video; public long Size;
    public DateTime When; // DateTime.MinValue = tanggal tidak diketahui
    public string Date { get { return When == DateTime.MinValue ? "" : When.ToString("yyyy-MM-dd HH:mm"); } }
}
class FailItem { public Media M; public string Target; public string Err; }
class Device {
    public string Name; public object Item; public string Serial; public bool Adb;
    public override string ToString() { return Name; }
}

// ===== Warna & kontrol bertema gelap =====
static class Theme {
    public static readonly Color Bg = Color.FromArgb(18, 19, 24);
    public static readonly Color Card = Color.FromArgb(27, 29, 36);
    public static readonly Color Field = Color.FromArgb(36, 39, 49);
    public static readonly Color Line = Color.FromArgb(48, 52, 66);
    public static readonly Color Text = Color.FromArgb(232, 234, 240);
    public static readonly Color Muted = Color.FromArgb(150, 156, 175);
    public static readonly Color Accent = Color.FromArgb(91, 140, 255);
    public static readonly Color Accent2 = Color.FromArgb(160, 107, 255);
    public static readonly Color Good = Color.FromArgb(61, 214, 140);
    public static readonly Color Bad = Color.FromArgb(255, 92, 108);

    public static GraphicsPath Round(RectangleF r, float rad) {
        var p = new GraphicsPath(); float d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    public static Color Mix(Color a, Color b, float t) {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
}

// Tombol membulat. Accent = gradasi biru-ungu, selain itu tombol abu gelap.
class Pill : Button {
    public bool Accent, Danger; bool hover, down;
    public Pill(string text, bool accent) {
        Text = text; Accent = accent; AutoSize = true; Cursor = Cursors.Hand; Margin = new Padding(4);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    public override Size GetPreferredSize(Size proposed) {
        var s = TextRenderer.MeasureText(Text, Font);
        return new Size(s.Width + (int)(Font.Height * 1.6f), s.Height + (int)(Font.Height * 0.9f));
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float lift = !Enabled ? 0 : down ? -0.08f : hover ? 0.12f : 0;
        using (var path = Theme.Round(r, Math.Min(Height / 2f - 1, 10))) {
            if (!Enabled) using (var b = new SolidBrush(Theme.Field)) g.FillPath(b, path);
            else if (Accent) {
                Color a = Theme.Accent, c = Theme.Accent2;
                if (lift > 0) { a = Theme.Mix(a, Color.White, lift); c = Theme.Mix(c, Color.White, lift); }
                if (lift < 0) { a = Theme.Mix(a, Color.Black, -lift); c = Theme.Mix(c, Color.Black, -lift); }
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), a, c, LinearGradientMode.Horizontal)) g.FillPath(b, path);
            } else {
                Color f = Danger ? Color.FromArgb(70, 32, 40) : Theme.Field;
                f = lift >= 0 ? Theme.Mix(f, Color.White, lift * 0.6f) : Theme.Mix(f, Color.Black, -lift);
                using (var b = new SolidBrush(f)) g.FillPath(b, path);
                using (var pen = new Pen(Danger ? Color.FromArgb(120, 50, 60) : Theme.Line)) g.DrawPath(pen, path);
            }
        }
        Color fore = !Enabled ? Theme.Muted : Danger ? Theme.Bad : Accent ? Color.White : Theme.Text;
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}

// Bilah progres tipis bergradasi (ProgressBar bawaan Windows tidak bisa diwarnai).
class Meter : Control {
    int val, max = 1, phase; bool marquee;
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 30 };
    public Meter() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        tick.Tick += delegate { phase = (phase + 6) % 1000; Invalidate(); };
    }
    public int Maximum { get { return max; } set { max = Math.Max(1, value); Invalidate(); } }
    public int Value { get { return val; } set { val = Math.Max(0, Math.Min(max, value)); Invalidate(); } }
    public bool Marquee { get { return marquee; } set { marquee = value; tick.Enabled = value; Invalidate(); } }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
        var track = new RectangleF(0, 0, Width - 1, Height - 1); float rad = Height / 2f - 0.5f;
        using (var p = Theme.Round(track, rad)) using (var b = new SolidBrush(Theme.Field)) g.FillPath(b, p);
        RectangleF fill;
        if (marquee) { float w = Width * 0.25f; fill = new RectangleF((Width + w) * phase / 1000f - w, 0, w, Height - 1); }
        else { if (val == 0) return; fill = new RectangleF(0, 0, Math.Max(Height, (Width - 1) * (float)val / max), Height - 1); }
        g.SetClip(track);
        using (var p = Theme.Round(fill, rad))
        using (var b = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), Theme.Accent, Theme.Accent2, LinearGradientMode.Horizontal))
            g.FillPath(b, p);
    }
}

class MainForm : Form {
    [DllImport("shell32.dll")] static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object o, out IntPtr pidl);
    [DllImport("shell32.dll")] static extern int SHCreateItemFromIDList(IntPtr pidl, ref Guid iid, out IShellItem item);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid iid, out IShellItem item);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static readonly HashSet<string> Photos = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        ".jpg",".jpeg",".png",".gif",".bmp",".webp",".heic",".heif",".dng",".tif",".tiff",".cr2",".nef",".arw" };
    static readonly HashSet<string> Videos = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        ".mp4",".mov",".3gp",".mkv",".avi",".webm",".m4v",".mts",".wmv",".mpg",".mpeg" };

    ComboBox cbDevice = new ComboBox(), cbFilter = new ComboBox(), cbDate = new ComboBox(), cbLayout = new ComboBox();
    Pill btnRefresh = new Pill("Segarkan", false), btnScan = new Pill("Pindai HP", true), btnAdb = new Pill("Siapkan ADB", false),
         btnAll = new Pill("Pilih semua", false), btnNone = new Pill("Kosongkan", false),
         btnDest = new Pill("Ganti folder", false), btnOpen = new Pill("Buka folder", false),
         btnCopy = new Pill("Salin ke laptop", true), btnStop = new Pill("Berhenti", false);
    TextBox txtSearch = new TextBox();
    Label lblDest = new Label(), lblSel = new Label(), lblSelSub = new Label(), lblDevice = new Label();
    CheckBox chkHide = new CheckBox();
    ListView list = new ListView();
    Meter bar = new Meter();
    Label status = new Label();
    string dest;
    List<Media> all = new List<Media>();
    HashSet<Media> selected = new HashSet<Media>();
    HashSet<Media> onPc = new HashSet<Media>();
    bool filling, busy;
    int sortCol = 3; bool sortDesc = true; // awalnya: terbaru di atas
    string scannedSerial;
    volatile bool stop;
    string adbPath;
    readonly List<Process> procs = new List<Process>();
    // Satu transfer pada satu waktu untuk mengurangi tekanan baca pada penyimpanan HP.
    const int AdbParallel = 1;
    const string AdbRoot = "/storage/emulated/0";
    int unreadable;
    readonly System.Windows.Forms.Timer searchDelay = new System.Windows.Forms.Timer { Interval = 250 };
    readonly System.Windows.Forms.Timer plugDelay = new System.Windows.Forms.Timer { Interval = 1500 };
    // Semua objek COM hidup di satu thread STA ini agar jendela tetap responsif.
    BlockingCollection<Action> jobs = new BlockingCollection<Action>();

    MainForm() {
        Text = "Penyalin Foto & Video HP";
        Font = new Font("Segoe UI", 10f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1080, 740);
        MinimumSize = new Size(960, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg; ForeColor = Theme.Text;
        Padding = new Padding(18, 10, 18, 12);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        // --- Kepala ---
        var head = new Panel { Dock = DockStyle.Top, Height = 66 };
        var title = new Label { Text = "Penyalin Foto & Video HP", AutoSize = true, Font = new Font("Segoe UI Semibold", 17f), Location = new Point(0, 4), UseMnemonic = false };
        var sub = new Label { Text = "Salin foto dan video dari HP ke laptop. File asli di HP tidak pernah dihapus.", AutoSize = true, ForeColor = Theme.Muted, Location = new Point(2, 40) };
        head.Controls.Add(title); head.Controls.Add(sub);

        // --- Langkah 1: HP ---
        var step1 = Row();
        Dark(cbDevice, 360); cbDevice.Margin = new Padding(4, 8, 4, 4);
        lblDevice.AutoSize = true; lblDevice.ForeColor = Theme.Muted; lblDevice.Margin = new Padding(8, 12, 4, 4);
        btnAdb.Visible = false;
        step1.Controls.AddRange(new Control[] { Step("1", "HP"), cbDevice, btnRefresh, btnScan, btnAdb, lblDevice });

        // --- Langkah 2: pilih file ---
        var step2 = Row();
        txtSearch.Width = 220; txtSearch.BorderStyle = BorderStyle.FixedSingle; txtSearch.BackColor = Theme.Field; txtSearch.ForeColor = Theme.Text;
        txtSearch.Margin = new Padding(4, 9, 4, 4);
        Dark(cbFilter, 150); cbFilter.Items.AddRange(new object[] { "Foto & video", "Foto saja", "Video saja" }); cbFilter.SelectedIndex = 0;
        Dark(cbDate, 175); cbDate.Items.AddRange(new object[] { "Semua tanggal", "Hari ini", "7 hari terakhir", "30 hari terakhir", "Tahun ini" }); cbDate.SelectedIndex = 0;
        foreach (var c in new Control[] { cbFilter, cbDate }) c.Margin = new Padding(4, 8, 4, 4);
        chkHide.Text = "Sembunyikan yang sudah ada di laptop"; chkHide.AutoSize = true; chkHide.FlatStyle = FlatStyle.Flat;
        chkHide.ForeColor = Theme.Text; chkHide.Margin = new Padding(12, 11, 4, 4);
        step2.Controls.AddRange(new Control[] { Step("2", "Pilih"), txtSearch, cbFilter, cbDate });
        var step2b = Row();
        var indent = Step("", ""); indent.Text = "";
        step2b.Controls.AddRange(new Control[] { indent, btnAll, btnNone, chkHide });

        // --- Daftar ---
        var listWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Theme.Line };
        list.Dock = DockStyle.Fill; list.View = View.Details; list.CheckBoxes = true; list.FullRowSelect = true;
        list.BorderStyle = BorderStyle.None; list.BackColor = Theme.Card; list.ForeColor = Theme.Text;
        float k; using (var g = CreateGraphics()) k = g.DpiX / 96f; // lebar kolom tidak ikut diskalakan otomatis
        list.Columns.Add("Nama file", (int)(270 * k)); list.Columns.Add("Jenis", (int)(70 * k));
        list.Columns.Add("Ukuran", (int)(90 * k), HorizontalAlignment.Right); list.Columns.Add("Tanggal", (int)(140 * k));
        list.Columns.Add("Di laptop", (int)(110 * k)); list.Columns.Add("Folder di HP", (int)(260 * k));
        // Kepala kolom digambar sendiri agar ikut gelap; baris tetap digambar Windows.
        list.OwnerDraw = true;
        list.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { e.DrawDefault = true; };
        list.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; };
        list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e) {
            using (var b = new SolidBrush(Theme.Field)) e.Graphics.FillRectangle(b, e.Bounds);
            using (var p = new Pen(Theme.Line)) {
                e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                e.Graphics.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top + 6, e.Bounds.Right - 1, e.Bounds.Bottom - 7);
            }
            var r = Rectangle.Inflate(e.Bounds, -8, 0);
            var align = e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
            TextRenderer.DrawText(e.Graphics, e.Header.Text, list.Font, r, e.ColumnIndex == sortCol ? Theme.Text : Theme.Muted,
                align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        };
        // Kolom terakhir mengisi sisa lebar supaya tidak ada sisa kepala kolom berwarna terang.
        list.Resize += delegate { StretchLastColumn(); };
        list.ColumnWidthChanged += delegate(object s, ColumnWidthChangedEventArgs e) { if (e.ColumnIndex < list.Columns.Count - 1) StretchLastColumn(); };
        listWrap.Controls.Add(list);

        // --- Langkah 3: simpan & salin ---
        var foot = new Panel { Dock = DockStyle.Bottom, Height = 124, Padding = new Padding(0, 10, 0, 0) };
        var destRow = Row(); destRow.AutoSize = false; destRow.Height = 50; destRow.WrapContents = false;
        lblDest.AutoSize = false; lblDest.Size = new Size(300, 26); lblDest.AutoEllipsis = true; lblDest.TextAlign = ContentAlignment.MiddleLeft;
        lblDest.ForeColor = Theme.Text; lblDest.Margin = new Padding(4, 8, 6, 4);
        Dark(cbLayout, 235); cbLayout.Margin = new Padding(4, 8, 4, 4);
        cbLayout.Items.AddRange(new object[] { "Susun sesuai folder HP", "Susun per bulan", "Semua dalam satu folder" }); cbLayout.SelectedIndex = 0;
        destRow.Controls.AddRange(new Control[] { Step("3", "Simpan ke"), lblDest, btnDest, cbLayout, btnOpen });
        var goRow = new Panel { Dock = DockStyle.Fill };
        lblSel.AutoSize = true; lblSel.Font = new Font("Segoe UI Semibold", 15f); lblSel.Location = new Point(4, 6);
        lblSelSub.AutoSize = true; lblSelSub.ForeColor = Theme.Muted; lblSelSub.Location = new Point(6, 38);
        var goBtns = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        btnCopy.Font = new Font("Segoe UI Semibold", 11f); btnStop.Danger = true; btnStop.Enabled = false;
        btnCopy.Margin = new Padding(4, 8, 0, 4); btnStop.Margin = new Padding(4, 10, 6, 4);
        goBtns.Controls.Add(btnStop); goBtns.Controls.Add(btnCopy);
        goRow.Controls.Add(goBtns); goRow.Controls.Add(lblSel); goRow.Controls.Add(lblSelSub);
        foot.Controls.Add(goRow); foot.Controls.Add(destRow);

        bar.Dock = DockStyle.Bottom; bar.Height = 6;
        status.Dock = DockStyle.Bottom; status.Height = 30; status.TextAlign = ContentAlignment.MiddleLeft; status.ForeColor = Theme.Muted;
        // Urutan Add menentukan susunan dock: yang terakhir ditambahkan menempel paling luar.
        Controls.Add(listWrap); Controls.Add(Gap(8)); Controls.Add(step2b); Controls.Add(step2); Controls.Add(step1); Controls.Add(head);
        Controls.Add(foot); Controls.Add(Gap(6)); Controls.Add(bar); Controls.Add(status);

        // --- Setelan yang diingat ---
        dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Dari HP");
        try {
            var s = File.ReadAllLines(SettingsFile());
            if (s.Length > 0 && s[0].Trim().Length > 0) dest = s[0].Trim();
            int lay; if (s.Length > 1 && int.TryParse(s[1], out lay) && lay >= 0 && lay < cbLayout.Items.Count) cbLayout.SelectedIndex = lay;
        } catch { }
        lblDest.Text = dest;

        btnRefresh.Click += delegate { LoadDevices(); };
        btnScan.Click += delegate { Scan(); };
        btnAll.Click += delegate { CheckAll(true); };
        btnNone.Click += delegate { CheckAll(false); };
        btnCopy.Click += delegate { Copy(); };
        btnAdb.Click += delegate { SetupAdb(); };
        btnOpen.Click += delegate { OpenFolder(dest); };
        btnStop.Click += delegate { stop = true; status.Text = "Menghentikan..."; KillProcs(); };
        btnDest.Click += delegate {
            using (var d = new FolderBrowserDialog { SelectedPath = Directory.Exists(dest) ? dest : "" })
                if (d.ShowDialog(this) == DialogResult.OK) { dest = d.SelectedPath; lblDest.Text = dest; SaveSettings(); RefreshOnPc(); Fill(); }
        };
        cbLayout.SelectedIndexChanged += delegate { SaveSettings(); RefreshOnPc(); Fill(); };
        cbFilter.SelectedIndexChanged += delegate { Fill(); };
        cbDate.SelectedIndexChanged += delegate { Fill(); };
        chkHide.CheckedChanged += delegate { Fill(); };
        txtSearch.TextChanged += delegate { searchDelay.Stop(); searchDelay.Start(); };
        searchDelay.Tick += delegate { searchDelay.Stop(); Fill(); };
        plugDelay.Tick += delegate { plugDelay.Stop(); if (!busy) LoadDevices(); };
        list.ColumnClick += delegate(object s, ColumnClickEventArgs e) {
            if (sortCol == e.Column) sortDesc = !sortDesc; else { sortCol = e.Column; sortDesc = e.Column == 2 || e.Column == 3; }
            Fill();
        };
        list.ItemChecked += delegate(object s, ItemCheckedEventArgs e) {
            if (filling) return;
            var m = (Media)e.Item.Tag;
            if (e.Item.Checked) selected.Add(m); else selected.Remove(m);
            Summary();
        };
        FormClosing += delegate(object s, FormClosingEventArgs e) {
            if (busy && MessageBox.Show(this, "Proses masih berjalan. Tetap keluar?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes)
                e.Cancel = true;
        };

        var worker = new Thread(delegate() {
            foreach (var job in jobs.GetConsumingEnumerable()) {
                try { job(); }
                catch (Exception ex) {
                    var msg = ex.Message;
                    UI(delegate { SetBusy(false); status.Text = "Gagal."; MessageBox.Show(this, "Terjadi kesalahan:\n" + msg, Text); });
                }
            }
        });
        worker.SetApartmentState(ApartmentState.STA); worker.IsBackground = true; worker.Start();
        Shown += delegate { Fill(); LoadDevices(); };
#if DEMO
        // Hanya untuk mengecek tampilan tanpa HP: csc /define:DEMO ...
        Shown += delegate {
            dest = Path.Combine(Path.GetTempPath(), "PenyalinMediaHP-demo"); lblDest.Text = dest; // jangan sentuh folder asli
            var rnd = new Random(1);
            string[] dirs = { "DCIM\\Camera", "Pictures\\Screenshots", "WhatsApp\\Media\\WhatsApp Images", "Movies" };
            for (int i = 0; i < 40; i++) {
                bool v = i % 4 == 3;
                all.Add(new Media { Remote = "/x", Name = (v ? "VID_" : "IMG_") + "202612" + (10 + i % 9) + "_" + (100000 + i * 731) + (v ? ".mp4" : ".jpg"),
                    Folder = dirs[i % 4], Video = v, Size = v ? rnd.Next(20, 400) << 20 : rnd.Next(800, 6000) << 10, When = DateTime.Now.AddHours(-i * 9) });
            }
            for (int i = 0; i < 14; i++) selected.Add(all[i]);
            onPc.Add(all[20]); onPc.Add(all[21]);
            Fill();
            if (Environment.GetEnvironmentVariable("DEMO_LAPORAN") != null)
                BeginInvoke((Action)delegate { Report(12, 2, new List<string> { "DCIM\\Camera\\VID_1.mp4\r\n      Di HP : /x\r\n      Sebab : I/O error" }, 0, dest, new List<string>(), TimeSpan.FromSeconds(83)); });
        };
#endif
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int on = 1;
        try { DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { } // bilah judul gelap (Windows 10 20H1+/11)
        try {
            SetWindowTheme(list.Handle, "DarkMode_Explorer", null);
            IntPtr header = SendMessage(list.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero); // LVM_GETHEADER
            SetWindowTheme(header, "DarkMode_ItemsView", null);
            foreach (var cb in new[] { cbDevice, cbFilter, cbDate, cbLayout }) SetWindowTheme(cb.Handle, "DarkMode_CFD", null);
            SendMessage(txtSearch.Handle, 0x1501, (IntPtr)1, "Cari nama atau folder..."); // EM_SETCUEBANNER
        } catch { }
    }

    // HP dicolok/dicabut: segarkan daftar HP otomatis.
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x219 && plugDelay != null && (m.WParam == (IntPtr)7 || m.WParam == (IntPtr)0x8000 || m.WParam == (IntPtr)0x8004)) { plugDelay.Stop(); plugDelay.Start(); }
        base.WndProc(ref m);
    }

    static FlowLayoutPanel Row() {
        return new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 2, 0, 2) };
    }
    void StretchLastColumn() {
        int n = list.Columns.Count, used = 0;
        for (int i = 0; i < n - 1; i++) used += list.Columns[i].Width;
        int w = list.ClientSize.Width - used - 1;
        // Scrollbar tegak kadang belum terhitung di ClientSize tepat setelah daftar diisi.
        if (list.ClientSize.Width == list.Width && list.Items.Count > 0
            && list.GetItemRect(list.Items.Count - 1).Bottom > list.ClientSize.Height) w -= SystemInformation.VerticalScrollBarWidth;
        if (w > 80 && list.Columns[n - 1].Width != w) list.Columns[n - 1].Width = w;
    }
    static Control Gap(int h) { return new Panel { Dock = DockStyle.Top, Height = h }; }
    static Label Step(string n, string text) {
        return new Label { Text = n + "  " + text, AutoSize = true, ForeColor = Theme.Accent, Font = new Font("Segoe UI Semibold", 10.5f),
            Margin = new Padding(0, 11, 8, 4), MinimumSize = new Size(96, 0) };
    }
    static void Dark(ComboBox cb, int width) {
        cb.DropDownStyle = ComboBoxStyle.DropDownList; cb.Width = width;
        cb.BackColor = Theme.Field; cb.ForeColor = Theme.Text;
        // Digambar sendiri: kotak bawaan Windows tetap putih di beberapa versi.
        cb.DrawMode = DrawMode.OwnerDrawFixed; cb.ItemHeight = cb.Font.Height + 8;
        cb.DrawItem += delegate(object s, DrawItemEventArgs e) {
            bool hot = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var b = new SolidBrush(hot ? Theme.Mix(Theme.Field, Theme.Accent, 0.45f) : Theme.Field)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, cb.Items[e.Index].ToString(), cb.Font, Rectangle.Inflate(e.Bounds, -4, 0), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        };
    }
    void UI(Action a) { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); }

    static string SettingsFile() { return Path.Combine(AdbHome(), "setelan.txt"); }
    void SaveSettings() {
        try { Directory.CreateDirectory(AdbHome()); File.WriteAllLines(SettingsFile(), new[] { dest, cbLayout.SelectedIndex.ToString() }); } catch { }
    }
    static void OpenFolder(string dir) {
        try { Directory.CreateDirectory(dir); Process.Start("explorer.exe", Q(dir)); } catch { }
    }

    void SetBusy(bool b) {
        busy = b;
        foreach (Control c in new Control[] { cbDevice, cbFilter, cbDate, cbLayout, txtSearch, chkHide, btnRefresh, btnScan, btnAll, btnNone, btnDest, btnCopy, btnAdb, list })
            c.Enabled = !b;
        btnStop.Enabled = b;
        if (!b) { bar.Marquee = false; bar.Value = 0; Summary(); }
    }

    static dynamic NewShell() { return Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); }

    void LoadDevices() {
        SetBusy(true); status.Text = "Mencari HP...";
        jobs.Add(delegate {
            var found = new List<Device>();
            string hint = null;
            adbPath = FindAdb();
            if (adbPath != null) {
                try {
                    // start-server dijalankan tanpa redirect agar proses daemon tidak menahan pipe.
                    using (var sp = Process.Start(new ProcessStartInfo(adbPath, "start-server") { UseShellExecute = false, CreateNoWindow = true }))
                        sp.WaitForExit(20000);
                    string outp;
                    using (var p = StartAdb("devices -l", true, false)) { outp = p.StandardOutput.ReadToEnd(); p.WaitForExit(10000); }
                    foreach (string raw in outp.Split('\n')) {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("List of") || line.StartsWith("*")) continue;
                        string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        string state = parts.Length > 1 ? parts[1] : "";
                        if (state == "device") {
                            string model = "";
                            foreach (string part in parts) if (part.StartsWith("model:")) model = part.Substring(6).Replace('_', ' ');
                            found.Add(new Device { Name = (model.Length > 0 ? model : parts[0]) + "  ·  cepat (USB debugging)", Serial = parts[0], Adb = true });
                        } else if (state == "unauthorized")
                            hint = "HP terdeteksi tapi belum diizinkan: lihat layar HP, tap \"Izinkan\" pada popup USB debugging. Daftar HP akan segar sendiri.";
                    }
                } catch { }
            }
            try {
                var removable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var d in DriveInfo.GetDrives())
                    if (d.DriveType == DriveType.Removable && d.IsReady) removable.Add(d.Name);
                dynamic computer = NewShell().NameSpace(17); // "This PC"
                foreach (dynamic it in computer.Items()) {
                    string path = it.Path, name = it.Name;
                    // HP (MTP/PTP) tidak punya huruf drive; path-nya memuat \\?\
                    if (path.Contains(@"\\?\") || removable.Contains(path)) found.Add(new Device { Name = name + "  ·  lambat (Transfer file)", Item = (object)it });
                }
            } catch { }
            bool anyAdb = found.Exists(delegate(Device d) { return d.Adb; });
            UI(delegate {
                var prev = cbDevice.SelectedItem as Device;
                cbDevice.Items.Clear(); cbDevice.Items.AddRange(found.ToArray());
                int keep = prev == null ? -1 : found.FindIndex(delegate(Device d) { return d.Name == prev.Name; });
                if (keep >= 0) cbDevice.SelectedIndex = keep; else if (found.Count > 0) cbDevice.SelectedIndex = 0;
                SetBusy(false);
                btnAdb.Visible = adbPath == null;
                lblDevice.Text = found.Count == 0 ? "Belum ada HP" : found.Count + " HP terdeteksi";
                if (anyAdb) status.Text = "HP siap. Klik \"Pindai HP\".";
                else if (adbPath == null) status.Text = "Mode cepat butuh ADB: klik \"Siapkan ADB\". " + (found.Count > 0 ? "(Sementara bisa pakai mode lambat.)" : "");
                else if (hint != null) status.Text = hint;
                else status.Text = found.Count > 0
                    ? "Hanya mode lambat yang terdeteksi. Untuk mode cepat aktifkan USB debugging di HP."
                    : "HP belum terdeteksi. Buka kunci HP, sambungkan USB, aktifkan USB debugging atau mode \"Transfer file\".";
            });
        });
    }

    // ===== ADB =====
    static string AdbHome() {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PenyalinMediaHP");
    }

    static string FindAdb() {
        string b = AppDomain.CurrentDomain.BaseDirectory;
        foreach (string d in new string[] { b, Path.Combine(b, "platform-tools"), Path.Combine(AdbHome(), "platform-tools") }) {
            string f = Path.Combine(d, "adb.exe");
            if (File.Exists(f)) return f;
        }
        foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) {
            try {
                string f = Path.Combine(d.Trim().Trim('"'), "adb.exe");
                if (File.Exists(f)) return f;
            } catch { }
        }
        return null;
    }

    static string Q(string a) {
        if (a.Length > 0 && a.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0) return a;
        var sb = new StringBuilder("\"");
        int bs = 0;
        foreach (char c in a) {
            if (c == '\\') bs++;
            else if (c == '"') { sb.Append('\\', bs * 2 + 1); sb.Append('"'); bs = 0; }
            else { sb.Append('\\', bs); bs = 0; sb.Append(c); }
        }
        sb.Append('\\', bs * 2); sb.Append('"');
        return sb.ToString();
    }

    Process StartAdb(string args, bool redirect, bool track) {
        var psi = new ProcessStartInfo(adbPath, args) { UseShellExecute = false, CreateNoWindow = true };
        if (redirect) {
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8; psi.StandardErrorEncoding = Encoding.UTF8;
        }
        var p = Process.Start(psi);
        if (track) lock (procs) procs.Add(p);
        return p;
    }

    void Untrack(Process p) { lock (procs) procs.Remove(p); }

    void KillProcs() {
        lock (procs) foreach (var p in procs) { try { if (!p.HasExited) p.Kill(); } catch { } }
    }

    void Background(Action a) {
        var t = new Thread(delegate() {
            try { a(); }
            catch (Exception ex) {
                var msg = ex.Message;
                UI(delegate { SetBusy(false); status.Text = "Gagal."; MessageBox.Show(this, "Terjadi kesalahan:\n" + msg, Text); });
            }
        });
        t.IsBackground = true; t.Start();
    }

    void SetupAdb() {
        if (MessageBox.Show(this, "Unduh Android platform-tools (ADB, sekitar 10 MB) resmi dari Google?\nDisimpan di:\n" + AdbHome(),
            Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        SetBusy(true); bar.Marquee = true; status.Text = "Mengunduh ADB...";
        Background(delegate {
            string err = null;
            try {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
                Directory.CreateDirectory(AdbHome());
                string zip = Path.Combine(AdbHome(), "platform-tools.zip");
                using (var wc = new WebClient()) wc.DownloadFile("https://dl.google.com/android/repository/platform-tools-latest-windows.zip", zip);
                string target = Path.Combine(AdbHome(), "platform-tools");
                if (Directory.Exists(target)) Directory.Delete(target, true);
                ZipFile.ExtractToDirectory(zip, AdbHome());
                File.Delete(zip);
            } catch (Exception ex) { err = ex.Message; }
            UI(delegate {
                SetBusy(false);
                if (err != null) { status.Text = "Gagal menyiapkan ADB."; MessageBox.Show(this, "Gagal menyiapkan ADB:\n" + err, Text); return; }
                MessageBox.Show(this, "ADB siap.\n\nDi HP: Pengaturan > Tentang ponsel > ketuk \"Nomor build\" 7x, lalu Opsi pengembang > aktifkan \"USB debugging\". Sambungkan USB dan tap \"Izinkan\" di HP.", Text);
                LoadDevices();
            });
        });
    }

    void ScanAdb(Device dev) {
        Background(delegate {
            var result = new List<Media>();
            unreadable = 0;
            var names = new List<string>();
            foreach (string e in Photos) names.Add("-iname '*" + e + "'");
            foreach (string e in Videos) names.Add("-iname '*" + e + "'");
            // Satu perintah find+stat di dalam HP: jauh lebih cepat daripada menelusuri via MTP.
            string cmd = "find " + AdbRoot + " -type f ! -path '*/.*' ! -path '" + AdbRoot + "/Android/data/*' ! -path '" + AdbRoot + "/Android/obb/*' \\( "
                + string.Join(" -o ", names.ToArray()) + " \\) -exec stat -c '%s|%Y|%n' {} +";
            var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            int count = 0;
            using (var p = StartAdb("-s " + Q(dev.Serial) + " shell -T " + Q(cmd), true, true)) {
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (!string.IsNullOrEmpty(e.Data)) Interlocked.Increment(ref unreadable); };
                p.BeginErrorReadLine();
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null) {
                    int a = line.IndexOf('|'); int b = a < 0 ? -1 : line.IndexOf('|', a + 1);
                    if (b < 0) continue;
                    long size, sec;
                    if (!long.TryParse(line.Substring(0, a), out size) || !long.TryParse(line.Substring(a + 1, b - a - 1), out sec)) continue;
                    string path = line.Substring(b + 1).TrimEnd('\r');
                    int slash = path.LastIndexOf('/');
                    if (slash < 0) continue;
                    string name = Safe(path.Substring(slash + 1));
                    string ext = Path.GetExtension(name);
                    bool video = Videos.Contains(ext);
                    if (!video && !Photos.Contains(ext)) continue;
                    string dir = path.Substring(0, slash);
                    dir = dir.Length > AdbRoot.Length ? dir.Substring(AdbRoot.Length).Trim('/') : "";
                    var segs = dir.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < segs.Length; i++) segs[i] = Safe(segs[i]);
                    DateTime when = DateTime.MinValue;
                    try { when = epoch.AddSeconds(sec).ToLocalTime(); } catch { }
                    result.Add(new Media { Remote = path, Name = name, Folder = string.Join("\\", segs), Video = video, Size = size, When = when });
                    if (++count % 300 == 0) { int c = count; UI(delegate { if (busy && !stop) status.Text = "Memindai (" + c + " file)..."; }); }
                    if (stop) break;
                }
                if (stop) { try { if (!p.HasExited) p.Kill(); } catch { } }
                p.WaitForExit(5000);
                Untrack(p);
            }
            ScanDone(result, stop, unreadable, " pesan galat dari HP diabaikan.", "Pastikan USB debugging diizinkan di HP.");
        });
    }

    void ScanDone(List<Media> result, bool halted, int bad, string badText, string emptyHint) {
        UI(delegate {
            all = result; SetBusy(false); RefreshOnPc(); Fill();
            string note = (halted ? " (dihentikan, daftar belum lengkap)" : "") + (bad > 0 ? " " + bad + badText : "");
            status.Text = result.Count == 0 && !halted
                ? "Tidak ada foto/video terbaca. " + emptyHint + note
                : "Ditemukan " + result.Count + " file. Centang yang mau disalin, atau klik \"Pilih semua\"." + note;
        });
    }

    static string CleanErr(string e) {
        if (string.IsNullOrEmpty(e)) return "gagal membaca file dari HP";
        string first = null;
        foreach (string raw in e.Split('\n')) {
            string l = raw.Trim();
            if (l.Length == 0 || Regex.IsMatch(l, @"^\[\s*\d+%\]")) continue;
            first = l; break;
        }
        if (first == null) first = e.Trim();
        if (e.IndexOf("I/O error", StringComparison.OrdinalIgnoreCase) >= 0)
            return "ADB/Android gagal membaca data file (I/O error); ini belum membuktikan file sepenuhnya rusak";
        return first.Length > 200 ? first.Substring(0, 200) : first;
    }

    // Salin 1 file dengan "adb pull". Mengembalikan null bila sukses.
    string PullOne(string serial, Media m, string tmp, string target) {
        string err = null;
        try {
            var errText = new StringBuilder();
            using (var p = StartAdb("-s " + Q(serial) + " pull -a " + Q(m.Remote) + " " + Q(tmp), true, true)) {
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (errText) errText.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (errText) errText.AppendLine(e.Data); };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                p.WaitForExit();
                Untrack(p);
                if (stop) err = "dihentikan";
                else if (p.ExitCode != 0) err = errText.ToString().Trim();
            }
            if (err == null) err = Finish(m, tmp, target);
        } catch (Exception ex) { err = ex.Message; }
        if (err != null) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        return err;
    }

    // Cara cadangan pertama: baca isi file lewat "cat" di HP, bukan "pull".
    string CatOne(string serial, Media m, string tmp, string target) {
        string err = null;
        try {
            var errText = new StringBuilder();
            string cmd = "cat '" + m.Remote.Replace("'", "'\\''") + "'";
            using (var p = StartAdb("-s " + Q(serial) + " shell -T " + Q(cmd), true, true)) {
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (errText) errText.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                    p.StandardOutput.BaseStream.CopyTo(fs);
                p.WaitForExit();
                Untrack(p);
                if (stop) err = "dihentikan";
                else if (p.ExitCode != 0) { err = errText.ToString().Trim(); if (err.Length == 0) err = "I/O error"; }
            }
            if (err == null) err = Finish(m, tmp, target);
        } catch (Exception ex) { err = ex.Message; }
        if (err != null) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        return err;
    }

    // Pemulihan lanjutan: Toybox dd dapat melanjutkan pembacaan setelah read error.
    // conv=sync mengisi blok yang gagal dibaca dengan byte nol agar bagian setelahnya tetap terbaca.
    // Output diberi nama khusus supaya tidak disangka salinan asli yang terjamin utuh.
    string RecoverWithDd(string serial, Media m, string tmp, string target, out string savedPath, out string note) {
        savedPath = null; note = null;
        string err = null;
        try {
            var errText = new StringBuilder();
            string remote = "'" + m.Remote.Replace("'", "'\\''") + "'";
            string cmd = "dd if=" + remote + " bs=512 conv=noerror,sync";
            using (var p = StartAdb("-s " + Q(serial) + " shell -T " + Q(cmd), true, true)) {
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) {
                    if (e.Data != null) lock (errText) errText.AppendLine(e.Data);
                };
                p.BeginErrorReadLine();
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write)) {
                    p.StandardOutput.BaseStream.CopyTo(fs);
                    fs.Flush();
                }
                p.WaitForExit();
                p.WaitForExit(); // pastikan event stderr selesai diproses
                Untrack(p);
                if (stop) err = "dihentikan";
            }
            if (err != null) return err;

            var fi = new FileInfo(tmp);
            if (!fi.Exists || fi.Length == 0) { err = "metode pemulihan tidak menghasilkan data"; return err; }

            long rawLength = fi.Length;
            bool trimmedPadding = false;
            // conv=sync dapat menambahkan padding pada blok terakhir. Pangkas hanya byte
            // ekstra di ujung agar panjang keluaran tidak melebihi ukuran asli.
            if (m.Size > 0 && rawLength > m.Size) {
                using (var trim = new FileStream(tmp, FileMode.Open, FileAccess.Write, FileShare.None))
                    trim.SetLength(m.Size);
                trimmedPadding = true;
            }
            long recoveredLength = new FileInfo(tmp).Length;
            bool sameSize = m.Size > 0 && recoveredLength == m.Size;
            // Panjang yang sama TIDAK membuktikan isi file utuh. Selalu beri nama
            // khusus dan instruksi pemeriksaan, bahkan bila ukurannya cocok.
            string suffix = " (hasil-dd-periksa)";
            string dir = Path.GetDirectoryName(target);
            string stem = Path.GetFileNameWithoutExtension(target);
            string ext = Path.GetExtension(target);
            string candidate = Path.Combine(dir, stem + suffix + ext);
            for (int i = 2; File.Exists(candidate); i++)
                candidate = Path.Combine(dir, stem + suffix + " " + i + ext);

            File.Move(tmp, candidate);
            savedPath = candidate;
            string diagnostic;
            lock (errText) diagnostic = errText.ToString().Trim();
            string sizeNote = sameSize
                ? "panjang keluaran disamakan dengan ukuran sumber"
                : "keluaran " + SizeText(recoveredLength) + ", ukuran sumber " + SizeText(m.Size);
            note = sizeNote
                + (trimmedPadding ? "; padding blok terakhir dd dipangkas" : "")
                + (diagnostic.Length > 0 ? "; dd melaporkan: " + CleanErr(diagnostic) : "")
                + ". Ukuran sama tidak menjamin isi utuh. Coba buka dan periksa hasilnya; simpan file asli di HP.";
            return null;
        } catch (Exception ex) {
            err = ex.Message;
            return err;
        } finally {
            if (err != null) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
    }

    static string Finish(Media m, string tmp, string target) {
        var fi = new FileInfo(tmp);
        if (!fi.Exists) return "tidak tersalin";
        if (m.Size > 0 && fi.Length != m.Size) return "ukuran berbeda (file terpotong, I/O error)";
        File.Move(tmp, target);
        // Samakan tanggal file di laptop dengan tanggal di HP agar urutan di galeri tetap benar.
        if (m.When != DateTime.MinValue) { try { File.SetLastWriteTime(target, m.When); } catch { } }
        return null;
    }

    // Folder tujuan untuk satu file, sesuai pilihan susunan.
    static string DirFor(Media m, string dest, int layout) {
        if (layout == 0) return Path.Combine(dest, m.Folder);
        if (layout == 1) return Path.Combine(dest, m.When == DateTime.MinValue ? "Tanpa tanggal" : m.When.ToString("yyyy-MM"));
        return dest;
    }

    static string Speed(long doneBytes, long totalBytes, Stopwatch sw) {
        double s = sw.Elapsed.TotalSeconds;
        if (s < 2 || doneBytes <= 0) return "";
        double rate = doneBytes / s;
        double left = Math.Max(0, totalBytes - doneBytes) / rate;
        string eta = left < 60 ? (int)left + " dtk" : left < 3600 ? (int)Math.Ceiling(left / 60) + " mnt" : (int)(left / 3600) + " jam " + (int)(left % 3600 / 60) + " mnt";
        return "  ·  " + SizeText((long)rate) + "/dtk  ·  sisa ±" + eta;
    }

    void CopyAdb(List<Media> items, string dest, int layout, string serial) {
        Background(delegate {
            int ok = 0, skipped = 0, done = 0;
            var failed = new List<string>();
            var recovered = new List<string>();
            var failItems = new List<FailItem>();
            // Tentukan nama tujuan lebih dulu (berurutan) agar tidak bentrok antar-pekerja.
            var plan = new List<KeyValuePair<Media, string>>();
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long totalBytes = 0, doneBytes = 0;
            foreach (var m in items) {
                try {
                    string dir = DirFor(m, dest, layout);
                    Directory.CreateDirectory(dir);
                    string name = m.Name; bool exists = false;
                    for (int i = 2; ; i++) {
                        string full = Path.Combine(dir, name);
                        bool on = File.Exists(full);
                        if (!on && !reserved.Contains(full)) break;
                        if (on && m.Size > 0 && new FileInfo(full).Length == m.Size) { exists = true; break; }
                        name = Path.GetFileNameWithoutExtension(m.Name) + " (" + i + ")" + Path.GetExtension(m.Name);
                    }
                    if (exists) skipped++;
                    else { string full = Path.Combine(dir, name); reserved.Add(full); plan.Add(new KeyValuePair<Media, string>(m, full)); totalBytes += m.Size; }
                } catch (Exception ex) { lock (failed) failed.Add(m.Name + ": " + ex.Message); }
            }
            done = skipped + failed.Count;
            int baseDone = done;
            UI(delegate { if (busy) bar.Value = baseDone; });
            var sw = Stopwatch.StartNew();
            int next = -1, finished = 0;
            var workers = new List<Thread>();
            for (int w = 0; w < AdbParallel; w++) {
                var t = new Thread(delegate() {
                    while (!stop) {
                        int idx = Interlocked.Increment(ref next);
                        if (idx >= plan.Count) break;
                        var m = plan[idx].Key; string target = plan[idx].Value; string tmp = target + ".part";
                        string err = null;
                        // Coba sampai 3x: error I/O dari HP kadang sementara (beban, kabel, HP tidur).
                        for (int attempt = 1; attempt <= 3; attempt++) {
                            err = PullOne(serial, m, tmp, target);
                            if (err == null || err == "dihentikan") break;
                            Thread.Sleep(1500 * attempt);
                        }
                        if (err == "dihentikan") break;
                        if (err == null) Interlocked.Increment(ref ok);
                        else lock (failItems) failItems.Add(new FailItem { M = m, Target = target, Err = err });
                        long db = Interlocked.Add(ref doneBytes, m.Size);
                        int d = Interlocked.Increment(ref finished); string nm = m.Name;
                        string sp = Speed(db, totalBytes, sw);
                        UI(delegate { if (busy) { bar.Value = baseDone + d; if (!stop) status.Text = "Menyalin " + (baseDone + d) + "/" + items.Count + ": " + nm + sp; } });
                    }
                });
                t.IsBackground = true; t.Start(); workers.Add(t);
            }
            foreach (var t in workers) t.Join();
            // Tahap 2: ulangi secara berurutan, lalu coba cat dan pemulihan dd.
            if (failItems.Count > 0 && !stop) {
                int r = 0, tot = failItems.Count;
                foreach (var it2 in failItems.ToArray()) {
                    if (stop) break;
                    r++; var cur = it2; int rr = r;
                    UI(delegate { if (!stop) status.Text = "Mencoba ulang file bermasalah " + rr + "/" + tot + ": " + cur.M.Name; });
                    string tmp2 = cur.Target + ".part";
                    string e2 = PullOne(serial, cur.M, tmp2, cur.Target);
                    if (e2 != null && e2 != "dihentikan") e2 = CatOne(serial, cur.M, tmp2, cur.Target);
                    if (e2 == null) { ok++; failItems.Remove(cur); }
                    else if (e2 != "dihentikan") {
                        string rescuedPath, rescuedNote;
                        string e3 = RecoverWithDd(serial, cur.M, tmp2, cur.Target, out rescuedPath, out rescuedNote);
                        if (e3 == null) {
                            string rel = rescuedPath.StartsWith(dest, StringComparison.OrdinalIgnoreCase) ? rescuedPath.Substring(dest.Length).TrimStart('\\') : rescuedPath;
                            recovered.Add(rel + "\r\n      " + rescuedNote);
                            failItems.Remove(cur);
                        } else cur.Err = e2 + "\r\nPemulihan lanjutan: " + e3;
                    }
                }
            }
            foreach (var f in failItems)
                failed.Add((f.M.Folder.Length > 0 ? f.M.Folder + "\\" : "") + f.M.Name + "\r\n      Di HP : " + f.M.Remote + "\r\n      Sebab : " + CleanErr(f.Err));
            int processed = baseDone + finished;
            Report(ok, skipped, failed, items.Count - processed, dest, recovered, sw.Elapsed);
        });
    }

    void Scan() {
        var dev = cbDevice.SelectedItem as Device;
        if (dev == null) { MessageBox.Show(this, "Belum ada HP yang terdeteksi. Sambungkan HP dengan kabel USB lalu klik Segarkan.", Text); return; }
        all = new List<Media>(); selected.Clear(); onPc.Clear(); Fill();
        stop = false; SetBusy(true); bar.Marquee = true; status.Text = "Memindai...";
        scannedSerial = dev.Adb ? dev.Serial : null;
        if (dev.Adb) { ScanAdb(dev); return; }
        jobs.Add(delegate {
            var result = new List<Media>();
            unreadable = 0;
            dynamic root = dev.Item;
            Walk(root.GetFolder, "", result, 0);
            ScanDone(result, stop, unreadable, " folder/file tidak bisa dibaca.", "Pastikan HP tidak terkunci dan mode \"Transfer file\" aktif.");
        });
    }

    void Walk(dynamic folder, string rel, List<Media> result, int depth) {
        if (folder == null || depth > 12) return;
        UI(delegate { if (busy && !stop) status.Text = "Memindai (" + result.Count + " file): " + rel; });
        foreach (dynamic it in folder.Items()) {
            if (stop) return;
            try {
                string name = it.Name;
                if ((bool)it.IsFolder) {
                    if (name.StartsWith(".") || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                    Walk(it.GetFolder, rel.Length == 0 ? Safe(name) : rel + "\\" + Safe(name), result, depth + 1);
                    continue;
                }
                // Name bisa tanpa ekstensi, jadi ambil nama file aslinya.
                string full = Convert.ToString((object)it.ExtendedProperty("System.FileName"));
                if (!string.IsNullOrEmpty(full)) name = full;
                name = Safe(name);
                string ext = Path.GetExtension(name);
                bool video = Videos.Contains(ext);
                if (!video && !Photos.Contains(ext)) continue;
                long size = 0; DateTime when = DateTime.MinValue;
                try { size = Convert.ToInt64((object)it.ExtendedProperty("System.Size")); } catch { }
                try {
                    object o = it.ExtendedProperty("System.DateModified");
                    if (o is DateTime) when = ((DateTime)o).ToLocalTime();
                } catch { }
                result.Add(new Media { Item = (object)it, Name = name, Folder = rel, Video = video, Size = size, When = when });
            } catch { unreadable++; }
        }
    }

    static string Safe(string name) {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name == "." || name == ".." ? "_" : name;
    }

    // File yang sudah ada di laptop (nama + ukuran sama) di folder tujuan saat ini.
    // ponytail: dicek di thread UI; pindahkan ke thread latar bila HP punya >50 ribu file.
    void RefreshOnPc() {
        onPc.Clear();
        int layout = cbLayout.SelectedIndex;
        foreach (var m in all) {
            try {
                var fi = new FileInfo(Path.Combine(DirFor(m, dest, layout), m.Name));
                if (fi.Exists && (m.Size <= 0 || fi.Length == m.Size)) onPc.Add(m);
            } catch { }
        }
    }

    int Compare(Media a, Media b) {
        int r;
        switch (sortCol) {
            case 1: r = a.Video.CompareTo(b.Video); break;
            case 2: r = a.Size.CompareTo(b.Size); break;
            case 3: r = a.When.CompareTo(b.When); break;
            case 4: r = onPc.Contains(a).CompareTo(onPc.Contains(b)); break;
            case 5: r = string.Compare(a.Folder, b.Folder, StringComparison.OrdinalIgnoreCase); break;
            default: r = 0; break;
        }
        if (r == 0) r = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        return sortDesc ? -r : r;
    }

    void Fill() {
        filling = true; list.BeginUpdate(); list.Items.Clear();
        int f = cbFilter.SelectedIndex;
        DateTime cutoff = DateTime.MinValue, today = DateTime.Today;
        switch (cbDate.SelectedIndex) {
            case 1: cutoff = today; break;
            case 2: cutoff = today.AddDays(-6); break;
            case 3: cutoff = today.AddDays(-29); break;
            case 4: cutoff = new DateTime(today.Year, 1, 1); break;
        }
        string q = txtSearch.Text.Trim();
        var shown = new List<Media>();
        foreach (var m in all) {
            if ((f == 1 && m.Video) || (f == 2 && !m.Video)) continue;
            if (cutoff != DateTime.MinValue && m.When < cutoff) continue;
            if (chkHide.Checked && onPc.Contains(m)) continue;
            if (q.Length > 0 && m.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && m.Folder.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
            shown.Add(m);
        }
        shown.Sort(Compare);
        var rows = new ListViewItem[shown.Count];
        for (int i = 0; i < shown.Count; i++) {
            var m = shown[i]; bool here = onPc.Contains(m);
            var row = new ListViewItem(new[] { m.Name, m.Video ? "Video" : "Foto", SizeText(m.Size), m.Date, here ? "✓ sudah ada" : "", m.Folder.Length > 0 ? m.Folder : "(utama)" });
            row.Tag = m; row.Checked = selected.Contains(m);
            row.UseItemStyleForSubItems = false;
            foreach (ListViewItem.ListViewSubItem s in row.SubItems) { s.ForeColor = Theme.Text; s.BackColor = Theme.Card; }
            row.SubItems[1].ForeColor = m.Video ? Theme.Accent2 : Theme.Accent;
            row.SubItems[4].ForeColor = Theme.Good;
            row.SubItems[5].ForeColor = Theme.Muted;
            rows[i] = row;
        }
        list.Items.AddRange(rows);
        for (int i = 0; i < list.Columns.Count; i++) {
            string h = list.Columns[i].Text.TrimEnd(' ', '▲', '▼');
            list.Columns[i].Text = i == sortCol ? h + (sortDesc ? " ▼" : " ▲") : h;
        }
        list.EndUpdate(); filling = false; BeginInvoke((Action)StretchLastColumn); Summary();
    }

    void CheckAll(bool on) {
        filling = true; list.BeginUpdate();
        foreach (ListViewItem row in list.Items) {
            row.Checked = on;
            if (on) selected.Add((Media)row.Tag); else selected.Remove((Media)row.Tag);
        }
        list.EndUpdate(); filling = false; Summary();
    }

    // Hanya file yang tercentang DAN tampil sesuai filter yang disalin.
    List<Media> Chosen() {
        var l = new List<Media>();
        foreach (ListViewItem row in list.Items) if (selected.Contains((Media)row.Tag)) l.Add((Media)row.Tag);
        return l;
    }

    void Summary() {
        long total = 0; int photos = 0, videos = 0; var c = Chosen();
        foreach (var m in c) { total += m.Size; if (m.Video) videos++; else photos++; }
        lblSel.Text = c.Count == 0 ? "Belum ada file dipilih" : c.Count + " file dipilih  ·  " + SizeText(total);
        lblSelSub.Text = all.Count == 0 ? "Sambungkan HP lalu klik \"Pindai HP\"."
            : photos + " foto, " + videos + " video dipilih  ·  " + list.Items.Count + " dari " + all.Count + " file tampil";
        if (!busy) btnCopy.Enabled = c.Count > 0;
    }

    static string SizeText(long b) {
        if (b >= 1L << 30) return (b / 1073741824.0).ToString("0.00") + " GB";
        if (b >= 1L << 20) return (b / 1048576.0).ToString("0.0") + " MB";
        return (b / 1024) + " KB";
    }

    void Copy() {
        var items = Chosen();
        if (items.Count == 0) { MessageBox.Show(this, "Centang dulu file yang mau disalin.", Text); return; }
        int layout = cbLayout.SelectedIndex; IntPtr owner = Handle;
        string dest = this.dest;
        // Cek ruang kosong agar penyalinan tidak berhenti di tengah jalan.
        long need = 0; foreach (var m in items) if (!onPc.Contains(m)) need += m.Size;
        try {
            Directory.CreateDirectory(dest);
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dest)));
            if (drive.IsReady && drive.AvailableFreeSpace < need + (200L << 20)
                && MessageBox.Show(this, "Ruang kosong di " + drive.Name + " hanya " + SizeText(drive.AvailableFreeSpace) + ", sedangkan file yang mau disalin sekitar "
                    + SizeText(need) + ".\n\nTetap lanjut? Sebagian file mungkin gagal tersalin.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        } catch (Exception ex) { MessageBox.Show(this, "Folder tujuan tidak bisa dipakai:\n" + ex.Message, Text); return; }
        stop = false; SetBusy(true); bar.Maximum = items.Count; bar.Value = 0;
        // Pakai HP yang tadi dipindai, bukan pilihan di kotak HP yang mungkin sudah berubah.
        if (items[0].Remote != null) { CopyAdb(items, dest, layout, scannedSerial); return; }
        jobs.Add(delegate {
            int ok = 0, skipped = 0, done = 0;
            var failed = new List<string>();
            var sw = Stopwatch.StartNew();
            long totalBytes = 0, doneBytes = 0; foreach (var m in items) totalBytes += m.Size;
            foreach (var m in items) {
                if (stop) break;
                int n = done + 1; var cur = m; string sp = Speed(doneBytes, totalBytes, sw);
                UI(delegate { if (!stop) status.Text = "Menyalin " + n + "/" + items.Count + ": " + cur.Name + sp; });
                try {
                    string dir = DirFor(m, dest, layout);
                    Directory.CreateDirectory(dir);
                    string name = m.Name; bool exists = false;
                    for (int i = 2; File.Exists(Path.Combine(dir, name)); i++) {
                        if (m.Size > 0 && new FileInfo(Path.Combine(dir, name)).Length == m.Size) { exists = true; break; }
                        name = Path.GetFileNameWithoutExtension(m.Name) + " (" + i + ")" + Path.GetExtension(m.Name);
                    }
                    if (exists) skipped++;
                    else {
                        CopyOne(m.Item, dir, name, owner);
                        var fi = new FileInfo(Path.Combine(dir, name));
                        if (!fi.Exists) failed.Add(m.Name + ": tidak tersalin");
                        else if (m.Size > 0 && fi.Length != m.Size) failed.Add(m.Name + ": ukuran berbeda, periksa filenya");
                        else ok++;
                    }
                } catch (Exception ex) { failed.Add(m.Name + ": " + ex.Message); }
                done++; doneBytes += m.Size; int v = done;
                UI(delegate { if (busy) bar.Value = v; });
            }
            Report(ok, skipped, failed, items.Count - done, dest, new List<string>(), sw.Elapsed);
        });
    }

    void Report(int ok, int skipped, List<string> failed, int pending, string dest, List<string> recovered, TimeSpan took) {
        UI(delegate {
            SetBusy(false); RefreshOnPc(); Fill();
            string time = took.TotalMinutes >= 1 ? (int)took.TotalMinutes + " mnt " + took.Seconds + " dtk" : took.Seconds + " dtk";
            string summary = "Berhasil disalin: " + ok + "\r\nSudah ada (dilewati): " + skipped
                + (recovered.Count > 0 ? "\r\nHasil pemulihan (perlu diperiksa): " + recovered.Count : "")
                + (failed.Count > 0 ? "\r\nBermasalah: " + failed.Count : "")
                + (pending > 0 ? "\r\nBelum diproses: " + pending : "")
                + "\r\nWaktu: " + time + "\r\n\r\nLokasi: " + dest;
            status.Text = "Selesai. Berhasil " + ok + (skipped > 0 ? ", dilewati " + skipped : "") + (recovered.Count > 0 ? ", pemulihan " + recovered.Count : "")
                + (failed.Count > 0 ? ", bermasalah " + failed.Count : "") + ".";
            if (failed.Count == 0 && recovered.Count == 0) {
                bool clean = pending == 0;
                ShowReport(clean ? "Selesai!" : "Dihentikan", summary, "", 0, "", dest, clean);
                return;
            }

            bool io = false;
            foreach (string f in failed) if (f.IndexOf("I/O", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("rusak", StringComparison.OrdinalIgnoreCase) >= 0) { io = true; break; }
            var sb = new StringBuilder();
            if (io) sb.AppendLine("Catatan: I/O error menunjukkan jalur baca ADB/Android gagal. Itu bukan bukti pasti file korup. Aplikasi galeri/pemutar pihak ketiga mungkin masih dapat menampilkan atau memutar data yang berhasil dibacanya.\r\n");
            if (recovered.Count > 0) {
                sb.AppendLine("HASIL PEMULIHAN (periksa sebelum dipakai):\r\n");
                foreach (string r in recovered) sb.AppendLine("- " + r + "\r\n");
                sb.AppendLine("File hasil-dd-periksa bisa memiliki blok kosong/rusak meskipun ukuran akhirnya sama dengan sumber. Simpan file asli di HP.\r\n");
            }
            if (failed.Count > 0) {
                sb.AppendLine("Daftar lengkap file yang masih gagal (" + failed.Count + " file):\r\n");
                int n = 0;
                foreach (string f in failed) sb.AppendLine((++n) + ". " + f + "\r\n");
            }
            string details = sb.ToString();
            var nameList = new List<string>();
            foreach (string f in failed) {
                string first = f; int cut = f.IndexOf("\r\n");
                if (cut >= 0) first = f.Substring(0, cut);
                else { int c2 = f.IndexOf(": "); if (c2 > 0) first = f.Substring(0, c2); }
                int bs = first.LastIndexOf('\\');
                if (bs >= 0) first = first.Substring(bs + 1);
                nameList.Add(first);
            }
            string names = string.Join("\r\n", nameList.ToArray());
            string reportName = failed.Count > 0 ? "laporan-gagal.txt" : "laporan-pemulihan.txt";
            string reportText = (nameList.Count > 0 ? "NAMA FILE BERMASALAH (cari di HP):\r\n" + names + "\r\n\r\n" : "")
                + summary + "\r\n\r\n" + details;
            try { File.WriteAllText(Path.Combine(dest, reportName), reportText, Encoding.UTF8); summary += "\r\nLaporan disimpan: " + reportName; } catch { }
            ShowReport(failed.Count > 0 ? "Selesai, ada file bermasalah" : "Selesai, ada hasil pemulihan", summary, names, nameList.Count, details, dest, false);
        });
    }

    void ShowReport(string heading, string summary, string names, int count, string details, string dest, bool good) {
        using (var f = new Form()) {
            f.Text = Text; f.Font = Font; f.ShowIcon = false; f.ShowInTaskbar = false; f.BackColor = Theme.Bg; f.ForeColor = Theme.Text;
            f.StartPosition = FormStartPosition.CenterParent; f.Padding = new Padding(18, 12, 18, 10);
            f.AutoScaleDimensions = new SizeF(96f, 96f); f.AutoScaleMode = AutoScaleMode.Dpi;
            bool more = details.Length > 0;
            f.ClientSize = more ? new Size(760, 620) : new Size(460, 300); f.MinimumSize = more ? new Size(520, 420) : new Size(400, 280);
            f.HandleCreated += delegate { int on = 1; try { DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch { } };
            var head = new Label { Text = heading, Dock = DockStyle.Top, AutoSize = true, Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = good ? Theme.Good : more ? Theme.Bad : Theme.Text, Padding = new Padding(0, 0, 0, 6) };
            var lbl = new Label { Text = summary, Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(0, 0, 0, 6) };
            var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
            var btnClose = new Pill("Tutup", false) { DialogResult = DialogResult.OK };
            var btnFolder = new Pill("Buka folder hasil", true);
            btnFolder.Click += delegate { OpenFolder(dest); f.Close(); };
            panel.Controls.Add(btnFolder); panel.Controls.Add(btnClose);
            if (more) {
                var lblNames = new Label { Text = count > 0 ? "Cari " + count + " file ini di HP (Galeri / File Manager):" : "Rincian hasil pemulihan:", Dock = DockStyle.Top, AutoSize = true,
                    Padding = new Padding(0, 8, 0, 4), Font = new Font("Segoe UI Semibold", 10.5f) };
                var txtNames = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Top, BorderStyle = BorderStyle.FixedSingle,
                    Height = count > 0 ? 200 : 0, WordWrap = false, Text = names, BackColor = Theme.Card, ForeColor = Theme.Text, Font = new Font("Segoe UI Semibold", 13f) };
                var lblDet = new Label { Text = "Detail:", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 8, 0, 4) };
                var txt = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle,
                    WordWrap = true, Text = details, BackColor = Theme.Card, ForeColor = Theme.Text, Font = new Font("Consolas", 9.5f) };
                var btnNames = new Pill("Salin nama file", false);
                var btnAllTxt = new Pill("Salin detail", false);
                btnNames.Click += delegate { try { if (names.Length > 0) Clipboard.SetText(names); btnNames.Text = "Tersalin ✓"; } catch { } };
                btnAllTxt.Click += delegate { try { Clipboard.SetText(details); btnAllTxt.Text = "Tersalin ✓"; } catch { } };
                panel.Controls.Add(btnNames); panel.Controls.Add(btnAllTxt);
                f.Controls.Add(txt); f.Controls.Add(lblDet); f.Controls.Add(txtNames); f.Controls.Add(lblNames);
                f.Shown += delegate { txtNames.Select(0, 0); txt.Select(0, 0); };
            }
            f.Controls.Add(lbl); f.Controls.Add(head); f.Controls.Add(panel);
            f.AcceptButton = btnClose;
            f.ShowDialog(this);
        }
    }

    static void CopyOne(object source, string dir, string name, IntPtr owner) {
        Guid iid = typeof(IShellItem).GUID;
        IntPtr pidl; IShellItem src, dst;
        Marshal.ThrowExceptionForHR(SHGetIDListFromObject(source, out pidl));
        try { Marshal.ThrowExceptionForHR(SHCreateItemFromIDList(pidl, ref iid, out src)); }
        finally { Marshal.FreeCoTaskMem(pidl); }
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(Path.GetFullPath(dir), IntPtr.Zero, ref iid, out dst));
        var op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09")));
        try {
            // tanpa dialog Windows: SILENT | NOCONFIRMATION | NOCONFIRMMKDIR | NOERRORUI
            op.SetOperationFlags(0x4 | 0x10 | 0x200 | 0x400);
            op.SetOwnerWindow(owner);
            op.CopyItem(src, dst, name, IntPtr.Zero);
            op.PerformOperations();
        } finally { Marshal.ReleaseComObject(op); }
    }

    [STAThread]
    static void Main() {
        try { SetProcessDPIAware(); } catch { } // teks tajam di layar ber-skala 125%/150%
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}
