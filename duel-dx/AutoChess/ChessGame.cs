namespace DuelDx;

/// <summary>내 유닛 하나 — 벤치면 <see cref="Row"/> 가 −1 이고 <see cref="Col"/> 이 벤치 칸.</summary>
internal sealed class ChessPiece(int unit)
{
    internal readonly int Unit = unit;
    internal int Star = 1, Col, Row = -1;
    internal bool OnBoard => Row >= 0;
    internal ChessUnitDef Def => ChessData.Units[Unit];

    /// <summary>판 값 — 산 값 그대로(합친 것은 들어간 수만큼).</summary>
    internal int Value => Def.Cost * (Star == 1 ? 1 : Star == 2 ? 3 : 9);
}

/// <summary>
/// 창토체스의 규칙 — 골드 · 상점 · 레벨 · 배치 · 셋 합치기 · 라운드 결과. 화면을 모른다(화면 없이 수천 판을 돌려 난이도를 잰다).
/// </summary>
internal sealed class ChessGame(Random rng)
{
    internal int Gold = ChessData.StartGold, Level = ChessData.StartLevel, Exp, Life = ChessData.StartLife, Round = 1, Streak;
    internal bool Locked, Won;
    internal readonly List<ChessPiece> Pieces = [];
    /// <summary>상점 칸의 유닛 번호 — −1 은 산 칸.</summary>
    internal readonly int[] Shop = [-1, -1, -1, -1, -1];

    internal bool Lost => Life <= 0;
    internal bool Over => Won || Lost;
    internal int BoardCount => Pieces.Count(p => p.OnBoard);
    internal IEnumerable<ChessPiece> Board => Pieces.Where(p => p.OnBoard);
    internal (string Name, bool Boss, ChessFoe[] Foes) Enemy => ChessData.Rounds[Round - 1];
    internal int Interest => Math.Min(ChessData.MaxInterest, Gold / ChessData.InterestPer);

    /// <summary>연승 · 연패 보너스 — 2 연속 1, 4 연속 2, 6 연속 3.</summary>
    internal int StreakGold => Math.Min(3, Math.Abs(Streak) / 2);

    internal ChessPiece? At(int col, int row) => Pieces.FirstOrDefault(p => p.Row == row && p.Col == col);

    internal void Begin() => RollShop();

    private void RollShop()
    {
        for (int i = 0; i < Shop.Length; i++)
        {
            int roll = rng.Next(100), cost = 1;
            foreach (int odds in ChessData.Odds[Level]) { if (roll < odds) break; roll -= odds; cost++; }
            var pool = Enumerable.Range(0, ChessData.Units.Length).Where(u => ChessData.Units[u].Cost == cost).ToList();
            Shop[i] = pool[rng.Next(pool.Count)];
        }
    }

    private int FreeBench() => Enumerable.Range(0, ChessData.BenchSize).Where(c => At(c, -1) == null).DefaultIfEmpty(-1).First();

    /// <summary>상점 칸을 산다. 못 사면 까닭을 돌려준다.</summary>
    internal string? Buy(int slot)
    {
        if (slot < 0 || slot >= Shop.Length || Shop[slot] < 0) return "이미 산 칸입니다";
        int unit = Shop[slot], cost = ChessData.Units[unit].Cost, bench = FreeBench();
        if (Gold < cost) return $"골드가 모자랍니다 ({cost - Gold} 더)";
        // 벤치가 차도, 이걸로 셋이 모이면 살 수 있다
        if (bench < 0 && Pieces.Count(p => p.Unit == unit && p.Star == 1) < 2) return "벤치가 꽉 찼습니다";
        Gold -= cost;
        Shop[slot] = -1;
        Pieces.Add(new ChessPiece(unit) { Col = bench < 0 ? ChessData.BenchSize : bench });
        while (Merge()) { }
        return null;
    }

    /// <summary>방금 합쳐져 별이 오른 유닛 — 화면이 보여 주고 비운다.</summary>
    internal ChessPiece? JustMerged;

    /// <summary>같은 유닛 · 같은 별 셋을 하나로 — 판에 선 것이 남는다.</summary>
    private bool Merge()
    {
        var three = Pieces.Where(p => p.Star < ChessData.MaxStar).GroupBy(p => (p.Unit, p.Star)).FirstOrDefault(g => g.Count() >= 3)?
                          .OrderByDescending(p => p.OnBoard).ThenBy(p => p.Col).Take(3).ToList();
        if (three == null) return false;
        Pieces.Remove(three[1]);
        Pieces.Remove(three[2]);
        three[0].Star++;
        JustMerged = three[0];
        return true;
    }

    internal string? Reroll()
    {
        if (Gold < ChessData.RerollCost) return "골드가 모자랍니다";
        Gold -= ChessData.RerollCost;
        Locked = false;
        RollShop();
        return null;
    }

    internal string? BuyExp()
    {
        if (Level >= ChessData.MaxLevel) return "이미 가장 높은 레벨입니다";
        if (Gold < ChessData.ExpCost) return "골드가 모자랍니다";
        Gold -= ChessData.ExpCost;
        AddExp(ChessData.ExpPerBuy);
        return null;
    }

    private void AddExp(int exp)
    {
        if (Level >= ChessData.MaxLevel) return;
        Exp += exp;
        while (Level < ChessData.MaxLevel && Exp >= ChessData.ExpNeed[Level]) { Exp -= ChessData.ExpNeed[Level]; Level++; }
        if (Level >= ChessData.MaxLevel) Exp = 0;
    }

    internal void Sell(ChessPiece p)
    {
        if (Pieces.Remove(p)) Gold += p.Value;
    }

    /// <summary>유닛을 옮긴다 — 내 진영(줄 4~7)이나 벤치(줄 −1). 누가 서 있으면 자리를 바꾼다. 못 옮기면 까닭.</summary>
    internal string? Move(ChessPiece p, int col, int row)
    {
        bool board = row >= 0;
        if (col < 0 || col >= (board ? ChessData.Cols : ChessData.BenchSize) || row >= ChessData.Rows) return "그곳에는 못 둡니다";
        if (board && row < ChessData.Rows / 2) return "아래쪽 내 진영에만 둘 수 있습니다";
        var there = At(col, row);
        if (there == p) return null;
        if (board && !p.OnBoard && there == null && BoardCount >= Level) return $"레벨 {Level} 에는 {Level}명까지 세웁니다";
        if (there != null) (there.Col, there.Row) = (p.Col, p.Row);
        (p.Col, p.Row) = (col, row);
        return null;
    }

    /// <summary>빈자리가 남으면 벤치에서 비싼 유닛부터 세운다 — 근접은 앞줄, 쏘는 유닛은 뒷줄.</summary>
    internal void FillBoard()
    {
        int[] order = [3, 4, 2, 5, 1, 6, 0, 7];
        while (BoardCount < Level && Pieces.Where(p => !p.OnBoard).OrderByDescending(p => p.Value).ThenBy(p => p.Col).FirstOrDefault() is { } p)
        {
            bool melee = ChessData.Classes[p.Def.Class].Range == 1;
            int[] rows = melee ? [4, 5, 6, 7] : [7, 6, 5, 4];
            var (c, r) = rows.SelectMany(row => order.Select(col => (col, row))).First(x => At(x.col, x.row) == null);
            (p.Col, p.Row) = (c, r);
        }
    }

    /// <summary>질 때 깎이는 생명 — 라운드와 살아남은 적 수.</summary>
    internal int LossDamage(int survivors) => 2 + Round / 2 + 2 * survivors;

    /// <summary>
    /// 라운드를 끝낸다 — 이기든 지든 다음 라운드로 가고(마지막 라운드는 이겨야 끝난다), 수입 · 경험치 · 새 상점.
    /// 돌려주는 것은 깎인 생명과 번 골드.
    /// </summary>
    internal (int Damage, int Income) Finish(bool won, int survivors)
    {
        int damage = won ? 0 : LossDamage(survivors);
        Life = Math.Max(0, Life - damage);
        Streak = won ? Math.Max(1, Streak + 1) : Math.Min(-1, Streak - 1);
        bool last = Round >= ChessData.Rounds.Length;
        if (won && last) Won = true;
        if (Over) return (damage, 0);
        int income = ChessData.BaseIncome + Interest + StreakGold + (won ? 1 : 0);
        Gold += income;
        AddExp(ChessData.ExpPerRound);
        if (!last) Round++;
        if (!Locked) RollShop();
        Locked = false;
        return (damage, income);
    }
}
