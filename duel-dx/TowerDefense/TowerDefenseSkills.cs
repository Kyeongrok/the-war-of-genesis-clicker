using DuelDx.Native;
using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 타워 어빌리티(사용자 요청 td-16) — 판에서 타워를 고르면 짓기 칸 자리에 그 타워가 배울 수 있는 어빌리티가 나오고, 골드로 3단계까지 배운다.
/// 배운 것은 재사용 시간마다 공격에 얹혀 저절로 나가거나(한 명 · 범위 · 한 줄 · 둘레 · 전체) 늘 먹는다(연속 공격 · 오라 · 생명).
/// 목록과 수치는 <see cref="TowerDefenseSkillBook"/>.
/// </summary>
/// <remarks>연출은 전투의 어빌리티 연출이 아니라 불 · 얼음 · 번개가 터지는 원본 그림을 맞은 자리에 띄우는 것 — 전투 연출은 전투 유닛에 묶여 있어 여기서 못 쓴다.</remarks>
internal sealed class TowerDefenseSkills(GameWindow host, TowerDefenseScene scene)
{
    private const int Cell = ObtMap.CellWidth;
    private const int CardX = 62, CardsW = 576, CardH = 54, CardGap = 2, CardTop = 422;

    /// <summary>칸 폭 — 넷까지는 142, 올리기 전에 배운 것까지 다섯이 넘으면 좁혀 다 보인다.</summary>
    private static int WidthOf(int count) => CardsW / Math.Max(TowerDefenseSkillBook.MaxPerTower, count) - CardGap;

    /// <summary>멈춤이 풀린 뒤 이만큼은 다시 멈추지 않는다(초) — 여러 타워가 이어 걸어 영영 못 걷게 하지 않도록.</summary>
    private const double StunGuard = 2.5;

    private readonly record struct Fx(double X, double Y, double At, TdElement Element, double Radius);

    private readonly List<Fx> _fx = [];
    private readonly List<(double X1, double Y1, double X2, double Y2, double At, TdElement Element)> _lines = [];

    /// <summary>이번 웨이브에 막은 생명 피해(<see cref="TdSkillKind.Guard"/>).</summary>
    private int _guarded;

    internal void Reset()
    {
        _fx.Clear();
        _lines.Clear();
        _guarded = 0;
    }

    // ── 배우기 ──

    /// <summary>그 타워가 배울 수 있는 것 — 올리기 전에 배운 것은 새 타워의 목록에 없어도 남아 이어 배울 수 있다.</summary>
    internal static List<TdSkill> Of(TowerDefenseScene.Tower t) =>
        [.. t.Def.Skills.Concat(t.Learned.Keys.Where(k => !t.Def.Skills.Contains(k)))];

    internal void Learn(TowerDefenseScene.Tower t, TdSkill skill)
    {
        int level = t.Level(skill);
        if (level >= TdSkill.MaxLevel) { host.Toast($"{skill.Name} — 이미 끝까지 배웠습니다"); return; }
        int cost = skill.CostAt(level);
        if (!scene.Pay(cost)) return;
        t.Spent += cost;
        t.Learned[skill] = level + 1;
        if (level == 0 && skill.Active) t.ReadyAt[skill] = scene.Sim;
        scene.Float($"{skill.Name} {level + 1}", t.X - 20, t.Y - 60, 0xFF90E8FF);
    }

    // ── 늘 먹는 것 ──

    internal static double Passive(TowerDefenseScene.Tower t, TdSkillKind kind)
    {
        double best = 0;
        foreach (var (s, level) in t.Learned) if (s.Kind == kind) best = Math.Max(best, s.ValueAt(level));
        return best;
    }

    /// <summary>배운 오라 — 둘레 타워들 가운데 가장 센 것 하나. 영웅의 타고난 오라와는 더해진다.</summary>
    internal static (double Power, double Haste) Aura(IEnumerable<TowerDefenseScene.Tower> towers, TowerDefenseScene.Tower on)
    {
        double power = 0, haste = 0, reach = TdData.AuraRange * Cell;
        foreach (var t in towers)
        {
            if (t.Learned.Count == 0 || (t.X - on.X) * (t.X - on.X) + (t.Y - on.Y) * (t.Y - on.Y) > reach * reach) continue;
            power = Math.Max(power, Passive(t, TdSkillKind.AuraPower));
            haste = Math.Max(haste, Passive(t, TdSkillKind.AuraHaste));
        }
        return (power, haste);
    }

    private static int BestLevel(IEnumerable<TowerDefenseScene.Tower> towers, TdSkillKind kind) =>
        towers.SelectMany(t => t.Learned).Where(l => l.Key.Kind == kind).Select(l => l.Value).DefaultIfEmpty(0).Max();

    /// <summary>웨이브가 시작될 때 — 막은 수를 되돌리고, 채울 생명을 돌려준다(타워가 여럿이어도 가장 높은 단계 하나만).</summary>
    internal int WaveStarted(IEnumerable<TowerDefenseScene.Tower> towers)
    {
        _guarded = 0;
        return BestLevel(towers, TdSkillKind.Heal);
    }

    /// <summary>적이 끝까지 갔을 때 깎일 생명 — 막을 수 있는 만큼 뺀다.</summary>
    internal int Leak(IEnumerable<TowerDefenseScene.Tower> towers, int leak)
    {
        int block = Math.Clamp(BestLevel(towers, TdSkillKind.Guard) - _guarded, 0, leak);
        _guarded += block;
        return leak - block;
    }

    // ── 쓰기 ──

    /// <summary>
    /// 공격이 나가는 순간 — 준비된 것 가운데 가장 큰 것 하나를 얹어 쓴다. <paramref name="dps"/> 는 그 타워의 초당 피해(오라 포함)라
    /// 무기가 느리든 빠르든 같은 몫이 나간다.
    /// </summary>
    internal void Cast(TowerDefenseScene.Tower t, TowerDefenseScene.Enemy target, double dps, double reach, IReadOnlyList<TowerDefenseScene.Enemy> enemies)
    {
        TdSkill? skill = null;
        foreach (var s in TowerDefenseSkillBook.Skills)
            if (s.Active && t.Level(s) > 0 && scene.Sim >= t.ReadyAt.GetValueOrDefault(s)) { skill = s; break; }
        if (skill == null) return;

        double r = skill.Radius * Cell;
        List<TowerDefenseScene.Enemy> hit = skill.Kind switch
        {
            TdSkillKind.Blast => Near(enemies, target.X, target.Y, r),
            TdSkillKind.Nova => Near(enemies, t.X, t.Y, r),
            TdSkillKind.All => [.. enemies.Where(e => e.Alive)],
            TdSkillKind.Line => OnLine(enemies, t, target, reach * 1.3),
            _ => target.Alive ? [target] : [],
        };
        if (hit.Count == 0) return;   // 둘레 기술인데 아직 안 닿는다 — 아껴 둔다

        int level = t.Level(skill);
        t.ReadyAt[skill] = scene.Sim + skill.Cooldown;
        scene.Float(skill.Name, t.X - skill.Name.Length * 5, t.Y - 62, ColorOf(skill.Element));
        foreach (var e in hit)
        {
            _fx.Add(new Fx(e.X, e.Y - 14, scene.Sim, skill.Element, 0));
            if (skill.Weak > 0) { e.Weak = Math.Max(scene.Sim < e.WeakUntil ? e.Weak : 0, skill.WeakAt(level)); e.WeakUntil = scene.Sim + TdSkill.WeakSeconds; }
            if (skill.Slow > 0) e.SlowDown(e.Big ? skill.Slow * 0.5 : skill.Slow, scene.Sim, TdSkill.SlowSeconds);
            if (skill.Stun > 0 && scene.Sim >= e.StunUntil + StunGuard) e.StunUntil = scene.Sim + skill.StunAt(level) * (e.Big ? 0.4 : 1);
            if (skill.Burn > 0)
            {
                double burn = dps * skill.BurnAt(level) / TdSkill.BurnSeconds;
                if (scene.Sim >= e.BurnUntil || burn >= e.BurnPerSecond) (e.BurnPerSecond, e.BurnFrom) = (burn, t);
                e.BurnUntil = scene.Sim + TdSkill.BurnSeconds;
            }
            if (skill.Power > 0) scene.Hurt(t, e, dps * skill.PowerAt(level) - e.Def.Armor);
        }
        if (skill.Kind == TdSkillKind.Line) { var (x, y) = LineEnd(t, target, reach * 1.3); _lines.Add((t.X, t.Y - 22, x, y - 22, scene.Sim, skill.Element)); }
        if (skill.Kind is TdSkillKind.Blast) _fx.Add(new Fx(target.X, target.Y, scene.Sim, skill.Element, r));
        if (skill.Kind is TdSkillKind.Nova) _fx.Add(new Fx(t.X, t.Y, scene.Sim, skill.Element, r));
        if (BurstObs(skill.Element) is > 0 and var obs) scene.ObsSounds(obs, 0, target.X);
    }

    private static List<TowerDefenseScene.Enemy> Near(IEnumerable<TowerDefenseScene.Enemy> enemies, double x, double y, double r) =>
        [.. enemies.Where(e => e.Alive && (e.X - x) * (e.X - x) + (e.Y - y) * (e.Y - y) <= r * r)];

    private static (double X, double Y) LineEnd(TowerDefenseScene.Tower t, TowerDefenseScene.Enemy target, double length)
    {
        double dx = target.X - t.X, dy = target.Y - t.Y, d = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
        length = Math.Max(length, d);
        return (t.X + dx / d * length, t.Y + dy / d * length);
    }

    private static List<TowerDefenseScene.Enemy> OnLine(IEnumerable<TowerDefenseScene.Enemy> enemies, TowerDefenseScene.Tower t, TowerDefenseScene.Enemy target, double length)
    {
        var (ex, ey) = LineEnd(t, target, length);
        double dx = ex - t.X, dy = ey - t.Y, len2 = Math.Max(1, dx * dx + dy * dy), half = Cell * 0.6;
        return [.. enemies.Where(e =>
        {
            if (!e.Alive) return false;
            double k = Math.Clamp(((e.X - t.X) * dx + (e.Y - t.Y) * dy) / len2, 0, 1), px = t.X + dx * k - e.X, py = t.Y + dy * k - e.Y;
            return px * px + py * py <= half * half;
        })];
    }

    /// <summary>타는 적 — 매 걸음. 방어는 안 먹는다.</summary>
    internal void Burn(IReadOnlyList<TowerDefenseScene.Enemy> enemies, double dt)
    {
        foreach (var e in enemies)
            if (e.Alive && scene.Sim < e.BurnUntil && e.BurnFrom is { } from) scene.Hurt(from, e, e.BurnPerSecond * dt, tick: true);
        _fx.RemoveAll(f => scene.Sim - f.At > 0.8);
        _lines.RemoveAll(l => scene.Sim - l.At > 0.45);
    }

    // ── 그리기 ──

    /// <summary>터지는 그림(파트1 Obs) — 전투의 마법탄이 터질 때와 같은 것. 없는 갈래는 0.</summary>
    private static int BurstObs(TdElement e) => e switch { TdElement.Fire => 48, TdElement.Ice => 51, TdElement.Thunder => 71, _ => 0 };

    internal static uint ColorOf(TdElement e) => e switch
    {
        TdElement.Fire => 0xFFFFA050, TdElement.Ice => 0xFF90E8FF, TdElement.Thunder => 0xFFFFFF80, TdElement.Light => 0xFFFFF0C0, TdElement.Dark => 0xFFD0A0FF, _ => 0xFFFFFFFF,
    };

    internal void DrawEffects(int ox, int oy, (int X, int Y) cam)
    {
        foreach (var (x1, y1, x2, y2, at, element) in _lines)
        {
            uint a = (uint)(Math.Clamp(1 - (scene.Sim - at) / 0.45, 0, 1) * 200) << 24, color = ColorOf(element) & 0x00FFFFFF;
            int ax = ox + (int)x1 - cam.X, ay = oy + (int)y1 - cam.Y, bx = ox + (int)x2 - cam.X, by = oy + (int)y2 - cam.Y;
            scene.Line(ax, ay, bx, by, color | (a >> 1 & 0xFF000000), 9);
            scene.Line(ax, ay, bx, by, 0x00FFFFFF | a, 3);
        }
        foreach (var f in _fx)
        {
            int sx = ox + (int)f.X - cam.X, sy = oy + (int)f.Y - cam.Y;
            double age = scene.Sim - f.At;
            uint color = ColorOf(f.Element) & 0x00FFFFFF, a = (uint)(Math.Clamp(1 - age / 0.8, 0, 1) * 220) << 24;
            if (f.Radius > 0)
            {
                double k = Math.Min(1, age * 4);
                scene.Circle(sx, sy, (int)(f.Radius * k), color | a);
                scene.Circle(sx, sy, (int)(f.Radius * k) - 2, color | (a >> 1 & 0xFF000000));
                continue;
            }
            int tick = (int)(age * TicksPerSecond), obs = BurstObs(f.Element);
            if (obs > 0 && host.DrawUi(Part1Game.ObsBase + obs, 0, tick, sx, sy, UiBlend.Add, loop: false)) continue;
            host.DrawUi(BattleScene.HitEffectObs, 1, tick, sx, sy, UiBlend.Add, loop: false);
            scene.Circle(sx, sy, 5 + (int)(age * 40), color | a);
        }
    }

    /// <summary>적의 상태 — 멈춤은 머리 위 노란 고리, 타는 중은 주황, 약해진 것은 보라 고리(발밑).</summary>
    internal void DrawState(TowerDefenseScene.Enemy e, int sx, int sy, int top)
    {
        if (scene.Sim < e.StunUntil) scene.Ellipse(sx, top - 2, 9, 3, 0xFFFFFF60);
        if (scene.Sim < e.WeakUntil) scene.Ellipse(sx, sy, 11, 4, 0xD0C080FF);
        if (scene.Sim < e.BurnUntil) scene.Ellipse(sx, sy, 8, 3, 0xE0FF9040);
    }

    // ── 배우는 칸(짓기 칸 자리) ──

    internal static int CardAt(TowerDefenseScene.Tower t, int lx, int ly)
    {
        if (ly < CardTop || ly >= CardTop + CardH) return -1;
        int n = Of(t).Count, cardW = WidthOf(n);
        for (int i = 0; i < n; i++)
            if (lx >= CardX + i * (cardW + CardGap) && lx < CardX + i * (cardW + CardGap) + cardW) return i;
        return -1;
    }

    internal void DrawCards(TowerDefenseScene.Tower t, int ox, int oy, int hover)
    {
        var skills = Of(t);
        scene.Outlined(skills.Count > 0 ? $"{t.Def.Name} 어빌리티 — 누르거나 1~{skills.Count} 키로 배우기 · 왼쪽 탭은 짓기" : $"{t.Def.Name} — 배울 어빌리티가 없습니다",
                       ox + CardX + 2, oy + 404, 0xFF98A0B8, 11);
        int cardW = WidthOf(skills.Count);
        bool small = cardW < 110;
        for (int i = 0; i < skills.Count; i++)
        {
            var s = skills[i];
            int level = t.Level(s), x = ox + CardX + i * (cardW + CardGap), y = oy + CardTop;
            bool max = level >= TdSkill.MaxLevel;
            host.FillRect(x, y, cardW, CardH, hover == i ? 0xFF2C3860u : level > 0 ? 0xFF22345Au : 0xFF1E2640u);
            host.StrokeRect(x, y, cardW, CardH, level > 0 ? 0xFF90C8FFu : 0xFF404C70u);
            scene.Outlined(s.Name, x + (small ? 4 : 7), y + 4, ColorOf(s.Element), small ? 11 : 13);
            scene.Outlined(s.Short, x + 7, y + 20, 0xFF98A0B8, 10);
            for (int p = 0; p < TdSkill.MaxLevel; p++)
            {
                host.FillRect(x + 7 + p * 13, y + 40, 10, 6, p < level ? 0xFF90E8FFu : 0xFF101828u);
                host.StrokeRect(x + 7 + p * 13, y + 40, 10, 6, 0xFF6078A0);
            }
            string cost = max ? "완료" : small ? s.CostAt(level).ToString() : $"{s.CostAt(level)} 골드";
            scene.Outlined(cost, x + cardW - 8 - cost.Length * 8, y + 35, max ? 0xFF98A0B8u : scene.CanPay(s.CostAt(level)) ? 0xFFFFD860u : 0xFFFF7070u, 12);
            // 재사용 시간 — 칸 밑의 줄이 다 차면 다음 공격에 나간다
            if (level > 0 && s.Active)
            {
                double k = Math.Clamp(1 - (t.ReadyAt.GetValueOrDefault(s) - scene.Sim) / s.Cooldown, 0, 1);
                host.FillRect(x + 1, y + CardH - 3, (int)((cardW - 2) * k), 2, k >= 1 ? 0xFF90FF90u : 0xFF6090C0u);
            }
        }
    }

    /// <summary>짚은 어빌리티의 설명 줄 — 지금 단계와 다음 단계.</summary>
    internal static string[] Info(TowerDefenseScene.Tower t, int card)
    {
        var s = Of(t)[card];
        int level = t.Level(s);
        var lines = new List<string> { $"{s.Name} — {s.Short}" };
        if (level > 0) lines.Add($"지금 {level}단계: {s.Describe(level)}");
        if (level < TdSkill.MaxLevel) lines.Add($"{level + 1}단계({s.CostAt(level)} 골드): {s.Describe(level + 1)}");
        if (s.Active && s.Power > 0) lines.Add("「N초 몫」 — 이 타워가 N초 동안 치는 만큼의 피해");
        if (s.Kind is TdSkillKind.AuraPower or TdSkillKind.AuraHaste) lines.Add("영웅 오라와 더해짐 · 배운 오라끼리는 가장 센 것 하나");
        if (s.Kind is TdSkillKind.Heal or TdSkillKind.Guard) lines.Add("타워가 여럿이어도 가장 높은 단계 하나만");
        return [.. lines];
    }
}
