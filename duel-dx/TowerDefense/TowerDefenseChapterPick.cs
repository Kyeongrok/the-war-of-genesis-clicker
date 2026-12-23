using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>
/// 타워 디펜스 챕터 고르기(사용자 요청 td-14) — 시작 전에 파트1 셋 · 파트2 둘 가운데 하나를 고르면 그 챕터에 나오는 인물만 타워로 짓는다. 적은 공통.
/// 줄마다 이름 · 기록과 그 챕터 영웅들이 선다(그림은 뒤에서 읽혀 들어오는 대로).
/// </summary>
internal sealed class TowerDefenseChapterPick(GameWindow host, TowerDefenseScene scene)
{
    private const int X = 20, Y = 70, W = 600, H = 60, Step = 65, NameW = 200, HeroW = 48, Heroes = 8;

    internal static int Count => TowerDefenseRoster.Chapters.Length;

    internal static string NameOf(int chapter) => TowerDefenseRoster.Chapters[chapter - 1].Name;

    /// <summary>줄 — 단추 이름은 「chapter:1」 부터.</summary>
    internal static IEnumerable<(string Id, string Label, int X, int Y, int W, int H)> Rows() =>
        Enumerable.Range(1, Count).Select(c => ($"chapter:{c}", NameOf(c), X, Y + (c - 1) * Step, W, H));

    private static IEnumerable<TdTowerDef> HeroesOf(int chapter) => TdData.Towers.Where(t => t.Hero && t.Buildable && t.In(chapter)).Take(Heroes);

    /// <summary>줄에 세울 인물들.</summary>
    internal static IEnumerable<int> Portraits() => Enumerable.Range(1, Count).SelectMany(HeroesOf).Select(t => t.Chr);

    internal void Draw(int ox, int oy, string stageName, string? hover, Func<int, string> record)
    {
        host.FillRect(ox, oy, 640, 480, 0xFF0C1018);
        scene.Outlined($"{stageName} — 챕터 고르기", ox + X, oy + 18, 0xFFFFD860, 20);
        scene.Outlined("고른 챕터에 나오는 인물로 타워를 짓습니다. 적은 모든 챕터가 같습니다. (1~5 키)", ox + X, oy + 46, 0xFF98A0B8, 11);
        foreach (var (id, name, x, y, w, h) in Rows())
        {
            int chapter = int.Parse(id[8..]), rx = ox + x, ry = oy + y;
            bool on = hover == id;
            host.FillRect(rx, ry, w, h, on ? 0xFF2C3860u : 0xFF182038u);
            var clip = host._uiClip;
            host._uiClip = (rx + 1, ry + 1, w - 2, h - 2);
            int i = 0;
            foreach (var hero in HeroesOf(chapter)) scene.DrawStanding(hero.Chr, rx + NameW + HeroW / 2 + i++ * HeroW, ry + h + 4, on ? 1 : 0.8);
            host._uiClip = clip;
            host.StrokeRect(rx, ry, w, h, on ? 0xFFB0D0FFu : 0xFF404C70u);
            scene.Outlined($"파트{TowerDefenseRoster.Chapters[chapter - 1].Part}", rx + 10, ry + 6, 0xFF98A0B8, 10);
            scene.Outlined($"{chapter}. {name}", rx + 10, ry + 20, 0xFFFFFFFF, 15);
            if (record(chapter) is { Length: > 0 } mark) scene.Outlined(mark, rx + 10, ry + 42, 0xFFFFD860, 10);
        }
    }
}
