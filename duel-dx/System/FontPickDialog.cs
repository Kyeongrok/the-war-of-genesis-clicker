using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DuelDx;

/// <summary>
/// 글꼴 고르기 — 설정 &gt; 화면 &gt; 글꼴을 누르면 뜬다(버그 리포트 #144: 「굴림이나 도트 폰트도 어울릴까」). 이 PC 에 깔린 윈도우 글꼴을 찾기 칸 · 목록 · 미리 보기로 보이고,
/// 고른 글꼴은 게임 글 전부(<see cref="Native.TextRaster.Override"/>)에 쓴다. 「한글 글꼴만」은 「가」 글자가 든 글꼴만 남긴다(기본 켬 — 한글이 없으면 글이 네모로 나온다).
/// </summary>
/// <remarks>원본에 없는 창. 버그 리포트 창과 같이 WinForms 대화 상자를 게임 창 위에 띄운다.</remarks>
internal static class FontPickDialog
{
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern uint GetGlyphIndicesW(IntPtr hdc, string text, int count, ushort[] indices, uint flags);
    private const uint GGI_MARK_NONEXISTING_GLYPHS = 1;

    private const string DefaultItem = "(기본 — 맑은 고딕 · 원본 꼴)";
    private const string Sample = "창세기전 3 파트 2 — 살라딘 · 베라모드  HP 1234 / SOUL 100\nThe War of Genesis III  가나다라 ABC 0123";

    private static List<string>? _all;
    private static HashSet<string>? _hangul;

    /// <summary>깔린 글꼴 이름(가나다 차례)과 그 가운데 「가」 · 「힣」 이 둘 다 있는 것 — 한 번만 훑는다.</summary>
    private static (List<string> All, HashSet<string> Hangul) Installed()
    {
        if (_all != null && _hangul != null) return (_all, _hangul);
        using var fonts = new InstalledFontCollection();
        var all = fonts.Families.Select(f => f.Name).Where(n => !n.StartsWith('@')).Distinct().ToList();
        all.Sort(StringComparer.CurrentCulture);
        var hangul = new HashSet<string>();
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        try
        {
            var idx = new ushort[2];
            foreach (var name in all)
            {
                try
                {
                    using var f = new Font(name, 12f, GraphicsUnit.Pixel);
                    if (f.Name != name) continue;   // 못 만든 꼴은 GDI+ 가 다른 꼴로 바꾼다
                    IntPtr h = f.ToHfont();
                    IntPtr old = SelectObject(dc, h);
                    if (GetGlyphIndicesW(dc, "가힣", 2, idx, GGI_MARK_NONEXISTING_GLYPHS) == 2 && idx[0] != 0xFFFF && idx[1] != 0xFFFF) hangul.Add(name);
                    SelectObject(dc, old);
                    DeleteObject(h);
                }
                catch (Exception ex) when (ex is ArgumentException or ExternalException) { }
            }
        }
        finally { DeleteDC(dc); }
        return (_all = all, _hangul = hangul);
    }

    /// <summary>창을 띄운다 — 고르면 글꼴 이름(기본이면 빈 글), 닫으면 null.</summary>
    internal static string? Pick(IntPtr hwnd, string? current)
    {
        if (GameWindow.Offscreen)
        {
            // 화면 밖 시험: DUELDX_FONT_SHOT=<png> 면 창을 화면 밖에 그려 남기고, DUELDX_FONT_PICK 을 고른 것으로 친다.
            if (Environment.GetEnvironmentVariable("DUELDX_FONT_SHOT") is { Length: > 0 } png)
            {
                using var shot = Build(1f, current, out _);
                shot.StartPosition = FormStartPosition.Manual;
                shot.Location = new Point(-8000, -8000);
                shot.Show();
                Application.DoEvents();
                using var bitmap = new Bitmap(shot.Width, shot.Height);
                shot.DrawToBitmap(bitmap, new Rectangle(0, 0, shot.Width, shot.Height));
                bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            }
            return Environment.GetEnvironmentVariable("DUELDX_FONT_PICK");
        }
        var owner = new NativeWindow();
        owner.AssignHandle(hwnd);
        try
        {
            float k = Math.Max(1f, GetDpiForWindow(hwnd) / 96f);
            Cursor.Current = Cursors.WaitCursor;   // 처음 열 때 깔린 글꼴을 훑느라 몇 초 걸린다
            using var form = Build(k, current, out var list);
            return form.ShowDialog(owner) == DialogResult.OK && list.SelectedItem is string chosen ? (chosen == DefaultItem ? "" : chosen) : null;
        }
        finally { owner.ReleaseHandle(); }
    }

    private static Form Build(float k, string? current, out ListBox list)
    {
        int S(int v) => (int)Math.Round(v * k);
        var (all, hangul) = Installed();
        var font = new Font("Malgun Gothic", 12f * k, GraphicsUnit.Pixel);
        int width = S(460);
        var form = new Form
        {
            Text = "글꼴 고르기", FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            Font = font, AutoScaleMode = AutoScaleMode.None,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(S(12)),
        };
        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        var head = new Label
        {
            AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(0, 0, 0, S(6)),
            Text = "게임의 모든 글을 고른 글꼴로 그립니다. 굴림 · 돋움 같은 옛 글꼴이나 따로 깔아 둔 도트 글꼴도 고를 수 있습니다.",
        };
        var search = new TextBox { Width = width, Margin = new Padding(0, 0, 0, S(4)), PlaceholderText = "찾기 (글꼴 이름 일부)" };
        var onlyHangul = new CheckBox { Text = "한글 글꼴만", Checked = true, AutoSize = true, Margin = new Padding(0, 0, 0, S(4)) };
        var box = new ListBox { Width = width, Height = S(240), IntegralHeight = false, Margin = new Padding(0) };
        list = box;
        var preview = new Label
        {
            Width = width, Height = S(76), Margin = new Padding(0, S(8), 0, 0), BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(16, 20, 40), ForeColor = Color.White, Padding = new Padding(S(6)), Text = Sample,
        };
        // 미리 보기 글꼴은 이름마다 하나만 만들고 창을 닫을 때 지운다 — Control.Font 는 값이 같은(Font.Equals) 새 글꼴이면 옛 것을 그대로 두어,
        // 바꿀 때마다 옛 것을 지우면 지운 글꼴로 그리다 「Parameter is not valid」 로 죽었다.
        var previewFonts = new Dictionary<string, Font>();
        void ShowPreview()
        {
            string name = box.SelectedItem as string is { } s && s != DefaultItem ? s : Native.TextRaster.DefaultFace;
            if (!previewFonts.TryGetValue(name, out var f)) previewFonts[name] = f = new Font(name, 14f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            preview.Font = f;
        }
        void Fill()
        {
            string want = box.SelectedItem as string ?? (current is { Length: > 0 } c ? c : DefaultItem);
            string q = search.Text.Trim();
            box.BeginUpdate();
            box.Items.Clear();
            box.Items.Add(DefaultItem);
            foreach (var n in all)
                if ((!onlyHangul.Checked || hangul.Contains(n)) && (q.Length == 0 || n.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
                    box.Items.Add(n);
            box.EndUpdate();
            int at = box.Items.IndexOf(want);
            box.SelectedIndex = at >= 0 ? at : 0;
        }
        search.TextChanged += (_, _) => Fill();
        onlyHangul.CheckedChanged += (_, _) => Fill();
        box.SelectedIndexChanged += (_, _) => ShowPreview();
        var ok = new Button { Text = "고르기", AutoSize = true, MinimumSize = new Size(S(96), 0), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "닫기", AutoSize = true, MinimumSize = new Size(S(96), 0), DialogResult = DialogResult.Cancel };
        box.DoubleClick += (_, _) => { if (box.SelectedItem != null) { form.DialogResult = DialogResult.OK; form.Close(); } };
        var bottom = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Width = width, Margin = new Padding(0, S(10), 0, 0), Dock = DockStyle.Fill };
        bottom.Controls.AddRange([cancel, ok]);
        layout.Controls.AddRange([head, search, onlyHangul, box, preview, bottom]);
        form.Controls.Add(layout);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        // 지금 고른 글꼴이 한글이 없는 꼴이면 「한글 글꼴만」을 끄고 연다 — 목록에서 안 보이면 안 된다.
        if (current is { Length: > 0 } cur && !hangul.Contains(cur)) onlyHangul.Checked = false;
        Fill();
        ShowPreview();
        form.Disposed += (_, _) => { font.Dispose(); foreach (var f in previewFonts.Values) f.Dispose(); };
        return form;
    }
}
