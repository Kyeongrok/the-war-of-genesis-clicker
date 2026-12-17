using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 핸들러를 통째로 옮긴 필살기 넷 — 빅 뱅 · 인페르노 · 무신멸뢰옥 · 코메트(버그 리포트 #25, fg-111). 뽑은 표(AbilityScripts.g.cs)는 대상 고리 · 이동 클래스 · 지연을 못 읽고,
/// 준비 7 은 핸들러 틱을 안 따르므로 타격 키가 없는 모션에서 피해가 0.05초 만에 먼저 떴다.
/// </summary>
/// <remarks>
/// <para>빅 뱅(work 1593, <c>0x100b5990</c>): 모션 48+방향. t=45 에 1434:0 · 582:51 포물선(시전자 z+50 → 겨눈 칸, 30틱, 높이 거리/2), 카메라를 겨눈 칸으로.
/// t=75 에 1211:0 다섯(겨눈 칸 z+80i) · 1434:1, t=80 에 111:0 넷(칸 ±80). t=85 에 범위 안 모두 함께 맞는다.</para>
/// <para>인페르노(work 1581, <c>0x100b1fd0</c>): 모션 48, T0+80 에 215:3 → 215:4(200틱) → 215:5(시전자 z+100). 48 이 끝나면(T1) 모션 49, 적마다 화염탄 하나 + 나머지 25 − N 은 범위의 아무 칸.
/// 탄마다 D = 0~149틱에 시전자 (x+23, z+80)에서 틱당 15 로 날며 틱마다 475:2 · 불똥 472:0, 닿으면 1211:0, 그 효과가 끝날 때(F+27) 그 적이 맞는다. T1+140 에 모션 50.</para>
/// <para>무신멸뢰옥(work 1530, <c>0x100b1150</c>): 시전자는 숨고 복제가 선다 — 모션 48(100틱 뒤 20틱 동안 1.03배씩), 이어 모션 49(1.806배, 90틱 뒤 줄어듦, 105틱) · 902:9.
/// T138 에 1432:0, T140 에 324:1 셋. T112~228 의 4틱마다(30번) 시전자 둘레 2칸(~T148) · 3칸(~T188) · 4칸의 적을 다시 모아 친다 — 3타가 아니다(<c>0x100b15cb</c>).</para>
/// <para>코메트(work 1528, <c>0x100b0000</c>): 모션 90 뒤 1433:0, t=20 에 혜성 200:0(z+150, 위아래로 흔들리며 248틱) · 215:3 → 215:4, 흔들림 2(250틱), 파편 251 쉰 개가 솟았다가 혜성으로 빨려 든다.
/// 혜성이 z+600 으로 솟으면(t≈277) 영상 0033 · 0046, 그 뒤 대상마다 한 번 맞는다. 영상 0046 위의 대상 복제는 영상이 전투를 멈춰 옮기지 않았다.</para>
/// <para>헬 카이트(work 1467, <c>0x10092000</c>, 버그 리포트 #34): 모션 90, 시전자 윤곽의 낱알 5:1 이 50틱 머문 뒤 사방 먼 곳(±(2~7)×256)으로 날아갔다가
/// 「윤곽 수/4 + 100」틱에 몸으로 돌아오고(389:4), 다 돌아오면 영상 0006. 영상 뒤 32틱 밝게 물든 화면이 걷히며 흔들리고, 25틱 뒤 용 321:0 넷이
/// 화면 왼쪽 위에서 화면 가운데로 날아들어(앞장선 용은 321:3 으로) 그 자리에 111:0 · 199:0 · 170:0(50틱) → 170:1. 321:3 이 끝나면 시전자 둘레 ±280 × ±200(월드)에
/// 폭발 180 · 181 · 181 열 개씩(지연 10~34틱, 0 모션 1~4번 → 1 모션) — 50틱 뒤 대상 모두가 맞는다. 낱알 떼 251 · 불씨 뿌리개 292 · 109:6 · 몸 복제는 옮기지 않았다.</para>
/// 몸 복제의 그리기 칸 17(더하기)은 보통 그리기로 갈음했다.
/// <para>밍밍 스페셜(work 1587, <c>0x100b2fc0</c>, 버그 리포트 #161): 모션 48 한 번 → 49 되풀이. 대상 i 마다 시전자 제 Obs 의 모션 92+rand%10(밍밍 그림)을
/// 대상 발치에 지연 25·i 로 띄우고, 그 그림의 나이 9 에 그 대상이 맞는다(<c>0x100b312a</c>). 마지막 그림이 끝나면 모션 50.</para>
/// <para>폭풍검(work 1588, <c>0x100b8500</c>, 버그 리포트 #161): 모션 17 → 시전자 숨김 · 1437:0. 분신 98 이 z+80 까지 감속하며 떠올라 90틱, 그 위 215:0 → 215:1,
/// 화면 위 두 점((80,0) · (560,0))에서 분신 위 z+196 으로 번개 줄 둘(90틱). 85틱 동안 틱마다 1/8 로 화면 번쩍임(방식 11 · 세기 16). 분신 2 가 z+800 으로 솟으면 영상 0047(음악 40 %).
/// 영상 뒤 대상마다 D = 30~279틱에 x∓3 번개 기둥(204 — 발치 · z+425 · z+850), 204:2 가 끝나면 220:0 과 함께 맞는다. 대상이 30 보다 적으면 남는 수만큼 시전자 둘레 빈 번개.
/// 330틱 뒤 시전 자세(모션 20)가 z+900 에서 떨어져 내리고 다시 보인다. 원본은 빈 번개도 그 칸의 적을 치지만(<c>0x100b9675</c>) 여기서는 대상만 한 번씩 친다.</para>
/// </remarks>
internal sealed class FinisherStageSkill(GameWindow host)
{
    internal const int BigBangWork = 1593, InfernoWork = 1581, MushinWork = 1530, CometWork = 1528, HellKiteWork = 1467;
    internal const int MingmingWork = 1587, StormSwordWork = 1588;

    internal static bool Handles(int work) => work is BigBangWork or InfernoWork or MushinWork or CometWork or HellKiteWork or MingmingWork or StormSwordWork;

    /// <summary>핸들러 안에서 같은 대상을 여러 번 치는가.</summary>
    internal static bool HitsRepeatedly(int work) => work == MushinWork;

    private const double LiftY = 0.6, WorldY = 0.8;

    internal IEnumerable<bool> Routine(WorkData w, UnitState user, int col, int row, List<int> targets, Action<int> hit) => w.Id switch
    {
        BigBangWork => BigBang(user, col, row, targets, hit),
        InfernoWork => Inferno(user, targets, hit),
        MushinWork => Mushin(user, hit),
        HellKiteWork => HellKite(w, user, targets, hit),
        MingmingWork => Mingming(user, targets, hit),
        StormSwordWork => StormSword(w, user, targets, hit),
        _ => Comet(w, user, targets, hit),
    };

    private static double Tick(double n) => n / TicksPerSecond;

    private IEnumerable<bool> Wait(double until)
    {
        while (host._lastTime < until) yield return true;
    }

    private (int X, int Y) CellFoot(int col, int row) => (col * TileW + TileW / 2, host.CellCenterY(col, row));

    private void Fx(int obs, int motion, double start, double x, double y, double? life = null) => host.HeavenEarthAb.AddTimedFx(obs, motion, start, (x, y), life, false);

    private void Sound(int obs, int motion, double at) => host.AcrostAb.FxSound(obs, motion, at);

    private IEnumerable<bool> BigBang(UnitState user, int col, int row, List<int> targets, Action<int> hit)
    {
        var (ux, uy) = host.Btl.UnitFoot(user);
        var (tx, ty) = CellFoot(col, row);
        double t0 = host._lastTime;
        host.HeavenEarthAb.PlayRawMotion(user, user.Facing switch { Facing.Up => 48, Facing.Down => 50, _ => 49 }, loop: false);
        foreach (bool _ in Wait(t0 + Tick(45))) yield return true;

        double launch = host._lastTime, peak = Math.Sqrt(Math.Pow(tx - ux, 2) + Math.Pow((ty - uy) / WorldY, 2)) * 0.5 * LiftY;
        Sound(1434, 0, launch);
        host.Btl.CenterOnCell(col, row);
        host.StagingAb._stageDraws.Add(() =>
        {
            double n = (host._lastTime - launch) * TicksPerSecond;
            if (n >= 30) return false;
            double f = n / 30;
            // 582:51 은 몸 그림의 모션이라 제 Obs 로 그린다(되풀이) — 효과 그림 칸으로 읽으면 안 나온다.
            if (host._sprites.TryGetValue(user.ChrCode, out var sprite) && sprite.FrameOfMotion(51, (int)n % Math.Max(1, sprite.MotionTicks(51)), false) is { } ball)
                host.BlitMasked(ball.Px, ball.W, ball.H, (int)(ux + (tx - ux) * f) + ball.X, (int)(uy - 30 * (1 - f) + (ty - uy) * f - Math.Sin(Math.PI * f) * peak) + ball.Y);
            return true;
        });
        double burst = launch + Tick(30), ring = launch + Tick(35);
        for (int i = 0; i < 5; i++) Fx(1211, 0, burst, tx, ty - 80 * i * LiftY);
        Sound(1434, 1, burst);
        foreach (var (dx, dy) in new[] { (80, 0), (-80, 0), (0, 80), (0, -80) }) Fx(111, 0, ring, tx + dx, ty + dy * WorldY);

        foreach (bool _ in Wait(launch + Tick(40))) yield return true;
        foreach (int t in targets) hit(t);
        foreach (bool _ in Wait(burst + Tick(27))) yield return true;
    }

    private IEnumerable<bool> Inferno(UnitState user, List<int> targets, Action<int> hit)
    {
        var he = host.HeavenEarthAb;
        var random = host.Btl._fxRandom;
        var (ux, uy) = host.Btl.UnitFoot(user);
        double t0 = host._lastTime, aura = uy - 100 * LiftY;
        double first = t0 + Tick(80), second = first + he.OnceSeconds(215, 3), third = second + Tick(200);
        Fx(215, 3, first, ux, aura);
        Fx(215, 4, second, ux, aura, 200);
        Fx(215, 5, third, ux, aura);
        foreach (bool _ in Wait(t0 + he.PlayRawMotion(user, 48, loop: false))) yield return true;

        double t1 = host._lastTime;
        he.PlayRawMotion(user, 49, loop: true, holdSeconds: 30);
        double fromX = ux + 23, fromY = uy - 80 * LiftY;
        var strikes = new List<(double At, int Target)>();
        var sparks = new List<(double Start, double X, double Y, double Vx, double Vy)>();
        void Ball(double toX, double toY, int target)
        {
            int delay = random.Next(150);
            double dist = Math.Sqrt(Math.Pow(toX - fromX, 2) + Math.Pow((toY - fromY) / WorldY, 2));
            int flight = (int)Math.Ceiling(dist / 15);
            double start = t1 + Tick(delay), land = start + Tick(flight + 2);
            for (int k = 0; k <= flight; k++)
            {
                double f = flight == 0 ? 1 : (double)k / flight, x = fromX + (toX - fromX) * f, y = fromY + (toY - fromY) * f, at = start + Tick(k);
                Fx(475, 2, at, x, y);
                double way = dist > 0 ? 6 * (toX - fromX) / dist : 0, wayY = dist > 0 ? 6 * (toY - fromY) / dist : 0;
                sparks.Add((at, x, y, way + (random.Next(2) * 2 - 1) * (random.Next(8) + 4), wayY + (random.Next(2) * 2 - 1) * (random.Next(8) + 4) * WorldY));
            }
            Sound(1435, 0, start);
            Fx(1211, 0, land, toX, toY);
            Sound(1435, 1, land);
            if (target >= 0) strikes.Add((land + Tick(27), target));
        }
        foreach (int t in targets)
        {
            var (tx, ty) = host.Btl.UnitFoot(host._units[t]);
            Ball(tx, ty, t);
        }
        for (int k = targets.Count; k < 25; k++)
        {
            int dc = random.Next(15) - 7, dr = random.Next(15) - 7;
            if (Math.Abs(dc) + Math.Abs(dr) > 7) { k--; continue; }
            int c = user.Col + dc, r = user.Row + dr;
            if ((uint)c >= host.Cols || (uint)r >= host.Rows) { k--; continue; }
            var (tx, ty) = CellFoot(c, r);
            Ball(tx, ty, -1);
        }
        host.StagingAb._stageDraws.Add(() =>
        {
            bool alive = false;
            foreach (var s in sparks)
            {
                double age = (host._lastTime - s.Start) * TicksPerSecond;
                if (age >= 18) continue;
                alive = true;
                if (age < 0) continue;
                double travel = (1 - Math.Pow(0.85, age)) / 0.15;
                host.DrawUi(472, 0, (int)age, (int)(s.X + s.Vx * travel), (int)(s.Y + s.Vy * travel), UiBlend.Add, loop: false);
            }
            return alive;
        });

        bool ended = false;
        double closeAt = t1 + Tick(140);
        foreach (var (at, target) in strikes.OrderBy(s => s.At))
        {
            if (!ended && at >= closeAt)
            {
                foreach (bool _ in Wait(closeAt)) yield return true;
                he.PlayRawMotion(user, 50, loop: false);
                ended = true;
            }
            foreach (bool _ in Wait(at)) yield return true;
            hit(target);
        }
        if (!ended)
        {
            foreach (bool _ in Wait(closeAt)) yield return true;
            he.PlayRawMotion(user, 50, loop: false);
        }
        user.PlayAction(ObsMotionTable.ActionStand, 0);
    }

    private IEnumerable<bool> Mushin(UnitState user, Action<int> hit)
    {
        host._sprites.TryGetValue(user.ChrCode, out var sprite);
        int first = Math.Max(1, (sprite?.MotionTicks(48) ?? 139) - 1), loop = Math.Max(1, sprite?.MotionTicks(49) ?? 7);
        double t0 = host._lastTime, second = t0 + Tick(first), end = Math.Max(t0 + Tick(230), second + Tick(105));
        var (ux, uy) = host.Btl.UnitFoot(user);
        user.Fade = 0;
        foreach (var (tick, sound) in sprite?.RawClip(48)?.Sounds ?? []) host._pendingSounds.Add((t0 + Tick(tick), sound));

        void Clone(int motion, int tick, double scale)
        {
            if (sprite?.FrameOfMotion(motion, tick, false) is not { } f) return;
            int w = Math.Max(1, (int)(f.W * scale)), h = Math.Max(1, (int)(f.H * scale));
            var px = new uint[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = f.Px[Math.Min(f.H - 1, y * f.H / h) * f.W + Math.Min(f.W - 1, x * f.W / w)];
            host.BlitMasked(px, w, h, ux + (int)(f.X * scale), uy + (int)(f.Y * scale));
        }
        host.StagingAb._stageDraws.Add(() =>
        {
            if (host._lastTime >= end) return false;
            int t = (int)((host._lastTime - t0) * TicksPerSecond);
            if (t < first) Clone(48, t, Math.Pow(1.03, Math.Clamp(t - 100 + 1, 0, 20)));
            else if (t - first < 105) Clone(49, (t - first) % loop, 1.806 * Math.Pow(0.97087, Math.Clamp(t - first - 90, 0, 15)));
            return true;
        });
        Fx(902, 9, second, ux, uy, 105);
        Sound(1432, 0, second);
        double stone = t0 + Tick(140);
        foreach (var (dx, dy) in new[] { (-80, 0), (80, 0), (0, 80) }) Fx(324, 1, stone, ux + dx, uy + dy * WorldY - 50 * LiftY, 88);

        for (int t = 112; t <= 228; t += 4)
        {
            foreach (bool _ in Wait(t0 + Tick(t))) yield return true;
            int reach = t < 150 ? 2 : t < 190 ? 3 : 4;
            for (int i = 0; i < host._units.Length; i++)
                if (host._units[i] is { Alive: true, OnField: true } foe && BattleScene.SeesAsFoe(user, foe)
                    && Math.Abs(foe.Col - user.Col) + Math.Abs(foe.Row - user.Row) <= reach)
                    hit(i);
        }
        foreach (bool _ in Wait(end)) yield return true;
        user.Fade = 1;
        user.PlayAction(ObsMotionTable.ActionStand, 0);
    }

    private IEnumerable<bool> Comet(WorkData w, UnitState user, List<int> targets, Action<int> hit)
    {
        var he = host.HeavenEarthAb;
        var random = host.Btl._fxRandom;
        foreach (bool _ in Wait(host._lastTime + he.PlayRawMotion(user, 90, loop: false))) yield return true;
        user.PlayAction(ObsMotionTable.ActionStand, 0);

        double t0 = host._lastTime, rise = t0 + Tick(268);
        var (ux, uy) = host.Btl.UnitFoot(user);
        Fx(1433, 0, t0, ux, uy);
        Sound(1433, 0, t0);
        he._shakes.Add((t0, t0 + Tick(250), 2, false));
        double Height(double t) => t < 268 ? 150 + (Math.Abs((t - 8) % 30 - 15) / 15 * 16 - 8) : Math.Min(600, 142 + (t - 268) * 60);

        var rocks = new List<(int Motion, double Start, double X, double Y, List<double> Rise, List<(double X, double Y)> Fall)>();
        for (int i = 0; i < 50; i++)
        {
            int m = random.Next(6);
            double sx = ux - 280 + random.Next(560), sy = uy + (random.Next(440) - 200) * WorldY, start = t0 + Tick(random.Next(180));
            var up = new List<double>();
            for (double z = 0, speed = 14; z < 120; speed = Math.Max(1, speed * 0.85)) up.Add(z = Math.Min(120, z + speed));
            var down = new List<(double, double)>();
            double fromY = sy - 120 * LiftY, toY = uy - 150 * LiftY, dist = Math.Sqrt(Math.Pow(ux - sx, 2) + Math.Pow((toY - fromY) / WorldY, 2));
            for (double run = 0, speed = 2; run < dist; speed = Math.Min(40, speed * 1.3))
            {
                run = Math.Min(dist, run + speed);
                double f = dist > 0 ? run / dist : 1;
                down.Add((sx + (ux - sx) * f, fromY + (toY - fromY) * f));
            }
            rocks.Add((m, start, sx, sy, up, down));
            if (m >= 4)
            {
                double landed = start + Tick(up.Count + down.Count);
                Fx(705, 1, landed, ux, uy - 120 * LiftY);
                Sound(1433, 1, landed);
            }
        }
        double end = t0 + Tick(277);
        Sound(1433, 2, rise);
        host.StagingAb._stageDraws.Add(() =>
        {
            if (host._lastTime >= end) return false;
            double t = (host._lastTime - t0) * TicksPerSecond;
            foreach (var r in rocks)
            {
                int age = (int)((host._lastTime - r.Start) * TicksPerSecond);
                if (age < 0 || age >= r.Rise.Count + r.Fall.Count) continue;
                var (x, y) = age < r.Rise.Count ? (r.X, r.Y - r.Rise[age] * LiftY) : r.Fall[age - r.Rise.Count];
                host.DrawUi(251, r.Motion, age, (int)x, (int)y, UiBlend.Alpha, loop: true);
            }
            if (t >= 20)
            {
                int age = (int)t - 20, cy = uy - (int)(Height(t) * LiftY);
                host.DrawUi(200, 0, age, ux, cy, UiBlend.Add, loop: true);
                if (age < 13) host.DrawUi(215, 3, age, ux, cy, UiBlend.Add, loop: false);
                else host.DrawUi(215, 4, age - 13, ux, cy, UiBlend.Add, loop: true);
            }
            return true;
        });
        foreach (bool _ in Wait(end)) yield return true;

        host.Cut.Start(w);
        while (host.Cut.Playing) yield return true;
        foreach (int t in targets) hit(t);
    }

    /// <summary>
    /// 헬 카이트(<c>0x10092000</c>) — 전에는 뽑은 표의 「대상 칸」 효과(용 321 · 불길 111 · 199 · 170 · 폭발 180 · 181)가 자기 자리 기술이라 겨눈 칸 = 시전자 칸에
    /// 한 장씩 겹쳐 떠서, 영상이 끝나자마자 시전자 몸에서 폭발이 터지고 시전자는 시전 모션(90)을 그제야 이어 하며 맞는 것처럼 보였다(버그 리포트 #34).
    /// 원본 차례대로 — 모션 90 과 낱알 → 영상 → 화면 걷힘 → 용 → 화면 가득 흩어진 폭발 → 50틱 뒤 판정.
    /// </summary>
    private IEnumerable<bool> HellKite(WorkData w, UnitState user, List<int> targets, Action<int> hit)
    {
        var he = host.HeavenEarthAb;
        var random = host.Btl._fxRandom;
        var (ux, uy) = host.Btl.UnitFoot(user);
        double t0 = host._lastTime;
        void Log(string text)
        {
            if (BattleScene.Trace)
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"), $"{host._lastTime:F2} hellkite {text}" + Environment.NewLine);
        }

        // 단계 0 · 1 — 모션 90(한 번), 389:1 · 320:1. 윤곽 낱알: 원본은 시전자 그림의 윤곽점마다 5:1 을 만든다(0x1000ce10). 여기서는 몸 둘레 타원 위 150 점.
        double motionEnd = t0 + he.PlayRawMotion(user, 90, loop: false);
        Sound(389, 1, t0 + Tick(1));
        Sound(320, 1, t0);
        const int Points = 150;
        int back = Points / 4 + 100;                      // 돌아오기 시작하는 틱(0x100c3a80) — 389:4 도 이때 울린다
        Sound(389, 4, t0 + Tick(back));
        var motes = new List<(int Appear, List<(double X, double Y)> Path)>();
        for (int i = 0; i < Points; i++)
        {
            double a = 2 * Math.PI * i / Points;
            (double X, double Y) home = (ux + 14 * Math.Cos(a), uy - 36 + 36 * Math.Sin(a));
            int sx = random.Next(2) == 0 ? -1 : 1, sy = random.Next(2) == 0 ? -1 : 1;
            (double X, double Y) far = (home.X + sx * (random.Next(6) + 2) * 256.0, home.Y + sy * (random.Next(6) + 2) * 256.0 * WorldY);
            int appear = random.Next(50);
            var path = new List<(double X, double Y)>();
            double x = home.X, y = home.Y, speed = 1;
            for (int t = appear; t < back; t++)
            {
                path.Add((x, y));
                if (t < appear + 50) continue;            // 50틱 머문 뒤 떠난다(+0x78 의 +0x24 = 지연 + 50)
                (x, y, speed) = Step(x, y, far, speed);
            }
            for (int guard = 0; guard < 200; guard++)
            {
                path.Add((x, y));
                if (Math.Abs(x - home.X) < 0.5 && Math.Abs(y - home.Y) < 0.5) break;
                (x, y, speed) = Step(x, y, home, speed);
            }
            motes.Add((appear, path));
        }
        static (double X, double Y, double Speed) Step(double x, double y, (double X, double Y) to, double speed)
        {
            double dx = to.X - x, dy = to.Y - y, far = Math.Sqrt(dx * dx + dy * dy);
            if (far <= speed) return (to.X, to.Y, Math.Min(100, speed * 1.1));
            return (x + dx / far * speed, y + dy / far * speed, Math.Min(100, speed * 1.1));
        }
        double motesEnd = t0 + Tick(motes.Max(m => m.Appear + m.Path.Count));
        host.StagingAb._stageDraws.Add(() =>
        {
            if (host._lastTime >= motesEnd) return false;
            int t = (int)((host._lastTime - t0) * TicksPerSecond);
            foreach (var (appear, path) in motes)
            {
                int age = t - appear;
                if (age < 0 || age >= path.Count) continue;
                host.DrawUi(5, 1, age, (int)path[age].X, (int)path[age].Y, UiBlend.Add, loop: true);
            }
            return true;
        });
        foreach (bool _ in Wait(motionEnd)) yield return true;
        user.PlayAction(ObsMotionTable.ActionStand, 0);
        foreach (bool _ in Wait(motesEnd)) yield return true;

        // 단계 2 · 3 — 영상 0006. 끝나면 389:3.
        Log("movie");
        host.Cut.Start(w);
        while (host.Cut.Playing) yield return true;
        Sound(389, 3, host._lastTime);

        // 단계 4 — 32틱 동안 밝게 물든 화면(방식 1, 세기 32 − n)이 걷히고 가볍게 흔들린다. 단계 5 — 25틱.
        double t4 = host._lastTime;
        he._shakes.Add((t4, t4 + Tick(32), 1, false));
        for (int n = 1; n <= 32; n++)
        {
            host.Btl.PlayTintFlash(1, 32 - n, 1);
            foreach (bool _ in Wait(t4 + Tick(n))) yield return true;
        }
        foreach (bool _ in Wait(t4 + Tick(32 + 25))) yield return true;

        // 단계 6 — 용 321:0 넷이 화면 왼쪽 위(원본 화면 (0,0) 언저리)에서 화면 가운데로 빠르기 50(최대 70)으로 날아들어 닿으면 사라지고,
        // 앞장선 용은 화면 가운데에서 321:3(0x100c3b80)으로 바뀐다. 그 자리에 불길 111:0 · 199:0 · 170:0(50틱) → 170:1.
        double t6 = host._lastTime;
        Log("dragons");
        Sound(389, 1, t6);
        (double X, double Y) corner = (host._camX, host._camY), centre = (host._camX + host.ViewWidth / 2.0, host._camY + host.ViewHeight / 2.0);
        int arrive = 0;
        foreach (var (dx, dy) in new[] { (0, 0), (-93, -80), (-59, -10), (-20, -56) })
        {
            (double X, double Y) from = (corner.X + dx, corner.Y + dy), to = (centre.X + dx, centre.Y + dy);
            double dist = Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
            int fly = Math.Max(1, (int)Math.Ceiling(dist / 50));
            if (dx == 0) arrive = fly;
            host.StagingAb._stageDraws.Add(() =>
            {
                double age = (host._lastTime - t6) * TicksPerSecond;
                if (age >= fly) return false;
                double f = age / fly;
                host.DrawUi(321, 0, (int)age, (int)(from.X + (to.X - from.X) * f), (int)(from.Y + (to.Y - from.Y) * f), UiBlend.Alpha, loop: true);
                return true;
            });
        }
        double fire = t6 + Tick(arrive);
        int swoop = Math.Max(1, host.UiFor(321)?.MotionLength(3) ?? 16);
        Fx(321, 3, fire, centre.X, centre.Y);
        Sound(389, 2, fire);
        Fx(111, 0, fire, centre.X, centre.Y);
        Fx(199, 0, fire, centre.X, centre.Y);
        Fx(170, 0, fire, centre.X, centre.Y, 50);
        Fx(170, 1, fire + Tick(50), centre.X, centre.Y);

        // 단계 7 — 용(321:3)이 끝나면 화면이 흔들리고, 시전자 둘레 ±280 × ±200(월드, 40 간격)에 폭발 서른 개가 10~34틱 늦게 터진다(0 모션 1~4번 → 1 모션).
        double t7 = fire + Tick(swoop);
        foreach (bool _ in Wait(t7)) yield return true;
        Log($"explosions (dragons arrive +{arrive}, swoop {swoop} ticks)");
        he._shakes.Add((t7, t7 + Tick(10), 4, false));
        foreach (int obs in new[] { 180, 181, 181 })
            for (int k = 0; k < 10; k++)
            {
                int rx = random.Next(15), ry = random.Next(11), loops = random.Next(4) + 1;
                double x = ux + (rx * 5 - 35) * 8, y = uy + (ry * 5 - 25) * 8 * WorldY, start = t7 + Tick(rx + ry + 10);
                double first = Math.Max(1, host.UiFor(obs)?.MotionLength(0) ?? 1) * loops;
                Fx(obs, 0, start, x, y, first);
                Sound(obs, 0, start);
                Fx(obs, 1, start + Tick(first), x, y);
            }

        // 단계 8 — 50틱 뒤 범위 안 모두에게 판정(1001).
        foreach (bool _ in Wait(t7 + Tick(50))) yield return true;
        Log($"hit {targets.Count}");
        foreach (int t in targets) hit(t);
    }

    private void Trace(string text)
    {
        if (BattleScene.Trace)
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"), $"{host._lastTime:F2} {text}" + Environment.NewLine);
    }

    /// <summary>시전자 제 그림(Obs)의 모션 한 컷을 발치 (x, y) 에 찍는다 — 분신 · 밍밍 그림처럼 몸 Obs 를 이펙트로 쓰는 것.</summary>
    private bool DrawOwn(UnitSprite? sprite, int motion, int tick, double x, double y, bool loop)
    {
        if (sprite == null) return false;
        int len = Math.Max(1, sprite.MotionTicks(motion));
        if (sprite.FrameOfMotion(motion, loop ? tick % len : Math.Min(tick, len - 1), false) is not { } f) return false;
        host.BlitMasked(f.Px, f.W, f.H, (int)x + f.X, (int)y + f.Y);
        return true;
    }

    private void OwnSounds(UnitSprite? sprite, int motion, double at)
    {
        foreach (var (tick, sound) in sprite?.RawClip(motion)?.Sounds ?? []) host._pendingSounds.Add((at + Tick(tick), sound));
    }

    /// <summary>
    /// 번개 줄(끈 개체 <c>0x100ca260</c>) — 두 점 사이를 <paramref name="points"/> 마디 지그재그로 잇고 그릴 때마다 새로 흔든다(<c>0x100c91f0</c>).
    /// 마디마다 rand % 흔들림 을 위아래 번갈아 비킨다. 가운데 옅은 하늘색 줄에 짙은 남색 번짐 두 겹(원본 여섯 겹 세 색 — 굵기는 가설).
    /// </summary>
    internal void DrawBolt(double x0, double y0, double x1, double y1, int jitter, int points)
    {
        var random = host.Btl._fxRandom;
        double dx = x1 - x0, dy = y1 - y0, len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) return;
        double nx = -dy / len, ny = dx / len;
        var pts = new (double X, double Y)[points + 1];
        for (int i = 0; i <= points; i++)
        {
            double f = (double)i / points, off = i == 0 || i == points ? 0 : (random.Next(Math.Max(1, jitter)) - jitter / 2.0) * (i % 2 == 0 ? 1 : -1);
            pts[i] = (x0 + dx * f + nx * off, y0 + dy * f + ny * off);
        }
        foreach (var (spread, colour) in new[] { (2, 0x6028308Cu), (1, 0xA05060D0u), (0, 0xFFB5BEFFu) })
            for (int i = 0; i < points; i++)
            {
                var (ax, ay) = pts[i];
                var (bx, by) = pts[i + 1];
                int steps = (int)Math.Max(1, Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay)));
                for (int s = 0; s <= steps; s++)
                {
                    double px = ax + (bx - ax) * s / steps, py = ay + (by - ay) * s / steps;
                    host.FillRect((int)px - spread, (int)py - spread, 2 * spread + 1, 2 * spread + 1, colour);
                }
            }
    }

    /// <summary>밍밍 스페셜(<c>0x100b2fc0</c>) — 대상마다 25틱 간격으로 밍밍 그림이 뜨고, 그 그림의 나이 9 에 그 대상이 맞는다.</summary>
    private IEnumerable<bool> Mingming(UnitState user, List<int> targets, Action<int> hit)
    {
        var he = host.HeavenEarthAb;
        var random = host.Btl._fxRandom;
        host._sprites.TryGetValue(user.ChrCode, out var sprite);
        foreach (bool _ in Wait(host._lastTime + he.PlayRawMotion(user, 48, loop: false))) yield return true;

        double t1 = host._lastTime;
        he.PlayRawMotion(user, 49, loop: true, holdSeconds: 60);
        var shows = new List<(double Start, int Motion, int Len, int Target)>();
        for (int i = 0; i < targets.Count; i++)
        {
            int motion = 92 + random.Next(10), len = Math.Max(1, sprite?.MotionTicks(motion) ?? 44);
            double start = t1 + Tick(25 * i);
            shows.Add((start, motion, len, targets[i]));
            OwnSounds(sprite, motion, start);
        }
        double end = shows.Count > 0 ? shows.Max(s => s.Start + Tick(s.Len)) : t1;
        bool drew = false;
        host.StagingAb._stageDraws.Add(() =>
        {
            if (host._lastTime >= end) return false;
            foreach (var s in shows)
            {
                int age = (int)((host._lastTime - s.Start) * TicksPerSecond);
                if (age < 0 || age >= s.Len) continue;
                var (x, y) = host.Btl.UnitFoot(host._units[s.Target]);
                drew |= DrawOwn(sprite, s.Motion, age, x, y, loop: false);
            }
            return true;
        });
        foreach (var s in shows)
        {
            foreach (bool _ in Wait(s.Start + Tick(9))) yield return true;
            hit(s.Target);
        }
        foreach (bool _ in Wait(end)) yield return true;
        Trace($"mingming {shows.Count} shows, drew {drew}");
        foreach (bool _ in Wait(host._lastTime + he.PlayRawMotion(user, 50, loop: false))) yield return true;
        user.PlayAction(ObsMotionTable.ActionStand, 0);
    }

    /// <summary>폭풍검(<c>0x100b8500</c>) — 분신 · 번개 줄 · 번쩍임 → 영상 0047 → 대상마다 흩어진 번개 기둥 → 330틱 뒤 떨어져 내림.</summary>
    private IEnumerable<bool> StormSword(WorkData w, UnitState user, List<int> targets, Action<int> hit)
    {
        var he = host.HeavenEarthAb;
        var random = host.Btl._fxRandom;
        host._sprites.TryGetValue(user.ChrCode, out var sprite);
        var (ux, uy) = host.Btl.UnitFoot(user);

        // 단계 0 — 모션 17(동작 5 앞모습) 한 번.
        foreach (bool _ in Wait(host._lastTime + he.PlayRawMotion(user, 17, loop: false))) yield return true;

        // 단계 1 — 시전자 숨김, 1437:0, 분신 1 이 z+80 까지 감속하며 떠오른다(빠르기 6 × 0.9, 최소 1), 수명 90.
        double t1 = host._lastTime;
        user.Fade = 0;
        Sound(1437, 0, t1);
        var rise1 = new List<double>();
        for (double z = 0, speed = 6; rise1.Count < 90; speed = Math.Max(1, speed * 0.9)) rise1.Add(z = Math.Min(80, z + speed));
        var rise2 = new List<double>();
        for (double z = 70, speed = 40; z < 800; speed = Math.Min(200, speed * 1.15)) rise2.Add(z = Math.Min(800, z + speed));
        double clone2At = t1 + Tick(90), movieAt = clone2At + Tick(rise2.Count);
        int aura0 = Math.Max(1, host.UiFor(215)?.MotionLength(0) ?? 13);
        double[] corners = [80, 560];
        host.StagingAb._stageDraws.Add(() =>
        {
            int t = (int)((host._lastTime - t1) * TicksPerSecond);
            if (t >= 90 + rise2.Count) return false;
            double z = t < 90 ? rise1[Math.Max(0, t)] : rise2[t - 90];
            double cy = uy - z * LiftY;
            DrawOwn(sprite, 98, t, ux, cy, loop: true);
            int aura = t < 90 ? t : t - 90;
            if (t < 90 && aura < aura0) host.DrawUi(215, 0, aura, ux, (int)(cy - 100 * LiftY), UiBlend.Add, loop: false);
            else host.DrawUi(215, 1, aura, ux, (int)(cy - 100 * LiftY), UiBlend.Add, loop: true);
            if (t < 90)
            {
                // 번개 줄 둘 — 화면 왼쪽 위 · 오른쪽 위(원본 640 폭의 80 · 560)에서 분신 위 z+196 으로, 흔들림 12 · 마디 25.
                double top = cy - 196 * LiftY;
                foreach (double sx in corners) DrawBolt(host._camX + sx * host.ViewWidth / 640.0, host._camY, ux, top, 12, 25);
            }
            return true;
        });
        // 단계 2 — 85틱 동안 틱마다 1/8 로 한 틱 번쩍임(방식 11 · 세기 16 = 채널마다 max(c, 세기)).
        for (int n = 1; n <= 85; n++)
        {
            foreach (bool _ in Wait(t1 + Tick(n))) yield return true;
            if (random.Next(8) == 0) host.Btl.PlayTintFlash(11, 16, 1);
        }
        foreach (bool _ in Wait(movieAt)) yield return true;

        // 단계 3 — 영상 0047, 도는 동안만 음악 40 %.
        Trace("stormsword movie");
        host.FadeMusic(40, 20);
        host.Cut.Start(w);
        while (host.Cut.Playing) yield return true;
        host.FadeMusic(100, 20);

        // 단계 4 — 대상마다 D = 30~279틱 뒤 번개 기둥(x−3: 204:1 · 5 · 6 · 7, x+3: 204:1 · 4 · 3 · 2), 204:2 가 끝나면 220:0 과 함께 맞는다.
        double t4 = host._lastTime;
        double Bolt(double x, double y, double start, double? life)
        {
            foreach (var (dx, motions) in new[] { (-3, new[] { 1, 5, 6, 7 }), (3, new[] { 1, 4, 3, 2 }) })
                for (int k = 0; k < 4; k++)
                {
                    int z = k <= 1 ? 0 : k == 2 ? 425 : 850;
                    Fx(204, motions[k], start, x + dx, y - z * LiftY, life);
                }
            double done = start + (life is { } l ? Tick(l) : he.OnceSeconds(204, 2));
            Fx(220, 0, done, x, y);
            Sound(1437, 1, start);
            return done;
        }
        var strikes = new List<(double At, int Target)>();
        foreach (int t in targets)
        {
            var (tx, ty) = host.Btl.UnitFoot(host._units[t]);
            strikes.Add((Bolt(tx, ty, t4 + Tick(random.Next(250) + 30), null) + Tick(1), t));
        }
        for (int k = targets.Count; k < 30; k++)
            Bolt(ux + random.Next(560) - 280, uy + (random.Next(400) - 200) * WorldY, t4 + Tick(random.Next(250) + 30), 6);
        foreach (var (at, target) in strikes.OrderBy(s => s.At))
        {
            foreach (bool _ in Wait(at)) yield return true;
            hit(target);
        }

        // 단계 5 — 330틱 뒤 시전 자세(모션 20)가 z+900 에서 떨어져 내린다(빠르기 50 × 0.95).
        foreach (bool _ in Wait(t4 + Tick(331))) yield return true;
        var fall = new List<double>();
        for (double z = 900, speed = 50; z > 0; speed = Math.Max(1, speed * 0.95)) fall.Add(z = Math.Max(0, z - speed));
        double t5 = host._lastTime;
        host.StagingAb._stageDraws.Add(() =>
        {
            int t = (int)((host._lastTime - t5) * TicksPerSecond);
            if (t >= fall.Count) return false;
            DrawOwn(sprite, 20, t, ux, uy - fall[t] * LiftY, loop: true);
            return true;
        });
        foreach (bool _ in Wait(t5 + Tick(fall.Count))) yield return true;
        Trace($"stormsword done: {strikes.Count} bolts on targets, fall {fall.Count} ticks");
        user.Fade = 1;
        user.PlayAction(ObsMotionTable.ActionStand, 0);
    }
}
