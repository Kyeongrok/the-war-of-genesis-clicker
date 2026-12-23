namespace WarOfGenesis.Assets;

/// <summary>
/// 타워 디펜스의 챕터 다섯(파트1 분기 셋 · 파트2 줄기 둘, 사용자 요청 td-14) — 시작 전에 하나를 고르고 그 챕터에 나오는 인물만 타워로 짓는다.
/// 적은 스테이지 것이라 모든 챕터가 같다.
/// </summary>
/// <remarks>
/// 명단은 원본 자료에서: 파트1 은 <c>episode.eps</c> 의 분기(0 시반 슈미터 · 1 크림슨 크루세이더 · 2 아포칼립스) → 챕터의 전투(btl)에 서는 인물과 그 세력의 고용 병종,
/// 파트2 는 <c>EPS\Episode.dat</c> 의 왼쪽(에피소드 4) · 오른쪽(에피소드 5) 챕터에서 닿는 전투에 서는 인물.
/// </remarks>
public static class TowerDefenseRoster
{
    /// <summary>챕터 번호는 1부터(<see cref="TdTowerEntry.Chapters"/> 가 적는 값) — 이 배열의 차례 + 1.</summary>
    public static readonly (int Part, string Name)[] Chapters =
    [
        (1, "시반 슈미터"), (1, "크림슨 크루세이더"), (1, "아포칼립스"), (2, "영혼의 검"), (2, "뫼비우스의 우주"),
    ];

    private const int P1 = TowerDefenseBook.Part1Base;

    /// <summary>처음부터 있던 타워(<see cref="TowerDefenseBook.DefaultTowers"/>)가 나오는 챕터.</summary>
    private static readonly Dictionary<string, int[]> BaseChapters = new()
    {
        ["나이트"] = [2], ["파이크"] = [2], ["어쌔신"] = [1, 2], ["알가지"] = [1], ["조의선인"] = [1], ["솔져"] = [2], ["스파히"] = [1], ["위자드"] = [2], ["아이스 마스터"] = [2],
        ["살라딘"] = [1, 3], ["버몬트"] = [2], ["크리스티앙"] = [3], ["셰라자드"] = [1], ["어윈 록슬리"] = [2], ["얀 지슈카"] = [1],
        ["살라딘(2부)"] = [4], ["크리스티앙(2부)"] = [4], ["죠안"] = [4], ["베라모드"] = [5],
    };

    /// <summary>바탕 타워 목록에 챕터를 적고 챕터마다 모자란 타워를 더한다.</summary>
    internal static List<TdTowerEntry> Extend(List<TdTowerEntry> towers)
    {
        foreach (var t in towers) if (BaseChapters.TryGetValue(t.KeyOrName, out var c)) t.Chapters = [.. c];
        towers.AddRange(Added());
        foreach (var t in towers) t.Skills = TowerDefenseSkillBook.For(t);
        return towers;
    }

    /// <summary>
    /// 챕터가 없던 때에 편집기가 저장한 towers.json 을 지금 꼴로 — 고친 수치는 그대로 두고 챕터 · 없는 타워를 채운다.
    /// 올리기(td-12)도 없던 파일이면 그것도 바탕 값에서. 손으로 더한 타워는 챕터를 비워 모든 챕터에 나온다.
    /// </summary>
    internal static void Migrate(List<TdTowerEntry> saved, List<TdTowerEntry> defaults)
    {
        // 어빌리티(td-16)가 없던 파일 — 저장된 타워마다 바탕 것을 채운다
        if (saved.All(t => t.Skills.Count == 0)) foreach (var t in saved) t.Skills = TowerDefenseSkillBook.For(t);
        if (saved.Any(t => t.Chapters.Count > 0)) return;
        bool upgrades = saved.Any(t => t.Upgrades.Count > 0);
        foreach (var d in defaults)
        {
            if (saved.FirstOrDefault(t => t.KeyOrName == d.KeyOrName) is not { } t) { saved.Add(d); continue; }
            t.Chapters = d.Chapters;
            if (!upgrades) t.Upgrades = d.Upgrades;
        }
    }

    private static IEnumerable<TdTowerEntry> Added() =>
    [
        // 시반 슈미터 — 투르 병종과 한제국 용병
        T(1, P1 + 573, "예니체리니", "Sword", 60, "예니체리"),
        T(1, P1 + 485, "화랑", "Spear", 60),
        T(1, P1 + 542, "바시바조크", "Gun", 80, "바시바조크B", "스파히바주카"),
        T(1, P1 + 575, "카이슬림", "Magic", 110, "자이슬림"),
        T(1, P1 + 576, "사이슬림", "Frost", 90, "자이슬림"),
        U(P1 + 572, "바시바조크B", "Gun", 140, 1.7),
        U(P1 + 578, "자이슬림", "Magic", 190, 1.7),
        H(1, P1 + 1, "마르자나", "DualBlade", 400, 1.8, "Haste", 0.20),
        H(1, P1 + 2, "무카파", "DualBlade", 420, 1.8, "Power", 0.20),
        H(1, P1 + 5, "발라 디 에빌 아이", "GreatSword", 450, 1.8, "Power", 0.25),
        H(1, P1 + 17, "아두스 베이", "Sword", 400, 1.8, "Haste", 0.20),
        H(1, P1 + 14, "알 무파사", "Sword", 420, 1.9, "Range", 0.15),
        H(1, P1 + 15, "이븐 알 왈리드", "Magic", 450, 1.8, "Power", 0.20),
        H(1, P1 + 9, "사피 알 딘", "Magic", 420, 1.8, "Range", 0.15),

        // 크림슨 크루세이더 — 팬드래건 병종
        T(2, P1 + 544, "CIO", "Beam", 100),
        T(2, P1 + 536, "중장병", "Gun", 120, 1.4),
        H(2, P1 + 31, "죠엘 남작", "Sword", 400, 1.8, "Haste", 0.20),
        H(2, P1 + 35, "아델라이데 우드빌", "Sword", 450, 1.9, "Power", 0.25, 3),
        H(2, P1 + 39, "제임스 더글라스", "Gun", 450, 1.8, "Range", 0.15),
        H(2, P1 + 44, "모건 르 페이", "GreatSword", 420, 1.8, "Haste", 0.20),
        H(2, P1 + 45, "레이브 올마이", "Gun", 420, 1.8, "Range", 0.20),
        H(2, P1 + 26, "오스만 누리파샤", "GreatSword", 480, 1.9, "Power", 0.25),
        H(2, P1 + 24, "알 아샤", "DualBlade", 400, 1.8, "Haste", 0.20),
        H(2, P1 + 25, "이슈탈", "Bow", 420, 1.9, "Range", 0.15),

        // 아포칼립스 — 게이시르 병종
        T(3, P1 + 174, "게이시르 나이트", "Sword", 50, "제국디펜더", "다크 나이트"),
        T(3, P1 + 324, "임페리얼 나이트", "GreatSword", 90, "다크 나이트"),
        T(3, P1 + 586, "발키리", "DualBlade", 70, "제국디펜더"),
        T(3, P1 + 587, "파일럿", "Gun", 80, "에이스"),
        T(3, P1 + 589, "드래군", "Gun", 110, 1.35, "드래군랜서"),
        T(3, P1 + 591, "서번트화이어", "Magic", 110, "워락"),
        T(3, P1 + 593, "서번트썬더", "Magic", 120, 1.1, "워락"),
        T(3, P1 + 337, "서번트", "Frost", 90, "서번트아이스"),
        U(P1 + 581, "제국디펜더", "Sword", 130, 1.7),
        U(P1 + 583, "다크 나이트", "GreatSword", 160, 1.8),
        U(P1 + 588, "에이스", "Gun", 150, 1.8),
        U(P1 + 339, "워락", "Magic", 190, 1.8),
        H(3, P1 + 58, "철가면", "GreatSword", 500, 1.9, "Power", 0.30),
        H(3, P1 + 37, "아스트럴 스태포트", "Sword", 420, 1.8, "Haste", 0.20),
        H(3, P1 + 78, "카트린느 메디시스", "DualBlade", 420, 1.8, "Haste", 0.20),
        H(3, P1 + 90, "마리아", "Gun", 430, 1.8, "Range", 0.15),
        H(3, P1 + 99, "시즈", "GreatSword", 480, 1.9, "Power", 0.25),

        // 영혼의 검 · 뫼비우스의 우주 — 파트2 병사(둘 다 나오는 것은 같이)
        T(4, 360, "아델룬1", "Sword", 50, "아델룬장교").Also(5),
        T(4, 361, "아델룬2", "GreatSword", 90, "강화아델룬").Also(5),
        T(4, 437, "구룡방원", "DualBlade", 70, "루나스권법가").Also(5),
        T(4, 268, "일반병사", "Gun", 80, "글로리가드", "페이온").Also(5),
        T(4, 318, "블랙스피어스", "Beam", 100),
        T(4, 283, "팡테온가드", "Magic", 110, "마스터").Also(5),
        T(4, 252, "광신도", "Frost", 90, "엘더마스터"),
        T(4, 316, "해적", "Gun", 60, 0.75, "은빛갈기"),
        T(5, 424, "하이델룬", "Spear", 80, 1.2),
        T(5, 12, "길드원", "Gun", 60, 0.75, "로드"),
        T(5, 488, "연구원", "Beam", 100),
        T(5, 251, "무녀", "Frost", 90, "엘더마스터"),
        U(304, "아델룬장교", "Sword", 130, 1.7),
        U(302, "강화아델룬", "GreatSword", 160, 1.7),
        U(249, "루나스권법가", "DualBlade", 150, 1.8),
        U(266, "글로리가드", "Gun", 140, 1.7),
        U(392, "페이온", "Gun", 180, 1.9),
        U(254, "마스터", "Magic", 180, 1.7),
        U(255, "엘더마스터", "Frost", 170, 1.6),
        U(327, "은빛갈기", "Gun", 130, 1.5),
        U(289, "로드", "Gun", 140, 1.6),
        H(4, 247, "엠블라", "Magic", 480, 1.9, "Power", 0.25),
        H(4, 241, "리차드", "Gun", 450, 1.8, "Range", 0.15),
        H(4, 244, "유진", "GreatSword", 460, 1.8, "Power", 0.20),
        H(4, 238, "디에네", "DualBlade", 420, 1.8, "Haste", 0.20),
        H(4, 57, "젠", "DualBlade", 440, 1.9, "Haste", 0.20),
        H(4, 246, "루크랜서드", "Magic", 450, 1.8, "Range", 0.15),
        H(4, 237, "데미안", "Sword", 450, 1.9, "Power", 0.20),
        H(5, 222, "란", "Sword", 480, 2.0, "Haste", 0.25),
        H(5, 236, "네리사", "Spear", 420, 1.8, "Range", 0.15),
        H(5, 245, "샤크바리", "GreatSword", 460, 1.8, "Power", 0.20),
        H(5, 240, "루시엔", "Gun", 450, 1.8, "Range", 0.20),
        H(5, 398, "리엔", "DualBlade", 430, 1.8, "Haste", 0.20),
        H(5, 64, "카를로스", "Sword", 440, 1.8, "Power", 0.20),
        H(5, 56, "아셀라스", "DualBlade", 430, 1.8, "Haste", 0.15),
        H(5, 38, "레드헤드", "Spear", 420, 1.8, "Power", 0.15),
        H(5, 66, "테오렐", "Gun", 430, 1.8, "Range", 0.15),
    ];

    private static TdTowerEntry T(int chapter, int chr, string name, string weapon, int cost, params string[] up) => T(chapter, chr, name, weapon, cost, 1, up);

    private static TdTowerEntry T(int chapter, int chr, string name, string weapon, int cost, double power, params string[] up) =>
        new() { Chr = chr, Name = name, Weapon = weapon, Cost = cost, Power = power, Chapters = [chapter], Upgrades = [.. up] };

    private static TdTowerEntry U(int chr, string name, string weapon, int cost, double power) =>
        new() { Chr = chr, Name = name, Weapon = weapon, Cost = cost, Power = power, Buildable = false };

    private static TdTowerEntry H(int chapter, int chr, string name, string weapon, int cost, double power, string aura, double auraValue, int also = 0) =>
        new() { Chr = chr, Name = name, Weapon = weapon, Cost = cost, Power = power, Hero = true, Aura = aura, AuraValue = auraValue, Chapters = also > 0 ? [chapter, also] : [chapter] };

    private static TdTowerEntry Also(this TdTowerEntry t, int chapter) { t.Chapters.Add(chapter); return t; }
}
