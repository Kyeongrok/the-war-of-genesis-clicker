namespace DuelDx;

/// <summary>
/// 마비 · 빙결 · 이동 불가로 군단에서 떨어진 부하가 다 풀리면 제 군단으로 돌아오게 한다(사용자 요청 fg-172, 버그 리포트 #188).
/// </summary>
/// <remarks>
/// 원본에는 돌아오는 처리가 없다 — 떼기만 한다(<c>0x1007c3dd → 0x10072fd0</c>, <see cref="BattleScene.DetachFollower"/>). 적 군단도 똑같이 돌아온다.
/// 풀리는 길(3% 굴림 · 큐어 · 아이템 · 다른 상태에 덮임)이 여럿이라 풀리는 자리마다 부르지 않고, 다음 차례를 고르기 앞에서 한꺼번에 본다.
/// </remarks>
/// <param name="host">판의 유닛들을 쥔 창.</param>
internal sealed class LegionReturn(GameWindow host)
{
    /// <summary>군단에서 떼는 상태이상 — 마비 5 · 빙결 6 · 이동 불가 25.</summary>
    private static bool Held(UnitState u) => u.HasStatus(5) || u.HasStatus(6) || u.HasStatus(25);

    /// <summary>떨어지기 직전 — 돌아갈 대장과 진형 칸을 적어 둔다.</summary>
    internal void Remember(UnitState u)
    {
        if ((uint)u.LeaderIndex >= (uint)host._units.Length) return;
        u.HomeLeader = host._units[u.LeaderIndex];
        u.HomeSlot = u.FormationSlot;
    }

    /// <summary>대장을 물려받았다 — 떨어져 있는 부하들도 새 대장에게 돌아가게.</summary>
    internal void LeaderChanged(UnitState old, UnitState now)
    {
        foreach (var u in host._units)
            if (u.HomeLeader == old && u != now) u.HomeLeader = now;
    }

    /// <summary>차례를 고르기 앞 — 풀린 부하를 군단으로 돌려보낸다. 대장이 쓰러졌거나 판 밖이면 혼자 남는다.</summary>
    internal void Sweep()
    {
        foreach (var u in host._units)
            if (u is { Detached: true, Alive: true, OnField: true, IsBusy: false, HomeLeader: { Alive: true, OnField: true, LeaderIndex: < 0 } leader }
                && leader != u && !Held(u) && Array.IndexOf(host._units, leader) is >= 0 and var index)
                Rejoin(u, leader, index);
    }

    private void Rejoin(UnitState u, UnitState leader, int index)
    {
        u.LeaderIndex = index;
        u.FormationSlot = u.HomeSlot;
        u.Detached = false;
        u.HomeLeader = null;
        u.Side = leader.Side;      // 떨어지며 편 3 이 된 내 부하는 다시 편 4 로
        u.Awake = leader.Awake;
        u.Tp = leader.Tp;          // 다시 붙는 부하의 TP 는 대장 것으로 덮는다(0x10072ef0)
        host.StatusScr.RefreshUnitStats(u);
        // 떨어져 있는 사이 대장이 멀리 갔으면 곁으로 걸어온다(SyncFollowers 가 거리 4 안에 들 때까지). 파트1 부대는 대장이 걸을 때 따로 따라온다.
        if (!host._scene.IsPart1)
        {
            var spots = BattleScene.FormationRing.Select(d => (Col: leader.Col + d.Dx, Row: leader.Row + d.Dy))
                .Where(p => p.Col >= 0 && p.Row >= 0 && p.Col < host.Cols && p.Row < host.Rows && host.Btl.CanStand(p.Col, p.Row, u))
                .OrderBy(p => Math.Abs(p.Col - u.Col) + Math.Abs(p.Row - u.Row)).ToList();
            if (spots.Count > 0) host.Btl._followerTarget[u] = spots[0];
        }
        if (BattleScene.Trace)
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "dueldx_trace.log"),
                $"legion return: unit {Array.IndexOf(host._units, u)} chr {u.ChrCode} side {u.Side} ({u.Col},{u.Row}) → leader {index} chr {leader.ChrCode} ({leader.Col},{leader.Row})" + Environment.NewLine);
    }

    /// <summary>
    /// 돌아갈 군단을 안 적던 세이브 — 판을 새로 세울 때의 대장(<paramref name="built"/>)을 돌아갈 곳으로 삼는다.
    /// 그 대장이 쓰러졌으면 같은 레코드에서 대장을 물려받은 부하를 찾는다.
    /// </summary>
    internal void Infer(UnitState u, UnitState? built, int slot)
    {
        if (!u.Detached || built == null) return;
        u.HomeLeader = built.Alive ? built
            : host._units.FirstOrDefault(h => h != u && h is { Alive: true, WasFollower: true, Detached: false, LeaderIndex: < 0 } && h.Record == u.Record);
        u.HomeSlot = slot;
    }
}
