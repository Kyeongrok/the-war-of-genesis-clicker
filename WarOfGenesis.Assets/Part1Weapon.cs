namespace WarOfGenesis.Assets;

/// <summary>
/// 파트1 무기 체계 — 갈래(이름 · 다루는 어빌리티 · 두손 · 기본 공격), 공격력 두 가지(TS · SS), 무기로 치는 세기 식과 그 설명 글을 한곳에 둔다.
/// </summary>
/// <remarks>
/// 무기 공격력은 둘이다(원본 화면 글 「TS:%d SS:%d」, <c>alpha.dll 0x1011c854</c>):
/// <list type="bullet">
/// <item><b>TS</b>(<see cref="Part1Item.Attack"/>) — 기본 공격 · 한 번 크게 치는 기술에 든다. 대검처럼 무거운 무기가 높다.</item>
/// <item><b>SS</b>(<see cref="Part1Item.Ss"/>) — 연속 공격(2연~6연)에 든다. 세검처럼 가벼운 무기가 높다.</item>
/// </list>
/// 전에는 식 · 이름 · 설명이 여러 화면에 따로 있어 SS 가 「무게」로 적혔다(버그 리포트 #190) — 무기 글과 식은 여기만 고친다.
/// </remarks>
public static class Part1Weapon
{
    /// <summary>무기 갈래 하나(아이템 <c>+0x44</c>).</summary>
    /// <param name="Mastery">이 갈래를 끼려면 있어야 하는 어빌리티(<c>0x1009e260</c>).</param>
    /// <param name="BasicAttack">기본 공격 <c>Attack.dat</c> 번호 — 1 칼공격 · 2 창공격 · 3 빔소드공격 · 4 활공격 · 5 단발사격 · 10 빔라이플공격(가설: 이름과 사거리 갈래로 맞췄다).</param>
    /// <param name="TwoHanded">두손 무기 — 끼면 둘째 손이 비어야 한다.</param>
    public sealed record Kind(int Type, string Name, int Mastery, int BasicAttack = 1, bool TwoHanded = false);

    private static readonly Dictionary<int, Kind> Kinds = new Kind[]
    {
        new(1, "단검", 14), new(2, "세검", 10), new(3, "장검", 11), new(4, "곡도", 12), new(5, "대검", 13, TwoHanded: true), new(6, "빔소드", 15, 3),
        new(7, "활", 19, 4, TwoHanded: true), new(8, "권총", 16, 5), new(9, "소총", 17, 5), new(10, "빔라이플", 18, 10), new(11, "창", 20, 2, TwoHanded: true),
        new(22, "필름 장검", 11),
    }.ToDictionary(k => k.Type);

    /// <summary>그 아이템 갈래의 무기 — 무기가 아니면 null.</summary>
    public static Kind? Of(int type) => Kinds.GetValueOrDefault(type);

    /// <summary>이 무기로 치는 기본 공격(<c>Attack.dat</c> 번호) — 맨손은 칼공격 1.</summary>
    public static int BasicAttack(Part1Item? weapon) => (weapon is null ? null : Of(weapon.Type))?.BasicAttack ?? 1;

    /// <summary>쏘는 기본 공격인가(활 · 총 · 빔라이플).</summary>
    public static bool Shoots(Part1Item? weapon) => BasicAttack(weapon) is 4 or 5 or 10;

    /// <summary>무기의 두 공격력 — 「TS 25(단타) · SS 127(연타)」. 0 인 것은 뺀다.</summary>
    public static IEnumerable<string> PowerTexts(Part1Item weapon)
    {
        if (weapon.Attack > 0) yield return $"TS {weapon.Attack}(단타)";
        if (weapon.Ss > 0) yield return $"SS {weapon.Ss}(연타)";
    }

    /// <summary>둘째 손 무기로 치는 세기 식인가(<c>Attack.dat +0x42</c> 가 29~31).</summary>
    public static bool IsSecondHand(int formula) => formula is >= 29 and <= 31;

    /// <summary>무기로 치는 세기 식의 세기 — 무기를 안 쓰는 식(마법 · 회복 …)이면 null. 나머지는 <see cref="Part1Combat.Power"/>.</summary>
    public static int? Power(int formula, Part1Combat.Attacker a)
    {
        var weapon = IsSecondHand(formula) ? a.Weapon2 : a.Weapon1;
        int ts = weapon?.Attack ?? 0, ss = weapon?.Ss ?? 0;
        // 무기 속성 세기 E — 속성 부여 상태(유닛 +0x249~+0x24b)면 ×120/100(0x1003f000). 둘째 손은 부여를 안 받는다.
        int e = weapon?.ElementPower ?? 0;
        if (a.Enchanted && !IsSecondHand(formula)) e = e * 120 / 100;
        return formula switch
        {
            0 or 7 or 29 => (ts + 10) * a.Str + e * e,
            1 or 30 => (a.Dex + a.Skill) * ss / 2 + e * e,
            2 => (ss + ts + 20) * a.Skill / 2 + e * e,
            3 => ss * a.Skill / 2 + ts * a.Str / 2 + e * e,
            4 => (a.Dex + a.Skill) * ss / 3 + ts * a.Str / 3 + e * e,
            31 => (ts + ss) * a.Skill / 2,
            _ => null,
        };
    }

    /// <summary><see cref="Power"/> 의 식을 사람이 읽는 글로 — 「STR × TS」. 무기를 안 쓰는 식이면 null.</summary>
    public static string? FormulaText(int formula) => formula switch
    {
        0 or 7 or 29 => "STR × TS",
        1 or 30 => "(DEX + SKILL) × SS",
        2 or 31 => "SKILL × (TS + SS)",
        3 => "STR × TS + SKILL × SS",
        4 => "STR × TS + (DEX + SKILL) × SS",
        _ => null,
    };
}
