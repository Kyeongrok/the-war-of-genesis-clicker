using System.IO;
using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 챕터 고르기 화면(menu-4) — 게임에 있는 챕터를 모두 늘어놓고 고르면 그 챕터의 모세스 화면을 연다.
/// </summary>
/// <remarks>
/// 원본에는 챕터를 고르는 화면이 없다(스토리가 챕터를 정한다). 이 데모는 <c>Chp\NNNN.chp</c> 를 모두 읽어
/// 제목(TXR 2284~2313 이 이야기 순서)·항성계·행성·장소 수를 보여 주고, 고르면 [[분석-모세스]] 의 항행 페이지를 그 챕터 자료로 연다.
/// 파일 끝이 안 맞는 챕터(0002·0009·0024·0037)는 배치가 다른 것이라 건너뛴다.
/// 행성 구체 그림(Obs 0606~0635)은 챕터마다 1MB 가까이 되어 <b>0010 챕터 것만</b> 넣었다 — 나머지 챕터는 구체 없이 장소 칸만 나온다.
/// </remarks>
internal sealed unsafe class ChaptersScreen(GameWindow host)
{
    internal const int ChaptersMaxW = 900, ChaptersMaxRowH = 22, ChaptersTop = 52, ChaptersCols = 2;

    /// <summary>
    /// 창 너비와 줄 높이 — 화면에 맞춘다. 타이틀·모세스 화면(640×480)에서는 900 너비가 좌우로 잘렸다(사용자 보고 menu-15).
    /// </summary>
    internal int ChaptersW => Math.Min(ChaptersMaxW, host.ViewWidth - 16);
    internal int ChaptersRowH => Math.Clamp((host.ViewHeight - 16 - ChaptersTop - 30) / Math.Max(1, (Chapters().Count + ChaptersCols - 1) / ChaptersCols), 14, ChaptersMaxRowH);

    internal bool _chaptersOpen;
    internal List<(int Id, string Title, ChapterFile Chp)>? _chapters;
    internal int _chaptersHover = -1;

    /// <summary>assets/moses/chp 를 모두 읽어 이야기 순서(제목 TXR)로 늘어놓는다.</summary>
    internal List<(int Id, string Title, ChapterFile Chp)> Chapters()
    {
        if (_chapters != null) return _chapters;
        var list = new List<(int, string, ChapterFile)>();
        string folder = Path.Combine(AssetsFolder.Find("moses"), "chp");
        if (Directory.Exists(folder))
            foreach (string path in Directory.EnumerateFiles(folder, "*.chp"))
            {
                if (!int.TryParse(Path.GetFileNameWithoutExtension(path), out int id)) continue;
                if (ChapterFile.Parse(id, File.ReadAllBytes(path)) is not { } chp) continue;
                list.Add((id, host.Mos.Text(chp.TitleText), chp));
            }
        // 제목 TXR 2284~2313 이 이야기 순서다. 그 밖(외전·시험용)은 뒤로.
        int Rank((int Id, string Title, ChapterFile Chp) c) => c.Chp.StoryRank;
        return _chapters = [.. list.OrderBy(Rank).ThenBy(c => c.Item1)];
    }

    internal (int X, int Y, int H) ChaptersPanel()
    {
        int rows = (Chapters().Count + ChaptersCols - 1) / ChaptersCols;
        int h = ChaptersTop + rows * ChaptersRowH + 30;
        return (host._camX + (host.ViewWidth - ChaptersW) / 2, host._camY + (host.ViewHeight - h) / 2, h);
    }

    internal int ChapterAt(int bx, int by)
    {
        var (x, y, _) = ChaptersPanel();
        int rows = (Chapters().Count + ChaptersCols - 1) / ChaptersCols, colW = (ChaptersW - 24) / ChaptersCols;
        int col = (bx - x - 12) / colW, row = (by - y - ChaptersTop) / ChaptersRowH;
        if (col < 0 || col >= ChaptersCols || row < 0 || row >= rows) return -1;
        int index = col * rows + row;
        return index < Chapters().Count ? index : -1;
    }

    internal bool OnChaptersClick(int bx, int by)
    {
        if (!_chaptersOpen) return false;
        int index = ChapterAt(bx, by);
        if (index < 0) { _chaptersOpen = false; return true; }
        _chaptersOpen = false;
        host.Play(66);
        JumpTo(Chapters()[index].Chp);
        return true;
    }

    /// <summary>
    /// 개발 메뉴에서 챕터로 건너뛴다 — 동료 목록을 그 챕터 자리 것으로 꾸리고 모세스를 연다. 화면 밖 시험은
    /// <c>DUELDX_MOSES=1 DUELDX_CHAPTER=&lt;Chp&gt; DUELDX_CHAPTERJUMP=1</c> 이 이 길로 연다.
    /// </summary>
    internal void JumpTo(ChapterFile chp)
    {
        // 동료 목록을 그 챕터 자리 것으로 — 건너뛴 챕터의 합류 · 이탈을 다시 돌린다(버그 리포트 #147, 죠안 · 크리스티앙이 영혼의 검에 출전).
        // 주인 파티로 먼저 바꾸어야 지금 파티 목록(_members)이 맞는 파티를 받는다 — OpenMoses 의 SwitchParty 는 그때 할 일이 없다.
        if (host.EpisodesScr.Episodes().FirstOrDefault(e => e.Chapter == chp.Id) is { } ep) host.PartySt.SwitchParty(ep.Party);
        host.PartySt.RosterAsOf(chp.Id);
        host.Mos.OpenMoses(chp);
        if (BattleScene.Trace)
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "dueldx_trace.log"),
                $"chapter jump {chp.Id}: 파티 {host.EpisodesScr._partyNo} 동료 [{string.Join(",", host.Mos._members.Order())}]"
                + string.Concat(host.PartySt._partyBank.OrderBy(p => p.Key).Select(p => $" · 파티 {p.Key} [{string.Join(",", p.Value.Members.Order())}]"))
                + Environment.NewLine);
    }

    internal void UpdateChaptersHover(int bx, int by)
    {
        if (_chaptersOpen) _chaptersHover = ChapterAt(bx, by);
    }

    internal void DrawChapters()
    {
        if (!_chaptersOpen) return;
        var (x, y, h) = ChaptersPanel();
        var list = Chapters();
        int rows = (list.Count + ChaptersCols - 1) / ChaptersCols, colW = (ChaptersW - 24) / ChaptersCols;

        host.UiFill(host._camX, host._camY, host.ViewWidth, host.ViewHeight, 0xC0000000);
        host.UiFill(x, y, ChaptersW, h, StatusScreen.PanelBg);
        host.UiStroke(x, y, ChaptersW, h, StatusScreen.BoxLine);
        host.UiText("챕터 고르기", x + 12, y + 14, 0xFFFFE8A0, 17);
        host.UiText(ChaptersW >= 700 ? "고르면 그 챕터의 모세스 항행 화면이 열립니다. Esc 로 닫습니다." : "고르면 그 챕터가 열립니다 · Esc: 닫기", x + 150, y + 18, DimGray);
        // 좁은 화면에서는 「행성 · 장소」 칸을 빼고 제목에 자리를 준다.
        bool counts = colW >= 380;
        int titleW = colW - 70 - (counts ? 140 : 12);

        for (int i = 0; i < list.Count; i++)
        {
            var (id, title, chp) = list[i];
            int rx = x + 12 + i / rows * colW, ry = y + ChaptersTop + i % rows * ChaptersRowH;
            if (i == _chaptersHover) host.UiFill(rx, ry - 2, colW - 8, ChaptersRowH, 0x4060A0FF);
            host.UiText($"Chp {id:D4}", rx, ry, DimGray);
            // 제목 칸이 아닌 챕터(0001 등)는 엉뚱한 긴 글이 들어 있어 칸 너비만큼만 보인다.
            string label = title.Length > 0 ? title : "(제목 없음)";
            if (label.Length > 18) label = label[..18] + "…";
            while (label.Length > 2 && host.UiGetText(label, White).W > titleW) label = label[..^2] + "…";
            host.UiText(label, rx + 70, ry, White);
            if (counts) host.UiText($"행성 {chp.Planets.Count} · 장소 {chp.Places.Count}", rx + colW - 130, ry, DimGray);
        }
    }
}
