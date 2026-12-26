namespace DuelDx;

/// <summary>싸우는 유닛 하나 — 자리는 칸 단위이고, 걷는 동안 <see cref="X"/>/<see cref="Y"/> 가 두 칸 사이를 간다.</summary>
internal sealed class ChessFighter(int unit, int star, bool mine, int col, int row, ChessBonus bonus, double power)
{
    internal readonly int Unit = unit, Star = star;
    internal readonly bool Mine = mine;
    internal int Col = col, Row = row;
    internal double X = col, Y = row;
    internal double FromX = col, FromY = row, MoveAt = -9;

    internal readonly ChessUnitDef Def = ChessData.Units[unit];
    internal readonly ChessBonus Bonus = bonus;
    internal ChessClassStats Stats => ChessData.Classes[Def.Class];

    internal readonly double MaxHp = ChessData.Classes[ChessData.Units[unit].Class].Hp * ChessData.CostPower[ChessData.Units[unit].Cost] * ChessData.StarPower[star] * (1 + bonus.Hp) * power;
    internal readonly double Attack = ChessData.Classes[ChessData.Units[unit].Class].Attack * ChessData.CostPower[ChessData.Units[unit].Cost] * ChessData.StarPower[star] * (1 + bonus.Attack) * power;
    internal readonly double Interval = ChessData.Classes[ChessData.Units[unit].Class].Interval / (1 + bonus.Haste);
    internal readonly int Armor = ChessData.Classes[ChessData.Units[unit].Class].Armor + bonus.Armor;

    internal double Hp, Mana, Cooldown, StunUntil = -1, DeadAt = -1, HitAt = -9;
    internal bool Alive => DeadAt < 0;
    internal bool Moving(double now) => now < MoveAt + ChessBattle.StepSeconds;

    /// <summary>공격 — 겨눈 적과 맞는 때. <see cref="Casting"/> 이면 기술.</summary>
    internal ChessFighter? Target;
    internal double AttackAt = -9, StrikeAt = -1;
    internal bool Casting;

    /// <summary>공격을 시작하고 맞을 때까지(초) — 화면이 그 인물 모션의 타격 키로 바꾼다.</summary>
    internal double Windup = 0.3;

    /// <summary>이 싸움에서 준 피해(기술 포함).</summary>
    internal double Dealt;
}

/// <summary>싸움에서 일어난 일 — 화면이 소리 · 그림으로 옮긴다.</summary>
internal enum ChessEventKind { Attack, Shoot, Hit, Skill, Death }

internal readonly record struct ChessEvent(ChessEventKind Kind, ChessFighter From, ChessFighter? To, double Amount = 0, bool Crit = false);

/// <summary>날아가는 탄(칸 단위).</summary>
internal sealed class ChessShot(ChessFighter from, ChessFighter target, bool skill)
{
    internal readonly ChessFighter From = from, Target = target;
    internal readonly bool Skill = skill;
    internal double X = from.X, Y = from.Y;
}

/// <summary>
/// 실시간 자동 전투 — 모두 가장 가까운 적에게 걸어가 사거리에 들면 친다. 칠 때 · 맞을 때 기력이 차고, 다 차면 다음 공격이 기술이 된다.
/// 화면을 모르며 고정 걸음(<see cref="Tick"/>)으로 돌아 배속 · 화면 빠르기에 결과가 안 흔들린다.
/// </summary>
internal sealed class ChessBattle
{
    internal const double Tick = 1.0 / 30, StepSeconds = 0.38, MaxSeconds = 45, ShotSpeed = 11, FullMana = 100;

    internal readonly List<ChessFighter> Fighters = [];
    internal readonly List<ChessShot> Shots = [];
    internal readonly List<ChessEvent> Events = [];
    internal double Now;
    private readonly Random _rng;

    internal ChessBattle(IEnumerable<ChessPiece> mine, int round, Random rng)
    {
        _rng = rng;
        var board = mine.ToList();
        var ids = board.Select(p => p.Unit).ToList();
        foreach (var p in board) Fighters.Add(new ChessFighter(p.Unit, p.Star, true, p.Col, p.Row, ChessData.BonusFor(p.Def, ids), 1));
        var (_, _, foes) = ChessData.Rounds[round - 1];
        var theirs = foes.Select(f => f.Unit).ToList();
        foreach (var f in foes)
            Fighters.Add(new ChessFighter(f.Unit, f.Star, false, f.Col, f.Row, ChessData.BonusFor(ChessData.Units[f.Unit], theirs), ChessData.FoePower(round)));
        foreach (var f in Fighters)
        {
            f.Hp = f.MaxHp;
            f.Cooldown = 0.15 + rng.NextDouble() * 0.25;   // 다 같이 한꺼번에 안 치게
        }
    }

    internal int Alive(bool mine) => Fighters.Count(f => f.Mine == mine && f.Alive);

    /// <summary>끝났는가 — 시간이 다 되면 못 이긴 것이다.</summary>
    internal bool Done => Alive(true) == 0 || Alive(false) == 0 || Now >= MaxSeconds;
    internal bool Won => Alive(false) == 0 && Alive(true) > 0;

    internal static int Distance(ChessFighter a, ChessFighter b) => Math.Max(Math.Abs(a.Col - b.Col), Math.Abs(a.Row - b.Row));

    internal void Step()
    {
        Now += Tick;
        // 차례가 한쪽에 유리하지 않게 걸음마다 반대로 돈다
        bool back = (int)(Now / Tick) % 2 == 0;
        for (int i = 0; i < Fighters.Count; i++)
        {
            var f = Fighters[back ? Fighters.Count - 1 - i : i];
            if (f.Alive) Act(f);
        }
        foreach (var s in Shots.ToArray())
        {
            double dx = s.Target.X - s.X, dy = s.Target.Y - s.Y, d = Math.Sqrt(dx * dx + dy * dy), go = ShotSpeed * Tick;
            if (!s.Target.Alive) { Shots.Remove(s); continue; }
            if (d > go) { s.X += dx / d * go; s.Y += dy / d * go; continue; }
            Shots.Remove(s);
            if (s.Skill) SkillHit(s.From, s.Target); else Basic(s.From, s.Target);
        }
    }

    private void Act(ChessFighter f)
    {
        double k = Math.Clamp((Now - f.MoveAt) / StepSeconds, 0, 1);
        (f.X, f.Y) = (f.FromX + (f.Col - f.FromX) * k, f.FromY + (f.Row - f.FromY) * k);
        if (Now < f.StunUntil) { f.StrikeAt = -1; return; }
        f.Cooldown -= Tick;
        if (f.StrikeAt >= 0)
        {
            if (Now >= f.StrikeAt) { f.StrikeAt = -1; Release(f); }
            return;
        }
        if (f.Moving(Now)) return;

        if (f.Target is not { Alive: true } t || Distance(f, t) > f.Stats.Range) f.Target = t = Nearest(f)!;
        if (t == null) return;
        if (Distance(f, t) > f.Stats.Range) { Walk(f); return; }
        if (f.Cooldown > 0) return;
        f.Casting = f.Mana >= FullMana;
        if (f.Casting) f.Mana = 0;
        f.Cooldown = f.Interval;
        f.AttackAt = Now;
        f.StrikeAt = Now + Math.Min(f.Windup, f.Interval * 0.8);
        Events.Add(new(ChessEventKind.Attack, f, t));
    }

    private ChessFighter? Nearest(ChessFighter f) =>
        Fighters.Where(e => e.Alive && e.Mine != f.Mine).OrderBy(e => Distance(f, e)).ThenBy(e => Math.Abs(e.Col - f.Col) + Math.Abs(e.Row - f.Row)).FirstOrDefault();

    /// <summary>칠 수 있는 가장 가까운 칸으로 한 걸음 — 칸마다 한 명이라 서로 돌아간다(여덟 쪽 BFS).</summary>
    private void Walk(ChessFighter f)
    {
        const int C = ChessData.Cols, R = ChessData.Rows;
        var taken = new bool[C * R];
        foreach (var o in Fighters) if (o.Alive) taken[o.Row * C + o.Col] = true;
        var from = new int[C * R];
        Array.Fill(from, -1);
        int start = f.Row * C + f.Col;
        from[start] = start;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        int forward = f.Mine ? -1 : 1;
        (int X, int Y)[] steps = [(0, forward), (-1, forward), (1, forward), (-1, 0), (1, 0), (-1, -forward), (1, -forward), (0, -forward)];
        while (queue.Count > 0)
        {
            int at = queue.Dequeue(), c = at % C, r = at / C;
            if (at != start && Fighters.FirstOrDefault(e => e.Alive && e.Mine != f.Mine && Math.Max(Math.Abs(e.Col - c), Math.Abs(e.Row - r)) <= f.Stats.Range) is { } goal)
            {
                while (from[at] != start) at = from[at];
                (f.FromX, f.FromY, f.MoveAt) = (f.Col, f.Row, Now);
                (f.Col, f.Row) = (at % C, at / C);
                f.Target = goal;
                return;
            }
            foreach (var (dx, dy) in steps)
            {
                int nc = c + dx, nr = r + dy, n = nr * C + nc;
                if (nc < 0 || nc >= C || nr < 0 || nr >= R || taken[n] || from[n] >= 0) continue;
                from[n] = at;
                queue.Enqueue(n);
            }
        }
    }

    private void Release(ChessFighter f)
    {
        // 겨눈 적이 그새 쓰러졌으면 사거리 안의 다른 적에게
        var t = f.Target is { Alive: true } now ? now : Nearest(f);
        if (t == null || Distance(f, t) > f.Stats.Range + 1) { if (f.Casting) f.Mana = FullMana; f.Casting = false; return; }
        if (f.Casting)
        {
            f.Casting = false;
            if (f.Def.Class == ChessClass.Shooter) t = Fighters.Where(e => e.Alive && e.Mine != f.Mine).OrderBy(e => e.Hp).First();
            Events.Add(new(ChessEventKind.Skill, f, t));
            if (f.Stats.Range > 1) Shoot(f, t, true); else SkillHit(f, t);
            return;
        }
        f.Mana += 14 + f.Bonus.Mana;
        if (f.Stats.Range > 1) Shoot(f, t, false); else Basic(f, t);
    }

    private void Shoot(ChessFighter f, ChessFighter t, bool skill)
    {
        Shots.Add(new ChessShot(f, t, skill));
        Events.Add(new(ChessEventKind.Shoot, f, t));
    }

    private void Basic(ChessFighter f, ChessFighter t)
    {
        bool crit = _rng.NextDouble() < 0.05 + f.Bonus.Crit;
        Hurt(f, t, f.Attack * (crit ? 1.8 : 1), crit);
    }

    /// <summary>직업마다의 기술 — 수치는 공격력의 몇 배.</summary>
    private void SkillHit(ChessFighter f, ChessFighter t)
    {
        double power = f.Attack * (1 + f.Bonus.Skill);
        var foes = Fighters.Where(e => e.Alive && e.Mine != f.Mine).ToList();
        switch (f.Def.Class)
        {
            case ChessClass.Sword:
                Hurt(f, t, power * 2.6, true);
                f.Hp = Math.Min(f.MaxHp, f.Hp + f.MaxHp * 0.12 * (1 + f.Bonus.Skill));
                break;
            case ChessClass.Spear:
                int dx = Math.Sign(t.Col - f.Col), dy = Math.Sign(t.Row - f.Row);
                foreach (var e in foes.Where(e => Enumerable.Range(1, 4).Any(i => e.Col == f.Col + dx * i && e.Row == f.Row + dy * i))) Hurt(f, e, power * 2.4, true);
                break;
            case ChessClass.Swift:
                for (int i = 0; i < 4; i++) Hurt(f, t, power * 0.95, _rng.NextDouble() < 0.05 + f.Bonus.Crit);
                break;
            case ChessClass.Great:
                foreach (var e in foes.Where(e => Distance(f, e) <= 1)) Hurt(f, e, power * 1.9, true);
                break;
            case ChessClass.Fighter:
                Hurt(f, t, power * 2.2, true);
                t.StunUntil = Math.Max(t.StunUntil, Now + 1.4);
                break;
            case ChessClass.Shooter:
                Hurt(f, t, power * 3.0, true);
                break;
            case ChessClass.Mage:
                foreach (var e in foes.Where(e => Distance(t, e) <= 1))
                {
                    Hurt(f, e, power * 2.1, true);
                    e.StunUntil = Math.Max(e.StunUntil, Now + 0.6);
                }
                break;
        }
    }

    private void Hurt(ChessFighter f, ChessFighter t, double damage, bool crit)
    {
        if (!t.Alive) return;
        damage = Math.Min(t.Hp, damage * 100 / (100 + t.Armor));
        t.Hp -= damage;
        t.HitAt = Now;
        t.Mana = Math.Min(FullMana, t.Mana + 6);
        f.Dealt += damage;
        if (f.Alive) f.Hp = Math.Min(f.MaxHp, f.Hp + damage * f.Bonus.Leech);
        Events.Add(new(ChessEventKind.Hit, f, t, damage, crit));
        if (t.Hp > 0.001) return;
        t.Hp = 0;
        t.DeadAt = Now;
        t.StrikeAt = -1;
        Events.Add(new(ChessEventKind.Death, f, t));
    }
}
