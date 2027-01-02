using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 카메라 — 창은 판의 일부(<see cref="ViewHeight"/>·<see cref="ViewWidth"/>)만 보여 주고, 원본처럼 <b>카메라 명령</b>으로
/// 대상을 화면 한가운데에 둔다(감사4 C1). 마우스 휠로 직접 올리고 내릴 수 있다. 머리 줄·알림·창들은 보이는 영역 기준으로 그린다.
/// </summary>
internal sealed unsafe partial class BattleScene
{
    /// <summary>보이는 영역의 맨 윗줄(판 픽셀).</summary>
    internal double _camPos, _camTarget;

    /// <summary>보이는 영역의 맨 왼쪽(판 픽셀) — 640 보다 넓은 맵에서만 0 이 아니다.</summary>
    internal double _camPosX, _camTargetX;

    /// <summary>카메라가 오른쪽으로 갈 수 있는 끝 — 맵 그림 너비까지.</summary>
    internal int CamMaxX => Math.Max(0, Math.Min(host.BoardWidth, host.BoardIsMap ? Math.Max(host.ViewWidth, host._map!.Width) : host.BoardWidth) - host.ViewWidth);
    internal void ScrollCamera(double delta) => _camTarget = ClampCamY(_camTarget + delta);

    internal void ScrollCameraX(double delta) => _camTargetX = ClampCamX(_camTargetX + delta);
    /// <summary>카메라 x 끝 — 0 ~ <see cref="CamMaxX"/>, 파트1 전장 범위(행동 103)가 있으면 그 픽셀 끝 안(<c>0x10031c86</c>, <see cref="Part1BattleRange"/>).</summary>
    internal double ClampCamX(double x) => host._scene.IsPart1 && _part1Range is { Active: true } r ? r.ClampX(x, CamMaxX) : Math.Clamp(x, 0, CamMaxX);
    internal int ClampCamX(int x) => (int)Math.Round(ClampCamX((double)x));

    /// <summary>카메라 y 끝 — <see cref="ClampCamX"/> 와 같이.</summary>
    internal double ClampCamY(double y) => host._scene.IsPart1 && _part1Range is { Active: true } r ? r.ClampY(y, host.CamMax) : Math.Clamp(y, 0, host.CamMax);
    internal int ClampCamY(int y) => (int)Math.Round(ClampCamY((double)y));

    /// <summary>전장 범위가 바뀐 뒤 — 지금 카메라를 그 안으로 곧바로 옮긴다.</summary>
    internal void ClampCameraToRange()
    {
        _camPosX = ClampCamX(_camPosX); _camTargetX = ClampCamX(_camTargetX);
        _camPos = ClampCamY(_camPos); _camTarget = ClampCamY(_camTarget);
    }

    // ── 카메라 명령 (원본 CBattle +0x3ccc 큐의 축소판, 감사4 C1·C19) ─────────────────────────────
    // 원본은 「이 월드 점을 화면 한가운데에」 명령을 큐 머리에 덮어쓰고(0x1006e570), 틀마다 0x1006dcb0 이
    // 속도 0 이면 max(4, ⌊거리/5⌋) px 씩 곧은 선으로 다가간다. 거리 < 속도면 도착 — 점 명령(종류 0)은 빠지고,
    // 따라가기(종류 1, 0x1006e730)는 주인 자리를 틀마다 다시 읽으며 저절로 안 끝난다. 여백 규칙은 없다.
    // 상태·이벤트는 큐가 빌 때까지(0x1006e850) 다음 단계로 안 간다 — 그래서 행동·대사·창은 카메라가 선 뒤에 나온다.

    /// <summary>지금 카메라 명령 — 가운데에 둘 판 픽셀(X, Y), 속도(0 = 자동), 따라갈 유닛 번호(−1 = 점 명령).</summary>
    internal (double X, double Y, int Speed, int Follow)? _camGoal;

    /// <summary>카메라가 점 명령을 수행 중인가 — 기다리는 조건(0x1006e850). 따라가기는 저절로 안 끝나므로 기다림에서 뺀다.</summary>
    internal bool CameraBusy => _camGoal is { Follow: < 0 };

    /// <summary>틱 단위로 움직이려고 모아 두는 틱 조각.</summary>
    internal double _camTickAcc;

    /// <summary>판 픽셀 (x, y) 를 화면 가운데로(0x1006e570 — 머리 칸을 덮어쓴다, 쌓지 않음).</summary>
    internal void CenterOn(double x, double y, int speed = 0)
    {
        _camGoal = (x, y, speed, -1);
        _edgeBlocked = true;
        if (Trace)
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "dueldx_trace.log"), $"{host._lastTime:F2} camera centre ({x:F0},{y:F0}) from ({_camPosX:F0},{_camPos:F0})" + Environment.NewLine);
    }

    /// <summary>칸 가운데를 화면 가운데로 — 칸은 판 안으로 자른다.</summary>
    internal void CenterOnCell(int col, int row)
    {
        col = Math.Clamp(col, 0, host.Cols - 1);
        row = Math.Clamp(row, 0, host.Rows - 1);
        CenterOn(col * TileW + TileW / 2, host.CellCenterY(col, row));
    }

    /// <summary>
    /// 판 픽셀 (x, y) 를 <b>곧바로</b> 화면 가운데에 둔다(미끄러지지 않는다) — 바로 뒤에 마우스 커서를 그 자리에 놓아야 할 때 쓴다
    /// (패드 배치: 칸을 고르러 들어갈 때). 미끄러지는 동안 커서를 놓으면 카메라가 마저 가면서 커서 밑의 칸이 달라진다.
    /// </summary>
    internal void CenterNow(double x, double y)
    {
        _camGoal = null;
        _edgeBlocked = true;
        _camPosX = _camTargetX = ClampCamX(x - host.ViewWidth / 2.0);
        _camPos = _camTarget = ClampCamY(y - host.ViewHeight / 2.0);
        host._camX = (int)Math.Round(_camPosX);
        host._camY = (int)Math.Round(_camPos);
    }

    /// <summary>유닛 발 자리를 한 번 가운데로(0x100eabe0 — 종류 0, 따라가기 아님).</summary>
    internal void CenterOnUnit(UnitState u)
    {
        var (fx, fy) = host.Btl.UnitFoot(u);
        CenterOn(fx, fy);
    }

    /// <summary>걷는 유닛 따라가기(0x100eac40(8) — 틱당 최대 8px). 도착하면 <see cref="UpdateCamera"/> 가 풀어 준다(0x100eac60).</summary>
    internal void FollowUnit(int index, int speed = 8)
    {
        if ((uint)index < host._units.Length) { _camGoal = (0, 0, speed, index); _edgeBlocked = true; }
    }

    /// <summary>
    /// 걷기 시작한 유닛 따라가기 — 이미 따라가는 유닛이 아직 걷는 중이면 그대로 둔다. 여럿이 같이 걸으면 가장 오래 걸을 유닛 하나만 따라간다.
    /// 전에는 칸을 뗄 때마다 그 유닛으로 바꿔, 사건 201 로 비룡 셋이 함께 떠나는 Btl 20007 에서 화면이 셋 사이를 오갔다(버그 리포트 #206).
    /// </summary>
    internal void FollowWalker(UnitState unit)
    {
        static bool Walking(UnitState u) => u.IsMoving || u.Path.Count > 0;
        if (_camGoal is { Follow: >= 0 } g && g.Follow < host._units.Length && host._units[g.Follow] is var now && now.OnField && Walking(now)) return;
        var lead = unit;
        foreach (var u in host._units)
            if (u.Alive && u.OnField && u.LeaderIndex < 0 && !u.Entering && u.Path.Count > lead.Path.Count + (lead == unit ? 1 : 0)) lead = u;
        FollowUnit(Array.IndexOf(host._units, lead));
    }

    /// <summary>
    /// 카메라 명령이 걸린 뒤 마우스가 움직일 때까지 가장자리 스크롤을 쉰다 — 커서가 가장자리 띠에 놓인 채(패드로 하면 흔하다)면
    /// 틱마다 16~20px 씩 되밀어 「차례 인물을 가운데로」가 끝내 못 닿았다(사용자 보고 fa-53). 마우스를 움직이면 다시 민다.
    /// </summary>
    internal bool _edgeBlocked;

    /// <summary>내 차례가 막 온 인물을 화면에 보여야 하나 — 명령이 다른 것에 덮였어도 안 보이면 다시 가운데로 보낸다(<see cref="UpdateCamera"/>).</summary>
    internal bool _showTurnUnit;

    /// <summary>그 유닛이 보이는 영역 안(가장자리 한 칸 안쪽)에 서 있나.</summary>
    internal bool UnitInView(UnitState u)
    {
        var (fx, fy) = host.Btl.UnitFoot(u);
        return fx >= host._camX + TileW && fx < host._camX + host.ViewWidth - TileW
            && fy >= host._camY + GridTop + 2 * TileH && fy < host._camY + host.ViewHeight - TileH / 2;
    }

    /// <summary>
    /// 점 명령을 걸고 멈출 때까지 기다리는 루틴 조각 — 원본 상태 하위 0 의 「가운데 → 0x1006e850 == 0 까지 머묾」.
    /// 막히는 일이 없게 3초에서 끊는다.
    /// </summary>
    internal IEnumerable<bool> CenterAndWait(double x, double y)
    {
        CenterOn(x, y);
        for (double end = host._lastTime + 3; CameraBusy && host._lastTime < end;) yield return true;
    }

    internal IEnumerable<bool> CenterUnitAndWait(UnitState u)
    {
        var (fx, fy) = host.Btl.UnitFoot(u);
        return CenterAndWait(fx, fy);
    }

    /// <summary>AI 차례(상태 8 → 14 CHRWORK 0x10069df0) — 그 인물을 가운데로 보내고 멈춘 뒤에 명령을 실행한다(감사4 C4).</summary>
    /// <summary>차례가 왔지만 아직 비추지 않은 먼 적(모드 「안 움직이는 먼 적은 안 비춤」, fg-86) — 걷기 시작하면 비춘다.</summary>
    internal UnitState? _camDeferredFor;

    internal IEnumerator<bool> CameraThen(UnitState u, IEnumerator<bool> inner)
    {
        foreach (bool b in CenterUnitAndWait(u)) yield return b;
        while (inner.MoveNext()) yield return inner.Current;
    }

    /// <summary>링(상태 9)·대상 고르기(10·11·12)에 들어설 때 행동 인물을 가운데로 — 지난 틀에 본 값.</summary>
    internal int _camSeenRing = -1;
    internal bool _camSeenAim;

    /// <summary>
    /// 플레이어가 움직일 수 있는 상태인가 — 원본 가장자리 스크롤(0x1006d910)은 상태 2(배치)·3·7·10·11·12·22 에서만 부른다(감사4 C10).
    /// AI 차례·행동·이벤트·결과 중에는 안 민다.
    /// </summary>
    internal bool EdgeScrollAllowed =>
        !host.Mos._mosesOpen && !host.FieldOpen && !host.TitleScr._titleOpen && !host.EpisodesScr._episodesOpen && _ringUnit < 0 && !_abilityMenu && host._statusUnit < 0 && !host.Sys.SystemOpen
        && !host.SceneFading && !EventsBusy && _outcome.Length == 0 && !LevelUpOpen
        && (_deployOpen || (IsPlayerTurn && !host._units[_turn].IsBusy));

    internal void UpdateCamera(double dt)
    {
        // 링이 열릴 때(상태 9 0x1006904c)·대상 고르기를 시작할 때(10·11·12) 행동 인물을 가운데로. 차례 시작(상태 22)은 안 옮긴다(감사4 C3).
        if (_ringUnit != _camSeenRing)
        {
            _camSeenRing = _ringUnit;
            if ((uint)_ringUnit < host._units.Length) CenterOnUnit(host._units[_ringUnit]);
        }
        bool aiming = _targetWork >= 0 || _abilityMenu;
        if (aiming && !_camSeenAim && (uint)_turn < host._units.Length) CenterOnUnit(host._units[_turn]);
        _camSeenAim = aiming;
        // 차례가 온 내 인물이 화면 밖이면 가운데로 — 카메라가 쉬고 있을 때만 본다. 보이면 그만둔다.
        if (_showTurnUnit && _camGoal == null)
        {
            if (!IsPlayerTurn) _showTurnUnit = false;
            else if (!host._units[_turn].IsBusy)
            {
                if (UnitInView(host._units[_turn])) _showTurnUnit = false;
                else CenterOnUnit(host._units[_turn]);
            }
        }

        // 틱마다(초당 30) 한 번씩 — 원본 이동은 틀 단위다.
        _camTickAcc += dt * TicksPerSecond;
        int ticks = Math.Min(6, (int)_camTickAcc);
        _camTickAcc -= (int)_camTickAcc;
        for (int i = 0; i < ticks; i++)
        {
            StepCameraGoal();
            StepEdgeScroll();
        }

        // 휠 스크롤(리메이크 편의)만 부드럽게 따라간다 — 명령·가장자리 스크롤은 _camPos 를 바로 옮기고 목표도 같이 맞춘다.
        _camPos += (_camTarget - _camPos) * Math.Min(1, dt * 8);
        if (Math.Abs(_camTarget - _camPos) < 0.5) _camPos = _camTarget;
        host._camY = ClampCamY((int)Math.Round(_camPos));
        _camPosX += (_camTargetX - _camPosX) * Math.Min(1, dt * 8);
        if (Math.Abs(_camTargetX - _camPosX) < 0.5) _camPosX = _camTargetX;
        host._camX = ClampCamX((int)Math.Round(_camPosX));
        // 기술의 화면 흔들림 — 원본 흔들림 개체(0x100c7040)는 지금 스크롤 기준 +세기 → −세기 로 번갈아 카메라 명령을 걸어
        // 스크롤이 원자리 ↔ 원자리+세기 를 오간다(한쪽, 폭 = 세기, 감사4 C18). ShakeOffset 의 ±세기 중 음수 쪽을 0 으로 접는다.
        var (sx, sy) = host.HeavenEarthAb.ShakeOffset();
        sx = Math.Max(0, sx);
        sy = Math.Max(0, sy);
        if (sx != 0 || sy != 0)
        {
            host._camX = ClampCamX(host._camX + sx);
            host._camY = ClampCamY(host._camY + sy);
        }
    }

    /// <summary>카메라 명령 한 틱(0x1006dcb0).</summary>
    internal void StepCameraGoal()
    {
        if (_camGoal is not { } g) return;
        double gx = g.X, gy = g.Y;
        if (g.Follow >= 0)
        {
            if (g.Follow >= host._units.Length) { _camGoal = null; return; }
            var u = host._units[g.Follow];
            // 걷기가 끝나면 따라가기를 뺀다(0x10077085 → 0x100eac60) — 카메라는 그 자리에 선다.
            if (!u.IsMoving && u.Path.Count == 0) { _camGoal = null; return; }
            (int fx, int fy) = host.Btl.UnitFoot(u);
            (gx, gy) = (fx, fy);
        }
        double tx = ClampCamX(gx - host.ViewWidth / 2.0), ty = ClampCamY(gy - host.ViewHeight / 2.0);
        double dx = tx - _camPosX, dy = ty - _camPos, dist = Math.Sqrt(dx * dx + dy * dy);
        int step = g.Speed > 0 ? g.Speed : Math.Max(4, (int)(dist / 5));
        if (dist < step)
        {
            (_camPosX, _camPos) = (tx, ty);
            if (g.Follow < 0) _camGoal = null;          // 점 명령은 도착하면 빠진다(0x1006e7b0)
        }
        else
        {
            _camPosX += dx / dist * step;                // 곧은 선(0x1001e3a0)
            _camPos += dy / dist * step;
        }
        (_camTargetX, _camTarget) = (_camPosX, _camPos);
    }

    /// <summary>
    /// 가장자리 스크롤 한 틱 — 원본 0x1006d910 은 틱마다 가로 20·세로 16px 을 <b>바로</b> 더한다(초당 600/480px, 감사4 C11).
    /// 원본은 끝 픽셀에서만 밀지만 창 모드라 24px 띠는 그대로 둔다(의도). 방향키는 걷기 그대로(사용자 결정).
    /// </summary>
    internal void StepEdgeScroll()
    {
        var (ddx, ddy) = EdgePush();
        if (ddx == 0 && ddy == 0) return;
        var (mx, my) = _mouseView;
        _camPosX = _camTargetX = ClampCamX(_camPosX + ddx);
        _camPos = _camTarget = ClampCamY(_camPos + ddy);
        host._mouse = (mx + (int)Math.Round(_camPosX), my + (int)Math.Round(_camPos));   // 마우스 밑의 판 자리도 따라 옮긴다
    }

    /// <summary>마우스가 가장자리 띠에 있어 맵을 미는 쪽(가로 ±20 · 세로 ±16, 안 밀면 0) — 스크롤과 화살표 커서가 같이 쓴다.</summary>
    internal (double X, double Y) EdgePush()
    {
        if (!EdgeScrollAllowed || _edgeBlocked) return (0, 0);
        if (host._dragScroll is { Held: true }) return (0, 0);   // 왼쪽 단추를 판 위에서 누르고 있는 동안은 끌기만(BattleDragScroll) — 떼는 칸이 누른 칸 그대로
        const int edge = 24;
        // 마우스는 화면(보이는 영역) 자리로 본다 — 판 자리로 보면 카메라가 한 번 밀린 뒤 마우스가 띠 밖으로 나간 셈이 되어 멈췄다.
        var (mx, my) = _mouseView;
        if (host.MiniMap.Contains(host._mouse.X, host._mouse.Y) || host.TurnList.Contains(host._mouse.X, host._mouse.Y) || host.Sweep.Contains(host._mouse.X, host._mouse.Y)) return (0, 0);   // 미니맵 위에서는 안 민다 — 누르러 가다 화면이 밀렸다
        if (host._mouse.X < 0 || mx < 0 || mx >= host.ViewWidth || my < 0 || my >= host.ViewHeight) return (0, 0);
        double ddx = mx < edge ? -20 : mx >= host.ViewWidth - edge ? 20 : 0;
        double ddy = my < GridTop + edge && my >= GridTop ? -16 : my >= host.ViewHeight - edge ? 16 : 0;
        return (ddx, ddy);
    }

    /// <summary>
    /// 가장자리에 닿은 마우스의 화살표 커서 — Obs 0052 모션 0~7(↑ ↗ → ↘ ↓ ↙ ← ↖, 0x1006d6a0). 링이 떠 있으면 안 바꾼다. 안 밀면 −1.
    /// </summary>
    internal int EdgeArrowMotion()
    {
        if (_ringUnit >= 0) return -1;
        var (x, y) = EdgePush();
        return (Math.Sign(x), Math.Sign(y)) switch
        {
            (0, -1) => 0, (1, -1) => 1, (1, 0) => 2, (1, 1) => 3, (0, 1) => 4, (-1, 1) => 5, (-1, 0) => 6, (-1, -1) => 7, _ => -1,
        };
    }

    /// <summary>마우스의 보이는 영역 안 자리(판 픽셀, 카메라 뺀 것) — WM_MOUSEMOVE 가 적는다.</summary>
    internal (int X, int Y) _mouseView = (-1, -1);

    /// <summary>
    /// 새 판의 카메라를 지운다 — 앞 전투의 세로 자리·명령이 남지 않게(감사4 C5: 예전엔 가로만 지웠다).
    /// </summary>
    internal void ResetCamera()
    {
        _camGoal = null;
        _camTickAcc = 0;
        _camSeenRing = -1;
        _camSeenAim = false;
        _edgeBlocked = _showTurnUnit = false;
        host._camX = host._camY = 0;
        _camPos = _camTarget = _camPosX = _camTargetX = 0;
    }

    /// <summary>
    /// 시작 카메라 — Btl 머리 워드 2·3 칸을 가운데에 두고 맵 그림 안으로 자른다, 보간 없이 바로(0x10063e44~0x10063f5x, 감사4 C5).
    /// </summary>
    internal void PlaceStartCamera()
    {
        ResetCamera();
        if (host._scene.StartCol < 0 || host._scene.StartRow < 0 || !host.BoardIsMap) return;
        int col = Math.Clamp(host._scene.StartCol, 0, host.Cols - 1), row = Math.Clamp(host._scene.StartRow, 0, host.Rows - 1);
        _camPosX = _camTargetX = ClampCamX(col * TileW + TileW / 2 - host.ViewWidth / 2);
        _camPos = _camTarget = ClampCamY(host.CellCenterY(col, row) - host.ViewHeight / 2);
        host._camX = (int)_camPosX;
        host._camY = (int)_camPos;
    }

}
