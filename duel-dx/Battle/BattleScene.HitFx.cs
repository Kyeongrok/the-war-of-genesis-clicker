using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 맞는 효과(fg-10) — 맞은 쪽 몸짓·흰 번쩍임·떨림, 불꽃 이펙트, 숫자·Miss 글자, 치명타 화면 물들이기.
/// </summary>
/// <remarks>
/// 옵시디안 분석-전투 "맞는 효과": 반응표(<c>0x1007a344</c>)는 결과 2(맞음)일 때만 반응한다 —
/// 맞은 쪽이 <b>동작 2</b>(모션 6·7·8)를 15틱 하고, 피해가 있으면 <b>Obs 0073</b> 모션 0~2 중 하나를
/// 유닛 기준점 18픽셀 위에 가산 합성으로 띄운다. 흰 번쩍임(물들이기 키)과 1픽셀 떨림(자리 키)은
/// 코드가 아니라 <b>그 모션 자료</b>에 들어 있어, 모션표를 그대로 재생하면 따라온다.
/// 빗나감은 연두색 "Miss" 글자만, 회복은 노란 숫자만(반응·소리 없음), 치명타는 화면 전체를 한 틱 물들인다.
/// 맞는 타격음은 따로 없다 — 비명(Dmg.dat)과 때리는 쪽 모션 소리뿐이다.
/// </remarks>
internal sealed unsafe partial class BattleScene
{
    /// <summary>맞음 동작 — 동작 2(모션 6·7·8), 15틱.</summary>
    internal const int HitAction = 2, HitActionTicks = 15;

    /// <summary>불꽃 이펙트 Obs 와 유닛 기준점에서의 높이(픽셀).</summary>
    internal const int HitEffectObs = 73, HitEffectLift = 18;

    /// <summary>쓰러질 때도 같은 동작 2 를 21틱 한다(명령 0x2717).</summary>
    internal const int DeathActionTicks = 21;

    internal readonly List<(int Obs, int Motion, double Start, int X, int Y)> _effects = [];

    /// <summary>치명타가 난 틱에 화면 전체를 한 번 물들인다(<c>0x1002e8f0(9,16,1,0)</c>, 파트1 은 <c>0x1001c3c0(22,16,1,0)</c>).</summary>
    internal double _critFlashAt = -1;

    /// <summary>맞은 쪽 반응 — 동작 2 와 불꽃 이펙트(피해가 있을 때만).</summary>
    /// <param name="spark">
    /// 파트1 판에서 불꽃을 띄우나 — 원본 피해 적용(<c>0x1003df30</c>)은 무기로 친 것(선택자 0 · 1 · 3 · 29 · 30)에만 띄운다(<see cref="Part1Rules.SparksOnHit"/>).
    /// 파트2 는 늘 띄운다.
    /// </param>
    internal void PlayHitReaction(UnitState target, bool damaged, bool spark = true)
    {
        // 맞음 동작은 그 유닛 모션(6·7·8)의 길이만큼 한 번 돈다 — 15틱이 아닌 모션이 119개다(ba-21 T7). 전에는 늘 15틱으로 잘랐다.
        // 파트1 그림은 동작 2 ← 파트1 동작 5(SetAction 기준 0xf, 0x1003df2b) — 흰 번쩍임·떨림은 모션표에 덧입혀 둔다(Part1Game.HurtKeys).
        int ticks = host._sprites.TryGetValue(target.ChrCode, out var sprite) ? sprite.Clip(HitAction, target.Facing)?.Length ?? 0 : 0;
        PlayActionFor(target, HitAction, ticks > 0 ? ticks : HitActionTicks);
        if (!damaged) return;
        var (x, y) = host.Btl.UnitFoot(target);
        if (host._scene.IsPart1)
        {
            // 파트1 — Obs 796 모션 rand()%3, z 30(= 18px 위), 쓰러지면 모션 0(0x1003de9d). 그림을 아직 못 받았으면(팩에 없는 PC) 파트2 의 Obs 73 으로.
            if (!spark) return;
            int obs = host.UiFor(Part1Game.ObsBase + Part1Game.HitSparkObs) != null ? Part1Game.ObsBase + Part1Game.HitSparkObs : HitEffectObs;
            _effects.Add((obs, target.Hp <= 0 ? 0 : host._rng.Next(3), host._lastTime, x, y - HitEffectLift));
            if (Trace)
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"), $"{host._lastTime:F2} part1 hit spark obs {obs} on {target.ChrCode}" + Environment.NewLine);
            return;
        }
        _effects.Add((HitEffectObs, host._rng.Next(3), host._lastTime, x, y - HitEffectLift));
    }

    /// <summary>
    /// 파트1 막 번쩍임 — 원본은 맞은 결과가 2 · 4 · 6 이면(<c>0x1003e235~</c>) 맞은 이의 상태 바이트를 보고 상태 그림 짓기 <c>0x10041c60</c> 으로
    /// 그 위(z 40)에 막 하나를 한 번 띄운다(<c>0x10085e00</c>, 맞은 이를 따라간다): 상태 10(아이스 실드, 선택자 14 · +0x250)이면 Obs 27:0,
    /// 쉐도우 실드(선택자 22 · 상태 11 · +0x251)면 들어온 타격의 선택자(+0x26a)가 5 · 6 이 아닐 때 Obs 14:0,
    /// 배리어(선택자 20 · 상태 9 · +0x24f)면 선택자가 5(마법)일 때 Obs 24:0. 셋은 따로 굴려 함께 뜰 수 있다.
    /// 리메이크는 셋을 <see cref="Part1Rules.Buffs"/> 의 선택자 14 · 22 · 20 으로 본다(아이스 실드는 BattleScene.Part1Support 가 건다).
    /// </summary>
    internal void FlashPart1Shield(UnitState t, int selector)
    {
        var (x, y) = host.Btl.UnitFoot(t);
        int lift = (int)(40 * 0.6);
        void Flash(int obs)
        {
            _effects.Add((Part1Game.ObsBase + obs, 0, host._lastTime, x, y - lift));
            if (Trace)
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"),
                    $"{host._lastTime:F2} part1 shield flash obs {obs} on {t.ChrCode} (식 {selector})" + Environment.NewLine);
        }
        if (Part1.Has(t, 14)) Flash(27);
        if (selector is not (5 or 6) && Part1.Has(t, 22)) Flash(14);
        if (selector == 5 && Part1.Has(t, 20)) Flash(24);
    }

    /// <summary>
    /// 파트2 막 번쩍임 — 원본은 피해 기술(설명자 종류 +0xf0 = 0)을 받은 뒤 결과(맞음 · 빗나감 · 피해 0)와 상관없이 반응표 끝
    /// (<c>0x10079f35</c> · 물체가 때리면 <c>0x10079504</c>)에서 맞은 이의 상태 칸을 보고 <c>0x1007bb40</c> 으로 막 하나씩을 띄운다
    /// (<c>0x100d2c40</c>, 맞은 이를 따라간다). 차례 7 → 10 → 8 → 41, 따로 굴려 함께 뜬다:
    /// 7(피해 감소 — 포스 필드 · 배리어) Obs 444:6 z 60, 10(피격 가속 — 엘레맨탈 실드 · 기가실드) 444:12 z 0,
    /// 8(자동 회복 — 캐노피) 444:14 z 0, 41(피해 되돌림 — 카운터 실드 · 필드) 466:1 z 80. 버그 리포트 #141 — 전에는 파트2 에 없었다.
    /// </summary>
    internal void FlashShields(UnitState t)
    {
        var (x, y) = host.Btl.UnitFoot(t);
        void Flash(int status, int obs, int motion, int z)
        {
            if (!t.HasStatus(status)) return;
            _effects.Add((obs, motion, host._lastTime, x, y - (int)(z * 0.6)));
            if (Trace)
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"),
                    $"{host._lastTime:F2} shield flash status {status} obs {obs}:{motion} on {t.ChrCode}" + Environment.NewLine);
        }
        Flash(7, 444, 6, 60);
        Flash(10, 444, 12, 0);
        Flash(8, 444, 14, 0);
        Flash(41, 466, 1, 80);
    }

    /// <summary>파트1 막기 · 피하기 동작 —파트1 동작 6(모션 0x12, 팔짱) · 동작 54(모션 0xa2). 54 는 40 뒤 자리(<see cref="Part1Game.ActionMap"/>)에 실려 있다.</summary>
    internal const int Part1BlockAction = 6, Part1DodgeAction = Part1Game.ExtraBase + 54;

    /// <summary>
    /// 파트1 막음(결과 4) · 피함(결과 5 · 7) — 맞는 이가 때린 이 쪽으로 돌아서(<c>0x10019de0</c> → <c>0x10035fa0</c> 가 방향 +0x4e 도 바꾼다)
    /// 막기는 동작 6, 피하기는 동작 54 를 한 번 한다(<c>0x1003df9a</c> · <c>0x1003dfda</c>). 맞기 몸짓 · 불꽃은 없다.
    /// 파트1 인물 그림 244 가운데 모션 18 이 빈 것이 156, 162 가 빈 것이 147 이다 — 원본도 빈 모션을 틀 뿐이라, 그러면 서 있는 그림 그대로다
    /// (<see cref="ObsMotionTable.Resolve"/> 가 서기를 준다).
    /// </summary>
    internal void PlayGuardReaction(UnitState attacker, UnitState target, int result)
    {
        if (attacker != target && (attacker.Col, attacker.Row) != (target.Col, target.Row))
            target.Facing = FacingToward(target.Col, target.Row, attacker.Col, attacker.Row);
        int action = result == Part1Rules.Blocked ? Part1BlockAction : Part1DodgeAction;
        host._sprites.TryGetValue(target.ChrCode, out var sprite);
        if (Trace)
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"),
                $"{host._lastTime:F2} part1 guard result {result} on {target.ChrCode}: action {action} facing {target.Facing} clip {sprite?.Clip(action, target.Facing)?.Id.ToString() ?? "none"} len {sprite?.Clip(action, target.Facing)?.Length ?? 0}" + Environment.NewLine);
        PlayAction(target, action);
    }

    /// <summary>쓰러질 때 소리 — 파트2 Snd 106, 파트1 Snd 2032(죽음 루틴 <c>0x1003e51d</c>).</summary>
    internal int DeathSound => host._scene.IsPart1 ? Part1Game.ObsBase + Part1Game.DeathSnd : SoundDeath;

    internal void PlayCritFlash() => _critFlashAt = host._lastTime;

    /// <summary>
    /// 화면 물들이기(<c>0x1002e8f0(방식, 세기, 틱, 1)</c>) — 치명타(방식 9)와 같은 함수다. 방식 1~7 은 <c>(k·점 + (31 − k)·세기) / 31</c>,
    /// k = 27 · 23 · 19 · 15 · 11 · 7 · 3. 선 블래스트가 타마다 쓴다(1타 방식 6, 그 뒤 방식 3 — 세기 16).
    /// </summary>
    internal (double At, int Mode, int Level, int Ticks) _tintFlash = (-1, 0, 0, 0);

    internal void PlayTintFlash(int mode, int level, int ticks) => _tintFlash = (host._lastTime, mode, level, ticks);

    /// <summary>동작을 정해진 틱 수만큼 재생한다(모션 길이 대신).</summary>
    internal void PlayActionFor(UnitState u, int action, int ticks)
    {
        u.PlayAction(action, ticks / TicksPerSecond);
        host.ScheduleActionSounds(u, action);
    }

    /// <summary>
    /// 인물 그림에 붙는 자식 층 — 제이슨처럼 몸과 무기가 나뉜 인물의 <b>무기 그림</b>(Obs 0426)과 검기가 여기로 붙는다
    /// (분석-모션 ba-8: 캐릭터 모션마다 키 종류 2 로 같은 번호의 모션을 같은 자리에 겹친다).
    /// </summary>
    /// <param name="mirror">
    /// 인물이 오른쪽을 볼 때 참 — 몸 그림은 옆모습을 뒤집어 그리므로(<see cref="UnitSprite.FrameFor"/>),
    /// 같이 붙는 무기·검기 층도 뒤집어야 한다. 안 그러면 왼쪽을 보고 치는 자료 그대로 나와 실제로는
    /// 오른쪽을 쳤는데 이펙트만 왼쪽에 남아 보인다(죠안의 「연」에서 나타난 증상).
    /// </param>
    /// <param name="fade">몸 그림과 같이 사라졌다 나타나게(<see cref="UnitState.Fade"/>) — 몸만 사라지고 무기가 남으면 안 된다.</param>
    /// <param name="loop">몸 모션이 되풀이하는가(서기·걷기) — 되풀이하면 자식 키도 한 바퀴마다 다시 터진다.</param>
    internal readonly HashSet<int> _missingLayers = [];

    internal void DrawUnitLayers(ObsMotionClip? clip, int tick, int footX, int footY, bool mirror, double fade = 1, bool loop = true)
    {
        if (clip == null || fade <= 0) return;
        // 되풀이하는 몸 모션에서는 틱을 한 바퀴로 접는다 — 원본도 모션이 처음으로 돌아가면 키를 다시 읽는다.
        int cycle = loop && clip.Length > 0 ? tick % clip.Length : tick;
        // 파트1 뒤집기 키(종류 10)가 걸린 모션은 주인과 상관없이 뒤집힌 쪽이다 — 물려받는 자식도 뒤집히고 x 가 뒤집힌다(0x1009869c · 0x100983e3).
        mirror |= clip.Mirror;
        foreach (var (start, obs, motion, dx, dy, _, flag) in clip.Children)
        {
            if (start > cycle) continue;
            // 자식은 <b>제 모션이 끝나면 사라진다</b> — 원본은 키마다 개체를 만들고 그 모션이 다 돌면 지운다(0x100e5410 case 2).
            // 안 지우면 앞선 키가 그대로 남아, 크리스티앙의 총 넣기(동작 24)에서 든 총과 <b>머리 위에 뜬 총</b>이 함께 보였다(사용자 보고).
            // 몸과 같이 도는 무기 층(제이슨 Obs 0426·Obs 0060)은 모션 길이가 몸과 같아 한 바퀴 내내 남는다.
            // DUELDX_TRACE 면 못 읽은 자식 그림(무기 층 따위)을 한 번씩 적는다 — 「무기를 안 들고 친다」 같은 증상을 가르려고.
            if (Trace && host.UiFor(obs) == null && _missingLayers.Add(obs))
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"), $"layer obs {obs} motion {motion}: 그림 없음" + Environment.NewLine);
            int life = host.UiFor(obs)?.ShownLength(motion) ?? 0;
            if (life > 0 && cycle - start >= life) continue;
            // 섞기 키 1~7 은 비침이다(4k/31) — 그리는 방식만 바꾸고 비침을 안 곱해, 베라모드(Obs 0507)가 칼을 휘두를 때 남기는 잔상(모션 84~89)이
            // 불투명하게 찍혔다(사용자 보고 fa-66).
            int key = host.UiFor(obs)?.BlendAt(motion, cycle - start) ?? 0;
            var blend = BlendOf(key);
            // 치우침(x, y)은 키에 들어 있다(분석-모션 ba-8: 인자 2·3). 주인이 반대쪽 옆을 보면 깃발 0 인 자식은 x 를 뒤집고 자식 그림도 뒤집는다(0x100e56f0).
            bool flip = mirror && flag == 0;
            host.DrawUi(obs, motion, cycle - start, footX + (flip ? -dx : dx), footY + dy, blend, mirror: flip, fade: fade * BlendFade(key));
            // 무기 층이 다시 부르는 자식(총구의 광선 Obs 0118 · 불꽃 · 검기 따위)도 그린다 — 원본 애니메이터는 자식의 자식까지 만든다(0x100e5410).
            // 전에는 한 겹만 그려 글로리가드의 사격(동작 9)에 광선이 안 나왔다(사용자 보고: Btl 0146). 자식도 제 모션이 끝나면 사라진다.
            // 파트1 충격파 124 는 자식이 자식을 부르며 띠 다섯 줄을 쌓는다(124:0 → 2 → 4 → 6 → 8) — 그래서 몇 겹이든 따라간다.
            var childClip = host.UiFor(obs)?.Clip(motion);
            DrawNestedLayers(childClip, cycle - start, footX + (flip ? -dx : dx), footY + dy, flip || childClip?.Mirror == true, fade, 1);
        }
    }

    /// <summary>
    /// 자식 층이 다시 부르는 자식들 — <paramref name="ownerMirror"/> 는 부른 층이 뒤집혀 있나(깃발 0 인 자식은 그것을 물려받아 x 와 그림을 뒤집는다).
    /// 자식도 제 모션이 끝나면 사라진다. 여덟 겹에서 멈춘다(제 자신을 부르는 그림 막기).
    /// </summary>
    private void DrawNestedLayers(ObsMotionClip? clip, int age, int x, int y, bool ownerMirror, double fade, int depth)
    {
        if (clip == null || depth > 8) return;
        foreach (var (nestedStart, nestedObs, nestedMotion, ndx, ndy, _, nestedFlag) in clip.Children)
        {
            if (nestedStart > age || host.UiFor(nestedObs) is not { } nested) continue;
            int nestedAge = age - nestedStart, nestedLife = nested.ShownLength(nestedMotion);
            if (nestedLife > 0 && nestedAge >= nestedLife) continue;
            bool nestedFlip = ownerMirror && nestedFlag == 0;
            int nestedKey = nested.BlendAt(nestedMotion, nestedAge);
            int nx = x + (nestedFlip ? -ndx : ndx), ny = y + ndy;
            host.DrawUi(nestedObs, nestedMotion, nestedAge, nx, ny, BlendOf(nestedKey), loop: false, mirror: nestedFlip, fade: fade * BlendFade(nestedKey));
            var nestedClip = nested.Clip(nestedMotion);
            DrawNestedLayers(nestedClip, nestedAge, nx, ny, nestedFlip || nestedClip?.Mirror == true, fade, depth + 1);
        }
    }

    /// <summary>시전자에서 대상으로 날아가는 이펙트 — (Obs, 모션, 시작, 출발 x·y, 도착 x·y).</summary>
    /// <remarks>Ticks 가 0 보다 크면 그 틱 동안 옮기며 모션을 되풀이한다(초상 컷인처럼 한 장짜리 모션). 0 이면 모션 길이 동안 한 번.</remarks>
    internal readonly List<(int Obs, int Motion, double Start, int FromX, int FromY, int ToX, int ToY, int Ticks)> _flyingEffects = [];

    /// <summary>날아가는 이펙트를 모션 길이 동안 출발에서 도착으로 옮기며 그린다.</summary>
    /// <summary>
    /// 빠르기가 정해진 직선탄(이동기 0x100c3490, 틱 0x10037b50) — 틱당 <c>Speed</c> px 로 To 를 향해 가고, 틱마다 빠르기에 배율을 곱하거나(방식 1)
    /// 더한다(방식 0). 최소·최대 빠르기로 자른다. 닿으면 사라진다. 전에는 「모션 길이 동안 등속」 한 가지뿐이었다(ba-21 fx F2).
    /// </summary>
    internal readonly List<(int Obs, int Motion, double Start, double FromX, double FromY, double ToX, double ToY,
                           double Speed, double Scale, int Mode, double Min, double Max, bool Mirror)> _shots = [];

    /// <summary>좌우를 뒤집어 그릴 이펙트(_effects 의 줄) — 시전자가 오른쪽을 볼 때 따위(0x100e56c0, ba-21 fx F10).</summary>
    internal readonly List<(int Obs, int Motion, double Start, int X, int Y)> _effectMirrors = [];

    /// <summary>
    /// 고리(0x100cd310)·포물선(0x100cb550) 이동기 — 고리: 가운데 둘레를 반지름 R0 → R1, 처음 각 A0 에서 각속도 W 로 Ticks 틱 돈다
    /// (점은 틱마다 하나 — 0x10039410). 고리 이펙트 자체는 안 보이고 <b>틱마다 그 자리에 그림을 하나씩 남긴다</b>(0x100cd3d0 — 수명 = 모션 길이 − 1),
    /// 그래서 보이는 것은 도는 꼬리다. 포물선: 이름과 달리 From → To 를 Ticks 틱에 <b>곧게</b> 간다(0x10037ac0 — 솟는 항이 없다).
    /// </summary>
    internal readonly List<(int Obs, int Motion, double Start, int Kind, double X0, double Y0, double X1, double Y1,
                           int Ticks, double R0, double R1, double A0, double W, bool Mirror)> _movers = [];

    /// <summary>
    /// 떨굼 이동기(틱 0x10038fa0)의 조각 — 틱마다 x += vx/2 · y += vy/2, vz′ = vz − 5, z += (vz + vz′)/4, z ≤ 0 이면 z = −z · vz = −vz′ × 튕김.
    /// 느려지고(|vz| &lt; 5) 땅에서 5 안이면 끝난다. 화면 y = y × 32/40 − z × 12/20(0x100ea910). 땅 높이는 시작 칸 기준 0 으로 본다(원본은 절대 높이 0 에서 튄다).
    /// </summary>
    internal readonly List<(int Obs, int Motion, double Start, double X, double Y, double Z, double Vx, double Vy, double Vz,
                           double Bounce, int Life, bool Mirror)> _fallers = [];

    /// <summary>연출 전용 난수 — 전투 판정의 난수 차례를 안 건드린다.</summary>
    internal readonly Random _fxRandom = new();

    /// <summary>
    /// 리인카네이션의 쫓는 그림(0x100c4810) — 앞잡이(안 보임, 0x100c45b0)는 (0,−51)에서 아홉 점을 틱당 3 으로 돌고, 그림은 (0,−52)에서 틱당 2 로 앞잡이를 향한다.
    /// 앞잡이가 끝난 다음 틱에 사라진다. 자리는 시전자 발 기준 월드 단위(화면 y × 0.8).
    /// </summary>
    internal readonly List<(int Obs, int Motion, double Start, int X, int Y, bool Mirror)> _chasers = [];

    internal static readonly (double X, double Y)[] ChaserPath =
        [(-30, -30), (-50, 0), (-30, 30), (0, 50), (30, 30), (50, 0), (30, -30), (20, -40), (0, -50)];

    internal void DrawChasers()
    {
        _chasers.RemoveAll(c =>
        {
            if (host._lastTime < c.Start) return false;
            if (host.UiFor(c.Obs) == null) return true;
            int ticks = (int)((host._lastTime - c.Start) * TicksPerSecond), at = 0;
            double lx = 0, ly = -51, fx = 0, fy = -52;
            for (int t = 0; t < ticks; t++)
            {
                if (at >= ChaserPath.Length) return true;       // 앞잡이가 끝난 다음 틱
                double left = 3;
                while (left > 0 && at < ChaserPath.Length)
                {
                    double dx = ChaserPath[at].X - lx, dy = ChaserPath[at].Y - ly, d = Math.Sqrt(dx * dx + dy * dy);
                    if (d <= left) { (lx, ly) = ChaserPath[at]; at++; break; }      // 점에 닿으면 그 틱은 거기서 멈춘다
                    (lx, ly, left) = (lx + dx / d * left, ly + dy / d * left, 0);
                }
                double cx = lx - fx, cy = ly - fy, far = Math.Sqrt(cx * cx + cy * cy);
                (fx, fy) = far <= 2 ? (lx, ly) : (fx + cx / far * 2, fy + cy / far * 2);
            }
            int key = host.UiFor(c.Obs)?.BlendAt(c.Motion, ticks) ?? 0;
            host.DrawUi(c.Obs, c.Motion, ticks, (int)(c.X + fx), (int)(c.Y + fy * 0.8), FxBlendOf(key),
                        loop: true, fade: BlendFade(key), mirror: c.Mirror);
            return false;
        });
    }

    /// <summary>뿌리개의 조각 탄(0x100c3340 + 0x100c3490) — 직선으로 가며 빠르기가 틱마다 바뀐다. 닿거나 수명(모션 길이 − 1)이 다하면 사라진다.</summary>
    internal readonly List<(int Obs, int Motion, double Start, double FromX, double FromY, double ToX, double ToY,
                           double Speed, double Scale, int Mode, int Life, bool Mirror)> _pieces = [];

    internal void DrawPieces()
    {
        _pieces.RemoveAll(s =>
        {
            if (host._lastTime < s.Start) return false;
            int tick = (int)((host._lastTime - s.Start) * TicksPerSecond);
            double dx = s.ToX - s.FromX, dy = s.ToY - s.FromY, total = Math.Sqrt(dx * dx + dy * dy);
            if (tick >= s.Life || host.UiFor(s.Obs) == null) return true;
            double speed = s.Speed, gone = 0;
            for (int t = 0; t < tick && gone < total; t++)
            {
                gone += speed;
                speed = Math.Clamp(s.Mode == 1 ? speed * s.Scale : speed + s.Scale, 1, 40);      // 이동기 기본 한도(1~40)
            }
            if (gone >= total && total > 0) return true;
            double k = total > 0 ? gone / total : 0;
            int key = host.UiFor(s.Obs)?.BlendAt(s.Motion, tick) ?? 0;
            host.DrawUi(s.Obs, s.Motion, tick, (int)(s.FromX + dx * k), (int)(s.FromY + dy * k),
                        FxBlendOf(key), loop: false, fade: BlendFade(key), mirror: s.Mirror);
            return false;
        });
    }

    /// <summary>
    /// 격려의 윤곽 알갱이 — Start 에 (X, Y)에 떠서 Hold 틱 뒤부터 80틱 동안 (Cx, Cy)로 나선을 그리며 모인다(반지름 곧게 0 으로, 틱당 0.03π).
    /// 자리는 화면 픽셀, 나선은 월드에서 원(화면 y × 0.8).
    /// </summary>
    internal readonly List<(int Obs, int Motion, double Start, int Hold, int X, int Y, int Cx, int Cy)> _cheer = [];

    internal void DrawCheer()
    {
        _cheer.RemoveAll(p =>
        {
            if (host._lastTime < p.Start) return false;
            int tick = (int)((host._lastTime - p.Start) * TicksPerSecond), k = tick - p.Hold;
            if (k >= 80 || host.UiFor(p.Obs) == null) return true;
            double x = p.X, y = p.Y;
            if (k > 0)
            {
                double dx = p.X - p.Cx, dy = (p.Y - p.Cy) / 0.8, far = Math.Sqrt(dx * dx + dy * dy) * (1 - k / 80.0), angle = Math.Atan2(dy, dx) + 0.03 * Math.PI * k;
                (x, y) = (p.Cx + far * Math.Cos(angle), p.Cy + far * Math.Sin(angle) * 0.8);
            }
            int key = host.UiFor(p.Obs)?.BlendAt(p.Motion, tick) ?? 0;
            host.DrawUi(p.Obs, p.Motion, tick, (int)x, (int)y, FxBlendOf(key), loop: true, fade: BlendFade(key));
            return false;
        });
    }

    /// <summary>틱마다 자리·모션이 미리 정해진 그림 하나(라이트닝 샤벨의 칼) — 틀을 다 쓰면 사라진다.</summary>
    internal readonly List<(int Obs, double Start, (int X, int Y, int Motion, bool Mirror)[] Frames)> _scripted = [];

    internal void DrawScripted()
    {
        _scripted.RemoveAll(s =>
        {
            if (host._lastTime < s.Start) return false;
            int tick = (int)((host._lastTime - s.Start) * TicksPerSecond);
            if (tick >= s.Frames.Length || host.UiFor(s.Obs) == null) return true;
            var f = s.Frames[tick];
            int key = host.UiFor(s.Obs)?.BlendAt(f.Motion, tick) ?? 0;
            host.DrawUi(s.Obs, f.Motion, tick, f.X, f.Y, FxBlendOf(key), loop: true, fade: BlendFade(key), mirror: f.Mirror);
            return false;
        });
    }

    /// <summary>고리 이동기의 꼬리 — 틱마다 한 점(미리 셈한 화면 자리)에 그림을 남긴다(0x100cd3d0, 수명 = 모션 길이 − 1).</summary>
    internal readonly List<(int Obs, int Motion, double Start, (int X, int Y)[] Points, bool Mirror)> _ringTrails = [];

    internal void DrawRingTrails()
    {
        _ringTrails.RemoveAll(m =>
        {
            if (host._lastTime < m.Start) return false;
            if (host.UiFor(m.Obs) == null) return true;
            int len = Math.Max(1, host.EffectTicks(m.Obs, m.Motion) - 1), now = (int)((host._lastTime - m.Start) * TicksPerSecond);
            if (now >= m.Points.Length + len) return true;
            for (int i = Math.Max(0, now - len + 1); i <= now && i < m.Points.Length; i++)
            {
                int age = now - i, key = host.UiFor(m.Obs)?.BlendAt(m.Motion, age) ?? 0;
                host.DrawUi(m.Obs, m.Motion, age, m.Points[i].X, m.Points[i].Y, FxBlendOf(key),
                            loop: false, fade: BlendFade(key), mirror: m.Mirror);
            }
            return false;
        });
    }

    internal void DrawFallers()
    {
        _fallers.RemoveAll(f =>
        {
            if (host._lastTime < f.Start) return false;
            int ticks = (int)((host._lastTime - f.Start) * TicksPerSecond);
            if (ticks >= f.Life || host.UiFor(f.Obs) == null) return true;
            double x = f.X, y = f.Y, z = f.Z, vz = f.Vz;
            for (int t = 0; t < ticks; t++)
            {
                x += f.Vx * 0.5;
                y += f.Vy * 0.5 * 0.8;
                double next = vz - 5.0;
                z += (vz + next) * 0.25;
                vz = next;
                if (z <= 0) { z = -z; vz = -next * f.Bounce; }
                if (vz > -5 && vz < 5 && z < 5) return true;
            }
            int key = host.UiFor(f.Obs)?.BlendAt(f.Motion, ticks) ?? 0;
            host.DrawUi(f.Obs, f.Motion, ticks, (int)x, (int)(y - z * 0.6), FxBlendOf(key),
                        loop: true, fade: BlendFade(key), mirror: f.Mirror);
            return false;
        });
    }

    internal void DrawMovers()
    {
        DrawFallers();
        DrawRingTrails();
        DrawChasers();
        DrawScripted();
        DrawPieces();
        DrawCheer();
        _movers.RemoveAll(m =>
        {
            if (host._lastTime < m.Start) return false;
            double ticks = (host._lastTime - m.Start) * TicksPerSecond;
            if (host.UiFor(m.Obs) == null) return true;
            if (ticks >= m.Ticks) return true;
            double k = ticks / Math.Max(1, m.Ticks), x = m.X0 + (m.X1 - m.X0) * k, y = m.Y0 + (m.Y1 - m.Y0) * k;
            if (m.Kind == 7) (x, y) = (m.X0, m.Y0);   // 제자리에 Ticks 틱(엘레맨탈 라이트의 빛덩이)
            if (m.Kind == 6)        // 떠오르는 나선 — 반지름 R0 원을 각속도 W 로 돌며 틱당 R1 씩 뜬다(높이 × 0.6)
                (x, y) = (m.X0 + m.R0 * Math.Cos(m.A0 + m.W * (int)ticks), m.Y0 + m.R0 * Math.Sin(m.A0 + m.W * (int)ticks) * TileH / TileW - m.R1 * (int)ticks * 0.6);
            int key = host.UiFor(m.Obs)?.BlendAt(m.Motion, (int)ticks) ?? 0;
            host.DrawUi(m.Obs, m.Motion, (int)ticks, (int)x, (int)y, FxBlendOf(key),
                   loop: true, fade: BlendFade(key), mirror: m.Mirror);
            return false;
        });
    }

    internal void DrawShots()
    {
        DrawMovers();
        _shots.RemoveAll(s =>
        {
            if (host._lastTime < s.Start) return false;
            int tick = (int)((host._lastTime - s.Start) * TicksPerSecond);
            double dx = s.ToX - s.FromX, dy = s.ToY - s.FromY, total = Math.Sqrt(dx * dx + dy * dy);
            if (total < 1 || host.UiFor(s.Obs) == null) return true;
            // 그 틱까지 간 거리를 처음부터 다시 센다(틱 수가 작아 싸다).
            double speed = Math.Max(1, s.Speed), gone = 0;
            for (int t = 0; t < tick && gone < total; t++)
            {
                gone += speed;
                speed = s.Mode == 1 ? speed * s.Scale : speed + s.Scale;
                if (s.Min > 0) speed = Math.Max(s.Min, speed);
                if (s.Max > 0) speed = Math.Min(s.Max, speed);
                speed = Math.Max(0.5, speed);
            }
            if (gone >= total || tick > 600) return true;
            double k = gone / total;
            int key = host.UiFor(s.Obs)?.BlendAt(s.Motion, tick) ?? 0;
            host.DrawUi(s.Obs, s.Motion, tick, (int)(s.FromX + dx * k), (int)(s.FromY + dy * k),
                   FxBlendOf(key), loop: true, fade: BlendFade(key), mirror: s.Mirror);
            return false;
        });
    }

    internal void DrawFlyingEffects()
    {
        DrawShots();
        _flyingEffects.RemoveAll(f =>
        {
            if (host._lastTime < f.Start) return false;
            int tick = (int)((host._lastTime - f.Start) * TicksPerSecond);
            if (host.UiFor(f.Obs) is not { } sprite) return true;
            int length = f.Ticks > 0 ? f.Ticks : Math.Max(1, sprite.MotionLength(f.Motion));
            if (tick >= length) return true;
            double t = (double)tick / length;
            host.DrawUi(f.Obs, f.Motion, tick, (int)(f.FromX + (f.ToX - f.FromX) * t), (int)(f.FromY + (f.ToY - f.FromY) * t),
                   f.Ticks > 0 ? UiBlend.Alpha : UiBlend.Add, loop: f.Ticks > 0);
            return false;
        });
    }

    internal void DrawEffects()
    {
        DrawFlyingEffects();
        host.NineCrusaderAb.DrawSwords();                                       // 나인 크루세이더의 나는 칼
        host.FinisherPreludeAb.DrawFinisherFx();                                   // 필살기 앞머리의 빛 알갱이·초상 컷인
        host.FinisherStrikeAb.Draw();                                              // 다크 스크림의 대상 옆 복제
        host.AcrostAb.DrawSummonGrow();
        host.HeavenEarthAb.DrawHeavenEarthFx();                                // 천지 파열무의 X 자 불길·파편(시각표 효과 — 서몬 몬스터도 쓴다)
        host.Part1Ab.Draw();                                                   // 파트1 기술(검 기술 · 썬더스탐 · 소환)
        DrawPart1AilmentMarks();                                               // 파트1 최면 · 혼란 · 컨디션이상의 머리 위 표지
        host.AcrostAb.DrawFireBalls();                                    // 엘레맨탈 파이어의 도는 불덩이
        host.FxLine.Draw();                                               // 마디를 따라가는 알갱이(일루션 히트 · 마인드 체인지 · 오버 테이크)와 때맞춘 일
        host.AstralArrowAb.DrawArrows();                                       // 아스트럴 애로우의 오르내리는 화살
        // 지우는 것은 모션이 <b>다 끝났을 때</b>다 — 첫 컷이 몇 틱 뒤에 시작하는 이펙트(크래쉬 봄의 폭탄, 메테오 착탄 170:1)는
        // 첫 틀에 그릴 컷이 없어 예전에는 뜨기도 전에 지워졌다. 그림이 아예 없는 Obs(소리 껍데기)는 바로 지운다.
        _effects.RemoveAll(e => DrawEffectOnce(e, mirror: false));
        _effectMirrors.RemoveAll(e => DrawEffectOnce(e, mirror: true));
    }

    /// <summary>이펙트 한 줄을 그린다 — 다 끝났으면 true(지운다).</summary>
    internal bool DrawEffectOnce((int Obs, int Motion, double Start, int X, int Y) e, bool mirror)
    {
        if (host._lastTime < e.Start) return false;             // 아직 기다리는 이펙트(지연)
        int tick = (int)((host._lastTime - e.Start) * TicksPerSecond);
        // 자식 키만으로 된 모션(필살기 금빛 띠 344:18·19 — 제 컷 없이 자식 여섯)도 있다 — 원본 애니메이터처럼 자식을 함께 그린다(0x100e5410).
        var clip = host.UiFor(e.Obs)?.Clip(e.Motion);
        // 이펙트의 시간줄 자식은 <b>제 모션 길이만큼만</b> 산다(0x100d2d00 — 길이 0 이면 한 틱) — 금빛 띠는 여섯 장이 한 틱에 하나씩 번갈아 뜨는 것이다.
        // 전에는 길이 0 인 자식을 안 지워 여섯 장이 쌓여 더해져 흰 네모가 됐다(사용자 보고: 이데아 캐논). 자식의 자식(띠의 가운데·오른쪽 조각)도 그린다.
        if (clip is { Children.Count: > 0 })
            foreach (var (start, obs, motion, dx, dy, _, _) in clip.Children)
            {
                if (start > tick || host.UiFor(obs) is not { } childSprite) continue;
                int age = tick - start;
                if (age >= Math.Max(1, childSprite.MotionLength(motion))) continue;
                void Layer(int layerObs, int layerMotion, int lx, int ly)
                {
                    int layerKey = host.UiFor(layerObs)?.BlendAt(layerMotion, age) ?? 0;
                    host.DrawUi(layerObs, layerMotion, age, lx, ly, layerKey is (>= 1 and <= 8) or 10 or 12 || Part1Blend.Is(layerKey) ? BlendOf(layerKey) : layerKey == 17 ? UiBlend.Add : UiBlend.Alpha,
                                loop: false, fade: BlendFade(layerKey), mirror: mirror);
                }
                Layer(obs, motion, e.X + dx, e.Y + dy);
                foreach (var (nestedStart, nestedObs, nestedMotion, ndx, ndy, _, _) in childSprite.Clip(motion)?.Children ?? [])
                    if (nestedStart <= age) Layer(nestedObs, nestedMotion, e.X + dx + ndx, e.Y + dy + ndy);
            }
        // 섞기 방식은 모션의 종류 3 키를 따른다(ba-21 fx F14): 1~8 은 그 단계의 반투명(칼날 171 · 바위 251:6 · 422:1), 10 은 닷지(450:0),
        // 그 밖(17 가산 · 키 없음 · 19 — 식을 못 푼 것)은 전처럼 가산. 전에는 전부 가산이라 반투명 이펙트가 하얗게 탔다.
        int key = host.UiFor(e.Obs)?.BlendAt(e.Motion, tick) ?? 0;
        var blend = FxBlendOf(key);
        if (host.DrawUi(e.Obs, e.Motion, tick, e.X, e.Y, blend, loop: false, fade: BlendFade(key), mirror: mirror)) return false;
        return host.UiFor(e.Obs) is not { } sprite || tick >= Math.Max(sprite.MotionLength(e.Motion), clip?.Children.Count > 0 ? clip.Length : 0);
    }

    /// <summary>파트1 치명 물들이기 세기(<c>0x1003dcf6</c> 의 0x10).</summary>
    internal const int Part1CritLevel = 16;

    /// <summary>치명타 물들이기 — 파트2 는 방식 9(픽셀 절반)에 가깝게, 파트1 은 방식 22(붉은 반전) 로 한 프레임만 화면을 번쩍인다.</summary>
    internal void DrawCritFlash()
    {
        if (_tintFlash.At >= 0 && host._lastTime - _tintFlash.At <= _tintFlash.Ticks / TicksPerSecond && _tintFlash.Mode is >= 1 and <= 7)
        {
            uint k = (uint)(31 - 4 * _tintFlash.Mode), add = (31 - k) * (uint)(_tintFlash.Level * 255 / 31);
            for (int i = 0; i < host._fb.Length; i++)
            {
                uint c = host._fb[i];
                host._fb[i] = 0xFF000000 | ((c >> 16 & 0xFF) * k + add) / 31 << 16 | ((c >> 8 & 0xFF) * k + add) / 31 << 8 | ((c & 0xFF) * k + add) / 31;
            }
        }
        if (_tintFlash.At >= 0 && host._lastTime - _tintFlash.At <= _tintFlash.Ticks / TicksPerSecond && _tintFlash.Mode == 11)
        {
            // 방식 11(색표 0x1000c8c0 → 0x10197818) — 채널마다 max(픽셀, 세기): 어두운 곳이 세기만큼 들려 허옇게 번쩍인다(폭풍검 0x100b8ad5).
            uint floor = (uint)(Math.Clamp(_tintFlash.Level, 0, 31) * 255 / 31);
            for (int i = 0; i < host._fb.Length; i++)
            {
                uint c = host._fb[i];
                host._fb[i] = 0xFF000000 | Math.Max(c >> 16 & 0xFF, floor) << 16 | Math.Max(c >> 8 & 0xFF, floor) << 8 | Math.Max(c & 0xFF, floor);
            }
        }
        if (_critFlashAt < 0 || host._lastTime - _critFlashAt > 1.0 / TicksPerSecond) return;
        if (host._scene.IsPart1)
        {
            // 파트1 치명 — 0x1001c3c0(22, 16, 1, 0): 한 틱 동안 그리는 개체 모두를 섞기 22 · 세기 16 으로(0x1001ae96). 색표(0x1000b8d0 을 돌려 읽음,
            // 555 표 R 0x10132dcc · G 0x101385cc · B 0x10137dcc): R = 세기(픽셀과 상관없음), G · B = 세기 × (31 − 픽셀) / 31 — 붉은 기 도는 어두운 반전.
            const int level = Part1CritLevel;
            uint red = (uint)(level * 255 / 31);
            for (int i = 0; i < host._fb.Length; i++)
            {
                uint c = host._fb[i];
                host._fb[i] = 0xFF000000 | red << 16 | (uint)(level * (255 - (int)(c >> 8 & 0xFF)) / 31) << 8 | (uint)(level * (255 - (int)(c & 0xFF)) / 31);
            }
            return;
        }
        for (int i = 0; i < host._fb.Length; i++)
        {
            uint c = host._fb[i];
            host._fb[i] = 0xFF000000 | ((c >> 16 & 0xFF) / 2 + 90) << 16 | ((c >> 8 & 0xFF) / 2 + 90) << 8 | ((c & 0xFF) / 2 + 90);
        }
    }

    // ── 숫자·글자 ────────────────────────────────────────────────────────────

    /// <summary>
    /// 숫자 색 — 원본 COLORREF 그대로 순색: 피해 0x0000ff = (255,0,0) · 회복 0x00ffff = (255,255,0) · Miss 0x64ff64(<c>0x100d2580</c>, 감사 3 H3).
    /// 전에는 피해 (255,48,48)·회복 (255,255,96) 으로 조금 바랬다.
    /// </summary>
    internal const uint DamageColor = 0xFFFF0000, HealColor2 = 0xFFFFFF00, MissColor = 0xFF64FF64;

    /// <summary>
    /// 떠오르는 숫자·글자 — 피해는 빨강 "HP 91", 회복은 노랑(안 떠오르고 옛 HP 에서 새 HP 로 세어 올라감),
    /// Miss 는 연두. 떠오름은 틱마다 z += 40/나이, 20틱에 사라진다(화면 픽셀 = z×12/20).
    /// 세어 올라가는 회복 숫자는 <b>목표 HP 에 닿는 그 틱에</b> 사라진다(<c>0x100d2950</c> — 차이/10(최소 1)씩이라 보통 10~11틱).
    /// </summary>
    /// <param name="dy">숫자를 그만큼 위(음수)·아래로 옮긴다 — 같은 유닛에 HP · 소울 숫자가 한꺼번에 뜰 때 겹치지 않게(버그 리포트 #99).</param>
    internal void ShowNumber(UnitState u, string text, uint color, bool rise = true, (int From, int To)? count = null, int dy = 0)
    {
        var (x, y) = host.Btl.UnitFoot(u);
        _numbers.Add((text, color, x, y + dy, host._lastTime, rise, count));
    }

    /// <summary>차례 시작에 장비로 찬 소울 숫자 색 — HP 회복(노랑)과 가르려고 하늘색(원본에 없는 표시, 버그 리포트 #99).</summary>
    internal const uint SoulHealColor = 0xFF60D8FF;

    /// <summary>판의 그 자리에 숫자를 띄운다 — 물체가 맞을 때는 물체 자리에 뜬다(0x100e77e0, ba-20 O P2).</summary>
    internal void ShowNumberAt(int x, int y, string text, uint color) => _numbers.Add((text, color, x, y, host._lastTime, true, null));

    internal readonly List<(string Text, uint Color, int X, int Y, double Start, bool Rise, (int From, int To)? Count)> _numbers = [];

    internal void DrawNumbers()
    {
        _numbers.RemoveAll(n =>
        {
            double age = (host._lastTime - n.Start) * TicksPerSecond;
            if (age > 20) return true;
            // 세어 올라가는 숫자 — 목표에 닿는 틱에 지운다(전에는 닿은 뒤로도 20틱까지 남았다, 감사 3 H3).
            if (n.Count is not { } c) return false;
            int diff = Math.Abs(c.To - c.From);
            return Math.Max(1, diff / 10) * (int)age >= diff;
        });
        foreach (var (text, color, x, y, start, rise, count) in _numbers)
        {
            int tick = (int)((host._lastTime - start) * TicksPerSecond);
            int lift = 24;
            if (rise)
            {
                // 0x100d2610: 틱마다 나이++ 뒤 z += 40/나이 — <b>정수 나눗셈, 나이 1 부터</b>(z 40 → 80, 100, 113, 123 …, 20틱째 178).
                int z = 40;
                for (int age = 1; age <= tick; age++) z += 40 / age;
                lift = z * 12 / 20;
            }
            string shown = text;
            if (count is { } c)
            {
                int step = Math.Max(1, Math.Abs(c.To - c.From) / 10);
                int value = c.From + Math.Sign(c.To - c.From) * Math.Min(Math.Abs(c.To - c.From), step * tick);
                shown = $"{text} {value}";
            }
            int w = host.BattleTextSize(shown, color, 16).W;
            // 피해 숫자는 유닛 기준 x −30 에서 왼쪽 맞춤(0x100d22e0(−30, 0, 40, …)) — Miss·회복은 전처럼 가운데.
            int left = color == DamageColor ? x - 30 : x - w / 2;
            // 검정 1픽셀 테두리 뒤에 제 색
            foreach (var (ox, oy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                host.BattleText(shown, left + ox, y - lift + oy, 0xFF000000, 16);
            host.BattleText(shown, left, y - lift, color, 16);
        }
    }
}
