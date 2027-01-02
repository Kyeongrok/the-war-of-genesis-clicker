using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>전투판 — 끝난 전투에서 나가기, 키로 걷기, 시험 훅, 유닛·격자 그리기.</summary>
internal sealed unsafe partial class BattleScene
{
    /// <summary>
    /// 전투가 끝나고 배너가 떠 있을 때 — 이기고 이어지는 전투가 있으면 그 전투로(이벤트 행동 10),
    /// 없거나 졌으면 모세스 화면으로 간다(mo-1). 키든 클릭이든 한 번이면 넘어간다(원본도 배너를 눌러 건너뛴다, 분석-전투).
    /// </summary>
    internal void LeaveFinishedBattle()
    {
        // 원본은 상태 24 가 끝나면 루프를 빠져나와 16틀 동안 화면을 검게, 음악을 100→10% 로 줄인 뒤 장면을 지운다
        // (0x10061d91~0x10061ea9, 감사4 C7·사운드 B3). 이미 페이드 중이면 그대로 둔다 — 끝나면 StepSceneFade 가 넘긴다.
        if (host._fadeOutStart >= 0) return;
        host._fadeInStart = -1;
        host._fadeOutStart = host._lastTime;
        host._afterFadeOut = null;
        host._fadeOutKeepMusic = false;
        if (BattleScene.Trace)
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "dueldx_trace.log"),
                $"{host._lastTime:F2} battle fade-out ({(host._lastTime - _outcomeAt) * TicksPerSecond:F0} ticks after outcome '{_outcome}')" + Environment.NewLine);
    }

    /// <summary>페이드아웃이 끝난 뒤 — 결과대로 다음 장면을 연다.</summary>
    internal void LeaveFinishedBattleNow()
    {
        // 결과와 행선지는 <b>한 번만</b> 쓴다 — 전에는 남아 있어서, 연대표(모세스가 아님)에서 에피소드를 누르면
        // 그 클릭이 다시 「배너 넘기기」가 되어 Btl 0137 의 끝 필드 55 가 또 열렸다(사용자 보고).
        bool won = _outcome.StartsWith('승');
        host.Stats.Finish(won);
        int nextField = _eventNextField;
        // 시험 전용: 결과와 행선지를 남긴다(DUELDX_TESTRUN 일 때만).
        TestRunTrace($"leave btl {host._scene.Id} won {won} outcome '{_outcome}' nextBattle {_eventNextBattle} nextField {nextField} sceneNext {host._scene.NextBattle} episodes {host.EpisodesScr.Episodes().Count} turnNo {_turnNo} t {host._lastTime:F1}");
        _outcome = "";
        _outcomeQuiet = false;
        _eventNextField = 0;
        // 상태이상은 그 전투에서만 간다 — 판에 남은 유닛에 붙어 있으면 모세스 스테이터스 창에 그대로 보였다(사용자 보고).
        foreach (var u in host._units) u.ClearStatus();
        // 진행 깃발은 <b>실제로 돈</b> 행동 102 만 세운다(RunEventAction) — 이긴 뒤 파일의 102 를 모두 적용하던 것은 안 터진 갈래의 깃발까지 세웠다(fg-21 ⑬).
        // 이어지는 전투는 이벤트 행동 10 이 정한 것뿐이다. Btl 자료의 첫 행동 10 은 챕터 자료가 없는 데모 흐름에서만 쓴다 —
        // 원본은 전멸·행동 11[0] 승리를 챕터(모세스)로 돌린다.
        int eventNext = _eventNextBattle;
        int next = _eventNextBattle > 0 ? _eventNextBattle : host.EpisodesScr.Episodes().Count == 0 ? host._scene.NextBattle : 0;
        _eventNextBattle = 0;
        // 파트1 판은 챕터 지도로 돌아간다(이기면 ✓) — 파트1 의 다음 판은 챕터 사건(502)이 정하는데, 그것을 옮기기 전까지는 플레이어가 지도에서 고른다.
        if (host._scene.IsPart1)
        {
            if (won) host.Part1.Cleared.Add(host._scene.Id - Part1Game.BattleBase);
            // 쓰러진 용병 · 무리 탈것은 잃는다 — 이 전투에 세운 것만(전투 끝에 한 번, RESTART · 불러오기는 되돌린다).
            SettlePart1Losses();
            host._mixer.StopEffect(Part1LoopSoundTag);
            bool chapterEnd = _part1ChapterEnd;
            _part1ChapterEnd = false;
            // 원본 전투 끝(0x1002c744): 결과 5(행동 101 → 10) = 장면 3 그 전투로 · 6(104 → 6) = 장면 5 그 필드로 · 7(105) = 장면 10 연대표(챕터 끝) ·
            // 그 밖의 승리 = 장면 4 챕터 지도. 전에는 늘 챕터로 돌아가 이어지는 전투(0039 → 0040)와 끝 필드(0023 → 필드 29)를 건너뛰었다.
            // 챕터의 남은 행동(502 뒤)은 그 사슬이 챕터로 돌아온 뒤에 잇는다.
            if (won && chapterEnd) { TestRunTrace("dest part1 timeline (105)"); host.Part1TitleScr.EndChapterFromBattle(); return; }   // 시험 전용 줄
            if (won && eventNext > 0) host.Part1TitleScr.ChainTo(1, eventNext);   // 사슬 자리 — 이어 하기 · 전투 세이브가 이 전투부터
            if (won && eventNext > 0 && host.Part1TitleScr.StartBattle(eventNext)) { TestRunTrace($"dest part1 battle {eventNext}"); return; }   // 시험 전용 줄
            if (won && nextField > 0) { TestRunTrace($"dest part1 field {nextField}"); host.Part1TitleScr.FieldFromBattle(nextField); return; }   // 시험 전용 줄
            TestRunTrace($"dest part1 chapter {host.Part1.ChapterId}");   // 시험 전용 줄
            host.Part1TitleScr.ReturnFromBattle(won);
            return;
        }
        if (won && next > 0 && host.Sys.StartBattle(next)) { TestRunTrace($"dest battle {next}"); return; }   // 시험 전용 줄
        // 행동 6 은 전투를 끝내고 그 필드로 보낸다.
        if (won && nextField > 0 && host.Fld.OpenField(nextField)) { TestRunTrace($"dest field {nextField}"); return; }   // 시험 전용 줄
        // 패배(결과 4·2)는 타이틀로 간다(0x10061d04) — 이어 하려면 세이브를 불러온다. 챕터 자료가 없는 데모 흐름만 모세스로.
        if (!won && host.EpisodesScr.Episodes().Count > 0) { TestRunTrace("dest title"); host.TitleScr.OpenTitle(); return; }   // 시험 전용 줄
        TestRunTrace($"dest moses (next {next} field {nextField})");   // 시험 전용 줄
        host.Mos.OpenMoses();   // 항행 페이지로, 떠날 때의 단계·행성·성계 그대로 연다(fg-21 ⑰, ba-20 G6)
    }

    /// <summary>
    /// 차례인 아군을 그쪽으로 돌려세우고, 이동 영역(파랑) 안이면 한 칸 걷게 한다(TP 는 행동할 때 한 번에 뺀다). 움직이는 중이면 무시한다.
    /// </summary>
    internal void TryStep(Facing facing, int dx, int dy)
    {
        if (!IsPlayerTurn) return;
        host._selected = _turn;
        var unit = host._units[_turn];
        if (unit.IsBusy) return;

        unit.Facing = facing;
        int col = unit.Col + dx, row = unit.Row + dy;
        if ((uint)col >= host.Cols || (uint)row >= host.Rows || ComputeRange(unit) is not { } range) return;
        int index = row * host.Cols + col;
        if (!range.CanReach(index))
        {
            // 설 수는 없어도 지나갈 수 있는 칸(같은 편이 선 칸·열린 문 — 영역을 셀 때 밟고 지나가 Prev 가 남는다)이 막고 있으면
            // 그 너머 첫 파란 칸까지 곧게 지나간다(사용자 요청 fa-49) — 클릭으로는 되는데 방향키·패드로는 한 칸도 못 나갔다.
            var through = new List<(int Col, int Row)>();
            for (int c = col, r = row, fromC = unit.Col, fromR = unit.Row; ; fromC = c, fromR = r, c += dx, r += dy)
            {
                if ((uint)c >= host.Cols || (uint)r >= host.Rows || Math.Abs(WalkHeightAt(c, r) - WalkHeightAt(fromC, fromR)) > 2) return;
                through.Add((c, r));
                int at = r * host.Cols + c;
                if (range.CanReach(at)) break;
                if (range.Prev[at] < 0) return;   // 벽·적·이동 영역 밖
            }
            foreach (var cell in through) unit.Path.Enqueue(cell);
            FollowUnit(_turn);
            return;
        }

        unit.BeginStep(col, row, host.StepTicksBetween(unit.Col, unit.Row, col, row));
        FollowUnit(_turn);                    // 걷는 동안 따라가기(0x100eac40(8), 감사4 C2)
    }

    /// <summary>누르고 있는 이동 키(누른 순서). 키보드 반복 대신 이걸로 한 칸이 끝나는 즉시 다음 칸을 잇는다.</summary>
    internal readonly List<int> _heldMoveKeys = [];

    internal void StepByKey(int key)
    {
        switch (host.MoveActionFor(key))
        {
            case KeyAction.MoveUp: TryStep(Facing.Up, 0, -1); break;
            case KeyAction.MoveDown: TryStep(Facing.Down, 0, 1); break;
            case KeyAction.MoveLeft: TryStep(Facing.Left, -1, 0); break;
            case KeyAction.MoveRight: TryStep(Facing.Right, 1, 0); break;
        }
    }

    /// <summary>DUELDX_POSE=&lt;Chr&gt;:&lt;동작&gt;:&lt;L|R|U|D&gt; 면 그 인물이 그 동작을 그 방향으로 되풀이한다(화면 밖 그림 시험용 — 무기 층·이펙트 자리를 본다).</summary>
    internal static readonly string? PoseHook = Environment.GetEnvironmentVariable("DUELDX_POSE");

    /// <summary>DUELDX_WORK=&lt;work 번호&gt;[:near] 면 첫 아군이 그 기술을 한 번 쓴다(화면 밖 이펙트 시험용 — 모션·이펙트 자리를 본다). near 면 적 셋을 곁으로 옮긴다.</summary>
    internal static readonly string? WorkHook = Environment.GetEnvironmentVariable("DUELDX_WORK");

    internal bool _workHookDone;

    /// <summary>DUELDX_SAVE=&lt;칸&gt; 이 걸어 둔 저장 — 한 번만 한다(화면 밖 시험용).</summary>
    internal int? _saveSlotPending;

    /// <summary>DUELDX_SAVEAT=&lt;초&gt; 면 그때 저장한다(기본 3초) — 전투가 이어진 뒤를 저장해 보려고.</summary>
    internal static readonly double SaveHookAt =
        double.TryParse(Environment.GetEnvironmentVariable("DUELDX_SAVEAT"), out double at) && at > 0 ? at : 3;

    /// <summary>DUELDX_AIM=&lt;work&gt; 면 플레이어 차례의 인물이 그 work 을 <b>제 칸에</b> 겨눠 누른 것처럼 한다(화면 밖 시험용 — 자기에게 쓰기).
    /// <c>DUELDX_AIM=&lt;work&gt;:&lt;열&gt;,&lt;줄&gt;[:&lt;열&gt;,&lt;줄&gt;]</c> 면 그 칸을 겨눈다(둘째 칸이 있으면 먼저 그 칸에 세운다) — 맵 물체 겨누기 시험.</summary>
    internal bool _aimHookDone;
    internal bool _itemHookDone;
    internal bool _tipHookDone;
    internal bool _aimCheckDone;

    internal void ApplyAimHook()
    {
        string[] aim = Environment.GetEnvironmentVariable("DUELDX_AIM")?.Split(':') ?? [];
        // DUELDX_AIMBY=<Chr> — 그 인물의 차례가 올 때까지 다른 내 인물은 쉬게 한다(총 · 회복 사거리를 그 인물로 칠해 볼 때). basic:foe 와도 함께 쓴다.
        if (!_aimHookDone && aim.Length > 0 && int.TryParse(Environment.GetEnvironmentVariable("DUELDX_AIMBY"), out int aimBy) && IsPlayerTurn && host.Tlk._talk == null
            && _runningEvent < 0 && host._units[_turn].ChrCode != aimBy)
        {
            Rest(_turn);
            return;
        }
        // DUELDX_AIM=basic:ally — 링 「공격」으로 가장 가까운 아군을 겨눈다(버서커 시험). basic:foe 면 가장 가까운 적(빌린 모습의 공격 동작 시험).
        if (!_aimHookDone && aim is ["basic", "ally" or "foe"] && IsPlayerTurn && _routine == null && host.Tlk._talk == null && _runningEvent < 0
            && host._units[_turn] is { Data: { } bd } bu && Work(bd.BasicWorkId) is { } bw)
        {
            _aimHookDone = true;
            bool foe = aim[1] == "foe";
            var mate = host._units.Where(x => x != bu && x.Alive && x.OnField && (foe ? SeesAsFoe(bu, x) : x.IsAlly)).OrderBy(x => Math.Abs(x.Col - bu.Col) + Math.Abs(x.Row - bu.Row)).FirstOrDefault();
            (_targetWork, _targetIsBasicAttack) = (bw.Id, true);
            int hpBefore = mate?.Hp ?? -1;
            bool tookBasic = mate != null && OnTargetClick(mate.Col, mate.Row);
            if (BattleScene.Trace)
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"),
                    $"aim hook basic: {bu.ChrCode}({bu.Col},{bu.Row}) berserk {bu.HasStatus(4)} → ally {mate?.ChrCode}({mate?.Col},{mate?.Row}) hp {hpBefore} took {tookBasic} routine {_routine != null} hint '{host._toast}'" + Environment.NewLine);
            return;
        }
        // 「basic」 은 차례 인물의 기본 공격 work(DUELDX_AIMSHOW 와 함께 — 기본 공격 사거리만 칠해 볼 때).
        if (_aimHookDone || aim.Length == 0) return;
        int id =aim[0] == "basic" ? (_turn >= 0 && host._units[_turn].Data is { } turnData ? turnData.BasicWorkId : -1) : int.TryParse(aim[0], out int parsed) ? parsed : -1;
        if (id < 0) return;
        if (!IsPlayerTurn || _routine != null || host.Tlk._talk != null || _runningEvent >= 0 || Work(id) is not { } w) return;
        _aimHookDone = true;
        var u = host._units[_turn];
        // DUELDX_AIMSHOW=1 이면 누르지 않고 어빌리티 목록에서 고른 것처럼만 한다 — 범위를 먼저 보이는 기술을 시험할 때.
        if (Environment.GetEnvironmentVariable("DUELDX_AIMSHOW") == "1") { SelectAbilityRow((host._db?.Abilities.GetValueOrDefault(w.AbilityId) is { } ab ? host._db.T(ab.NameId) : "", w, true, "")); return; }
        (_targetWork, _targetIsBasicAttack) = (w.Id, false);
        int before = u.Hp;
        bool took;
        if (aim.Length >= 2 && aim[1].Split(',') is [var ac, var ar] && int.TryParse(ac, out int aimCol) && int.TryParse(ar, out int aimRow))
        {
            if (aim.Length >= 3 && aim[2].Split(',') is [var sc, var sr] && int.TryParse(sc, out int standCol) && int.TryParse(sr, out int standRow))
                u.ResetTo(standCol, standRow, keepFacing: true);
            took = OnTargetClick(aimCol, aimRow);
        }
        else
        {
            u.Hp = Math.Max(1, u.Hp / 2);
            before = u.Hp;
            took = OnTargetClick(u.Col, u.Row);
        }
        if (BattleScene.Trace)
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"),
                $"aim hook: {u.ChrCode}({u.Col},{u.Row}) work {w.Id} tm {w.TargetMode} am {w.AreaMode} took {took} routine {_routine != null} toast '{host._toast}' hp {before}" + Environment.NewLine);
    }

    /// <summary>DUELDX_CLICKCELL=&lt;열&gt;,&lt;줄&gt; 면 플레이어 차례에 그 칸 한가운데를 한 번 누른다(화면 밖 시험용 — 클릭 이동).</summary>
    internal bool _clickHookDone;

    internal void ApplyClickHook()
    {
        if (_clickHookDone || Environment.GetEnvironmentVariable("DUELDX_CLICKCELL")?.Split(',') is not [var cs, var rs]
            || !int.TryParse(cs, out int col) || !int.TryParse(rs, out int row)) return;
        if (!IsPlayerTurn || _routine != null || host.Tlk._talk != null || host._units[_turn].IsBusy) return;
        _clickHookDone = true;
        var u = host._units[_turn];
        // DUELDX_CLICKFROM=<열>,<줄> 이면 누르기 전에 차례인 인물을 그 칸에 세운다 — 걸어가서 치는 거리를 시험할 때.
        if (Environment.GetEnvironmentVariable("DUELDX_CLICKFROM")?.Split(',') is [var fc, var fr] && int.TryParse(fc, out int fromCol) && int.TryParse(fr, out int fromRow))
            u.ResetTo(fromCol, fromRow, keepFacing: true);
        int bx = col * TileW + TileW / 2, by = host.CellTop(col, row) + TileH / 2;
        var range = ComputeRange(u);
        string why = $"click cell ({col},{row}) board ({bx},{by}) → RowAt {host.RowAt(bx, by)} unitAt {host.UnitAtBoard(bx, by)} object {ObjectAt(col, host.RowAt(bx, by))?.Data.Id} "
                   + $"turn {u.ChrCode}({u.Col},{u.Row}) reach {range?.CanReach(row * host.Cols + col)} path {(range is { } r ? PathWithin(r, u.Col, u.Row, row * host.Cols + col)?.Count : null)}";
        // 그 칸과 살아 있는 적들 칸의 커서(45 = 칼) · 걸어가 칠 길이 있나 — 커서와 클릭 판정이 어긋나는지 본다.
        why += $" cursor {host.CursorFor(bx, by)} foes [{string.Join(' ', host._units.Where(f => f.Alive && f.OnField && !f.IsAlly).Select(f => $"{f.Col},{f.Row}:{host.CursorFor(f.Col * TileW + TileW / 2, host.CellTop(f.Col, f.Row) + TileH / 2)}{(FindAttackPath(_turn, Array.IndexOf(host._units, f)) != null ? "+" : "-")}{(range?.Red[f.Row * host.Cols + f.Col] == true ? "R" : "")}{(Part1Big(f) ? "B" : "")}"))}]";
        // 그 자리에 윗면이 겹치는 칸들(줄:높이px/깃발) — 클릭이 다른 줄로 잡힐 때 어느 칸이 가로챘나 본다.
        why += $" overlap [{string.Join(' ', Enumerable.Range(0, host.Rows).Where(r => by >= host.CellTop(col, r) && by < host.CellTop(col, r) + TileH).Select(r => $"{r}:{host.HeightPx(col, r)}/{CellFlagsAt(col, r):x}"))}]";
        host.OnClick((int)((bx - host._camX) * host._zoom + host.ViewOffsetX), (int)((by - host._camY) * host._zoom + host.ViewOffsetY));
        why += $" → queued {u.Path.Count} toast '{host._toast}'";
        if (BattleScene.Trace) System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"), why + Environment.NewLine);
    }

    internal void ApplyWorkHook()
    {
        ApplyAimHook();
        ApplyClickHook();
        // DUELDX_AIMCHECK=<work>:<Chr> 면 그 인물이 그 work 을 제 칸에 겨눌 수 있는지만 추적에 적는다(쓰지는 않는다 — 차례가 아닌 인물도 본다).
        if (!_aimCheckDone && _turnNo >= 1 && Environment.GetEnvironmentVariable("DUELDX_AIMCHECK")?.Split(':') is [var cw, var cc]
            && int.TryParse(cw, out int checkWork) && int.TryParse(cc, out int checkChr) && Work(checkWork) is { } cwk
            && host._units.FirstOrDefault(x => x.ChrCode == checkChr && x.Alive && x.OnField) is { } cu)
        {
            _aimCheckDone = true;
            if (BattleScene.Trace)
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"),
                    $"aim check: {cu.ChrCode}({cu.Col},{cu.Row}) work {cwk.Id} tm {cwk.TargetMode} canAim {CanAimAt(cwk, cu, cu.Col, cu.Row)} inRange {InWorkRange(cwk, cu.Col, cu.Row, cu.Col, cu.Row, cu)} "
                    + $"flags {CellFlagsAt(cu.Col, cu.Row):x} afford {CanAfford(cu, cwk)} tp {cu.Tp} ctp {cu.Ctp} cost {(cu.Data is { } cd ? TpCostFor(cu, cd, cwk.Id) : -1)} soul {cu.Soul} need {(cu.Data is { } cd2 ? SoulNeedFor(cu, cd2, cwk.Id) : -1)} "
                    + $"h {HeightAt(cu.Col, cu.Row)} statuses {string.Join(',', cu.StatusId)}" + Environment.NewLine);
        }
        // DUELDX_ABILITYTIP=<줄> 이면 플레이어 차례에 어빌리티 목록을 열고 그 줄의 설명 창을 띄운다(화면 밖 시험용 — 설명 문구).
        if (!_tipHookDone && int.TryParse(Environment.GetEnvironmentVariable("DUELDX_ABILITYTIP"), out int tipRow) && IsPlayerTurn && _routine == null && host.Tlk._talk == null)
        {
            _tipHookDone = true;
            _abilityMenu = true;
            _abilityTop = 0;
            _abilityPressed = tipRow;
            var (tx, ty) = UnitFoot(host._units[_turn]);
            host._mouse = (tx + 20, ty - 120);
        }
        // DUELDX_ITEMMENU=<줄> 이면 플레이어 차례에 아이템 창을 열고 마우스를 그 줄 위에 둔다(화면 밖 시험용 — 줄 강조).
        if (!_itemHookDone && int.TryParse(Environment.GetEnvironmentVariable("DUELDX_ITEMMENU"), out int itemRow) && IsPlayerTurn && _routine == null && host.Tlk._talk == null)
        {
            _itemHookDone = true;
            _itemMenu = true;
            var (ix, iy, _) = ItemMenuRect();
            host._mouse = (ix + 60, iy + 12 + itemRow * ItemRowH + 8);
        }
        if (_turnNo >= 1) OpenUnitInfoIfAsked();
        if (WorkHook == null || _workHookDone || _routine != null || host._units.Length == 0) return;
        if (host.Tlk._talk != null || _outcome.Length > 0) return;   // 대사가 끝나기를 기다린다
        if (_turnNo < 1) return;                            // 시작 사건(적이 나타나기 전)이 끝나기를 기다린다
        var parts = WorkHook.Split(':');
        // DUELDX_WORKBY=<Chr> 면 그 인물이 쓴다(없으면 첫 아군).
        int by = int.TryParse(Environment.GetEnvironmentVariable("DUELDX_WORKBY"), out int chrBy) ? chrBy : 0;
        // 「basic」 이면 그 인물의 기본 공격 work.
        if (parts[0] == "basic" && host._units.FirstOrDefault(u => u.Alive && u.OnField && u.IsAlly && (by == 0 || u.ChrCode == by))?.Data is { } bd)
            parts[0] = bd.BasicWorkId.ToString();
        if (!int.TryParse(parts[0], out int id) || Work(id) is not { } w) return;
        int caster = Array.FindIndex(host._units, u => u.Alive && u.OnField && u.IsAlly && (by == 0 || u.ChrCode == by));
        if (caster < 0) return;
        _workHookDone = true;
        var a = host._units[caster];
        // DUELDX_P1BUFF=<선택자,…> 면 파트1 판의 적 모두에게 그 강화(배리어 20 · 쉐도우 실드 22 …)를 99 동안 걸어 둔다 — 맞을 때의 막 번쩍임을 보려고.
        if (host._scene.IsPart1 && Environment.GetEnvironmentVariable("DUELDX_P1BUFF") is { Length: > 0 } forcedBuffs)
            foreach (var enemy in host._units.Where(u => u.Alive && u.OnField && !u.IsAlly))
                foreach (var sel in forcedBuffs.Split(','))
                    if (int.TryParse(sel, out int s))
                    {
                        if (!Part1.Buffs.TryGetValue(enemy, out var buffs)) Part1.Buffs[enemy] = buffs = [];
                        buffs[s] = 99;
                    }
        // 「<work>:near」 면 적 셋을 시전자 곁 칸으로 옮겨 둔다 — 자기 중심 범위기(나인 크루세이더)를 시험할 때 대상이 있게.
        // 「<work>:near:mid:<L|R|U|D>」 — 시전자를 맵 가운데로 옮기고 첫 적을 그 방향 두 칸 앞에 둔다(방향 가지를 시험할 때).
        if (parts.Length > 2 && parts[2] == "mid") a.WarpTo(host.Cols / 2, host.Rows / 2);
        var (hx, hy) = parts.Length > 3 ? parts[3] switch { "L" => (-1, 0), "U" => (0, -1), "D" => (0, 1), _ => (1, 0) } : (1, 0);
        if (parts.Length > 1 && parts[1] == "near")
        {
            (int C, int R)[] spots = parts.Length > 3
                ? [(a.Col + 2 * hx, a.Row + 2 * hy), (a.Col + 3 * hx + hy, a.Row + 3 * hy + hx), (a.Col + 4 * hx - hy, a.Row + 4 * hy - hx)]
                : [(a.Col + 2, a.Row), (a.Col, a.Row + 2), (a.Col + 1, a.Row - 2)];
            int k = 0;
            foreach (var enemy in host._units.Where(u => u.Alive && u.OnField && !u.IsAlly))
            {
                if (k >= spots.Length) break;
                var (c, r) = spots[k++];
                if (c < 0 || r < 0 || c >= host.Cols || r >= host.Rows) continue;
                enemy.WarpTo(c, r);
            }
        }
        // 「<work>:ally」 면 시전자 말고 가장 먼 아군을 대상으로 — 리콜처럼 아군에게 쓰는 기술을 시험할 때.
        int target = parts.Length > 1 && parts[1] == "ally"
            ? Array.IndexOf(host._units, host._units.Where(u => u.Alive && u.OnField && u.IsAlly && u != a).OrderByDescending(u => Math.Abs(u.Col - a.Col) + Math.Abs(u.Row - a.Row)).FirstOrDefault())
            : Array.FindIndex(host._units, u => u.Alive && u.OnField && !u.IsAlly);
        // 「<work>:<열>,<줄>[:<설 열>,<설 줄>]」 — 그 칸을 대상 번호 없이 겨눈다(맵 물체 · 빈 칸에 쏘는 시험, 사거리는 안 본다). 셋째 칸이 있으면 시전자를 먼저 그 칸에 세운다.
        if (parts.Length > 1 && parts[1].Split(',') is [var ac, var ar] && int.TryParse(ac, out int aimCol) && int.TryParse(ar, out int aimRow))
        {
            if (parts.Length > 2 && parts[2].Split(',') is [var sc, var sr] && int.TryParse(sc, out int standCol) && int.TryParse(sr, out int standRow))
                a.WarpTo(standCol, standRow);
            CenterOnCell(aimCol, aimRow);
            _routine = UseWorkRoutine(caster, w, -1, aimCol, aimRow, []);
            return;
        }
        // 자기 중심 기술은 게임처럼 대상 없이(−1) 제 칸에 쓴다(UseSelfCentredWork).
        if (w.SelfCentred) { _routine = UseWorkRoutine(caster, w, -1, a.Col, a.Row, []); return; }
        // 빈 칸을 겨누는 기술(방식 7 — 혼·오메가 스윙)은 그 적 너머의 빈 칸을 겨눈다(돌진 시험).
        if (w.TargetMode == 7 && target >= 0)
        {
            var t = host._units[target];
            int tc = t.Col + Math.Sign(t.Col - a.Col), tr = t.Row + Math.Sign(t.Row - a.Row);
            _routine = UseWorkRoutine(caster, w, -1, tc, tr, []);
            return;
        }
        // 「…:cell」 이 붙으면 사람이 칸을 누를 때처럼 대상 번호 없이(−1) 그 적의 칸을 겨눈다 — 범위로 대상을 고르는 길을 시험한다.
        int pick = parts.Contains("cell") ? -1 : target;
        _routine = UseWorkRoutine(caster, w, pick,
                                  target >= 0 ? host._units[target].Col : a.Col,
                                  target >= 0 ? host._units[target].Row : a.Row, []);
    }

    internal void ApplyPoseHook()
    {
        if (PoseHook == null || host._units.Length == 0) return;
        var parts = PoseHook.Split(':');
        if (parts.Length < 2 || !int.TryParse(parts[0], out int chr) || !int.TryParse(parts[1], out int action)) return;
        foreach (var u in host._units)
        {
            if (u.ChrCode != chr || !u.Alive) continue;
            if (parts.Length > 2) u.Facing = parts[2] switch { "R" => Facing.Right, "U" => Facing.Up, "D" => Facing.Down, _ => Facing.Left };
            if (u.Action < 0) PlayAction(u, action);
        }
    }

    internal void DrawGridLines()
    {
        // 칸마다 제 높이 자리에 네모를 친다 — 층이 다른 칸은 격자도 어긋나 절벽이 보인다.
        // 화면에 보이는 칸만 — 전에는 맵의 모든 칸에 네모를 쳐서 넓은 맵에서 격자를 켜면 한 틀에 몇 ms 가 들었다(menu-58).
        int c0 = Math.Max(0, host._camX / TileW - 1), c1 = Math.Min(host.Cols, (host._camX + host.ViewWidth) / TileW + 2);
        for (int row = 0; row < host.Rows; row++)
            for (int col = c0; col < c1; col++)
            {
                int top = host.CellTop(col, row);
                if (top > host._camY + host.ViewHeight || top + TileH + 1 < host._camY) continue;
                host.StrokeRect(col * TileW, top, TileW + 1, TileH + 1, GridLine);
            }
    }

    internal void DrawUnits()
    {
        var sprites = host._sprites;
        // 그림을 읽는 스레드가 <b>인물 배열을 통째로 갈아 끼운다</b>(그림 없는 인물을 빼면서) —
        // 그리는 동안 길이가 줄면 칸을 벗어난다. 한 벌을 붙잡아 놓고 그린다.
        var units = host._units;

        // 아래 줄 인물이 위 줄 인물을 가리도록 발 위치(y) 순서로 그린다.
        // 파트1 판은 원본 그리기 목록 차례(세계 y, 세계 z + 19 — 0x1001ad10)로 — 맵 물체의 깊이 층(Part1MapObjects)을 유닛 사이사이에 끼워 그린다.
        var p1 = host._scene.IsPart1 ? Part1Objects : null;
        // 파트2: 맵 덧그림(벽 · 기둥 · 덩굴 — ObtMap.ParseDepth)이 그보다 뒷줄 유닛을 가린다(버그 리포트 #102-3). 맵 물체 층은 없고 가림 · 반투명만 같은 장치로.
        var cover = p1 ?? (host.BoardIsMap ? Part1Objects : null);
        if (p1 == null) cover?.BeginCoverOnly();
        var order = (p1 == null ? Enumerable.Range(0, units.Length).OrderBy(i => units[i].Y)
                                : Enumerable.Range(0, units.Length).OrderBy(i => Part1UnitKey(units[i]))).ToArray();
        // 체력바는 그 인물 바로 뒤에 그려 앞줄 인물이 덮게 한다(플레이어 제보 fa-80) — 앞 인물 그림과 겹치면 글도 판에 써서 함께 가려지게.
        var bodies = host._showGauges ? new (int X, int Y, int W, int H)?[units.Length] : null;
        if (bodies != null)
            for (int k = 0; k < units.Length; k++)
                if (units[k].Alive && units[k].OnField && sprites.TryGetValue(units[k].ChrCode, out var sp))
                {
                    var f = sp.FrameFor(units[k]);
                    var (bx, by) = UnitFoot(units[k]);
                    bodies[k] = (bx + f.X, by + f.Y, f.W, f.H);
                }
        // 파트1: 유닛보다 앞인 맵 띠(기둥 · 벽 · 건물)가 유닛을 가린다 — 원본 그리기 목록 그대로 불투명하게(Part1MapObjects.QueueMapCover, 버그 리포트 #64-1).
        if (cover != null)
        {
            var covered = new List<(int X, int Y, int W, int H, long Key)>();
            foreach (var u in units)
                if (u.Alive && u.OnField && sprites.TryGetValue(u.ChrCode, out var sp))
                {
                    var f = sp.FrameFor(u);
                    var (bx, by) = UnitFoot(u);
                    // 자리 키(1픽셀 떨림)와 딸린 층이 조금 삐져나와도 덮이게 4점 넉넉히.
                    covered.Add((bx + f.X - 4, by + f.Y - 4, f.W + 8, f.H + 8, CoverKey(u)));
                    // 체력바 · 레벨 동그라미 · 딱지도 같은 깊이로 가려지게(사용자 요청 fa-84) — 막대는 발밑이라 몸 네모 밖이다.
                    if (host._showGauges) { var g = GaugeRect(u); covered.Add((g.X, g.Y, g.W, g.H, CoverKey(u))); }
                }
            cover.QueueMapCover(covered);
            cover.GhostFrame(host._scene.IsPart1 ? host._part1CoverGhost : host._coverGhost);
        }
        host.Part1Ab.BeginGround();   // 땅에 깔린 기술 그림(천지파열무의 금 따위)도 유닛 사이에 깊이 차례로 — 버그 리포트 #84
        _gaugeLayerText.Clear();
        for (int at = 0; at < order.Length; at++)
        {
            int i = order[at];
            var unit = units[i];
            if (!unit.Alive || !unit.OnField) continue;
            DrawDepthUntil(cover, CoverKey(unit));
            var (footX, footY) = UnitFoot(unit);
            int headY = footY - TileH;

            // 몸 · 딸린 층 · 체력바를 그리는 앞뒤로 판을 떠 둔다(Part1MapObjects.UnitBegin) — 앞 맵 띠는 유닛 픽셀 자리에만 다시 찍고(버그 리포트 #68),
            // 가려진 캐릭터 반투명(모드, fa-84)이면 그 픽셀을 비쳐 그린다.
            if (cover != null && sprites.TryGetValue(unit.ChrCode, out var gs))
            {
                var gf = gs.FrameFor(unit);
                int gx0 = footX + gf.X - 24, gy0 = footY + gf.Y - 24, gx1 = footX + gf.X + gf.W + 24, gy1 = footY + gf.Y + gf.H + 24;
                if (bodies != null) { var g = GaugeRect(unit); gx0 = Math.Min(gx0, g.X); gy0 = Math.Min(gy0, g.Y); gx1 = Math.Max(gx1, g.X + g.W); gy1 = Math.Max(gy1, g.Y + g.H); }
                cover.UnitBegin(gx0, gy0, gx1 - gx0, gy1 - gy0, CoverKey(unit));
            }
            if (sprites.TryGetValue(unit.ChrCode, out var sprite))
            {
                var frame = sprite.FrameFor(unit);
                // 맞을 때의 흰 번쩍임(물들이기 키)과 1픽셀 떨림(자리 키)은 모션 자료에 들어 있다(분석-전투 fg-10).
                var (clip, tick) = sprite.CurrentClip(unit);
                var tint = clip?.TintAt(tick);
                var (ox, oy) = clip?.OffsetAt(tick) ?? (0, 0);
                // 몸 그림도 모션표의 섞기 키(종류 3)를 따른다 — 17 이면 더하기. 장교(Obs 0165·0863)는 걸을 때 몸이 빛 공으로 바뀌는데,
                // 불투명으로 찍어 공 둘레의 검은 부분이 원판처럼 남았다(사용자 보고, Btl 0256). 딸린 층·필드 소품은 이미 이렇게 그린다.
                // 1~7 은 비침(4k/31) — 베라모드(Obs 0507)는 칼을 휘두르는 동안(모션 9~11) 몸이 키 1 로 거의 사라졌다가 2~7 로 다시 나타난다(사용자 보고 fa-66).
                int bodyKey = clip?.BlendAt(tick) ?? 0;
                bool additive = bodyKey == 17;
                // 파트1: 지금 차례인 유닛(편 가리지 않음)에 주황↔노랑 1픽셀 테두리를 몸 뒤에(Part1TurnOutline, 0x10034bd9~) — 모드 > 일반, 기본 끔.
                if (i == _turn && host._part1TurnOutline && host._scene.IsPart1 && unit.Fade > 0)
                    Part1TurnOutline.Draw(host, frame, footX + frame.X + ox, footY + frame.Y + oy, (int)(host._lastTime * TicksPerSecond));
                // 파트1 그림의 키(9 더하기 · 13 비침 · 18 · 19 물들이기 …)는 원본 색표로(Part1Blend).
                // 파트1 온도 물들이기(0x10034a07~) — 맞을 때의 물들이기(+0x4c)가 없을 때만: 0 아래 푸른빛(29) · 160 넘으면 주황빛(28)(Part1MapObjects.TemperatureTint).
                var bodyPlan = Part1Blend.PlanOf(bodyKey);
                if (p1 != null && tint == null && bodyPlan is null or { Copy: true } && p1.TemperatureTint(unit) is { } heatPlan) bodyPlan = heatPlan;
                host.BlitMasked(frame.Px, frame.W, frame.H, footX + frame.X + ox, footY + frame.Y + oy, tint, BattleScene.StatusTintOf(unit), unit.Fade * BlendFade(bodyKey), additive,
                                bodyPlan);
                headY = footY + frame.Y;
                DrawUnitLayers(clip, tick, footX + ox, footY + oy, unit.Facing == Facing.Right, unit.Fade, loop: unit.Loops);
            }
            // 차례 표시는 TP 가 찬(차례 깃발이 선) <b>모든</b> 유닛에게 — 지금 움직이는 유닛은 행동 동안 숨긴다(0x100d1f70: +0xff && 상태≠22).
            bool acting = i == _turn && !(IsPlayerTurn && !unit.IsBusy);
            // 체력바를 차례 표시보다 먼저 — 반투명 모드가 떠 두는 것은 몸 · 체력바까지(차례 표시는 머리 위 표시라 뜨지 않는다). 둘은 겹치지 않는다(발밑 · 머리 위).
            // 체력바는 몸과 따로 적는다 — 발밑이라 앞줄 바닥 · 낭떠러지가 아니라 솟은 띠(기둥 · 벽)만 덮는다(Part1MapObjects.GaugeMinLevel).
            cover?.UnitMid();
            if (bodies != null) DrawGaugeInOrder(unit, order, at, bodies, cover);
            cover?.UnitEnd();
            if (unit.HasTurn && !acting && _outcome.Length == 0) DrawTurnMarker(unit, footX, headY, selected: i == host._selected);
        }
        DrawDepthUntil(cover, long.MaxValue);
        cover?.Flush();
    }

    /// <summary>
    /// 가림에 쓰는 유닛 깊이 열쇠 — 파트1 은 <see cref="Part1UnitKey"/>, 파트2 는 컷 끝을 안 더한 (40·줄 + 20, 20·높이 + 19).
    /// 파트2 는 그리는 차례가 발 y 순서라 열쇠도 y 순서를 지키게 컷 끝을 안 더한다 — 덧그림은 줄·40 에 놓이므로 「유닛보다 아랫줄 덧그림이 가린다」로 동작한다.
    /// </summary>
    private long CoverKey(UnitState unit) => host._scene.IsPart1 ? Part1UnitKey(unit) : Part1UnitGroundKey(unit);

    /// <summary>
    /// 깊이 열쇠가 <paramref name="key"/> 보다 뒤인 물체 층(<see cref="Part1MapObjects.DrawUntil"/>)과 땅에 깔린 기술 그림(<see cref="Part1Skill.DrawGroundUntil"/>)을
    /// 둘의 깊이 차례를 섞어 그린다 — 원본은 둘 다 한 그리기 목록에서 정렬된다(<c>0x1001ad10</c>). 같은 깊이면 물체 층이 먼저.
    /// </summary>
    private void DrawDepthUntil(Part1MapObjects? p1, long key)
    {
        var fx = host.Part1Ab;
        while (true)
        {
            long g = fx.NextGroundKey, o = p1?.NextKey ?? long.MaxValue;
            if (Math.Min(g, o) >= key) break;
            if (o <= g) p1!.DrawUntil(g == long.MaxValue ? key : Math.Min(g + 1, key));
            else fx.DrawGroundUntil(Math.Min(o, key));
        }
    }

    /// <summary>
    /// 그 인물의 체력바를 지금(그 인물 바로 뒤에) 판에 그린다. 뒤에 그릴 인물의 그림과 겹치면 글도 판에(같이 가려진다),
    /// 아니면 글은 나중에 새 UI 층에 또렷하게(<see cref="DrawGauges"/>).
    /// </summary>
    private void DrawGaugeInOrder(UnitState unit, int[] order, int at, (int X, int Y, int W, int H)?[] bodies, Part1MapObjects? p1)
    {
        var g = GaugeRect(unit);
        bool covered = false;
        for (int k = at + 1; k < order.Length && !covered; k++)
            if (bodies[order[k]] is { } b && b.X < g.X + g.W && g.X < b.X + b.W && b.Y < g.Y + g.H && g.Y < b.Y + b.H) covered = true;
        // 파트1: 앞의 기둥 · 벽 · 맵 물체가 막대를 덮으면 글(레벨 숫자 · 딱지)도 판에 — 새 UI 층에 쓰면 막대는 가려지고 숫자만 구조물 위에 떴다(fa-84).
        if (!covered && p1 != null) covered = p1.CoveredAhead(g.X, g.Y, g.W, g.H, CoverKey(unit));
        // 상태 창이 떠 있으면 막대 글도 판에 — 파트1 곁 패널(Part1StatusPanel)은 판에 그려, 층에 쓴 레벨 숫자가 패널 위로 비쳤다(버그 리포트 #128).
        bool board = covered || !host._hiResUi || host.BattleCovered || host._statusUnit >= 0;
        DrawGauge(unit, shapes: true, text: board, boardText: board);
        if (!board) _gaugeLayerText.Add(unit);
    }

    /// <summary>
    /// 파트1 유닛의 깊이 열쇠 — 칸 사이를 걷는 중이면 그 사이 줄 · 높이(<see cref="Part1MapObjects.UnitKey"/>), 세계 y 에 지금 컷의 아래 끝을 더한다.
    /// 원본 유닛은 모션을 걸 때마다(vt+0x68 <c>0x100981d0</c>) 깊이 칸 <c>+0x65</c> = 1 이라, 깊이 y(vt+0x70 <c>0x10097f70</c>) = 세계 y + (컷 높이 <c>+2</c> + 컷 y <c>+6</c>)·40/32 —
    /// 곧 그림의 아래 끝이다. 사람은 발이 그림 끝이라 거의 0 이지만, 3×3 전차 · 마장기는 그림이 한 줄 아래까지 내려와 앞줄로 정렬된다.
    /// 전에는 세계 y 만 써서 앞줄 바닥 띠(QueueMapCover)가 전차 아래쪽을 덮어 잘려 보였다(버그 리포트 #88).
    /// </summary>
    internal long Part1UnitKey(UnitState unit) =>
        Part1MapObjects.UnitKey(unit.Y, StampedHeightAt(unit.X, unit.Y), host._sprites.TryGetValue(unit.ChrCode, out var sp) ? sp.FrameFor(unit) is var f ? (f.Y + f.H) * 40 / 32 : 0 : 0);

    /// <summary>파트1 유닛이 선 땅의 깊이 열쇠(컷 끝을 안 더한 세계 y · 유닛 z) — 깊이 칸 0 인 이펙트가 유닛 (x, y) 에 놓일 때(<see cref="Part1Skill"/> GroundOf).</summary>
    internal long Part1UnitGroundKey(UnitState unit) => Part1MapObjects.UnitKey(unit.Y, StampedHeightAt(unit.X, unit.Y));

    /// <summary>
    /// 물체까지 찍은 걷기 높이(<see cref="WalkHeightAt"/>)를 네 이웃 칸으로 섞은 값 — 파트1 유닛이 서는 높이. 원본은 물체가 판 높이를 덮어써서(<c>0x100996e0</c>)
    /// 통 · 상자 위에 선 유닛은 그만큼 높이 선다. 파트2 는 맵 높이 그대로(<see cref="GameWindow.HeightPxAt"/>).
    /// </summary>
    private double StampedHeightAt(double x, double y)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        double H(int c, int r, double w) => w == 0 ? 0 : WalkHeightAt(c, r) * w;
        return H(x0, y0, (1 - fx) * (1 - fy)) + H(x0 + 1, y0, fx * (1 - fy)) + H(x0, y0 + 1, (1 - fx) * fy) + H(x0 + 1, y0 + 1, fx * fy);
    }

    /// <summary>차례 표시 그림 — Obs 0163(0x100d1de0 → 0x100e5310(Obs 0xa3, 모션)).</summary>
    internal const int TurnMarkerObs = 163;

    /// <summary>고른 인물의 차례 표시 색(금색).</summary>
    static readonly (uint R, uint G, uint B) SelectedMarker = (0xFF, 0xE0, 0x40);

    /// <summary>
    /// TP 가 찬 유닛 머리 위의 역삼각형(0x1006da40 → 0x10074320 이 붙이는 표시 객체). 모션 = (AI 편 ? 2 : 0) + (군단 부하 ? 1 : 0):
    /// 0 사람 편 연보라 · 1 사람 편 부하(작은 것) · 2 AI 편 주황 · 3 AI 편 부하. 모션마다 15틱에 4픽셀 까딱인다.
    /// 그림이 없으면 예전처럼 코드로 연보라 삼각형을 그린다.
    /// 지금 고른 인물(<paramref name="selected"/>)은 금색으로 물들인다 — 원본에는 없는 구분이다(사용자 요청: 차례가 여럿이면 누가 골라졌는지 안 보였다).
    /// </summary>
    internal void DrawTurnMarker(UnitState unit, int x, int headY, bool selected = false)
    {
        // 편은 0x10074250(그 부대가 AI 인가)으로 — 자동 진행(AutoPlay)이어도 사람 편은 연보라.
        // 파트1 용병은 편 3 으로 세워 AI 가 움직이지만(part1 용병 AI) 내 인물에게 딸린 내 병사다 — 사람 편 색으로(버그 리포트 #31: 주황이 적 표시로 보였다).
        bool human = unit.PlayerControlled || (unit.IsAlly && !host._allyAi) || _part1Mercs.Contains(unit);
        int motion = (human ? 0 : 2) + (unit.LeaderIndex >= 0 ? 1 : 0);
        int tick = (int)(host._lastTime * TicksPerSecond);
        if (selected && host.UiFor(TurnMarkerObs)?.FrameAt(motion, tick, true, false) is { } f)
        {
            // 그림의 밝기(가장 밝은 채널)는 살리고 색만 바꾼다 — 어두운 테두리는 그대로 어둡게 남는다.
            for (int yy = 0; yy < f.H; yy++)
                for (int xx = 0; xx < f.W; xx++)
                {
                    uint c = f.Px[yy * f.W + xx];
                    if ((c & 0xFF000000) == 0) continue;
                    uint lum = Math.Max(c >> 16 & 0xFF, Math.Max(c >> 8 & 0xFF, c & 0xFF));
                    host.SetPixel(x + f.X + xx, headY + f.Y + yy,
                        0xFF000000 | SelectedMarker.R * lum / 255 << 16 | SelectedMarker.G * lum / 255 << 8 | SelectedMarker.B * lum / 255);
                }
            return;
        }
        if (host.DrawUi(TurnMarkerObs, motion, tick, x, headY, GameWindow.UiBlend.Alpha)) return;
        const int W = 13, H = 9, Gap = 4;
        uint alpha = (uint)(150 + 105 * (0.5 + 0.5 * Math.Sin(host._lastTime * Math.PI * 2 * 1.5)));
        uint fill = alpha << 24 | (selected ? 0xFFE040u : 0xE0D8FF), edge = alpha << 24 | (selected ? 0x806010u : 0x6050A0);
        int top = headY - Gap - H;
        for (int row = 0; row < H; row++)
        {
            int half = (W / 2) * (H - 1 - row) / (H - 1);
            for (int dx = -half; dx <= half; dx++)
                host.SetPixel(x + dx, top + row, dx == -half || dx == half || row == 0 ? edge : fill);
        }
    }

    /// <summary>
    /// 길을 따라 나는 중인 유닛의 높이 — 앞뒤 네 칸까지의 땅 높이 평균(길의 두 끝에서는 그 칸 높이). 나는 중이 아니면 null.
    /// 땅 높이를 그대로 타면 절벽을 넘을 때 앞으로 가면서 화면에서는 뒤로 튀었다(버그 리포트 #206).
    /// </summary>
    private double? FlightHeight(UnitState unit)
    {
        if (unit.FlightCells is not { } cells || !(unit.IsMoving || unit.Path.Count > 0)) return null;
        double at = unit.FlightPosition, reach = Math.Min(4, Math.Min(at, cells.Count - 1 - at));
        double sum = 0;
        for (int k = -4; k <= 4; k++)
        {
            double s = Math.Clamp(at + reach * k / 4, 0, cells.Count - 1);
            int i = Math.Min((int)s, cells.Count - 2);
            var (a, b) = (cells[i], cells[i + 1]);
            sum += StampedHeightAt(a.Col + (b.Col - a.Col) * (s - i), a.Row + (b.Row - a.Row) * (s - i));
        }
        return sum / 9;
    }

    /// <summary>인물 발 자리(판 픽셀) — 걷는 중이면 두 칸 사이.</summary>
    internal (int X, int Y) UnitFoot(UnitState unit) =>
        ((int)(unit.X * TileW) + TileW / 2 + (int)unit.EntryX + (int)unit.Shift.X,
         GridTop + host.BoardPad + (int)(unit.Y * TileH) + TileH / 2
         - (int)Math.Round(host._scene.IsPart1 && host.BoardIsMap ? HeightStep * (FlightHeight(unit) ?? StampedHeightAt(unit.X, unit.Y)) : host.HeightPxAt(unit.X, unit.Y))
         + (int)unit.EntryY + (int)unit.Shift.Y);
}
