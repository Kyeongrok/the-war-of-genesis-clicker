namespace WarOfGenesis.Assets;

/// <summary>
/// 원본 파트1 아이템 자료(<c>Dats\Item.dat</c>)에 리메이크가 덧대는 값 — 사용자 결정으로 고친 것만 적는다(<see cref="Part1Item.LoadAll"/> 가 건다).
/// </summary>
public static class Part1ItemAdditions
{
    /// <summary>아이템 → (보정 코드, 새 값) 들과 바뀐 설명(null 이면 그대로).</summary>
    private static readonly Dictionary<int, ((int Code, int Value)[] Bonuses, string? Description)> Items = new()
    {
        // 10 유리검 — 저주 SPD −4 → −1(사용자 결정). AC −10 은 그대로.
        [10] = ([(Part1Bonus.Spd, -1)], "가격대 성능비는 우수하지만 저주가 걸려있는 세검(AC-10/SPD-1)"),
    };

    public static Part1Item Apply(Part1Item item)
    {
        if (!Items.TryGetValue(item.Id, out var add)) return item;
        var bonuses = item.Bonuses.ToArray();
        foreach (var (code, value) in add.Bonuses)
        {
            int at = Array.FindIndex(bonuses, b => b.Code == code);
            if (at >= 0) bonuses[at] = (code, value);
            else bonuses = [.. bonuses, (code, value)];
        }
        return item with { Bonuses = bonuses, Description = add.Description ?? item.Description };
    }
}
