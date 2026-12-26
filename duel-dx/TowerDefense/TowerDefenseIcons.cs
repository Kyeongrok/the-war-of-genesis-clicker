using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>짓기 카드 오른쪽 위의 갈래 그림(사용자 요청 td-26) — 근접(칼 · 주먹 · 요요) · 원거리(활) · 마법(불꽃) · 느리게(눈송이). 무기에서 정한다.</summary>
internal static class TowerDefenseIcons
{
    internal const int Size = 15;

    private static readonly string[] Melee =
    [
        "........###",
        ".......####",
        "......####.",
        ".....####..",
        "#...####...",
        "##.####....",
        ".#####.....",
        "..###......",
        ".####......",
        "###.##.....",
        "##.........",
    ];
    private static readonly string[] Ranged =
    [
        "...####....",
        ".....###...",
        "......###..",
        ".......##..",
        "..#....###.",
        "###########",
        "..#....###.",
        ".......##..",
        "......###..",
        ".....###...",
        "...####....",
    ];
    private static readonly string[] Magic =
    [
        ".....#.....",
        "....##.....",
        "....###....",
        "..#.####...",
        "..######.#.",
        ".#########.",
        ".####.####.",
        ".###...###.",
        ".###...###.",
        "..###.###..",
        "...#####...",
    ];
    private static readonly string[] Slow =
    [
        "....#.#....",
        ".#...#...#.",
        "..#..#..#..",
        "...#.#.#...",
        "#...###...#",
        ".#########.",
        "#...###...#",
        "...#.#.#...",
        "..#..#..#..",
        ".#...#...#.",
        "....#.#....",
    ];

    private static readonly string[] Fist =
    [
        "...........",
        "..##.##.##.",
        ".####.##.##",
        ".####.##.##",
        ".####.##.##",
        ".##########",
        "#..########",
        "##..#######",
        "###########",
        ".#########.",
        "..#######..",
    ];
    private static readonly string[] Yoyo =
    [
        "##.........",
        "..##.......",
        "....#......",
        ".....#.....",
        ".....#.....",
        "...#####...",
        "..#######..",
        "..###.###..",
        "..##...##..",
        "..###.###..",
        "...#####...",
    ];

    private static (string[] Dots, uint Color, string Name) Of(TdWeapon weapon) => weapon switch
    {
        TdWeapon.Bow or TdWeapon.Gun or TdWeapon.Beam => (Ranged, 0xFF90F090, "원거리"),
        TdWeapon.Magic => (Magic, 0xFFFF9050, "마법"),
        TdWeapon.Frost => (Slow, 0xFF80D8FF, "슬로우"),
        TdWeapon.Fist => (Fist, 0xFFFFD8A0, "근접"),   // 칼이 없는 이에게 칼 그림을 안 붙인다(td-33)
        TdWeapon.Whip => (Yoyo, 0xFFFF9090, "근접"),
        _ => (Melee, 0xFFF0F0FF, "근접"),
    };

    internal static string NameOf(TdWeapon weapon) => Of(weapon).Name;

    /// <summary>(x, y) 가 왼위인 <see cref="Size"/>² 어두운 바탕에 그린다. <paramref name="dim"/> 은 못 짓는 카드.</summary>
    internal static void Draw(GameWindow host, TdWeapon weapon, int x, int y, bool dim)
    {
        var (dots, color, _) = Of(weapon);
        if (dim) color = 0xFF000000 | (color >> 1 & 0x7F7F7F);
        host.FillRect(x, y, Size, Size, 0xD0000000);
        for (int r = 0; r < dots.Length; r++)
            for (int c = 0; c < dots[r].Length; c++)
                if (dots[r][c] == '#') host.SetPixel(x + 2 + c, y + 2 + r, color);
    }
}
