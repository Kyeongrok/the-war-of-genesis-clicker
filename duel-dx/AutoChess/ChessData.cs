namespace DuelDx;

/// <summary>창토체스 직업 — 공격 거리와 기술 꼴을 정한다.</summary>
/// <remarks>
/// 타워 디펜스의 무기 갈래를 그대로 쓰지 않는다 — 거기서는 구룡방원(맨손)이 쌍검, 알가지(곡도)가 대검이었다(ct-2).
/// 파트1 은 인물이 낀 무기 갈래, 파트2 는 무기 자료가 뭉뚱그려져 있어 공격 동작 그림(8 · 9)을 보고 골랐다 — 무기가 자식 층에 따로 있는 인물(코어헌터의 창)이 있어 몸 그림만 보면 틀린다.
/// </remarks>
internal enum ChessClass { Sword, Spear, Swift, Great, Fighter, Shooter, Mage }

/// <summary>창토체스 세력 — 타워 디펜스 챕터 명단(<c>TowerDefenseRoster</c>)의 다섯 줄기를 그대로 쓴다.</summary>
internal enum ChessFaction { None, Tur, Pandragon, Geysir, SoulSword, Moebius }

/// <summary>유닛 하나.</summary>
/// <param name="Chr">인물 번호(파트1 은 20000+).</param>
/// <param name="Fallback">파트1 그림이 없는 PC 에서 대신 서는 파트2 인물 — 파트2 인물은 자기 자신.</param>
/// <param name="Weapon">기본 공격 동작 · 탄을 고르는 타워 디펜스 무기 갈래의 이름 — 「Yoyo」 만 여기 것(근접 동작으로 던진다).</param>
internal sealed record ChessUnitDef(int Chr, int Fallback, string Name, ChessFaction Faction, ChessClass Class, string Weapon, int Cost);

/// <summary>직업의 바탕 수치(비용 1 · 1성).</summary>
/// <param name="Range">공격 거리(칸, 대각선도 1).</param>
internal sealed record ChessClassStats(string Name, int Hp, int Attack, double Interval, int Range, int Armor, string Skill, string SkillText);

/// <summary>시너지 한 단계 — 서로 다른 유닛 <paramref name="Need"/> 명이 판에 서면 켜진다.</summary>
internal sealed record ChessTier(int Need, ChessBonus Bonus, string Text);

/// <summary>시너지가 주는 것 — 몫은 0.2 = 20%.</summary>
internal readonly record struct ChessBonus(double Hp = 0, double Attack = 0, double Haste = 0, int Armor = 0, double Leech = 0, double Skill = 0, double Crit = 0, int Mana = 0)
{
    public static ChessBonus operator +(ChessBonus a, ChessBonus b) =>
        new(a.Hp + b.Hp, a.Attack + b.Attack, a.Haste + b.Haste, a.Armor + b.Armor, a.Leech + b.Leech, a.Skill + b.Skill, a.Crit + b.Crit, a.Mana + b.Mana);
}

/// <summary>적 라운드의 한 자리 — 칸은 적 진영 기준(<paramref name="Row"/> 0 이 맨 뒤, 3 이 앞줄).</summary>
internal sealed record ChessFoe(int Unit, int Star, int Col, int Row);

/// <summary>창토체스의 표 — 유닛 · 시너지 · 상점 확률 · 적 라운드.</summary>
internal static class ChessData
{
    internal const int Cols = 8, Rows = 8, BenchSize = 8, ShopSize = 5, MaxLevel = 9, StartLevel = 3, MaxStar = 3;
    internal const int StartLife = 100, StartGold = 8, RerollCost = 2, ExpCost = 4, ExpPerBuy = 4, ExpPerRound = 2;
    internal const int BaseIncome = 5, InterestPer = 10, MaxInterest = 5;

    private const int P1 = 20000;

    internal static readonly Dictionary<ChessClass, ChessClassStats> Classes = new()
    {
        [ChessClass.Sword] = new("검사", 620, 52, 0.95, 1, 22, "강타", "겨눈 적을 세게 베고 제 HP를 채운다"),
        [ChessClass.Spear] = new("창병", 580, 50, 1.00, 1, 20, "관통", "앞쪽 한 줄의 적을 꿰뚫는다"),
        [ChessClass.Swift] = new("쾌검사", 480, 44, 0.65, 1, 12, "연격", "겨눈 적을 네 번 이어 벤다"),
        [ChessClass.Great] = new("대검사", 700, 66, 1.30, 1, 24, "회전베기", "둘레의 적을 모두 벤다"),
        [ChessClass.Fighter] = new("격투가", 600, 48, 0.85, 1, 18, "일격", "겨눈 적을 세게 쳐 1.4초 동안 멈춘다"),
        [ChessClass.Shooter] = new("사수", 400, 50, 0.95, 4, 6, "저격", "HP가 가장 적은 적을 쏜다"),
        [ChessClass.Mage] = new("마법사", 380, 42, 1.10, 4, 6, "폭발", "겨눈 적과 둘레에 마법을 터뜨리고 잠깐 멈춘다"),
    };

    /// <summary>비용(1~5)에 따른 HP · 공격 배수.</summary>
    internal static readonly double[] CostPower = [0, 1.0, 1.18, 1.42, 1.75, 2.2];

    /// <summary>별(1~3)에 따른 HP · 공격 배수.</summary>
    internal static readonly double[] StarPower = [0, 1.0, 1.8, 3.2];

    /// <summary>다음 레벨까지의 경험치 — 자리는 지금 레벨.</summary>
    internal static readonly int[] ExpNeed = [0, 0, 0, 6, 10, 18, 30, 46, 64, 0];

    /// <summary>상점에 나오는 비용 1~5 의 확률(%) — 자리는 레벨.</summary>
    internal static readonly int[][] Odds =
    [
        [], [100, 0, 0, 0, 0], [100, 0, 0, 0, 0], [75, 25, 0, 0, 0], [55, 30, 15, 0, 0], [45, 33, 20, 2, 0],
        [30, 38, 25, 7, 0], [19, 32, 34, 14, 1], [16, 22, 32, 25, 5], [10, 15, 28, 32, 15],
    ];

    internal static readonly ChessUnitDef[] Units =
    [
        // 시반 슈미터
        P1Unit(387, 360, "어쌔신", ChessFaction.Tur, ChessClass.Swift, "Sword", 1),
        P1Unit(484, 268, "조의선인", ChessFaction.Tur, ChessClass.Shooter, "Bow", 1),
        P1Unit(192, 361, "알가지", ChessFaction.Tur, ChessClass.Swift, "Sword", 2),
        P1Unit(575, 254, "카이슬림", ChessFaction.Tur, ChessClass.Mage, "Magic", 2),
        P1Unit(17, 304, "아두스 베이", ChessFaction.Tur, ChessClass.Swift, "Sword", 3),
        P1Unit(10, 246, "셰라자드", ChessFaction.Tur, ChessClass.Mage, "Magic", 4),
        P1Unit(0, 219, "살라딘", ChessFaction.Tur, ChessClass.Swift, "DualBlade", 5),
        // 크림슨 크루세이더
        P1Unit(155, 360, "나이트", ChessFaction.Pandragon, ChessClass.Sword, "Sword", 1),
        P1Unit(159, 11, "파이크", ChessFaction.Pandragon, ChessClass.Spear, "Spear", 1),
        P1Unit(524, 11, "투창병", ChessFaction.Pandragon, ChessClass.Spear, "Spear", 2),
        P1Unit(539, 251, "아이스 마스터", ChessFaction.Pandragon, ChessClass.Mage, "Frost", 2),
        P1Unit(39, 240, "제임스 더글라스", ChessFaction.Pandragon, ChessClass.Shooter, "Gun", 3),
        P1Unit(35, 237, "아델라이데", ChessFaction.Pandragon, ChessClass.Sword, "Sword", 4),
        P1Unit(30, 245, "버몬트", ChessFaction.Pandragon, ChessClass.Sword, "Sword", 5),
        // 아포칼립스
        P1Unit(174, 360, "게이시르 나이트", ChessFaction.Geysir, ChessClass.Sword, "Sword", 1),
        P1Unit(586, 360, "발키리", ChessFaction.Geysir, ChessClass.Swift, "Sword", 1),
        P1Unit(589, 266, "드래군", ChessFaction.Geysir, ChessClass.Shooter, "Gun", 2),
        P1Unit(324, 302, "임페리얼 나이트", ChessFaction.Geysir, ChessClass.Sword, "Sword", 2),
        P1Unit(591, 258, "서번트화이어", ChessFaction.Geysir, ChessClass.Mage, "Magic", 3),
        P1Unit(58, 244, "철가면", ChessFaction.Geysir, ChessClass.Great, "GreatSword", 4),
        P1Unit(65, 220, "크리스티앙", ChessFaction.Geysir, ChessClass.Shooter, "Gun", 5),
        // 영혼의 검
        P2Unit(11, "코어헌터", ChessFaction.SoulSword, ChessClass.Spear, "Spear", 1),
        P2Unit(437, "구룡방원", ChessFaction.SoulSword, ChessClass.Fighter, "Sword", 1),
        P2Unit(197, "아지다하카", ChessFaction.SoulSword, ChessClass.Fighter, "Sword", 2),
        P2Unit(258, "해커", ChessFaction.SoulSword, ChessClass.Shooter, "Yoyo", 2),
        P2Unit(241, "리차드", ChessFaction.SoulSword, ChessClass.Shooter, "Gun", 3),
        P2Unit(244, "유진", ChessFaction.SoulSword, ChessClass.Great, "GreatSword", 4),
        P2Unit(247, "엠블라", ChessFaction.SoulSword, ChessClass.Mage, "Magic", 5),
        // 뫼비우스의 우주
        P2Unit(360, "아델룬", ChessFaction.Moebius, ChessClass.Swift, "Sword", 1),
        P2Unit(268, "일반병사", ChessFaction.Moebius, ChessClass.Shooter, "Gun", 1),
        P2Unit(424, "하이델룬", ChessFaction.Moebius, ChessClass.Shooter, "Gun", 2),
        P2Unit(251, "무녀", ChessFaction.Moebius, ChessClass.Mage, "Frost", 2),
        P2Unit(249, "루나스권법가", ChessFaction.Moebius, ChessClass.Fighter, "Sword", 3),
        P2Unit(222, "란", ChessFaction.Moebius, ChessClass.Sword, "Sword", 4),
        P2Unit(223, "베라모드", ChessFaction.Moebius, ChessClass.Mage, "Magic", 5),
    ];

    private static ChessUnitDef P1Unit(int chr, int fallback, string name, ChessFaction f, ChessClass c, string weapon, int cost) => new(P1 + chr, fallback, name, f, c, weapon, cost);
    private static ChessUnitDef P2Unit(int chr, string name, ChessFaction f, ChessClass c, string weapon, int cost) => new(chr, chr, name, f, c, weapon, cost);

    /// <summary>세력 시너지 — 그 세력 유닛만 받는다.</summary>
    internal static readonly Dictionary<ChessFaction, (string Name, ChessTier[] Tiers)> Factions = new()
    {
        [ChessFaction.Tur] = ("시반 슈미터", [new(2, new(Haste: 0.15), "공격 속도 +15%"), new(4, new(Haste: 0.35), "공격 속도 +35%"), new(6, new(Haste: 0.70), "공격 속도 +70%")]),
        [ChessFaction.Pandragon] = ("크림슨 크루세이더", [new(2, new(Armor: 15), "방어 +15"), new(4, new(Armor: 35), "방어 +35"), new(6, new(Armor: 70), "방어 +70")]),
        [ChessFaction.Geysir] = ("아포칼립스", [new(2, new(Attack: 0.15), "공격 +15%"), new(4, new(Attack: 0.35), "공격 +35%"), new(6, new(Attack: 0.70), "공격 +70%")]),
        [ChessFaction.SoulSword] = ("영혼의 검", [new(2, new(Leech: 0.12), "준 피해의 12% 회복"), new(4, new(Leech: 0.25), "준 피해의 25% 회복"), new(6, new(Leech: 0.45), "준 피해의 45% 회복")]),
        [ChessFaction.Moebius] = ("뫼비우스의 우주", [new(2, new(Hp: 0.18), "HP +18%"), new(4, new(Hp: 0.40), "HP +40%"), new(6, new(Hp: 0.80), "HP +80%")]),
    };

    /// <summary>직업 시너지 — 그 직업 유닛만 받는다.</summary>
    internal static readonly Dictionary<ChessClass, ChessTier[]> ClassTiers = new()
    {
        [ChessClass.Sword] = [new(2, new(Hp: 0.10, Armor: 15), "HP +10% · 방어 +15"), new(4, new(Hp: 0.25, Armor: 40), "HP +25% · 방어 +40")],
        [ChessClass.Spear] = [new(2, new(Attack: 0.20, Skill: 0.60), "공격 +20% · 기술 +60%")],
        [ChessClass.Swift] = [new(2, new(Crit: 0.20), "치명타 +20%"), new(4, new(Crit: 0.50), "치명타 +50%")],
        [ChessClass.Great] = [new(2, new(Attack: 0.35), "공격 +35%")],
        [ChessClass.Fighter] = [new(2, new(Mana: 6), "칠 때 기력 +6"), new(3, new(Mana: 14, Hp: 0.20), "칠 때 기력 +14 · HP +20%")],
        [ChessClass.Shooter] = [new(2, new(Haste: 0.18), "공격 속도 +18%"), new(4, new(Haste: 0.45), "공격 속도 +45%")],
        [ChessClass.Mage] = [new(2, new(Skill: 0.30), "기술 +30%"), new(4, new(Skill: 0.75, Mana: 5), "기술 +75% · 기력 더 빨리")],
    };

    internal static int IndexOf(string name) => Array.FindIndex(Units, u => u.Name == name);

    // ── 적 라운드 ──

    /// <summary>라운드 — 이름과 적. 라운드가 갈수록 유닛 · 별이 늘고, 5 의 배수는 우두머리가 이끈다.</summary>
    internal static readonly (string Name, bool Boss, ChessFoe[] Foes)[] Rounds =
    [
        R("국경 정찰병", F("나이트", 1, 3, 3)),
        R("정찰대", F("파이크", 1, 3, 3), F("일반병사", 1, 4, 1)),
        R("변방 수비대", F("나이트", 1, 3, 3), F("파이크", 1, 4, 3), F("투창병", 1, 5, 3)),
        R("떠돌이 용병", F("구룡방원", 1, 2, 3), F("코어헌터", 1, 5, 3), F("해커", 1, 3, 1), F("조의선인", 1, 5, 1)),
        B("아두스 베이의 선봉", F("아두스 베이", 1, 3, 3), F("어쌔신", 1, 2, 3), F("알가지", 1, 5, 3), F("카이슬림", 1, 4, 1)),
        R("아델룬 부대", F("아델룬", 2, 3, 3), F("하이델룬", 1, 4, 0), F("일반병사", 1, 2, 1), F("무녀", 1, 5, 1)),
        R("팬드래건 순찰대", F("나이트", 2, 3, 3), F("파이크", 2, 4, 3), F("투창병", 1, 2, 3), F("아이스 마스터", 1, 5, 1)),
        R("발키리 편대", F("발키리", 2, 2, 3), F("게이시르 나이트", 2, 4, 3), F("임페리얼 나이트", 1, 5, 3), F("드래군", 1, 3, 0), F("드래군", 1, 5, 0)),
        R("구룡방", F("구룡방원", 2, 2, 3), F("코어헌터", 2, 4, 3), F("아지다하카", 1, 5, 3), F("해커", 2, 3, 1), F("리차드", 1, 5, 0)),
        B("제임스 더글라스의 포진", F("제임스 더글라스", 2, 3, 0), F("나이트", 2, 2, 3), F("파이크", 2, 4, 3), F("투창병", 2, 5, 3), F("아이스 마스터", 2, 6, 1)),
        R("투르의 기습", F("어쌔신", 2, 1, 3), F("어쌔신", 2, 6, 3), F("알가지", 2, 3, 3), F("아두스 베이", 1, 4, 3), F("카이슬림", 2, 3, 1), F("조의선인", 2, 5, 0)),
        R("뫼비우스 전열", F("아델룬", 2, 2, 3), F("하이델룬", 2, 3, 0), F("루나스권법가", 2, 5, 3), F("일반병사", 2, 2, 0), F("일반병사", 2, 5, 0), F("무녀", 2, 4, 1)),
        R("제국 기갑대", F("임페리얼 나이트", 2, 2, 3), F("게이시르 나이트", 2, 4, 3), F("발키리", 2, 6, 3), F("드래군", 2, 2, 0), F("드래군", 2, 5, 0), F("서번트화이어", 2, 4, 1)),
        R("영혼의 검", F("유진", 1, 2, 3), F("아지다하카", 2, 4, 3), F("코어헌터", 2, 5, 3), F("구룡방원", 2, 6, 3), F("해커", 2, 3, 1), F("리차드", 2, 5, 0)),
        B("철가면", F("철가면", 2, 3, 3), F("임페리얼 나이트", 2, 2, 3), F("게이시르 나이트", 2, 5, 3), F("발키리", 2, 6, 3), F("서번트화이어", 2, 4, 1), F("드래군", 2, 2, 0)),
        R("셰라자드의 결계", F("셰라자드", 2, 4, 0), F("카이슬림", 2, 2, 1), F("아두스 베이", 2, 3, 3), F("알가지", 2, 4, 3), F("어쌔신", 3, 6, 3), F("조의선인", 2, 6, 0)),
        R("크림슨 크루세이더", F("아델라이데", 2, 3, 3), F("나이트", 3, 4, 3), F("파이크", 2, 5, 3), F("제임스 더글라스", 2, 2, 0), F("투창병", 2, 6, 3), F("아이스 마스터", 2, 4, 1), F("버몬트", 1, 2, 3)),
        R("란과 아델룬", F("란", 2, 3, 3), F("아델룬", 3, 4, 3), F("하이델룬", 2, 2, 0), F("루나스권법가", 2, 5, 3), F("일반병사", 2, 3, 0), F("무녀", 2, 5, 1), F("베라모드", 1, 6, 0)),
        R("엇갈린 운명", F("살라딘", 1, 2, 3), F("철가면", 2, 4, 3), F("버몬트", 1, 5, 3), F("크리스티앙", 1, 2, 0), F("셰라자드", 2, 4, 1), F("엠블라", 1, 5, 0), F("유진", 2, 6, 3)),
        B("베라모드", F("베라모드", 2, 4, 0), F("란", 2, 4, 3), F("루나스권법가", 2, 2, 3), F("아델룬", 3, 5, 3), F("하이델룬", 2, 6, 0), F("엠블라", 1, 3, 0), F("무녀", 2, 5, 1), F("일반병사", 3, 2, 0)),
    ];

    private static ChessFoe F(string name, int star, int col, int row) => new(IndexOf(name), star, col, row);
    private static (string, bool, ChessFoe[]) R(string name, params ChessFoe[] foes) => (name, false, foes);
    private static (string, bool, ChessFoe[]) B(string name, params ChessFoe[] foes) => (name, true, foes);

    /// <summary>라운드마다 적의 HP · 공격에 곱하는 배수 — 화면 없이 봇으로 돌려, 짝을 모으고 이자를 챙기는 봇의 승률이 고르게 내려가게 맞춘 값.</summary>
    internal static readonly double[] FoeScale = [1.00, 1.10, 1.00, 1.00, 1.05, 1.05, 0.95, 0.95, 1.00, 0.94, 0.94, 0.92, 0.88, 0.95, 0.74, 0.85, 0.65, 0.78, 0.87, 0.72];

    internal static double FoePower(int round) => FoeScale[round - 1];

    // ── 시너지 셈 ──

    /// <summary>판의 유닛들이 켠 시너지 — 같은 유닛은 하나로 센다.</summary>
    internal static List<(string Name, int Count, ChessTier[] Tiers, int Active, Func<ChessUnitDef, bool> For)> Traits(IEnumerable<int> units)
    {
        var defs = units.Distinct().Select(i => Units[i]).ToList();
        var list = new List<(string, int, ChessTier[], int, Func<ChessUnitDef, bool>)>();
        foreach (var (f, (name, tiers)) in Factions) Add(name, tiers, d => d.Faction == f);
        foreach (var (c, tiers) in ClassTiers) Add(Classes[c].Name, tiers, d => d.Class == c);
        return [.. list.OrderByDescending(t => t.Item4).ThenByDescending(t => t.Item2)];

        void Add(string name, ChessTier[] tiers, Func<ChessUnitDef, bool> match)
        {
            int n = defs.Count(match);
            if (n > 0) list.Add((name, n, tiers, tiers.Count(t => n >= t.Need), match));
        }
    }

    internal static ChessBonus BonusFor(ChessUnitDef def, IEnumerable<int> units) =>
        Traits(units).Where(t => t.Active > 0 && t.For(def)).Aggregate(new ChessBonus(), (sum, t) => sum + t.Tiers[t.Active - 1].Bonus);
}
