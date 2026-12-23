using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 상태이상 — 거는 규칙, 매 틱 피해, 행동 제약(분석-전투 「6. 상태이상」).
/// </summary>
/// <remarks>
/// work 의 (번호, 값) 짝 셋(<c>.att</c> 파일 28·31·34)이 곧 상태이상이다. 거는 차례(<c>0x1007c210</c>):
/// <list type="number">
/// <item>피해와 같은 명중식을 먼저 본다(빗나가면 아무것도 안 걸린다).</item>
/// <item>종류 0·2 이고 <b>공격자 레벨 ≤ 대상 레벨</b>이면 번호 5·6·12·19·22·23·24 는 실패한다.</item>
/// <item>번호 30·31·32·33·37·48 은 슬롯이 아니라 전투 보정(DEX·PSY·DEP·최대TP·최대SOUL·최대HP)에 바로 더한다. 34(최대 TP %)는 데모가 붙인 뜻이다.</item>
/// <item>나머지는 칸 셋에 — 같은 번호면 |값| 이 큰 쪽, 빈 칸, 그것도 없으면 이번에 안 쓴 칸 중 아무 데나.</item>
/// <item>44·45·46 은 이름이 「없음」인 <b>빈칸 표시</b>다 — 큐어처럼 셋을 걸면 칸 셋이 모두 지워진다.</item>
/// </list>
/// 지속 칸은 없다. 5(마비)·6(빙결)만 TP 틱마다 3% 로 풀리고, 47 은 쓰러질 때 쓰이며 지워지고, 나머지는 전투가 끝날 때까지 남는다.
/// 매 틱 피해(상태 16 → <c>0x1007a360</c>): 2·3·17 은 <c>값% × 최대 HP</c>(Num36 밑으로는 안 내려감), 16 은 TP(바닥 Num37), 15 는 SOUL(바닥 Num38).
/// 이름은 원본 <c>Dat/Sta.dat</c> 의 설명 TXR 이지만, 우리는 분석 노트의 뜻 표를 그대로 짧게 적어 쓴다.
/// </remarks>
internal sealed unsafe partial class BattleScene
{
    /// <summary>상태이상 칸 그림 — <c>Obs 0489</c>(전투가 미리 읽어 두는 공용 그림 스물넷 중 하나).</summary>
    internal const int AilmentIconObs = 489;

    /// <summary>해로운 상태이상이 걸릴 때 뜨는 글 색(연보라).</summary>
    internal const uint AilmentPopupColor = 0xFFE090FF;

    /// <summary>
    /// 그 유닛의 <paramref name="slot"/> 번째 상태이상 칸에 그릴 <c>Obs 0489</c> 모션.
    /// </summary>
    /// <remarks>
    /// 원본은 칸마다 <c>Sta.dat[번호]</c> 의 아이콘 번호를 그대로 모션으로 쓰고, <b>0 이면 「EMPTY」 판(모션 0)</b>이 나온다
    /// (분석-전투 「상태이상 칸 3개」, 창 228). 「없음」인 44·45·46 도 자료에서 아이콘이 0 이라 저절로 빈 칸이 된다.
    /// </remarks>
    internal int AilmentIconMotion(UnitState u, int slot)
    {
        int id = (uint)slot < 3 ? u.StatusId[slot] : 0;
        return id != 0 && host._db?.Statuses.GetValueOrDefault(id) is { } sta ? sta.Icon : 0;
    }

    /// <summary>
    /// 퍼센트로 늘리거나 줄이는 효과를 「무엇이 N% 감소/증가」로 풀어 쓴다(분석-전투 6절 표의 쓰임 그대로).
    /// 원본 문구는 「TP 소모량이 %d 변화」라 −30 이 붙으면 줄어드는지 늘어나는지 알기 어려웠다(사용자 보고: 리미트 크래쉬).
    /// 13 은 피해 ×(100+값), 14 는 받는 피해 ×(100−값) 이라 둘 다 값이 양수면 좋아진다. 38 은 %가 아니라 틱마다 TP 에 더하는 값이다.
    /// </summary>
    internal static string? ChangeText(int id, int value)
    {
        if (value == 0) return null;
        string Pct(string what) => $"{what} {Math.Abs(value)}% {(value < 0 ? "감소" : "증가")}";
        return id switch
        {
            // 10(피격 가속) — 맞을 때마다 TP 가 (값% × 가득 차기까지의 틱 수)만큼 찬다. 기가실드 설명은 「엘레맨탈 실드를 건다」뿐이라 여기서 풀어 준다(사용자 보고).
            10 => $"맞으면 다음 차례가 빨리 온다 (세기 {value})",
            13 => Pct("공격력"),
            14 => Pct("방어력"),
            18 => Pct("소울 소모량"),
            34 => Pct("최대 TP"),
            20 => Pct("TP 소모량"),
            29 => Pct("무기 공격력"),
            38 => $"턴 속도 {(value < 0 ? "느려짐" : "빨라짐")} (틱마다 TP {value:+#;-#})",
            _ => null,
        };
    }

    /// <summary>번호 → 짧은 이름(분석-전투 6절 표). 여기 없는 번호는 칸에 번호만 보인다.</summary>
    internal static readonly Dictionary<int, string> AilmentNames = new()
    {
        [1] = "DEX 저하", [2] = "화염", [3] = "중독", [4] = "버서커", [5] = "마비", [6] = "빙결",
        [7] = "피해 감소", [8] = "자동 회복", [9] = "소울 습득", [10] = "피격 가속", [11] = "경험치 증가",
        [12] = "어빌 봉인", [13] = "공격력 변화", [14] = "방어력 변화", [15] = "소울 소모", [16] = "TP 소모",
        [17] = "체력 소모", [18] = "소울 비용", [19] = "소울 정지", [20] = "TP 비용", [21] = "소울 습득 변화",
        [22] = "소울 사망", [23] = "TP 사망", [24] = "소울 만사망", [25] = "이동 불가", [26] = "휴식 불가",
        [27] = "악세사리 무시", [29] = "무기 공격력", [38] = "턴 속도", [40] = "DEP 저하",
        [41] = "반사", [42] = "EXP 증가", [43] = "소울 증가", [47] = "전투불능 방지",
    };

    /// <summary>슬롯이 아니라 전투 보정으로 들어가는 번호들.</summary>
    internal static bool IsStatBonus(int id) => id is 30 or 31 or 32 or 33 or 34 or 37 or 48;

    /// <summary>
    /// 데모가 붙인 번호(원본에 없다, 사용자 요청 — 타키리온의 SOUL 흡수): <b>49</b> 는 맞은 대상의 <b>지금 SOUL</b> 을 값만큼 바꾸고(−30 이면 30 깎는다),
    /// <b>50</b> 은 맞힌 대상 하나마다 <b>건 사람</b>의 SOUL 을 값만큼 채운다. 둘 다 칸에 안 들어가고 그 자리에서 끝난다.
    /// 건 사람 몫은 기술 비용을 치른 뒤에 한꺼번에 준다(<see cref="PayWorkCost"/>) — 먼저 주면 SOUL 이 가득일 때 넘친 만큼 잃는다.
    /// </summary>
    internal const int SoulDrainEffect = 49, SoulGainEffect = 50;

    /// <summary>칸에도 보정에도 안 남고 걸리는 순간 끝나는 번호(49 · 50).</summary>
    internal static bool IsInstant(int id) => id is SoulDrainEffect or SoulGainEffect;

    /// <summary>이번 행동에서 50(맞힌 대상마다 SOUL)으로 모인 몫과 그 주인.</summary>
    internal (UnitState? Who, int Amount) _soulGain;

    /// <summary>
    /// 상태이상까지 얹은 능력치 — 판정·이동 범위·능력치 표시는 모두 이것을 써야 한다.
    /// </summary>
    /// <remarks>
    /// 칸 아닌 보정 <b>30 DEX · 31 PSY · 32 DEP</b> 를 더하고, 칸에 걸린 <b>1(DEX −1, <c>0x1007ae8e</c>)</b> 과
    /// <b>40(DEP −1, <c>0x1007af85</c>)</b> 을 뺀다. 둘 다 0 밑으로는 안 내려간다. 최대 HP·TP·SOUL(33·37·48)은
    /// <see cref="RefreshUnitStats"/> 가 이미 반영한다.
    /// </remarks>
    internal static CharacterData? EffectiveData(UnitState u)
    {
        if (u.Data is not { } c) return null;
        int dex = c.Dex + u.BonusDex - (u.HasStatus(1) ? 1 : 0);
        int psy = c.Psy + u.BonusPsy;
        int dep = c.Dep + u.BonusDep - (u.HasStatus(40) ? 1 : 0);
        // 27(악세사리 무시)은 DLL 에서 읽는 곳이 없다(0x1007bf20/0x1007bb10 검색, ba-15) — 전에 셋째 칸을 빼던 것을 뺐다.
        if (dex == c.Dex && psy == c.Psy && dep == c.Dep) return c;
        return c with
        {
            Dex = (ushort)Math.Max(0, dex),
            Psy = (ushort)Math.Max(0, psy),
            Dep = (ushort)Math.Max(0, dep),
        };
    }

    /// <summary>
    /// 그 인물 눈에 상대가 적으로 보이나 — <b>4(버서커)</b> 가 걸려 있으면 <b>자기 말고 모두</b>가 적이다(<c>0x1006fde0</c>).
    /// </summary>
    /// <remarks>판정은 <b>움직이는 쪽</b> 기준이다. 버서커가 걸린 인물만 편을 못 가리고, 남들이 그 인물을 보는 눈은 그대로다.</remarks>
    internal static bool SeesAsFoe(UnitState viewer, UnitState other) =>
        viewer != other && (viewer.HasStatus(4) || Part1Rules.SeesAllAsFoes(viewer) || Hostile(viewer, other));   // 파트1 혼란도 모두가 적

    /// <summary>
    /// 두 편이 적인가 — 원본 세력 행렬(<c>0x1006b76f</c>)은 편 3·4 만 한편이고 <b>편 0·1·2 는 서로도 적</b>이다(fg-21 ⑭).
    /// 전에는 「편 ≥ 3 이냐」 하나로 갈라 적 세력끼리 안 싸웠다(Btl 0136 칼리오페 vs 로브 같은 3자전).
    /// </summary>
    internal static bool Hostile(UnitState a, UnitState b) => a.Side != b.Side && !(a.IsAlly && b.IsAlly);

    /// <summary>레벨이 같거나 낮으면 안 걸리는 번호들(종류 0·2 일 때).</summary>
    internal static bool NeedsLevelEdge(int id) => id is 5 or 6 or 12 or 19 or 22 or 23 or 24;

    internal readonly Random _ailmentRandom = new();

    /// <summary>
    /// work 의 상태이상을 대상에게 건다. 기본공격이면 <b>무기 아이템의 효과</b>를 건다.
    /// </summary>
    /// <remarks>
    /// 거는 함수(<c>0x1007bcc0</c>)는 들어오자마자 <b>명중을 제 손으로 한 번 더 굴린다</b> — 부르는 곳이 한 군데뿐이라
    /// 피해형(종류 0)은 <b>두 번째</b> 굴림이고, 회복·보조(1·2·3)에는 이것이 <b>유일한</b> 굴림이다.
    /// </remarks>
    /// <param name="crit">판정이 치명타였나 — 무기 효과는 그때만 걸린다.</param>
    internal bool ApplyAilments(UnitState attacker, UnitState target, WorkData w, bool crit = false)
    {
        _ailmentLanded = false;
        // 굴림은 종류 0·1·2·3 만(0x1007b580) — 물체 work(1471·1473·1474·1526, 종류 5·7)은 안 굴린다(ba-20 K8).
        if (w.Kind <= 3 && host._db is { } hitDb && attacker.Data is { } ha && target.Data is { } ht
            && _ailmentRandom.Next(100) >= hitDb.HitChance(ha, attacker.Tp, ht, target.Tp, w, target.Stance) + AimBonus(attacker)) return false;

        // <b>치명타인 기본공격</b>(work 번호 == 인물의 기본 work)이면 work 이 아니라 <b>무기 Itm 의 공격 효과</b>(파일 30/34/38)를 건다
        // (0x1007bcc0 의 둘째 인자 = 판정의 치명 깃발, 0x1007bd62~0x1007be4b). 무기가 없으면 아무것도 안 건다(0x1007bda4).
        // 치명이 아니면 work 자체의 상태 칸으로 간다(0x1007be53 — 기본공격은 비어 있다). 전에는 치명과 상관없이 늘 무기 효과를 걸어,
        // 아이템 편집기로 무기에 효과를 넣으면 원본보다 훨씬 자주 걸렸다(ba-20 K7). 원본 자료에는 이 칸이 든 아이템이 없다.
        (int Id, int Value)[] effects;
        if (crit && attacker.Data is { } ac && w.Id == ac.BasicWorkId)
        {
            if (ac.Items[0] == 0 || host._db?.Items.GetValueOrDefault(ac.Items[0]) is not { } weapon) return true;
            effects = [.. (weapon.AttackEffects ?? []).Select(e => ((int)e.Status, (int)e.Value))];
        }
        else effects = [.. w.Bonuses.Select(b => ((int)b.Stat, (int)b.Value))];
        // 레벨 조건(표 0x1007be84)은 그 효과 하나만 빼는 것이 아니다 — 종류 0·2 이고 공격자 레벨이 대상 이하인데
        // 세 효과 중 하나라도 5·6·12·19·22·23·24 이면 <b>work 전체가 실패</b>하고 회피 반응이 나온다(0x1007bcc0).
        // 이 검사는 무기 효과가 아니라 늘 <b>work 의 상태 칸</b>으로 본다(0x1007bd11~0x1007bd5a).
        if (w.Kind is 0 or 2 && (attacker.Data?.Level ?? 0) <= (target.Data?.Level ?? 0)
            && w.Bonuses.Any(e => NeedsLevelEdge(e.Stat))) return false;
        if (effects.Length == 0) return true;

        var used = new List<int>();
        var landed = new List<string>();
        foreach (var (id, value) in effects)
        {
            if (id == 0) continue;
            if (id == SoulDrainEffect)
            {
                int before = target.Soul;
                target.Soul = Math.Clamp(target.Soul + value, 0, Math.Max(target.Soul, target.MaxSoul));
                if (target.Soul != before) Popup(target, $"{host._db?.T(41)} {target.Soul - before:+#;-#}", value < 0 ? MissColor : HealColor2, 13);
                continue;
            }
            if (id == SoulGainEffect)
            {
                _soulGain = (attacker, (_soulGain.Who == attacker ? _soulGain.Amount : 0) + value);
                continue;
            }
            if (IsStatBonus(id))
            {
                AddStatBonus(target, id, value);
                continue;
            }
            PutAilment(target, (byte)id, (short)value, used, attacker);
            if (id is not (44 or 45 or 46) && AilmentNames.TryGetValue(id, out var name)) landed.Add(name);
        }
        // 걸린 상태이상 이름을 피해 숫자 위에 띄운다 — 원본은 아무것도 안 띄워 걸린 줄 몰랐다(사용자 보고 fa-64).
        if (landed.Count > 0) Popup(target, string.Join(" · ", landed), effects.Any(e => AilmentScore(e.Id, e.Value) < 0) ? AilmentPopupColor : HealColor2, 12, rise: 88);
        host.StatusScr.RefreshUnitStats(target);
        if (target.Hp > target.MaxHp) target.Hp = target.MaxHp;
        _ailmentLanded = effects.Any(e => e.Id != 0);
        return true;
    }

    /// <summary>방금 <see cref="ApplyAilments"/> 가 효과(상태이상·능력치 보정)를 하나라도 걸었나 — 피해 기술의 약화 경험치를 셀 때 본다.</summary>
    internal bool _ailmentLanded;

    internal static void AddStatBonus(UnitState u, int id, int value)
    {
        switch (id)
        {
            case 30: u.BonusDex += value; break;
            case 31: u.BonusPsy += value; break;
            case 32: u.BonusDep += value; break;
            case 33: u.BonusMaxTp += value; break;
            // 34 = 최대 TP 값% 가감 — 원본은 34 를 아무도 안 읽는 빈 번호다(WorkEnums). 마인드 어택이 고정 −5~−15 로는 거의 안 깎여
            // 퍼센트로 쓰려고 데모가 뜻을 붙였다(gm-skil-13). <b>지금</b> 최대 TP 에 곱하므로 겹쳐 맞아도 0 이 되지 않는다.
            case 34: u.BonusMaxTp += u.MaxTp * value / 100; break;
            case 37: u.BonusMaxSoul += value; break;
            case 48: u.BonusMaxHp += value; break;
        }
    }

    /// <summary>칸 셋에 넣기 — 같은 번호면 센 쪽, 빈 칸, 아니면 이번에 안 쓴 칸 중 아무 데나.</summary>
    internal void PutAilment(UnitState u, byte id, short value, List<int> used, UnitState? source = null)
    {
        // 마비·빙결·붙잡힘(5·6·25)이 걸리면 걷던 걸음을 그 자리에서 멈춘다(0x1007c480 이 이동을 막는다).
        if (id is 5 or 6 or 25)
        {
            u.Path.Clear();
            DetachFollower(u);   // 군단 부하면 군단에서 떨어진다(0x1007c3dd → 0x10072fd0, ba-20 C2)
        }
        for (int i = 0; i < 3; i++)
            if (u.StatusId[i] == id)
            {
                if (Math.Abs(value) > Math.Abs(u.StatusValue[i])) (u.StatusValue[i], u.StatusSource[i]) = (value, source);
                used.Add(i);
                return;
            }
        for (int i = 0; i < 3; i++)
            if (u.StatusId[i] == 0)
            {
                (u.StatusId[i], u.StatusValue[i], u.StatusSource[i]) = (id, value, source);
                used.Add(i);
                return;
            }
        var free = Enumerable.Range(0, 3).Where(i => !used.Contains(i)).ToList();
        if (free.Count == 0) return;
        int slot = free[_ailmentRandom.Next(free.Count)];
        (u.StatusId[slot], u.StatusValue[slot], u.StatusSource[slot]) = (id, value, source);
        used.Add(slot);
    }

    /// <summary>TP 틱마다 — 매 턴 깎이는 것들(상태 16 처리, 명령 0x2719 <c>0x1007a360</c>).</summary>
    /// <param name="turnStarts">
    /// 이번 틱에 차례 깃발(<c>+0xfe</c>)이 선 인물들 — 매 턴 피해(2·3·17 HP · 16 TP · 15 SOUL)는 <b>그 인물의 차례가 올 때 한 번</b>만 든다
    /// (<c>0x1006a6f9~0x1006a730</c>: 살아 있음 && 차례 깃발 && 상태 2·3·15·16·17). 마비·빙결 중에는 깃발이 안 서므로 풀릴 때까지 안 맞는다.
    /// 전에는 시간 틱마다 들어가 오버 드라이브(17, 최대 HP 10%)가 차례 하나 사이에 여러 번 깎였다(사용자 보고). 설명도 「매턴마다」다.
    /// 마비·빙결(5·6)이 풀리는 3% 굴림은 깃발 앞으로 옮겼다(<see cref="ReleaseFreeze"/>, ba-15 Q4).
    /// </param>
    internal void TickAilments(IReadOnlySet<UnitState> turnStarts)
    {
        if (host._db is not { } db) return;
        foreach (var u in host._units)
        {
            if (!u.Alive || !turnStarts.Contains(u)) continue;

            // 세 값을 <b>각각</b> 「값% × 최대 HP」 로 셈해 더한다 — 퍼센트를 먼저 합치면 정수 나눗셈에서 한둘 어긋난다.
            int percent = u.Status(2) + u.Status(3) + u.Status(17);
            if (percent > 0)
            {
                int damage = u.MaxHp * u.Status(2) / 100 + u.MaxHp * u.Status(3) / 100 + u.MaxHp * u.Status(17) / 100;
                int floor = db.N(36);
                // 바닥(Num36)은 <b>내부 HP</b>(갑옷 몫을 뺀 값)와 견준다 — 내부 HP − 피해가 바닥 밑이면 피해 = 내부 HP − 바닥이고,
                // 그 피해가 갑옷 배율로 줄어 내부에서 빠지므로 화면으로는 그 피해만큼 준다(0x1007a380~0x1007a4ea, ba-20 K9).
                // 전에는 화면 HP 로만 셈해 갑옷이 두꺼울수록 원본보다 많이 깎였다(갑옷 100 · HP 200 · 피해 150 → 원본 110, 전 50).
                int armor = u.Data is { } data ? db.ArmorRate(data) : 0, n6 = db.N(6);
                int inner = armor != 0 && n6 != 0 ? u.Hp * n6 / (armor + n6) : u.Hp;
                int hp = inner > floor ? u.Hp - Math.Min(damage, inner - floor) : u.Hp;
                if (hp < u.Hp)
                {
                    if (Trace)
                        File.AppendAllText(Path.Combine(Path.GetTempPath(), "dueldx_trace.log"),
                            $"{host._lastTime:F2} turn ailment unit {Array.IndexOf(host._units, u)} chr {u.ChrCode}{(u.LeaderIndex >= 0 ? $" (부하, 대장 {u.LeaderIndex})" : "")}: HP {u.Hp} → {hp}" + Environment.NewLine);
                    ShowNumber(u, $"{db.T(159)} {u.Hp - hp}", 0xFFFF6060);
                    u.Hp = hp;
                }
            }
            if (u.Status(16) is var tpLoss and > 0)
            {
                int floor = db.N(37);
                int tp = Math.Max(Math.Min(u.Tp, floor), u.Tp - tpLoss);
                if (tp < u.Tp) { ShowNumber(u, $"{db.T(38)} {u.Tp - tp}", 0xFF80D0FF); u.Tp = tp; }
            }
            if (u.Status(15) is var soulLoss and > 0)
            {
                int floor = db.N(38);
                int soul = Math.Max(Math.Min(u.Soul, floor), u.Soul - soulLoss);
                if (soul < u.Soul) { ShowNumber(u, $"{db.T(41)} {u.Soul - soul}", 0xFFC0A0FF); u.Soul = soul; }
            }

        }
    }

    /// <summary>SOUL 을 채운다 — 19(소울이 차지 않음)가 걸려 있으면 하나도 안 들어간다(<c>0x10071d45</c>).</summary>
    internal void AddSoul(UnitState u, int amount)
    {
        // 파트1 소울 게이지는 차례마다 +20 만 오른다(Part1Combat.GaugeOnTurn, StartTurn) — 행동·맞음으로 오르는 파트2 몫은 안 받는다.
        if (amount <= 0 || u.HasStatus(19) || host._scene.IsPart1) return;
        u.Soul = Math.Min(u.MaxSoul, u.Soul + amount);
    }

    /// <summary>work 이 무는 SOUL — 18(소울 소모량 %)만큼 늘거나 준다(<c>0x100724c4</c>).</summary>
    internal int SoulCostFor(UnitState u, CharacterData c, int workId) =>
        Part1SoulCost(workId) is { } p1 ? p1
        : u.Data is { JobId: 37 } ? 0 : PercentAdjust(host._db?.WorkSoulCost(c, workId) ?? 0, u.Status(18));   // 직업 37 은 비용 면제(0x10076380)

    /// <summary>work 을 쓰려면 있어야 하는 SOUL — 비용과 같은 보정을 받는다.</summary>
    internal int SoulNeedFor(UnitState u, CharacterData c, int workId) =>
        Part1SoulCost(workId) is { } p1 ? p1
        : u.Data is { JobId: 37 } ? 0 : PercentAdjust(host._db?.WorkSoulNeed(c, workId) ?? 0, u.Status(18));

    /// <summary>
    /// 파트1 판의 파트1 기술(work 20000 + Attack.dat 번호) — 원본은 소울(<c>Attack +0x4c</c>, 0~150 게이지)만 내고 TP 는 따로 없다(어빌리티 목록이 소울로 잿빛을 가른다,
    /// 분석-파트1-전투 24절 B). 이 게임은 TP 를 한 번의 행동값으로 쓰니 TP 는 기본 공격과 같게 둔다(<see cref="TpCostFor"/>). 파트1 기술이 아니면 null.
    /// 스킬 파일의 TP · 소울(파트2 인물이 쓸 때의 값)은 그대로다.
    /// </summary>
    private int? Part1SoulCost(int workId) =>
        host._scene.IsPart1 && Work(workId) is { } w && Part1.AttackOf(w) is { } attack ? attack.Cost : null;

    /// <summary><c>cost += cost × 값 / 100</c>(0x100726a1) — 곱한 몫만 0 쪽으로 버린다. <c>cost × (100+값) / 100</c> 은 값이 음수일 때 1 작게 나왔다(fg-22).</summary>
    internal static int PercentAdjust(int cost, int percent) => Math.Max(0, cost + cost * percent / 100);

    /// <summary>work 이 무는 TP — 20(TP 소모량 %)만큼 늘거나 준다(<c>0x10072694</c>).</summary>
    internal int TpCostFor(UnitState u, CharacterData c, int workId) =>
        PercentAdjust(Part1SoulCost(workId) is not null && host._db is { } db ? db.WorkTpCost(c, c.BasicWorkId) : host._db?.WorkTpCost(c, workId) ?? 0, u.Status(20));   // cost += cost×값/100(0x100726a1)

    /// <summary>
    /// 상태이상이 거는 사망 조건 — 22 SOUL 이 값 아래 · 23 TP 가 값 아래 · 24 SOUL 이 가득(<c>0x1007c689</c>~).
    /// </summary>
    internal static bool DiesByStatus(UnitState u) =>
        (u.HasStatus(22) && u.Status(22) > u.Soul)
        || (u.HasStatus(23) && u.Status(23) > u.Tp)
        || (u.HasStatus(24) && u.Soul >= u.MaxSoul);

    /// <summary>
    /// 8(자동 회복) — HP 가 값(최대 HP 한도)보다 적으면 그 값까지 채운다(<c>0x10067dd1</c>).
    /// 원본은 차례 시작이 아니라 <b>행동 하나가 끝날 때마다</b> 상태 20(<c>0x10067d70</c> 갈래 0)이 모든 유닛을 훑는다(ba-20 C1).
    /// </summary>
    internal void AutoHealAll()
    {
        foreach (var u in host._units)
            if (u.Alive && u.OnField) AutoHeal(u);
    }

    internal void AutoHeal(UnitState u)
    {
        if (!u.HasStatus(8) || u.Hp <= 0) return;
        int value = u.Status(8), upTo = Math.Min(value, u.MaxHp);
        if (u.Hp >= upTo) return;
        // 채우는 값 — 갑옷이 있으면 내부 HP = 값 × N6 / (갑옷 + N6) <b>+ 5</b> 라 화면으로는 값보다 조금 높다(0x10067ee7~0x10067f63, ba-20 C4).
        // 발동 문턱(위)은 값 그대로다.
        if (host._db is { } db && u.Data is { } c && db.ArmorRate(c) is var armor && armor != 0 && db.N(6) is var n6 && n6 != 0)
            upTo = Math.Min((value * n6 / (armor + n6) + 5) * (armor + n6) / n6, u.MaxHp);
        int before = u.Hp;
        u.Hp = Math.Max(upTo, before);
        ShowNumber(u, host._db?.T(159) ?? "", HealColor2, rise: false, count: (before, u.Hp));
    }

    /// <summary>
    /// 차례를 받을 수 있나 — 마비·빙결이면 못 받는다(<c>0x1007c480</c>). 파트1 최면(상태 14, +0x254)도 못 받는다 —
    /// 차례 고르기(<c>0x10031d20</c>)의 <c>0x10042750(4)</c> → <c>0x10042871</c> 이 +0x247 · +0x248 · +0x254 를 본다.
    /// </summary>
    internal bool CanTakeTurn(UnitState u) => !u.HasStatus(5) && !u.HasStatus(6) && !(host._scene.IsPart1 && (Part1.HasAilment(u, Part1Rules.Hypnosis) || Part1.HasAilment(u, Part1Rules.Shock) || Part1.HasAilment(u, Part1Rules.Frozen)));

    /// <summary>쓰러질 때 — 47(전투불능 방지)이 있으면 한 번 살아나고 그 칸이 지워진다.</summary>
    internal bool SurvivesFatal(UnitState u)
    {
        for (int i = 0; i < 3; i++)
            if (u.StatusId[i] == 47)
            {
                (u.StatusId[i], u.StatusValue[i], u.StatusSource[i]) = (0, 0, null);
                u.Hp = Math.Max(1, u.MaxHp);         // 원본은 최대 HP 로 되살린다(0x10068147 → 0x1007ac70). 전에는 Num 36(≈10)이었다.
                Popup(u, AilmentNames[47], 0xFFFFE070, 15);
                return true;
            }
        return false;
    }

    /// <summary>
    /// 상태이상으로 쓰러진 인물의 처치 경험치 — 그 상태이상을 건 인물들(살아 있고 편이 다른 쪽, 겹치면 한 번)이 똑같이 나눈다.
    /// 원본은 피해를 준 순간에만 경험치를 줘서(메시지 1016) 커스 따위로 쓰러지면 아무도 못 받았다.
    /// </summary>
    internal void GainAilmentKillExp(UnitState victim)
    {
        var sources = victim.StatusSource.OfType<UnitState>().Distinct()
                            .Where(s => s.Alive && s.IsAlly != victim.IsAlly).ToList();
        foreach (var s in sources) host.Actions.Aside(s, "상태이상", victim, 0, killed: true, () => GainKillExp(s, victim, sources.Count));
        if (sources.Count > 0) QueueLevelUps();
    }

    /// <summary>상태이상이 매 틱 깎아 쓰러뜨린 인물 — 동작 없이 바로 눕힌다.</summary>
    internal void KillUnit(UnitState u)
    {
        MarkDead(u);
        host.Play(DeathSound);
        CheckOutcome();
    }

    /// <summary>
    /// 쓰러뜨리기의 공통 끝 — 판에서 빼고, 군단 대장이면 첫 부하를 새 대장으로(승계 <c>0x100716c0</c>). 원본은 CHRDIE(<c>0x1006a9b8</c>·<c>0x1006ab5f</c>)·
    /// 207(<c>0x1004e845</c>)·909(<c>0x10055cb1</c>) 어디서 죽든 승계한다 — 전에는 기술 죽음에서만 해서 틱·반사·706·포탑·폭발로 쓰러진 대장의
    /// 부하가 영영 안 움직였다(감사5 L-B).
    /// </summary>
    internal void MarkDead(UnitState u)
    {
        if (!u.Alive) return;
        u.Alive = false;
        int index = Array.IndexOf(host._units, u);
        if (index >= 0) PromoteFollower(index);
        DropRider(u);
    }

    /// <summary>파트1 탈것 → 그 위의 탄 이(판 밖에 둔 유닛). 전투를 세울 때 채운다(BuildUnits).</summary>
    internal readonly Dictionary<UnitState, UnitState> _part1Riders = [];

    /// <summary>이 전투에서 쓰러진 무리 탈것(Chr) — 진행의 탈것 수는 전투가 끝날 때 뺀다(RESTART · 불러오기가 되돌릴 수 있게).</summary>
    internal readonly List<int> _part1LostMounts = [];

    /// <summary>배치에서 무리 탈것으로 세운 유닛(원본 +0x1c0 = 1) — 쓰러지면 무리가 하나 잃는다.</summary>
    internal readonly HashSet<UnitState> _part1TeamMounts = [];

    /// <summary>이 전투에 세운 용병 — 전투가 끝날 때 쓰러진 것만 용병 칸에서 뺀다(Btl 의 같은 Chr 동맹은 안 센다).</summary>
    internal readonly HashSet<UnitState> _part1Mercs = [];

    /// <summary>지우는 조건에 그 탈것의 탄 이도 함께 — 배치에서 빠진 탈것의 탄 이가 판 밖 「산 아군」으로 남지 않게.</summary>
    internal Func<UnitState, bool> WithRiders(Func<UnitState, bool> drop)
    {
        var riders = _part1Riders.Where(kv => drop(kv.Key)).Select(kv => kv.Value).ToHashSet();
        foreach (var mount in _part1Riders.Keys.Where(drop).ToList()) _part1Riders.Remove(mount);
        return u => drop(u) || riders.Contains(u);
    }

    /// <summary>
    /// 세이브 칸 — 탈것 ↔ 탄 이 짝마다 (탈것 자리, 탄 이 자리, 무리 탈것 1/0). 원본 유닛 기록(0x100340b0)이 탈것 <c>+0x1cc</c>(탄 이) ·
    /// 탄 이 <c>+0x1d0</c>(탈것) · <c>+0x1bc</c> · 무리 탈것 <c>+0x1c0</c> 를 함께 싣는다. 탄 이의 HP · 소울 · 상태는 판 밖 유닛 칸 그대로 적힌다.
    /// </summary>
    internal int[] SaveRiders() =>
        [.. _part1Riders.Select(kv => (Mount: Array.IndexOf(host._units, kv.Key), Rider: Array.IndexOf(host._units, kv.Value), Team: _part1TeamMounts.Contains(kv.Key)))
                        .Where(p => p.Mount >= 0 && p.Rider >= 0).SelectMany(p => new[] { p.Mount, p.Rider, p.Team ? 1 : 0 })];

    /// <summary>
    /// 불러온 판에 탈것 짝 · 무리 탈것 깃발 · 이 판에서 잃은 무리 탈것을 되살린다 — 자리 번호는 세이브 → 지금 판(<paramref name="mapped"/>).
    /// 칸이 없는 옛 세이브는 판을 세운 짝을 두되, 쓰러진 탈것의 짝은 풀고 무리 탈것이었으면 잃은 것으로 센다(쓰러질 때 DropRider 가 하던 것).
    /// </summary>
    internal void RestoreRiders(int[]? saved, int[]? lost, Func<int, int> mapped)
    {
        if (saved == null)
        {
            foreach (var mount in _part1Riders.Keys.Where(m => !m.Alive).ToList())
            {
                _part1Riders.Remove(mount);
                if (_part1TeamMounts.Remove(mount)) _part1LostMounts.Add(mount.ChrCode);
            }
            return;
        }
        _part1Riders.Clear();
        _part1TeamMounts.Clear();
        _part1LostMounts.Clear();
        for (int k = 0; k + 2 < saved.Length; k += 3)
        {
            if (mapped(saved[k]) is not (>= 0 and var m) || mapped(saved[k + 1]) is not (>= 0 and var r)) continue;
            _part1Riders[host._units[m]] = host._units[r];
            if (saved[k + 2] != 0) _part1TeamMounts.Add(host._units[m]);
        }
        if (lost != null) _part1LostMounts.AddRange(lost);
        if (Trace)
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "dueldx_trace.log"),
                $"part1 load riders {string.Join(' ', _part1Riders.Select(kv => $"{kv.Key.ChrCode}@({kv.Key.Col},{kv.Key.Row}){(kv.Key.Alive ? "" : "x")}{(_part1TeamMounts.Contains(kv.Key) ? "*" : "")}<-{kv.Value.ChrCode} hp {kv.Value.Hp} soul {kv.Value.Soul} field {kv.Value.OnField}"))}; lost [{string.Join(',', _part1LostMounts)}]" + Environment.NewLine);
    }

    /// <summary>
    /// 탈것이 쓰러졌다 — 탄 이는 그 칸(막혔으면 가장 가까운 빈 칸)에 내려서 살고, 무리는 그 탈것을 하나 잃는다(<c>0x10034560</c> → <c>0x100add40</c> · <c>0x100365e0</c>,
    /// 분석-파트1-챕터 10.3). 탈것이 모자라게 되면 그 사람의 탑승 지정도 지운다.
    /// </summary>
    private void DropRider(UnitState mount)
    {
        if (!_part1Riders.Remove(mount, out var rider) || !rider.Alive) return;
        var (col, row) = FreeCellNear(mount.Col, mount.Row, rider);
        PlaceRider(mount, rider, col, row);
        if (_part1TeamMounts.Remove(mount)) _part1LostMounts.Add(mount.ChrCode);   // 무리 탈것(원본 +0x1c0)만 잃는다 — 전투 파일이 태운 탈것은 아니다
        if (Trace)
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "dueldx_trace.log"),
                $"part1 mount down {mount.ChrCode} → rider {rider.ChrCode} at ({col},{row}), lost this battle {_part1LostMounts.Count(m => m == mount.ChrCode)}" + Environment.NewLine);
    }

    /// <summary>
    /// 전투가 끝날 때 — 쓰러진 탈것 · 용병을 진행에서 뺀다. 탈것이 모자라게 되면 그 탈것을 정한 사람의 탑승 지정도 지운다(뒤에 정한 사람부터).
    /// </summary>
    internal void SettlePart1Losses()
    {
        foreach (int mount in _part1LostMounts)
        {
            if (host.Part1.Mounts.GetValueOrDefault(mount) is not (> 0 and var left)) continue;
            if (left == 1) host.Part1.Mounts.Remove(mount); else host.Part1.Mounts[mount] = left - 1;
            var riders = host.Part1.Riding.Where(r => r.Value == mount).Select(r => r.Key).ToList();
            for (int i = riders.Count - 1; i >= left - 1 && i >= 0; i--) host.Part1.Riding.Remove(riders[i]);
        }
        foreach (var u in _part1Mercs)
            if (!u.Alive && host.Part1.Mercenaries.GetValueOrDefault(u.ChrCode) is > 0 and var count)
            {
                if (count == 1) host.Part1.Mercenaries.Remove(u.ChrCode); else host.Part1.Mercenaries[u.ChrCode] = count - 1;
            }
        _part1LostMounts.Clear();
        _part1Mercs.Clear();
    }

    /// <summary>피해 보정 — 때리는 쪽 13(공격력), 맞는 쪽 14(방어력)·7(피해 감소).</summary>
    internal static int AilmentDamage(UnitState attacker, UnitState target, int amount)
    {
        // 곱하는 차례가 결과를 바꾼다(정수 나눗셈) — 원본은 7 → 13 → 14 순이다(0x1007b880 · 0x1007b8b3 · 0x1007b8e2).
        // 꼴은 dmg += trunc(±값 × dmg / 100) — 곱한 몫만 0 쪽으로 버린다(음수 쪽에서 dmg×(100−값)/100 보다 1 크다, ba-15).
        if (target.Status(7) is var cut and not 0) amount += -cut * amount / 100;
        if (attacker.Status(13) is var atk and not 0) amount += atk * amount / 100;
        if (target.Status(14) is var def and not 0) amount += -def * amount / 100;
        return Math.Max(0, amount);
    }

    /// <summary>41(반사) — 받은 피해의 값% 를 때린 쪽에 돌려준다.</summary>
    internal void Counterattack(UnitState attacker, UnitState target, int amount)
    {
        int percent = target.Status(41);
        if (percent <= 0 || amount <= 0 || !attacker.Alive) return;
        // 맞은 쪽의 기본공격 사거리 안에 공격자가 있을 때만 돌려준다(0x1007b400) — 멀리서 쏜 공격자는 안 맞는다(fg-21 ⑪).
        if (target.Data is { } td && Work(td.BasicWorkId) is { } basic && !InWorkRange(basic, target.Col, target.Row, attacker.Col, attacker.Row, target)) return;
        int back = amount * percent / 100;
        if (back <= 0) return;
        int dealt = Math.Min(back, attacker.Hp);
        attacker.Hp = Math.Max(_demo != null ? 1 : 0, attacker.Hp - back);
        ShowNumber(attacker, $"{host._db?.T(159)} {back}", DamageColor);
        if (attacker.Hp > 0) { host.Actions.Aside(target, "피해 반사", attacker, dealt, killed: false); return; }
        // 반사로 쓰러뜨리면 반사한 쪽(부하면 대장)이 처치 보상을 받는다(메시지 1016).
        var winner = target.LeaderIndex >= 0 && target.LeaderIndex < host._units.Length ? host._units[target.LeaderIndex] : target;
        AddSoul(winner, 10);
        host.Actions.Aside(target, "피해 반사", attacker, dealt, killed: true, () => GainKillExp(winner, attacker));
        if (!SurvivesFatal(attacker)) KillUnit(attacker);
    }

    /// <summary>칸에 보이는 상태이상 이름들(빈 칸은 제외).</summary>
    internal List<string> AilmentLabels(UnitState u)
    {
        var list = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            int id = u.StatusId[i];
            if (id is 0 or 44 or 45 or 46) continue;
            string name = AilmentNames.TryGetValue(id, out var n) ? n : StatusScreen.StatBonusNames.GetValueOrDefault(id, $"상태 {id}");
            list.Add(ChangeText(id, u.StatusValue[i]) ?? (u.StatusValue[i] != 0 ? $"{name} {u.StatusValue[i]}" : name));
        }
        return list;
    }
}
