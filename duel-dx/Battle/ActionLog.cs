using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>
/// 행동 기록 — 우리 편 인물이 행동할 때마다 한 줄씩, 무슨 어빌리티로 누구에게 피해를 얼마나 주고 몇을 쓰러뜨리고 경험치를 얼마 얻었는지 적는다
/// (사용자 요청 menu-140, 원본에 없다). 보는 곳은 전투 통계 창의 「행동 기록」 탭(<see cref="StatsScreen"/>).
/// </summary>
/// <remarks>
/// 합계만 세는 <see cref="BattleStats"/> 와 다르게 동맹(편 3)도 적고, <b>군단 부하 · 용병이 대장과 함께 친 것은 대장의 그 행동에 넣는다</b> —
/// 부하가 쓰러뜨린 경험치도 대장이 받아서다. 물체(포탑 따위)에 준 피해도 넣는다. 판을 새로 열거나 불러오면 비운다(세이브에 안 싣는다).
/// 행동 밖에서 얻은 것(상태이상으로 쓰러짐 · 피해 반사)은 제 줄을 따로 둔다.
/// </remarks>
internal sealed class ActionLog(GameWindow host)
{
    internal sealed class Entry
    {
        internal required int Turn { get; init; }
        internal required UnitState Unit { get; init; }
        internal required WorkData? Work { get; init; }
        internal required string Who { get; init; }
        internal required string What { get; init; }
        internal readonly HashSet<object> Targets = [];
        internal string FirstTarget = "";
        internal int Hits, Misses, Kills, Broken, Exp;
        internal long Damage, Heal;
        /// <summary>기대 피해 — 때린(빗나간 것도) 타마다의 평균값을 더한 것.</summary>
        internal double Expected;

        internal string TargetText => Targets.Count > 1 ? $"{FirstTarget} 외 {Targets.Count - 1}" : FirstTarget;
    }

    /// <summary>이번 전투의 행동 — 오래된 것부터.</summary>
    internal readonly List<Entry> _entries = [];

    /// <summary>우리 편 인물마다 받은 차례 수 — 턴당 피해(DPT)의 나눗수. 걷기만 하거나 쉰 차례도 센다.</summary>
    private readonly Dictionary<UnitState, int> _turns = [];

    /// <summary>인물 하나의 이번 전투 합계.</summary>
    internal sealed record Person(UnitState Unit, string Who, int Turns, int Hits, int Misses, long Damage, double Expected, int Kills, long Heal, int Exp)
    {
        /// <summary>턴당 피해(Damage Per Turn) — 준 피해 ÷ 받은 차례. 차례를 받기 전에 반격만 했으면 한 차례로 친다.</summary>
        internal double Dpt => (double)Damage / Math.Max(1, Turns);
        /// <summary>기대 DPT — 운(명중 · 크리티컬 · 편차)을 뺀 평균. 실제가 이보다 크면 운이 좋았던 것이다.</summary>
        internal double ExpectedDpt => Expected / Math.Max(1, Turns);
        internal int HitPercent => Hits + Misses > 0 ? Hits * 100 / (Hits + Misses) : -1;
    }

    /// <summary>우리 편 인물마다의 합계 — 턴당 피해가 큰 것부터. 차례만 받고 아무것도 안 한 인물도 나온다.</summary>
    internal List<Person> People()
    {
        var acts = _entries.ToLookup(e => e.Unit);
        return [.. _turns.Keys.Union(_entries.Select(e => e.Unit)).Select(u => new Person(u, NameOf(u), _turns.GetValueOrDefault(u), acts[u].Sum(e => e.Hits), acts[u].Sum(e => e.Misses), acts[u].Sum(e => e.Damage), acts[u].Sum(e => e.Expected), acts[u].Sum(e => e.Kills), acts[u].Sum(e => e.Heal), acts[u].Sum(e => e.Exp)))
            .OrderByDescending(p => p.Dpt).ThenByDescending(p => p.Turns)];
    }

    /// <summary>차례가 왔다.</summary>
    internal void TurnStarted(UnitState u)
    {
        if (u.IsAlly && host.Btl._demo == null) _turns[u] = _turns.GetValueOrDefault(u) + 1;
    }

    private Entry? _now;     // 지금 하는 행동(우리 편이 아니면 null)
    private Entry? _aside;   // 행동 밖의 일을 적는 동안

    internal void Reset()
    {
        _entries.Clear();
        _turns.Clear();
        _now = _aside = null;
    }

    private string NameOf(UnitState u) => Array.IndexOf(host._units, u) is >= 0 and var i && host.UnitName(i) is { Length: > 0 } name ? name : $"Chr {u.ChrCode}";

    private UnitState? LeaderOf(UnitState u) => (uint)u.LeaderIndex < host._units.Length ? host._units[u.LeaderIndex] : null;

    private bool SameParty(UnitState a, UnitState b) => a == b || LeaderOf(a) == b || LeaderOf(b) == a;

    private string LabelOf(UnitState a, WorkData w) =>
        a.Data?.BasicWorkId == w.Id ? "일반 공격"
        : w.Id == BattleScene.StanceDefendWork ? "방어"
        : w.Id == BattleScene.StanceEvadeWork ? "회피"
        : host.Btl.UseLabel(w) is { Length: > 0 } label ? label : host.Btl.AbilityName(w);

    private Entry Add(UnitState a, WorkData? w, string what)
    {
        var entry = new Entry { Turn = host.Btl._turnNo, Unit = a, Work = w, Who = NameOf(a), What = what };
        _entries.Add(entry);
        return entry;
    }

    /// <summary>기술을 쓰기 시작했다 — 새 줄. 적의 행동이면 줄을 닫기만 한다. 아이템 이름은 쓰기 시작한 때만 알 수 있어 여기서 적는다.</summary>
    internal void Begin(UnitState a, WorkData w)
    {
        if (host.Btl._demo != null) return;   // 어빌리티 시연은 안 적는다
        _now = a.IsAlly ? Add(a, w, LabelOf(a, w)) : null;
    }

    /// <summary>그 유닛이 한 일을 적을 줄 — 지금 행동의 당사자(부하 · 대장 포함)면 그 줄, 아니면 새 줄. 우리 편이 아니면 null.</summary>
    private Entry? For(UnitState a, WorkData? w)
    {
        if (host.Btl._demo != null || !a.IsAlly) return null;
        if (_now != null && SameParty(_now.Unit, a)) return _now;
        return _now = Add(a, w, w != null ? LabelOf(a, w) : "물체 공격");
    }

    private static void Aim(Entry e, object target, string name)
    {
        if (e.Targets.Add(target) && e.Targets.Count == 1) e.FirstTarget = name;
    }

    /// <summary>대상에게 판정을 낸다(빗나가도 대상은 적는다).</summary>
    internal void Target(UnitState a, WorkData w, UnitState t)
    {
        if (For(a, w) is { } e) Aim(e, t, NameOf(t));
    }

    /// <summary>한 대 맞혔다 — <paramref name="dealt"/> 는 실제로 깎인 HP.</summary>
    internal void Hit(UnitState a, WorkData w, int dealt)
    {
        if (For(a, w) is not { } e) return;
        e.Hits++;
        e.Damage += Math.Max(0, dealt);
    }

    internal void Expect(UnitState a, WorkData w, double damage)
    {
        if (For(a, w) is { } e) e.Expected += damage;
    }

    internal void Miss(UnitState a, WorkData w)
    {
        if (For(a, w) is { } e) e.Misses++;
    }

    internal void Heal(UnitState a, WorkData w, int healed)
    {
        if (For(a, w) is { } e) e.Heal += Math.Max(0, healed);
    }

    internal void Kill(UnitState a, WorkData w)
    {
        if (For(a, w) is { } e) e.Kills++;
    }

    /// <summary>물체를 쳤다 — 부수면 처치 칸에 「물체」로 따로 센다.</summary>
    internal void HitObject(UnitState a, DemoObject obj, string name, int dealt, int expected, bool broke)
    {
        if (For(a, null) is not { } e) return;
        Aim(e, obj, name);
        e.Hits++;
        e.Damage += Math.Max(0, dealt);
        e.Expected += expected;
        if (broke) e.Broken++;
    }

    /// <summary>
    /// 경험치를 얻었다. <paramref name="shownOn"/> 은 파트1 탈것처럼 받는 이와 판에 선 이가 다를 때의 선 쪽이다.
    /// 지금 행동의 당사자가 아니면(드묾) 제 줄을 만든다.
    /// </summary>
    internal void Exp(UnitState receiver, int exp, UnitState? shownOn = null)
    {
        if (host.Btl._demo != null || !receiver.IsAlly || exp <= 0) return;
        var e = _aside ?? (_now != null && (SameParty(_now.Unit, receiver) || shownOn != null && SameParty(_now.Unit, shownOn)) ? _now : Add(receiver, null, "처치 보상"));
        e.Exp += exp;
    }

    /// <summary>행동 밖에서 적을 쓰러뜨리거나 피해를 줬다(상태이상 · 반사) — 제 줄에 적고, <paramref name="reward"/> 동안 얻은 경험치도 그 줄에 넣는다.</summary>
    internal void Aside(UnitState a, string what, UnitState victim, int dealt, bool killed, Action? reward = null)
    {
        if (a.IsAlly && host.Btl._demo == null)
        {
            _aside = Add(a, null, what);
            Aim(_aside, victim, NameOf(victim));
            if (dealt > 0) (_aside.Hits, _aside.Damage, _aside.Expected) = (1, dealt, dealt);
            if (killed) _aside.Kills = 1;
        }
        try { reward?.Invoke(); }
        finally { _aside = null; }
    }
}
