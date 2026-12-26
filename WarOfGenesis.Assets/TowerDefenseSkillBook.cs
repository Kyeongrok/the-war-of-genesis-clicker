namespace WarOfGenesis.Assets;

/// <summary>타워 어빌리티가 하는 일(td-16).</summary>
public enum TdSkillKind
{
    /// <summary>한 명 · 겨눈 자리 둘레 · 겨눈 쪽 한 줄 · 타워 둘레 · 싸움터 전체 — 재사용 시간마다 공격에 얹혀 나간다.</summary>
    Strike, Blast, Line, Nova, All,
    /// <summary>한 번 더 칠 확률 · 피해와 사거리 · 바로 쓰러뜨릴 확률 · 처치 골드 — 배우면 늘 먹는다.</summary>
    Combo, Focus, Execute, Loot,
    /// <summary>둘레 타워의 피해 · 공격 속도.</summary>
    AuraPower, AuraHaste,
    /// <summary>웨이브를 넘길 때 생명을 채운다 · 웨이브마다 생명 피해를 막는다.</summary>
    Heal, Guard,
}

public enum TdElement { None, Fire, Ice, Thunder, Light, Dark }

/// <summary>타워가 배우는 어빌리티 하나 — 이름은 원작 것, 수치는 타워 디펜스에 맞춘 것.</summary>
/// <param name="Cost">1단계 값(골드). 단계마다 <see cref="CostAt"/>.</param>
/// <param name="Cooldown">재사용 시간(초).</param>
/// <param name="Power">1단계 피해 — 그 타워가 몇 초 동안 치는 피해인가(무기가 달라도 같은 몫이 되게).</param>
/// <param name="Radius">맞는 반경(칸).</param>
/// <param name="Value">늘 먹는 것 · 오라의 1단계 몫.</param>
/// <param name="Stun">멈추는 초(1단계) · <paramref name="Slow"/> 늦추는 몫 · <paramref name="Burn"/> 4초에 걸쳐 더 태우는 피해(Power 와 같은 단위) · <paramref name="Weak"/> 받는 피해가 느는 몫.</param>
public sealed record TdSkill(string Name, TdSkillKind Kind, int Cost, double Cooldown = 0, double Power = 0, double Radius = 0, double Value = 0,
                             double Stun = 0, double Slow = 0, double Burn = 0, double Weak = 0, TdElement Element = TdElement.None)
{
    public const int MaxLevel = 3;
    public const double BurnSeconds = 4, SlowSeconds = 3, WeakSeconds = 5;

    private static readonly double[] Growth = [0, 1, 1.7, 2.5], TimeGrowth = [0, 1, 1.3, 1.6], CostGrowth = [1, 1.6, 2.4];

    /// <summary>지금 단계(0 = 안 배움)에서 다음 단계로 가는 값.</summary>
    public int CostAt(int level) => (int)Math.Round(Cost * CostGrowth[Math.Clamp(level, 0, MaxLevel - 1)] / 5) * 5;

    public double PowerAt(int level) => Power * Growth[level];
    public double BurnAt(int level) => Burn * Growth[level];
    public double ValueAt(int level) => Value * Growth[level];
    public double StunAt(int level) => Stun * TimeGrowth[level];
    public double WeakAt(int level) => Weak * TimeGrowth[level];

    /// <summary>공격에 얹혀 나가는 것인가(재사용 시간이 있다).</summary>
    public bool Active => Kind <= TdSkillKind.All;

    /// <summary>그 단계의 효과 한 줄.</summary>
    public string Describe(int level)
    {
        if (!Active)
            return Kind switch
            {
                TdSkillKind.Combo => $"칠 때 {ValueAt(level):P0} 확률로 한 번 더",
                TdSkillKind.Focus => $"피해 +{ValueAt(level):P0} · 사거리 +{ValueAt(level) / 2:P0}",
                TdSkillKind.Execute => $"칠 때 {ValueAt(level):P0} 확률로 바로 처치(큰 적 제외)",
                TdSkillKind.Loot => $"이 타워가 처치한 적의 골드 +{ValueAt(level):P0}",
                TdSkillKind.AuraPower => $"둘레 타워의 피해 +{ValueAt(level):P0}",
                TdSkillKind.AuraHaste => $"둘레 타워의 공격 속도 +{ValueAt(level):P0}",
                TdSkillKind.Heal => $"웨이브를 시작할 때 생명 +{level}",
                _ => $"웨이브마다 생명 피해 {level} 막기",
            };
        string where = Kind switch
        {
            TdSkillKind.Strike => "한 명", TdSkillKind.Blast => $"겨눈 적 둘레 {Radius:0.#}칸", TdSkillKind.Line => "한 줄", TdSkillKind.Nova => $"타워 둘레 {Radius:0.#}칸", _ => "모든 적",
        };
        var parts = new List<string> { $"{Cooldown:0}초마다 {where}" };
        if (Power > 0) parts.Add($"{PowerAt(level):0.#}초 몫 피해");
        if (Burn > 0) parts.Add($"불 {BurnAt(level):0.#}초 몫");
        if (Stun > 0) parts.Add($"{StunAt(level):0.#}초 멈춤");
        if (Slow > 0) parts.Add($"{Slow:P0} 느리게");
        if (Weak > 0) parts.Add($"받는 피해 +{WeakAt(level):P0}");
        return string.Join(" · ", parts);
    }

    /// <summary>칸에 적는 짧은 갈래 이름.</summary>
    public string Short => Kind switch
    {
        TdSkillKind.Strike => "한 명", TdSkillKind.Blast => "범위", TdSkillKind.Line => "한 줄", TdSkillKind.Nova => "둘레", TdSkillKind.All => "전체",
        TdSkillKind.Combo => "연속 공격", TdSkillKind.Focus => "피해 · 사거리", TdSkillKind.Execute => "즉시 처치", TdSkillKind.Loot => "골드",
        TdSkillKind.AuraPower => "오라 · 피해", TdSkillKind.AuraHaste => "오라 · 속도", TdSkillKind.Heal => "생명 회복", _ => "생명 보호",
    };
}

/// <summary>
/// 타워 어빌리티(사용자 요청 td-16) — 어빌리티 목록과 타워마다 배울 수 있는 것. 타워의 것은 towers.json 의 <see cref="TdTowerEntry.Skills"/> 가 적고(편집기 타워 표),
/// 적혀 있지 않던 파일은 <see cref="For"/> 로 채운다.
/// </summary>
public static partial class TowerDefenseSkillBook
{
    public const int MaxPerTower = 4;

    private const TdSkillKind Strike = TdSkillKind.Strike, Blast = TdSkillKind.Blast, Line = TdSkillKind.Line, Nova = TdSkillKind.Nova, All = TdSkillKind.All;
    private const TdElement Fire = TdElement.Fire, Ice = TdElement.Ice, Thunder = TdElement.Thunder, Light = TdElement.Light, Dark = TdElement.Dark;

    /// <summary>어빌리티 목록 — 위에 있는 것이 먼저 나간다(큰 기술부터).</summary>
    public static readonly TdSkill[] Skills =
    [
        // 필살기
        new("아수라파천무", Nova, 120, 22, 14, 2.4),
        new("천지파열무", Nova, 110, 20, 10, 2.2, Burn: 3, Element: Fire),
        new("지하드", Nova, 110, 20, 12, 2.2, Element: Light),
        new("설화난영참", Nova, 105, 20, 9, 2.0, Slow: 0.4, Element: Ice),
        new("블리자드 스탐", Blast, 105, 20, 8, 1.8, Slow: 0.5, Element: Ice),
        new("폭풍검", Blast, 105, 20, 10, 1.8, Element: Thunder),
        new("헬 스트라이크", Blast, 105, 20, 10, 1.8, Element: Dark),
        new("마룡광아탄", Line, 105, 18, 10, Burn: 3, Element: Fire),
        new("새틀라이트 어택", Blast, 110, 20, 11, 1.8, Element: Light),
        new("셰틀라이트 어텍", Blast, 110, 20, 11, 1.8, Element: Light),
        new("나인 크루세이더", Blast, 110, 20, 11, 2.0, Element: Light),
        new("페이온 스피리츠", Nova, 110, 20, 12, 2.2, Element: Light),
        new("풍아열공참", Strike, 85, 14, 12),
        // 싸움터 전체
        new("메테오", All, 120, 26, 5, Burn: 1.5, Element: Fire),
        new("메테오스트라이크", All, 120, 26, 6, Element: Fire),
        new("썬더스탐", All, 120, 26, 5, Stun: 0.5, Element: Thunder),
        new("썬더 스톰", All, 120, 26, 5, Stun: 0.5, Element: Thunder),
        new("문 라이트", All, 115, 26, 5, Slow: 0.35, Element: Ice),
        new("썬 라이트", All, 115, 26, 6, Element: Light),
        new("킬링 필드", All, 115, 26, 4, Weak: 0.15, Element: Dark),
        new("아마게돈", All, 125, 28, 7, Element: Dark),
        // 마법
        new("화이어 필드", Blast, 60, 11, 1, 1.3, Burn: 3, Element: Fire),
        new("화이어 볼", Blast, 60, 10, 3, 1.3, Element: Fire),
        new("화이어 블레이드", Strike, 45, 9, 4, Burn: 1.5, Element: Fire),
        new("화이어 애로우", Strike, 35, 8, 4, Element: Fire),
        new("프로즌 아이스", Blast, 70, 13, 2, 1.2, Stun: 1.0, Element: Ice),
        new("아이스 미사일", Blast, 55, 10, 3, 1.2, Slow: 0.35, Element: Ice),
        new("아이스 블레이드", Strike, 45, 9, 4, Slow: 0.5, Element: Ice),
        new("쇼크 웨이브", Nova, 75, 13, 4, 1.8, Stun: 0.5, Element: Thunder),
        new("에너지 필드", Blast, 65, 12, 3, 1.3, Stun: 0.6, Element: Thunder),
        new("라이트닝 볼츠", Strike, 45, 8, 5, Element: Thunder),
        new("썬더 블레이드", Strike, 45, 9, 4, Stun: 0.5, Element: Thunder),
        new("라이트닝 샤벨", Nova, 65, 11, 4, 1.6, Element: Thunder),
        new("엘레맨탈 파이어", Nova, 65, 11, 3, 1.8, Burn: 1.5, Element: Fire),
        new("엘레맨탈 아이스", Blast, 60, 11, 3, 1.2, Slow: 0.4, Element: Ice),
        new("엘레맨탈 썬더", Nova, 65, 11, 4, 1.8, Element: Thunder),
        new("엘레맨탈 버스터", Line, 65, 11, 4, Element: Thunder),
        new("아스트럴 파이어", Strike, 50, 9, 6, Element: Fire),
        new("아스트럴 애로우", Line, 60, 10, 4, Element: Light),
        new("아스트럴 블레이드", Line, 60, 10, 4, Element: Light),
        new("사이킥 크로스", Blast, 65, 11, 4, 1.4, Element: Light),
        new("소울 스트라이크", Blast, 60, 10, 3.5, 1.3, Element: Dark),
        new("소울 블레스트", Strike, 45, 8, 5, Element: Dark),
        new("브레인 스톰", Strike, 60, 11, 5, Stun: 0.8, Element: Dark),
        new("마인드 어택", Strike, 40, 8, 4, Element: Dark),
        new("파이널 버스터", Nova, 75, 12, 5, 1.8, Element: Light),
        new("크래쉬 봄", Nova, 70, 12, 5, 1.6, Element: Fire),
        new("카운터 봄", Nova, 65, 12, 4.5, 1.6, Element: Fire),
        new("카운터 미사일", Blast, 60, 10, 3.5, 1.2, Element: Fire),
        new("카운터 스피어", Line, 60, 10, 4, Element: Light),
        new("블레이드 샤워", Nova, 70, 11, 5, 1.7),
        new("더블 브레이크", Strike, 50, 9, 6),
        // 약하게 · 멈추게
        new("쇼크", Strike, 40, 10, 0, Stun: 1.4, Element: Thunder),
        new("브레인 브레이크", Strike, 45, 10, 0, Weak: 0.3, Element: Dark),
        new("커즈", Blast, 55, 11, 0, 1.4, Weak: 0.2, Element: Dark),
        new("커스", Blast, 55, 11, 0, 1.4, Weak: 0.2, Element: Dark),
        new("웹폰 크래쉬", Strike, 45, 10, 1, Weak: 0.3),
        new("블라인드", Blast, 50, 11, 0, 1.3, Slow: 0.45, Element: Dark),
        new("프레셔", Blast, 55, 12, 1, 1.2, Slow: 0.6),
        new("카운터 필드", Nova, 55, 12, 1, 1.8, Slow: 0.45, Element: Light),
        // 검기 · 총
        new("살", Strike, 50, 9, 6),
        new("비", Strike, 40, 8, 4.5),
        new("혼", Strike, 45, 9, 5, Element: Dark),
        new("파", Blast, 60, 10, 3.5, 1.3),
        new("참", Strike, 45, 8, 5),
        new("격", Nova, 60, 10, 4, 1.5),
        new("광", Line, 65, 10, 5, Element: Light),
        new("댓쉬", Line, 45, 9, 3.5),
        new("저격", Strike, 45, 10, 6),
        new("천노탄", Blast, 70, 11, 4.5, 1.4),
        new("필살 6연사", Strike, 70, 11, 9),
        new("연사", Strike, 40, 8, 4.5),
        // 늘 먹는 것
        new("연", TdSkillKind.Combo, 45, Value: 0.18),
        new("집중", TdSkillKind.Focus, 45, Value: 0.14),
        new("열혈", TdSkillKind.Focus, 50, Value: 0.16),
        new("암살", TdSkillKind.Execute, 60, Value: 0.03),
        new("잠긴상자열기", TdSkillKind.Loot, 45, Value: 0.2),
        // 둘레 · 생명
        new("버써크", TdSkillKind.AuraPower, 60, Value: 0.07),
        new("파워 업", TdSkillKind.AuraPower, 60, Value: 0.07),
        new("격려", TdSkillKind.AuraPower, 60, Value: 0.07),
        new("기도", TdSkillKind.AuraPower, 55, Value: 0.06),
        new("스피디", TdSkillKind.AuraHaste, 60, Value: 0.07),
        new("오버 드라이브", TdSkillKind.AuraHaste, 60, Value: 0.07),
        new("힐 윈드", TdSkillKind.Heal, 50),
        new("와이드 힐", TdSkillKind.Heal, 50),
        new("리커버리", TdSkillKind.Heal, 50),
        new("힐", TdSkillKind.Heal, 50),
        new("배리어", TdSkillKind.Guard, 45),
        new("기가실드", TdSkillKind.Guard, 45),
        new("아스트럴 실드", TdSkillKind.Guard, 45),
        new("엘레맨탈 실드", TdSkillKind.Guard, 45),
        new("포스 필드", TdSkillKind.Guard, 45),
        new("캐노피", TdSkillKind.Guard, 45),
        new("쉐도우 실드", TdSkillKind.Guard, 45),
        new("아이스 실드", TdSkillKind.Guard, 45),
    ];

    private static string Plain(string name) => name.Replace(" ", "");

    private static readonly Dictionary<string, TdSkill> ByName = Skills.ToDictionary(s => Plain(s.Name));

    /// <summary>이름으로 — 띄어쓰기는 가리지 않는다. 목록에 없으면 null.</summary>
    public static TdSkill? Find(string name) => ByName.GetValueOrDefault(Plain(name));

    /// <summary>그 타워의 바탕 어빌리티 — 표에 없는(손으로 더한) 타워는 무기 갈래의 것.</summary>
    public static List<string> For(TdTowerEntry t) =>
        [.. Towers.GetValueOrDefault(t.KeyOrName) ?? WeaponSkills(t.Weapon, t.Chr >= TowerDefenseBook.Part1Base)];

    /// <summary>원본에 쓸 만한 어빌리티가 없는 병사가 배우는 것 — 그 무기를 쓰는 인물들의 어빌리티.</summary>
    public static string[] WeaponSkills(string weapon, bool part1) => weapon switch
    {
        "Sword" => ["연", "비"],
        "Spear" or "Whip" => part1 ? ["댓쉬", "연"] : ["연", "아스트럴 애로우"],
        "DualBlade" or "Fist" => ["연", "혼"],
        "GreatSword" => part1 ? ["참", "격"] : ["연", "살"],
        "Bow" => ["집중", "저격"],
        "Gun" => part1 ? ["집중", "저격"] : ["연", "카운터 미사일"],
        "Beam" => part1 ? ["집중", "광"] : ["소울 스트라이크", "배리어"],
        "Magic" => part1 ? ["화이어 애로우", "화이어 볼"] : ["소울 블레스트", "브레인 스톰"],
        _ => part1 ? ["아이스 미사일", "프로즌 아이스"] : ["엘레맨탈 아이스", "힐"],
    };
}
