using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 파트1 검 기술 여덟 — 연 · 살 · 비 · 혼 · 파 · 참 · 격 · 광(어빌리티 23~31, 공격 11~50, 레벨마다 다음 공격 번호). 볼트 분석-파트1-검기술 5절.
/// </summary>
/// <remarks>
/// <para>원본 핸들러 <c>0x10045ad0</c>(연 11~15 · 다하카 두번 물기) · <c>0x10045c20</c>(살 16~20) · <c>0x10045df0</c>(비 21~25) · <c>0x10045f50</c>(혼 26~30) ·
/// <c>0x100463d0</c>(파 31~35) · <c>0x10046b20</c>(참 36~40) · <c>0x10046c70</c>(격 41~45) · <c>0x10047220</c>(광 46~50). 앞머리는 모두 종류 2(<see cref="WeaponPrep"/>).
/// 핸들러 안에서 레벨이 다른 것은 연 · 참의 시전자 동작(파트1 동작 11~15 = 2타~6타)뿐이고 나머지는 Attack.dat 의 수치만 다르다.</para>
/// <para>연 · 참은 이펙트 없이 시전자 동작만 걸고, 피해는 그 모션의 타격 키(종류 5)마다 난다(<c>0x10036130</c>). 여기서는 키 틱마다 <c>hit</c> 를 부르고
/// 전투가 키마다 따로 굴려 친다(<see cref="StrikesEachKey"/> — +0x66 을 곱하지 않는다). 전에는 첫 키에 타 수만큼 곱해 한 번만 쳐서
/// 둘째 칼부터는 숫자도 HP 줄음도 없었다(사용자 보고: btl 20141 죠안의 연 두 번째 타격이 안 들어간다).</para>
/// <para>비는 맞은 이를 4칸(160px)까지 밀어낸다(<c>0x100816d0</c>, <see cref="BiKnockback"/> — 버그 리포트 #95 전에는 먼지만 일었다).
/// 혼이 시전자를 겨눈 칸에 옮겨 두는 것은 여기서 하지 않는다 — 혼은 끝날 때까지 겨눈 칸에 서 있고, 판 자리 옮김은 전투(UseWorkRoutine 의 +0x31 = 7 갈래)가 한다.
/// 격의 범위 칸(<c>0x100393b0</c>, 모양 +0x33 = 2)은 칸 목록이 없어서 시전자에서 대상 쪽으로 곧게 R = +0x38 ÷ 4 칸(4~8)과 대상들의 칸으로 어림했다.</para>
/// </remarks>
internal sealed partial class Part1Skill
{
    /// <summary>파트1 검 기술 여덟의 공격 번호(11~50)인가.</summary>
    internal static bool IsWeaponSkill(int attackId) => attackId is >= 11 and <= 50;

    /// <summary>
    /// 연 · 참(· 다하카 두번 물기) work 인가 — 원본은 시전자 모션의 타격 키(종류 5)마다 <c>0x10036130</c> 이 따로 <c>0x1009d440</c> 을 불러
    /// 키마다 명중 · 피함 · 막음을 굴리고 피해를 준다(+0x66 을 세기에 곱하는 것은 AI 의 피해 어림 <c>0x10040985</c> 뿐). 그래서 전투가 타마다 따로 친다.
    /// </summary>
    internal static bool StrikesEachKey(int work) =>
        work >= Part1Game.ChrBase && Part1SkillBook.AttackIdOf(work) is (>= 11 and <= 15) or (>= 36 and <= 40);

    /// <summary>
    /// 시전자 모션의 타격 키(종류 5)로도 치는 파트1 기술인가 — 연 · 참(<see cref="StrikesEachKey"/>)과 풍아열공참(293).
    /// 풍아열공참 핸들러(<c>0x100602a0</c>)는 시전자에게 파트1 동작 14(5연, <c>0x1006041c</c>)를 걸고 맞음 사건은 499 의 하나(<c>0x1006067a</c>)뿐이지만,
    /// 동작 14 의 타격 키 다섯(살라딘 9 · 15 · 21 · 27 · 33틱, 죠안 12 · 30 · 36 · 42 · 48틱 — 키 (식 1/30, 모양 2, 크기 8, 적만))을
    /// 유닛 키 처리 <c>0x10036130</c> 이 따로 쳐서 앞의 다섯 타도 피해가 든다. 그 키 한 타는 키에 적힌 식 · 명중 100 으로 친다(<see cref="Part1Rules.KeySelector"/>).
    /// </summary>
    internal static bool StrikesWithKeys(int work) =>
        StrikesEachKey(work) || work >= Part1Game.ChrBase && Part1SkillBook.AttackIdOf(work) == 293;

    /// <summary>연 · 참을 쓰면 첫 타격 키에 적힐 세기 식(<see cref="Part1Game.StrikeSelectors"/>) — 예상 피해 안내용. 모르면 null.</summary>
    internal static int? FirstStrikeSelector(UnitState u, WorkData w)
    {
        if (!StrikesEachKey(w.Id) || u.Data is not { SpriteId: > Part1Game.ObsBase } d) return null;
        int id = Part1SkillBook.AttackIdOf(w.Id), part1Action = id <= 15 ? id : 11 + id - 36;
        int dir = u.Facing switch { Facing.Up => 0, Facing.Down => 2, _ => 1 };
        int obs = d.SpriteId - Part1Game.ObsBase;
        return (Part1Game.StrikeSelectors(obs, WeaponAction(part1Action), dir) ?? Part1Game.StrikeSelectors(obs, 13, dir))?[0];
    }

    /// <summary>
    /// 적을 안 치는 파트1 기술 — 타이밍 명중 띠를 안 띄운다(사용자 요청 fg-73). 댓쉬 366 · 워프 367 은 세기 식 4(무기)가 적혀 있어도 옮기기만 하고,
    /// 효과 범위 거르기 <c>+0x40</c> = 3(같은 편 · 자신만 — 집중 · 기도 · 블래스 · 스피디 · 배리어 …)은 빗나갈 적이 없다.
    /// </summary>
    internal static bool HitsNoFoe(int work) =>
        work >= Part1Game.ChrBase && Part1Attack.ById(Part1Attack.LoadAll(), Part1SkillBook.AttackIdOf(work)) is { } a && (a.Id is 366 or 367 || a.AreaFilter == 3);

    /// <summary>
    /// 검 기술 하나 — 공격 번호로 나눠 시각표를 깔고 끝나는 틱을 돌려준다. <paramref name="aim"/> 은 겨눈 칸의 발 자리(판 픽셀).
    /// 원본 T = 겨눈 칸에 선 이(+0x206)의 자리, 없으면 칸 가운데.
    /// </summary>
    internal int Weapon(int attackId, List<int> targets, (double X, double Y) aim, Action<int> hit) => attackId switch
    {
        >= 11 and <= 15 => Strike(attackId, targets, aim, hit),
        >= 16 and <= 20 => Sal(targets, aim, hit),
        >= 21 and <= 25 => Bi(targets, aim, hit),
        >= 26 and <= 30 => Hon(targets, aim, hit),
        >= 31 and <= 35 => Pa(targets, hit),
        >= 36 and <= 40 => Strike(11 + attackId - 36, targets, aim, hit),
        >= 41 and <= 45 => Gyeok(attackId, targets, aim, hit),
        >= 46 and <= 50 => Gwang(targets, aim, hit),
        _ => 0,
    };

    /// <summary>그 검 기술이 쓰는 파트1 그림(앞머리 184 · 시전자 모션의 자식 291 · 227 까지) — 파트1 이 없는 PC 에서 쓰기 전에 받아 둔다.</summary>
    internal static int[] WeaponNeeds(int attackId)
    {
        int[] common = [184, 291, 227];
        int[] own = attackId switch
        {
            >= 16 and <= 20 => [183],
            >= 21 and <= 25 => [285, 174],
            >= 26 and <= 30 => [230],
            >= 31 and <= 35 => [107, 615, 672, 619, 359, 246, 245],
            >= 41 and <= 45 => [10, 36],
            >= 46 and <= 50 => [526, 123],
            _ => [],
        };
        return [.. common.Concat(own).Distinct()];
    }

    /// <summary>
    /// 검 기술 앞머리 종류 2(<c>0x100437e0</c>, 24틱) — 시전자 머리 위(z+100)에 Obs 184:0(소리 83), 카메라를 시전자에,
    /// 대상 쪽을 보고 공격 자세(파트1 동작 9)를 붙든다. 24틱에 자세를 한 번 더 걸고 다음 틱에 핸들러가 돈다.
    /// </summary>
    private int WeaponPrep(UnitState user, (double X, double Y) aim)
    {
        var (hx, hy) = _home;
        Put(184, 0, 0, hx, hy - 100 * 0.6, sounds: true);
        host.Btl.CenterOnUnit(user);
        if (aim != _home) user.Facing = FacingOf(aim.X - hx, aim.Y - hy);
        user.PlayAction(Part2Action(9), 25 / TicksPerSecond);
        _afterPrep = (9, 5, false);   // 24틱에 공격 자세를 한 번 더(잠그지 않는다)
        return 25;
    }

    /// <summary>연 · 참 — 대상 쪽을 보고 파트1 동작 11~15(2타~6타)를 한 번. 모션의 타격 키마다 대상들을 친다.</summary>
    private int Strike(int part1Action, List<int> targets, (double X, double Y) aim, Action<int> hit)
    {
        var user = _user;
        var t = TargetPoint(targets, aim);
        user.Facing = FacingOf(t.X - _home.X, t.Y - _home.Y);
        var (length, hits, selectors) = PlayStrike(user, part1Action);
        UseKeyLine(part1Action);
        KeyHits(hits, selectors, targets, hit);
        return length + 1;
    }

    /// <summary>
    /// 모션 타격 키 틱마다 대상들을 친다(<c>0x10036130</c>). 원본은 Attack.dat 의 세기 식(연 1)이 아니라 <b>타격 키에 적힌 식</b>으로 친다
    /// (0x10036130 → 0x1003f3c0(키[0], …, 명중 100)) — 마장기(아론다이트 · Mk3)의 연 키는 0 = 기본 공격 식이라 한 타가 기본 공격만큼 든다.
    /// 전에는 늘 식 1((DEX + SKILL)·W/2)로 쳐서 무기 ATK 가 큰 마장기의 연이 기본 공격의 10분의 1 남짓이었다(댓글 제보 fg-121).
    /// </summary>
    private void KeyHits(List<int> hits, List<int?> selectors, List<int> targets, Action<int> hit)
    {
        for (int i = 0; i < hits.Count; i++)
        {
            int? selector = i < selectors.Count ? selectors[i] : null;
            foreach (int ti in targets)
            {
                Later(hits[i], () =>
                {
                    host.Btl.Part1.KeySelector = selector;
                    try { hit(ti); }
                    finally { host.Btl.Part1.KeySelector = null; }
                });
                // 큰 유닛은 키가 칠한 칸 가운데 차지한 칸 수만큼 맞는다(UseKeyLine, 버그 리포트 #86).
                if (_tileCells is not { } tiles || host._units[ti] is not { } u || !host.Btl.Part1Big(u)) continue;
                int covered = tiles.Count(c => host.Btl.Covers(u, c.Col, c.Row));
                for (int k = 1; k < covered; k++)
                    Later(hits[i] + _tileSpacing * k, () =>
                    {
                        host.Btl.Part1.KeySelector = selector;
                        TileStrike = true;
                        try { hit(ti); }
                        finally { TileStrike = false; host.Btl.Part1.KeySelector = null; }
                    });
            }
        }
    }

    /// <summary>살 — 시전자가 베고(파트1 동작 19), 15틱 뒤 대상 위(z+40)에 칼금 183(모션 0~2 중 하나)이 서며 한 틱 뒤 친다.</summary>
    private int Sal(List<int> targets, (double X, double Y) aim, Action<int> hit)
    {
        var user = _user;
        var t = TargetPoint(targets, aim);
        user.Facing = FacingOf(t.X - _home.X, t.Y - _home.Y);
        int last = Swing(user, 19, 8);
        foreach (var (ti, (tx, ty)) in Points(targets, aim))
        {
            int m = Rand(3);
            Put(183, m, 15, tx, ty - 40 * 0.6, sounds: true);
            if (ti >= 0) HitAt(16, ti, hit);
            last = Math.Max(last, 15 + Length(183, m));
        }
        return last + 1;
    }

    /// <summary>
    /// 비 — 시전자가 던지는 동작(파트1 동작 17)을 하고 15틱 뒤 검기 285:0(소리 96)이 시전자 z+60 에서 대상 z+60 으로 난다(빠르기 5 × 1.3, 최대 40).
    /// 가는 길에 처음 닿은 적을 그 자리에서 치고 멈춘다(<c>0x1007db00</c>). 원본은 그 적을 4칸 밀어내며 틱마다 먼지 174:3~5 둘을 일으킨다.
    /// </summary>
    private int Bi(List<int> targets, (double X, double Y) aim, Action<int> hit)
    {
        var user = _user;
        var (hx, hy) = _home;
        var t = TargetPoint(targets, aim);
        user.Facing = FacingOf(t.X - hx, t.Y - hy);
        int last = Swing(user, 17, 8);
        (double X, double Y) from = (hx, hy - 60 * 0.6), to = (t.X, t.Y - 60 * 0.6);
        var flight = Move(from, to, 5, 1.3);
        // 처음 닿는 적 — 길 위에서 그 발 자리에 반 칸(20px) 안으로 들어오는 첫 틱.
        int victim = -1, at = flight.Count;
        foreach (int ti in targets)
        {
            var (ux, uy) = host.Btl.UnitFoot(host._units[ti]);
            for (int k = 0; k < Math.Min(at, flight.Count); k++)
                if (Math.Abs(flight[k].X - ux) < 20 && Math.Abs(flight[k].Y + 60 * 0.6 - uy) < 20 * 0.8) { (victim, at) = (ti, k + 1); break; }
        }
        if (victim < 0 && targets.Count > 0) victim = targets[0];
        var path = flight.Take(at).Prepend(from).ToList();
        Along(285, 0, 15, AsPath(path), life: path.Count, sounds: true);
        Later(15, () => host.Btl.CenterOn(t.X, t.Y));
        int arrive = 15 + path.Count - 1;
        last = Math.Max(last, arrive);
        if (victim >= 0)
        {
            HitAt(arrive, victim, hit);
            last = Math.Max(last, BiKnockback(user, host._units[victim], arrive));
        }
        return last + 1;
    }

    /// <summary>비에 밀리지 않는 인물 — 원본 <c>0x1007db00</c> 이 유닛 +0x6c(Chr) = 0x270 이면 이동기를 안 싣는다.</summary>
    private const int BiUnpushableChr = 0x270;

    /// <summary>
    /// 비의 밀어내기(버그 리포트 #95) — 검기 탄 틱 <c>0x1007db00</c> 이 맞은 적을 탄 출발점(시전자)에서 그 적 쪽 4방향으로 160px(4칸) 너머 점까지
    /// 이동기 <c>0x100816d0</c> 에 싣는다: <c>+0xc8(유닛, 동작 5(맞음), 그 방향, 점, 빠르기 25, ×0.85, 1)</c>. 이동기 틱 <c>0x100819e0</c> 은 1틱에 맞음 동작을
    /// 붙들고(반복 1000) 판 자리에서 빼며, Attack 21~25 면 틱마다 먼지 174:3~5 둘을 (x ± rand%20, y+20)에 일으키고 <b>다음 칸이 차 있으면</b>(<c>0x10089bf0</c>) 멈춘다.
    /// 큰 유닛(+0xb9 ≠ 0)과 Chr 0x270 은 안 민다. 피해는 같은 틱에 바로 든다 — 쓰러질 적도 밀린 칸에서 쓰러진다.
    /// 맞음 동작은 원본처럼 미는 방향으로 건다. 끝나는 틱을 돌려준다. 전에는 판 상태를 바꾸지 않으려고 먼지만 그 자리에서 일었다.
    /// </summary>
    private int BiKnockback(UnitState user, UnitState victim, int arrive)
    {
        var (vx, vy) = host.Btl.UnitFoot(victim);
        if (host.Btl.Part1Big(victim) || victim.ChrCode == Part1Game.ChrBase + BiUnpushableChr) return arrive;
        int dir = Dir4((victim.Col - user.Col) * 40.0, (victim.Row - user.Row) * 40.0 * 0.8);
        var (dc, dr) = dir switch { 0 => (0, -1), 1 => (-1, 0), 3 => (1, 0), _ => (0, 1) };
        // 160px 를 빠르기 25 × 0.85 로 — 틱마다 간 거리(px).
        var flight = Move((0, 0), (160, 0), 25, 0.85).Select(p => p.X).ToList();
        // 다음 칸이 차거나 막히거나 걸어서 못 오르내릴 높이면 거기서 멈춘다 — 판 칸(40px) 단위로 미리 센다.
        int moved = 0;
        for (int col = victim.Col, row = victim.Row; moved < 4 && host.Btl.CanBePushed(col, row, col + dc, row + dr, victim); col += dc, row += dr) moved++;
        double reach = moved * 40.0;
        var steps = new List<double>();
        foreach (double d in flight)
        {
            steps.Add(Math.Min(d, reach));
            if (d >= reach) break;
        }
        if (BattleScene.Trace)
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "dueldx_trace.log"),
                $"part1 bi knockback {victim.ChrCode}({victim.Col},{victim.Row}) dir {dir} → {moved} cells, {steps.Count} ticks" + Environment.NewLine);
        int start = arrive + 1;
        Later(start, () =>
        {
            if (!victim.OnField) return;
            victim.Facing = FacingOf4(dir);
            Act(victim, 5, BattleScene.HitAction, repeat: 0);
            if (moved > 0) victim.BeginSlide(victim.Col + dc * moved, victim.Row + dr * moved);
        });
        for (int k = 0; k < steps.Count; k++)
        {
            double along = steps[k];
            if (moved > 0) Later(start + k, () => victim.SetSlide(along / reach));
            double sx = vx + dc * along, sy = vy + dr * along * 0.8;
            for (int n = 0; n < 2; n++) Put(174, Rand(3) + 3, start + k, sx + (Rand(2) == 0 ? -1 : 1) * Rand(20), sy + 20 * 0.8);
        }
        int end = start + steps.Count;
        Later(end, () =>
        {
            if (moved > 0) victim.SetSlide(1);
            if (victim.Alive && victim.Hp > 0) victim.PlayAction(ObsMotionTable.ActionStand, 0);
        });
        return end + Length(174, 3);
    }

    /// <summary>
    /// 혼 — 소리 1892, 시전자 발치에 칼바람 230(위·아래는 모션 0, 옆은 1), 시전자가 돌진 자세(파트1 동작 18)로 겨눈 칸까지 빠르기 20 × 1.8 로 내달린다.
    /// 틱마다 자기 그림의 잔상을 남기고, 지나는 칸의 적을 그 칸에 들어설 때 친다(<c>0x100769b0</c>). 닿으면 돌진 자세 두 번 → 내려 베기(동작 21).
    /// </summary>
    private int Hon(List<int> targets, (double X, double Y) aim, Action<int> hit)
    {
        var user = _user;
        var (hx, hy) = _home;
        var t = aim != _home ? aim : TargetPoint(targets, aim);
        int dir = Dir4(t.X - hx, t.Y - hy);
        user.Facing = FacingOf4(dir);
        Sound(1892, 0);
        // 칼바람 — 방향마다 자리 · 모션이 다르다(표 0x100463c0). 오른쪽은 뒤집는다.
        switch (dir)
        {
            case 0: Put(230, 0, 0, hx, hy); break;
            case 1: Put(230, 1, 0, hx, hy); break;
            case 2: Put(230, 0, 0, hx, hy + 20 * 0.8); break;
            default: Put(230, 1, 0, hx + 20, hy, mirror: true); break;
        }

        var dash = Move(_home, t, 20, 1.8);
        Act(user, 18, 1, repeat: 0);
        Later(0, () => host.Btl.CenterOn(t.X, t.Y));
        int body = user.Data?.SpriteId ?? 0;
        bool ghosts = body > Part1Game.ObsBase && host.UiFor(body) != null;
        var (gm, gmirror) = BodyMotion(18, dir);
        for (int k = 0; k < dash.Count; k++)
            if (ghosts) Along(body, gm, k, [(0, dash[k].X, dash[k].Y)], life: 14, mirror: gmirror, fadeFrom: 0.7, fadeTo: 0.1, rawObs: true);
        // 지나는 칸 — 대상마다 길에서 가장 가까운 틱에 친다.
        foreach (int ti in targets)
        {
            var (ux, uy) = host.Btl.UnitFoot(host._units[ti]);
            int best = 0;
            for (int k = 1; k < dash.Count; k++)
                if (Dist(dash[k], (ux, uy)) < Dist(dash[best], (ux, uy))) best = k;
            HitAt(best + 1, ti, hit);
        }
        int arrive = dash.Count, c1 = arrive + 2, c1Len = 2 * ActionTicks(user, 18, 1), c2 = c1 + c1Len + 2;
        Later(c1, () => Act(user, 18, 1, repeat: 2));
        Later(c2, () => Swing(user, 21, 8));
        int last = c2 + ActionTicks(user, 21, 8);
        // 원본은 시전자가 그 칸에 남는다 — 끝날 때까지 그 자리에 붙들어 둔다.
        var held = new List<(double X, double Y)>(dash);
        while (held.Count < last + 1) held.Add(t);
        Carry(0, held);
        return last + 1;
    }

    /// <summary>
    /// 파 — 소리 2043. 시전자가 보는 쪽에서 시계 방향으로 네 번 돌아 다시 그 쪽까지 다섯 걸음(파트1 동작 20 을 세 번씩). 걸음마다 자기 잔상이 그 쪽으로 80px 밀려나며 바래고,
    /// 칼금 107 · 615 · 672 · 619 · 359 · 246 이 시전자에 겹친다. 끝으로 마무리 칼금 245 가 서고, 그것이 사라질 때 둘레(맨해튼 2칸)를 친다(<c>0x10076950</c>).
    /// </summary>
    private int Pa(List<int> targets, Action<int> hit)
    {
        var user = _user;
        var (hx, hy) = _home;
        int d0 = Dir4Of(user.Facing);
        Sound(2043, 0);
        int step = 3 * ActionTicks(user, 20, 5);
        int body = user.Data?.SpriteId ?? 0;
        bool ghosts = body > Part1Game.ObsBase && host.UiFor(body) != null;
        int start = 0, last = 0;
        for (int k = 0; k < 5; k++)
        {
            int dir = ((d0 - k) % 4 + 4) % 4, next = ((d0 - k - 1) % 4 + 4) % 4;
            int s = start;
            Later(s, () => { user.Facing = FacingOf4(dir); Act(user, 20, 5, repeat: 3); });
            // 잔상 — 그 쪽 80px 의 점을 빠르기 2 × 2.0 으로 따라가며 3틱마다 한 단계씩 8 → 1 로 바랜다(21틱).
            if (ghosts)
            {
                var (ox, oy) = PaOffsets[dir];
                var slide = Move(_home, (hx + ox, hy + oy * 0.8), 2, 2.0);
                var (gm, gmirror) = BodyMotion(20, next);
                Along(body, gm, s, AsPath(slide.Prepend(_home).ToList()), life: 21, mirror: gmirror, fadeFrom: 0.8, fadeTo: 0.1, rawObs: true);
            }
            Put(107, Rand(3), s, hx, hy);
            Put(615, Rand(4), s, hx, hy);
            Put(672, Rand(3), s, hx, hy);
            Put(619, Rand(3), s, hx, hy);
            Put(359, Rand(3), s, hx, hy);
            Put(246, Rand(6), s, hx, hy);
            last = Math.Max(last, s + Math.Max(21, Length(107, 0)));
            start = s + step + 2;
        }
        // 마무리 칼금 — 처음 방향(위 0 · 왼 12 · 아래 8 · 오른 4)으로, 사라질 때 친다.
        int fin = d0 switch { 0 => 0, 1 => 12, 2 => 8, _ => 4 };
        Put(245, fin, start, hx, hy);
        int end = start + Length(245, fin);
        foreach (int ti in targets) HitAt(end, ti, hit);
        return Math.Max(last, end) + 1;
    }

    /// <summary>파 잔상이 밀려나는 쪽(월드 — 0 위 · 1 왼 · 2 아래 · 3 오른, 표 0x10046b00).</summary>
    private static readonly (int X, int Y)[] PaOffsets = [(0, -80), (-80, 0), (0, 80), (80, 0)];

    /// <summary>
    /// 격 — 시전자가 내려치고(파트1 동작 22) 범위 칸마다 시전자에서의 거리 d 에 따라 20 + d/10 틱 뒤 땅이 터진다(Obs 10:0, 소리 8). 터지는 그 칸을 한 틱 뒤 친다.
    /// 칸마다 돌 조각 36:0 열 개가 솟는다(빠르기 5~14 × 0.95, 0~19틱 더 늦게). 21틱쯤 카메라가 그 쪽으로 옮겨 간다.
    /// </summary>
    private int Gyeok(int attackId, List<int> targets, (double X, double Y) aim, Action<int> hit)
    {
        var user = _user;
        var (hx, hy) = _home;
        var t = TargetPoint(targets, aim);
        int dir = Dir4(t.X - hx, t.Y - hy);
        user.Facing = FacingOf4(dir);
        int last = Swing(user, 22, 8);
        // 범위 칸 — 대상 쪽으로 곧게 R 칸(+0x38 ÷ 4: Lv1 4 … Lv5 8)과 대상들의 칸.
        int reach = 4 + Math.Clamp(attackId - 41, 0, 4);
        var (ux, uy) = PaOffsets[dir];
        var cells = new List<(int Target, double X, double Y)>();
        for (int k = 1; k <= reach; k++) cells.Add((-1, hx + ux / 2.0 * k, hy + uy / 2.0 * k * 0.8));
        foreach (int ti in targets)
        {
            var (fx, fy) = host.Btl.UnitFoot(host._units[ti]);
            cells.RemoveAll(c => c.Target < 0 && Math.Abs(c.X - fx) < 20 && Math.Abs(c.Y - fy) < 16);
            cells.Add((ti, fx, fy));
        }
        foreach (var (ti, x, y) in cells)
        {
            double d = Math.Sqrt((x - hx) * (x - hx) + (y - hy) / 0.8 * ((y - hy) / 0.8));
            int at = 20 + (int)(d / 10);
            Put(10, 0, at, x, y);
            if (ti >= 0) HitAt(at + 1, ti, hit);
            for (int n = 0; n < 10; n++)
                Rise(36, 0, at + Rand(20), x + (Rand(2) == 0 ? -1 : 1) * Rand(20), y + (Rand(2) == 0 ? -1 : 1) * Rand(20) * 0.8, Rand(10) + 5, 0.95);
            last = Math.Max(last, at + 20 + Math.Max(Length(10, 0), Length(36, 0)));
        }
        Later(21, () => host.Btl.CenterOn(hx + ux / 2.0 * reach / 2, hy + uy / 2.0 * reach / 2 * 0.8));
        return last + 1;
    }

    /// <summary>광 — 시전자가 기술 동작(파트1 동작 23)을 하고 51틱 뒤 대상에 빛기둥 526:0(z+20, 소리 8)과 터짐 123:0(소리 64)이 서며 한 틱 뒤 친다.</summary>
    private int Gwang(List<int> targets, (double X, double Y) aim, Action<int> hit)
    {
        var user = _user;
        var t = TargetPoint(targets, aim);
        user.Facing = FacingOf(t.X - _home.X, t.Y - _home.Y);
        int last = Swing(user, 23, 8);
        foreach (var (ti, (tx, ty)) in Points(targets, aim))
        {
            Put(526, 0, 51, tx, ty - 20 * 0.6, sounds: true);
            Put(123, 0, 51, tx, ty, sounds: true);
            if (ti >= 0) HitAt(52, ti, hit);
        }
        return Math.Max(last, 51 + Math.Max(Length(526, 0), Length(123, 0))) + 1;
    }

    // ---- 도움 ----

    /// <summary>원본 T — 첫 대상의 발 자리, 없으면 겨눈 칸.</summary>
    private (double X, double Y) TargetPoint(List<int> targets, (double X, double Y) aim) =>
        targets.Count > 0 ? ((double, double))host.Btl.UnitFoot(host._units[targets[0]]) : aim;

    /// <summary>대상마다의 발 자리 — 대상이 없으면 겨눈 칸 하나(번호 −1).</summary>
    private List<(int Target, (double X, double Y) At)> Points(List<int> targets, (double X, double Y) aim) =>
        targets.Count > 0 ? [.. targets.Select(ti => (ti, ((double, double))host.Btl.UnitFoot(host._units[ti])))] : [(-1, aim)];

    private static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>파트1 네 방향(<c>0x10019de0</c>) — |dx| ≥ |dy| 면 왼 1 · 오른 3, 아니면 위 0 · 아래 2. dy 는 화면 값이라 월드로 되돌려 잰다.</summary>
    private static int Dir4(double dx, double dy) => Math.Abs(dx) >= Math.Abs(dy / 0.8) ? (dx < 0 ? 1 : dx > 0 ? 3 : 2) : (dy < 0 ? 0 : 2);

    private static int Dir4Of(Facing f) => f switch { Facing.Up => 0, Facing.Left => 1, Facing.Right => 3, _ => 2 };

    private static Facing FacingOf4(int dir) => dir switch { 0 => Facing.Up, 1 => Facing.Left, 3 => Facing.Right, _ => Facing.Down };

    /// <summary>파트1 동작 → 이 게임 동작. 11 · 12 는 2타 · 3타(13 · 14), 13~15 는 비어 있는 40 뒤 자리(ActionMap 에 넣어야 생긴다), 16 이상은 40 뒤.</summary>
    private static int WeaponAction(int part1) => part1 switch
    {
        11 => 13,
        12 => 14,
        >= 13 and <= 15 => Part1Game.ExtraBase + part1,
        _ => Part2Action(part1),
    };

    /// <summary>시전자 그림(잔상)의 모션 번호 — 파트1 SetAction 처럼 위 0 · 옆 1 · 아래 2, 오른쪽(3)은 옆을 뒤집는다.</summary>
    private static (int Motion, bool Mirror) BodyMotion(int part1Action, int dir4) =>
        (WeaponAction(part1Action) * 3 + (dir4 is 0 ? 0 : dir4 is 2 ? 2 : 1), dir4 == 3);

    /// <summary>그 동작 한 번의 길이(틱) — 그림에 없으면 <paramref name="fallback"/>(이 게임 동작)의 길이.</summary>
    private int ActionTicks(UnitState u, int part1Action, int fallback)
    {
        if (!host._sprites.TryGetValue(u.ChrCode, out var sprite)) return 1;
        int action = WeaponAction(part1Action), use = sprite.RawClip(action * 3) != null ? action : fallback;
        return Math.Max(1, (int)Math.Round(sprite.ActionSeconds(use, u.Facing) * TicksPerSecond));
    }

    /// <summary>시전자에게 파트1 동작을 지금 한 번 건다 — 그 모션의 소리(휘두르는 소리)도 낸다. 걸린 틱.</summary>
    private int Swing(UnitState u, int part1Action, int fallback)
    {
        if (!host._sprites.TryGetValue(u.ChrCode, out var sprite)) return 0;
        int action = WeaponAction(part1Action), use = sprite.RawClip(action * 3) != null ? action : fallback;
        double once = Math.Max(1 / TicksPerSecond, sprite.ActionSeconds(use, u.Facing));
        u.PlayAction(use, once);
        host.ScheduleActionSounds(u, use);
        return (int)Math.Round(once * TicksPerSecond);
    }

    /// <summary>
    /// 연 · 참의 칼질 — 파트1 동작 11~15 를 지금 걸고 (걸린 틱, 때리는 틱들)을 돌려준다. 때리는 틱은 그 모션의 타격 키에서 읽고,
    /// 키가 없으면 살라딘(Obs 196)의 키 자리. 4타~6타 동작이 그림에 없으면 2타 · 3타를 이어 붙인다(4 = 2+2 · 5 = 2+3 · 6 = 3+3).
    /// </summary>
    private (int Length, List<int> Hits, List<int?> Selectors) PlayStrike(UnitState u, int part1Action)
    {
        int[] keys = StrikeKeys[Math.Clamp(part1Action - 11, 0, 4)];
        if (!host._sprites.TryGetValue(u.ChrCode, out var sprite)) return (keys[^1] + 6, [.. keys], []);
        bool Has(int a) => sprite.RawClip(a * 3) != null;
        int Ticks(int a) => Math.Max(1, (int)Math.Round(sprite.ActionSeconds(a, u.Facing) * TicksPerSecond));
        List<int> HitsOf(int a, int[] fallback) =>
            sprite.Clip(a, u.Facing)?.Hits is { Count: > 0 } h ? [.. h.Select(x => x.Start).OrderBy(x => x)] : [.. fallback];
        // 타격 키마다 적힌 세기 식(0x10036130 → 0x1003f3c0(키[0], …)) — 그 동작의 타 수만큼, 모르면 null(Attack.dat 식).
        List<int?> SelectorsOf(int a, int count)
        {
            var s = u.Data is { SpriteId: > Part1Game.ObsBase } d
                ? Part1Game.StrikeSelectors(d.SpriteId - Part1Game.ObsBase, a, u.Facing switch { Facing.Up => 0, Facing.Down => 2, _ => 1 }) : null;
            return s is { } list && list.Count == count ? [.. list.Select(x => (int?)x)] : [.. Enumerable.Repeat<int?>(null, count)];
        }
        int own = WeaponAction(part1Action);
        if (Has(own))
        {
            int len = Ticks(own);
            u.PlayAction(own, len / TicksPerSecond);
            host.ScheduleActionSounds(u, own);
            var ownHits = HitsOf(own, keys);
            return (len, ownHits, SelectorsOf(own, ownHits.Count));
        }
        // 이어 붙이기 — 앞 동작이 끝나는 틱에 뒤 동작을 건다.
        (int A, int B) pair = part1Action switch { 13 => (13, 13), 14 => (13, 14), 15 => (14, 14), _ => (13, -1) };
        int a = Has(pair.A) ? pair.A : 8;
        int la = Ticks(a);
        u.PlayAction(a, la / TicksPerSecond);
        host.ScheduleActionSounds(u, a);
        var hits = HitsOf(a, a == 13 ? StrikeKeys[0] : [9]);
        var selectors = SelectorsOf(a, hits.Count);
        if (pair.B < 0 || !Has(pair.B)) return (la, hits, selectors);
        int b = pair.B, lb = Ticks(b);
        Later(la, () => { u.PlayAction(b, lb / TicksPerSecond); host.ScheduleActionSounds(u, b); });
        var later = HitsOf(b, b == 13 ? StrikeKeys[0] : StrikeKeys[1]);
        hits.AddRange(later.Select(x => la + x));
        selectors.AddRange(SelectorsOf(b, later.Count));
        return (la + lb, hits, selectors);
    }

    /// <summary>살라딘(Obs 196)의 동작 11~15 타격 키 틱(종류 5) — 아홉 인물이 모두 같다(Part1Game.ActionMap 주석).</summary>
    private static readonly int[][] StrikeKeys =
    [
        [9, 18], [9, 15, 21], [9, 15, 21, 27], [9, 15, 21, 27, 33], [9, 15, 18, 21, 24, 54],
    ];
}
