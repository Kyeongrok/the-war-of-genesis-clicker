using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace DuelDx.Native;

/// <summary>
/// 글자 한 줄을 BGRA 그림 한 장으로 굽는다. GDI+(System.Drawing)를 쓰는 것은 이 프로젝트가
/// 참값 비트맵 글꼴(게임 것)을 안 들고 있어서다 — 시스템 글꼴을 오프스크린으로 그려
/// 픽셀만 뽑아 쓰고, 화면 자체는 여전히 순수 Win32 창 + D3D11 로 찍는다.
/// </summary>
/// <remarks>
/// 글꼴은 기본 맑은 고딕 굵게. 파트1 글 꾸밈(<see cref="Part1Text"/>)은 원본 꼴 이름(굴림 · 궁서 · 바탕 · 가을체 · Premi)과 굵기를 넘긴다 —
/// 가을체 · Premi 는 원본이 깔아 두는 파트1 폴더의 <c>Font\G3Han.ttf</c> · <c>G3Eng.ttf</c> 이다(시스템에 없으면 거기서 읽는다). 못 찾으면 맑은 고딕.
/// </remarks>
internal static class TextRaster
{
    internal const string DefaultFace = "Malgun Gothic";

    /// <summary>
    /// 설정 &gt; 화면 &gt; 글꼴로 고른 윈도우 글꼴(버그 리포트 #144) — 있으면 기본 글꼴과 파트1 꾸밈 꼴(굴림 · 궁서 · 가을체 …) 모두를 이것으로 그린다. null 이면 원래대로.
    /// 글 그림 캐시(GameWindow.GetText · HiCanvas.Glyphs)는 열쇠에 <see cref="KeyTag"/> 를 넣어, 바꾸면 새로 굽는다.
    /// </summary>
    internal static string? Override { get; private set; } = UserSettings.Current.FontFace is { Length: > 0 } f ? f : null;

    /// <summary>글 그림 캐시 열쇠에 붙일 꼬리 — 고른 글꼴이 바뀌면 달라진다.</summary>
    internal static string KeyTag => Override == null ? "" : ":@" + Override;

    internal static void SetOverride(string? face)
    {
        Override = string.IsNullOrWhiteSpace(face) ? null : face;
        Fonts.Clear();
    }

    private static readonly Dictionary<(string Face, float Size, bool Bold), Font> Fonts = [];
    private static readonly Dictionary<string, FontFamily> Families = [];
    private static readonly PrivateFontCollection Private = new();

    /// <summary>파트1 폴더 <c>Font</c> 의 글꼴 파일 — 원본 설치가 시스템에 넣는 것.</summary>
    private static readonly Dictionary<string, string> Part1Files = new() { ["가을체"] = "G3Han.ttf", ["Premi"] = "G3Eng.ttf" };

    private static FontFamily Family(string face)
    {
        if (Families.TryGetValue(face, out var f)) return f;
        FontFamily? found = null;
        try { found = new FontFamily(face); } catch (ArgumentException) { }
        if (found == null && Part1Files.TryGetValue(face, out var file) && WarOfGenesis.Assets.Part1Game.Root is { } root)
        {
            try
            {
                string path = Path.Combine(root, "Font", file);
                if (File.Exists(path))
                {
                    Private.AddFontFile(path);
                    found = Private.Families.FirstOrDefault(p => p.Name == face);
                }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or System.Runtime.InteropServices.ExternalException) { }
        }
        return Families[face] = found ?? new FontFamily(DefaultFace);
    }

    private static Font FontFor(string? face, float fontSize, bool bold)
    {
        var fkey = (Override ?? face ?? DefaultFace, fontSize, bold);
        if (Fonts.TryGetValue(fkey, out var font)) return font;
        var family = Family(fkey.Item1);
        var style = bold && family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
        return Fonts[fkey] = new Font(family, fontSize, style, GraphicsUnit.Pixel);
    }

    private static readonly Bitmap MeasureBitmap = new(1, 1);
    private static readonly Graphics MeasureGraphics = MakeMeasure();

    private static Graphics MakeMeasure()
    {
        var g = Graphics.FromImage(MeasureBitmap);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        return g;
    }

    private static readonly StringFormat Drawn = new(StringFormat.GenericDefault) { FormatFlags = StringFormat.GenericDefault.FormatFlags | StringFormatFlags.MeasureTrailingSpaces };

    /// <summary>
    /// 글의 폭(픽셀) — 그림 없이 잰다. <see cref="Render"/> 와 같은 꼴(기본 StringFormat · AntiAliasGridFit)로 재고 앞뒤 여백만 뺀다.
    /// 전에는 활자 꼴(GenericTypographic)로 재서 실제로 그린 것보다 1~2% 좁았고, 긴 줄의 끝 글자가 대사 상자를 넘었다(사용자 제보 fa-101).
    /// </summary>
    public static float Width(string text, float fontSize, string? face = null, bool bold = true)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var font = FontFor(face, fontSize, bold);
        float Raw(string s) => MeasureGraphics.MeasureString(s, font, int.MaxValue, Drawn).Width;
        // 여백 = 한 글자 폭 × 2 − 두 글자 폭. 조각을 이어 그릴 때 여백이 조각마다 쌓이지 않게 뺀다.
        if (!Margins.TryGetValue(font, out float margin)) Margins[font] = margin = 2 * Raw("가") - Raw("가가");
        return Math.Max(0, Raw(text) - margin);
    }

    private static readonly Dictionary<Font, float> Margins = [];

    public static (uint[] Px, int W, int H)? Render(string text, Color color, float fontSize = 13f, string? face = null, bool bold = true)
    {
        var Font = FontFor(face, fontSize, bold);
        if (string.IsNullOrEmpty(text)) return null;

        using var measure = new Bitmap(1, 1);
        using (var mg = Graphics.FromImage(measure))
        {
            var size = mg.MeasureString(text, Font);
            int mw = Math.Max(1, (int)Math.Ceiling(size.Width));
            int mh = Math.Max(1, (int)Math.Ceiling(size.Height));

            using var bmp = new Bitmap(mw, mh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using var brush = new SolidBrush(color);
                g.DrawString(text, Font, brush, 0, 0);
            }

            var rect = new Rectangle(0, 0, mw, mh);
            var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var px = new uint[mw * mh];
                unsafe
                {
                    for (int y = 0; y < mh; y++)
                    {
                        uint* row = (uint*)(data.Scan0 + y * data.Stride);
                        for (int x = 0; x < mw; x++) px[y * mw + x] = row[x];
                    }
                }
                return (px, mw, mh);
            }
            finally { bmp.UnlockBits(data); }
        }
    }
}
