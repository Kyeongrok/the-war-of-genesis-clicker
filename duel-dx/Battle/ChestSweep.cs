using DuelDx.Native;
namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 상자먹기 — 적이 없고 안 연 상자만 남은 파트1 판에서, 내 인물들이 제 차례마다 상자로 걸어가 연다. 원본에 없는 편의 기능이다(사용자 요청 fa-98).
/// 왼쪽 단추(미니맵 · 상자 목록 아래, 차례 목록 위)를 누르면 안내 창이 뜨고, 「시작」 하면 돈다. Esc 나 같은 단추로 멈춘다.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>규칙은 손으로 할 때와 같다 — 걷기 비용 · 여는 TP 80 · 차례 순서 그대로, 상자 옆에 서서 연다(<see cref="Part1MapObjects.SweepOpen"/>). 남은 차례는 쉰다.</item>
/// <item>나누기 — 「잠긴상자열기」(63)를 가진 인물에게 잠긴 상자를 먼저 가까운 짝부터 맡기고, 나머지 상자를 나머지 인물에게 맡긴다. 맡은 것이 없으면 쉰다.</item>
/// <item>닫힌 문 때문에 못 가는 상자가 있으면 닿는 문을 먼저 연다.</item>
/// <item>서면 전투가 끝나는 칸(「사각형 안에 있나」 사건 — 암흑성 2F 의 계단 따위)에는 멈춰 서지 않는다. 지나가기만 하는 것은 사건을 안 부른다.</item>
/// <item>같은 상자로 세 차례 동안 가까워지지 못하면 그 인물은 그 상자를 포기한다(끝없이 돌지 않게).</item>
/// </list>
/// </remarks>
internal sealed class ChestSweep(GameWindow host)
{
    private const int ButtonW = 138, ButtonH = 22, WindowW = 380, LineH = 17, FarTp = 1_000_000, StaleTurns = 3;

    /// <summary>자동 진행 중 얻은 것 창이 떠 있는 틱(보통 120) — 상자마다 4초씩 멈추지 않게.</summary>
    internal const int SpoilTicks = 30;

    /// <summary>창 — 안내(시작 · 취소) 또는 결과(확인).</summary>
    private sealed record Window(string Title, List<(string Text, uint Color)> Lines, bool Ask);

    private Window? _window;
    private (int X, int Y, int W, int H)? _button, _ok, _cancel;

    /// <summary>돌고 있나.</summary>
    internal bool Running { get; private set; }

    /// <summary>돌고 있거나 창이 떠 있나 — 판 누르기를 막는다.</summary>
    internal bool Busy => Running || _window != null;

    private object? _board;                 // 시작한 판의 유닛 배열 — 불러오기 · RESTART 로 바뀌면 그만둔다
    private int _startLeft;
    private double _nextAt;
    private int _seenTurn = -1;             // 이미 거리를 재 둔 차례(_turnNo)
    private bool _walked;                   // 이번 차례에 상자 쪽으로 걸었나 — 다 서면 쉰다
    private readonly List<string> _got = [];
    private readonly Dictionary<(UnitState, object), (int Best, int Stale)> _progress = [];

    // ── 켜고 끄기 ────────────────────────────────────────────────────────────

    private List<Part1MapObjects.SweepTarget> Left() => [.. host.Btl.Part1Objects.SweepTargets().Where(t => !t.Door)];

    private bool FoesLeft => host._units.Any(u => u.Alive && u.OnField && !u.IsAlly);

    /// <summary>단추를 보일 때 — 파트1 전투, 판에 선 적이 없고, 안 연 상자가 있다.</summary>
    private bool Offered => host._battleLoaded && host._scene.IsPart1 && host._units.Length > 0 && !FoesLeft && host.Btl.Part1Objects.HasClosedChest;

    private void Ask()
    {
        var plan = MakePlan();
        var left = Left();
        var lines = new List<(string, uint)>
        {
            ($"남은 상자 {left.Count}개를 차례마다 걸어가서 엽니다.", White),
            ("중간에 멈추려면 Esc 키를 누르세요.", 0xFFFFE070),
        };
        int locked = left.Count(t => t.Locked);
        if (locked > 0)
        {
            var keys = Mine().Where(u => host.Btl.Part1Objects.CanUnlock(u)).Select(Name).ToList();
            lines.Add(keys.Count > 0 ? ($"잠긴 상자 {locked}개: {string.Join(", ", keys)} 우선", White)
                                     : ($"잠긴 상자 {locked}개: 여는 인물이 없습니다", 0xFFFF9060));
        }
        AddBlocked(lines, plan);
        _window = new("상자먹기", lines, plan.Jobs.Count > 0);
    }

    private void Start()
    {
        _window = null;
        Running = true;
        _board = host._units;
        _startLeft = Left().Count;
        _seenTurn = -1;
        _walked = false;
        _got.Clear();
        _progress.Clear();
        var btl = host.Btl;
        if (btl.IsPlayerTurn) btl.CancelTargeting(refund: true);
        btl._ringUnit = -1;
        btl._heldMoveKeys.Clear();
        Log($"start left {_startLeft}");
    }

    /// <summary>그만두고 결과 창을 띄운다.</summary>
    private void Stop(string why)
    {
        Running = false;
        var left = Left();
        var lines = new List<(string, uint)> { (why, 0xFFFFE070), ($"연 상자 {_startLeft - left.Count}개 · 남은 상자 {left.Count}개", White) };
        if (_got.Count > 0)
            foreach (string line in Wrap("얻은 것: " + string.Join(", ", _got.GroupBy(g => g).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key)))) lines.Add((line, 0xFF90D0FF));
        AddBlocked(lines, MakePlan());
        _window = new("상자먹기", lines, false);
        Log($"stop '{why}' left {left.Count} got {_got.Count}");
    }

    private void AddBlocked(List<(string, uint)> lines, Plan plan)
    {
        if (plan.Blocked.Count == 0) return;
        lines.Add(($"접근 못하는 상자 {plan.Blocked.Count}개", 0xFFFF9060));
        foreach (var (t, why) in plan.Blocked.Take(8)) lines.Add(($"  ({t.Col},{t.Row}) {why}", 0xFFFF9060));
        if (plan.Blocked.Count > 8) lines.Add(($"  … 그 밖에 {plan.Blocked.Count - 8}개", 0xFFFF9060));
    }

    /// <summary>상자에서 얻은 것을 적어 둔다(<see cref="Part1MapObjects"/> 가 열 때).</summary>
    internal void Note(string what) { if (Running) _got.Add(what); }

    // ── 누구에게 무엇을 ──────────────────────────────────────────────────────

    /// <param name="Jobs">인물 → 맡은 상자(문).</param>
    /// <param name="Blocked">아무도 못 가는 상자와 까닭.</param>
    private sealed record Plan(Dictionary<UnitState, Part1MapObjects.SweepTarget> Jobs, List<(Part1MapObjects.SweepTarget Target, string Why)> Blocked);

    private IEnumerable<UnitState> Mine() => host._units.Where(u => u is { Alive: true, OnField: true, LeaderIndex: < 0 } && host.Btl.IsMine(u) && u.PlayerControlled);

    private Plan MakePlan()
    {
        var objects = host.Btl.Part1Objects;
        var people = Mine().ToList();
        var targets = objects.SweepTargets();
        var ranges = people.ToDictionary(u => u, u => Safe(host.Btl.ComputeRange(u, tp: FarTp)));
        var costs = new Dictionary<(UnitState, object), int>();
        foreach (var u in people)
            if (ranges[u] is { } range)
                foreach (var t in targets)
                    if (objects.SweepCost(u, t, range) is { } cost && !GaveUp(u, t)) costs[(u, t.Key)] = cost;

        var blocked = new List<(Part1MapObjects.SweepTarget, string)>();
        bool door = false;
        foreach (var t in targets.Where(t => !t.Door && !people.Any(u => costs.ContainsKey((u, t.Key)))))
        {
            var able = people.Where(u => objects.CanSweep(u, t)).ToList();
            if (able.Count == 0) { blocked.Add((t, "잠김 — 열 수 있는 인물이 없음")); continue; }
            door = true;
            // 전투가 끝나는 칸을 빼지 않고 재면 갈 수 있나 — 까닭을 가른다.
            bool exit = able.Any(u => host.Btl.ComputeRange(u, tp: FarTp) is { } open && objects.SweepCost(u, t, open) != null) && !able.Any(u => GaveUp(u, t));
            blocked.Add((t, exit ? "그 앞에 서면 전투가 끝남" : able.Any(u => GaveUp(u, t)) ? "길이 막혀 다가가지 못함" : "갈 수 있는 길이 없음"));
        }

        var jobs = new Dictionary<UnitState, Part1MapObjects.SweepTarget>();
        var taken = new HashSet<object>();
        // 얼거나 잠든 인물에게는 맡기지 않는다 — 풀리면 다시 센다.
        void Deal(Func<UnitState, bool> who, Func<Part1MapObjects.SweepTarget, bool> what)
        {
            foreach (var (u, t, _) in people.Where(who).SelectMany(u => targets.Where(what).Where(t => costs.ContainsKey((u, t.Key))).Select(t => (u, t, Cost: costs[(u, t.Key)]))).OrderBy(p => p.Cost))
                if (!jobs.ContainsKey(u) && taken.Add(t.Key)) jobs[u] = t;
        }
        Deal(_ => true, t => !t.Door && t.Locked);          // 잠긴 상자는 여는 인물만 비용이 있다
        if (door) Deal(_ => true, t => t.Door);
        Deal(_ => true, t => !t.Door);
        return new(jobs, blocked);
    }

    private bool GaveUp(UnitState u, Part1MapObjects.SweepTarget t) => _progress.TryGetValue((u, t.Key), out var p) && p.Stale >= StaleTurns;

    /// <summary>서면 전투가 끝나는 칸을 뺀 이동 영역.</summary>
    private BattleScene.MoveRange? Safe(BattleScene.MoveRange? range)
    {
        if (range == null) return null;
        var exits = host.Btl.ExitRects();
        if (exits.Count == 0) return range;
        var cost = (int[])range.Cost.Clone();
        for (int i = 0; i < cost.Length; i++)
        {
            int col = i % range.Width, row = i / range.Width;
            if (exits.Any(r => col >= r.X1 && col <= r.X2 && row >= r.Y1 && row <= r.Y2)) cost[i] = int.MaxValue;
        }
        return new(cost, range.Prev, range.Red) { Width = range.Width };
    }

    // ── 진행 ────────────────────────────────────────────────────────────────

    /// <summary>매 틀 — 내 차례이고 판이 한가하면 한 걸음 나아간다.</summary>
    internal void Update()
    {
        if (_window != null && !host._battleLoaded) _window = null;
        if (!Running) return;
        var btl = host.Btl;
        if (!ReferenceEquals(_board, host._units) || !host._battleLoaded || btl._outcome.Length > 0) { Running = false; return; }
        if (_window != null || !host.MiniMap.HudVisible || btl.LevelUpOpen) return;
        if (FoesLeft) { Stop("적이 나타나 멈췄습니다."); return; }
        if (!btl.IsPlayerTurn || btl._autoSaveFor >= 0 || btl.CameraBusy || btl.Part1Objects.TouchPending || host._lastTime < _nextAt) return;
        var u = host._units[btl._turn];
        if (u.IsBusy) return;
        _nextAt = host._lastTime + 0.25;    // 눈으로 따라갈 틈

        bool fresh = _seenTurn != btl._turnNo;
        if (fresh) { _seenTurn = btl._turnNo; _walked = false; }
        if (Left().Count == 0) { Stop("상자를 모두 열었습니다."); return; }
        if (_walked) { btl.Rest(btl._turn); return; }

        var plan = MakePlan();
        if (plan.Jobs.Count == 0) { Stop("더 열 수 있는 상자가 없습니다."); return; }
        if (!plan.Jobs.TryGetValue(u, out var job)) { btl.Rest(btl._turn); return; }

        var objects = btl.Part1Objects;
        var near = Safe(btl.ComputeRange(u));
        if (near != null && objects.SweepOpen(u, job, near)) { _walked = false; Log($"open {u.ChrCode} ({u.Col},{u.Row}) → ({job.Col},{job.Row}){(job.Locked ? " 잠김" : "")}{(job.Door ? " 문" : "")}"); return; }

        // 한 차례에 못 닿는다 — 거기까지의 길에서 이번 차례에 설 수 있는 가장 먼 칸으로.
        var far = Safe(btl.ComputeRange(u, tp: FarTp));
        if (fresh && far != null && objects.SweepCost(u, job, far) is { } left)
        {
            var (best, stale) = _progress.GetValueOrDefault((u, job.Key), (int.MaxValue, 0));
            _progress[(u, job.Key)] = left < best ? (left, 0) : (best, stale + 1);
        }
        var path = near == null || far == null ? null : objects.SweepPath(u, job, far);
        for (int i = (path?.Count ?? 0) - 1; i >= 0; i--)
        {
            int cell = path![i].Row * host.Cols + path[i].Col;
            if (!near!.CanReach(cell) || btl.PathWithin(near, u.Col, u.Row, cell) is not { Count: > 0 } steps) continue;
            foreach (var step in steps) u.Path.Enqueue(step);
            _walked = true;
            Log($"walk {u.ChrCode} ({u.Col},{u.Row}) → ({path[i].Col},{path[i].Row}) for ({job.Col},{job.Row})");
            return;
        }
        btl.Rest(btl._turn);
    }

    // ── 누르기 ──────────────────────────────────────────────────────────────

    private static bool In((int X, int Y, int W, int H)? box, int x, int y) => box is var (bx, by, w, h) && x >= bx && x < bx + w && y >= by && y < by + h;

    /// <summary>단추 위이거나 창이 떠 있나 — 끌기 · 가장자리 스크롤이 비킨다.</summary>
    internal bool Contains(int bx, int by) => _window != null || In(_button, bx, by);

    /// <summary>창 · 단추를 눌렀으면 true. 창이 떠 있으면 밖을 눌러도 먹는다.</summary>
    internal bool OnClick(int bx, int by)
    {
        if (_window != null)
        {
            if (In(_ok, bx, by)) Confirm();
            else if (In(_cancel, bx, by)) _window = null;
            return true;
        }
        if (!In(_button, bx, by)) return false;
        if (Running) Stop("상자먹기를 멈췄습니다."); else Ask();
        return true;
    }

    private void Confirm() { if (_window is { Ask: true }) Start(); else _window = null; }

    /// <summary>도는 동안 판을 누르면 — 먹고 멈추는 법을 알린다(대사 · 고르기 창 · 얻은 것 창은 그대로 받게 false).</summary>
    internal bool SwallowsClick()
    {
        if (!Running || !host.MiniMap.HudVisible) return false;
        host.Toast("상자먹기 중입니다 — Esc 로 멈춥니다");
        return true;
    }

    /// <summary>키 — 창이면 Enter · Space 확인 / Esc 닫기, 도는 동안은 Esc 로 멈추고 나머지는 먹는다.</summary>
    internal bool OnKey(int key)
    {
        if (_window != null)
        {
            if (key is Win32.VK_RETURN or Win32.VK_SPACE) Confirm();
            else if (key == Win32.VK_ESCAPE) _window = null;
            return true;
        }
        if (!Running || !(host.MiniMap.HudVisible || host.Btl.LevelUpOpen)) return false;
        if (key == Win32.VK_ESCAPE)
        {
            if (host.Btl.LevelUpOpen) host.Btl.CloseLevelUp();
            Stop("상자먹기를 멈췄습니다.");
        }
        return true;
    }

    // ── 그리기 ──────────────────────────────────────────────────────────────

    /// <summary>차례 목록을 이만큼 아래로 — 단추가 안 떠 있으면 0.</summary>
    internal int StackHeight => _button is { } b ? b.H + 6 : 0;

    internal void DrawButton()
    {
        _button = null;
        if (!host.MiniMap.HudVisible || !(Running || Offered)) return;
        int x = host._camX + 4, y = host._camY + (host._showStatusBar ? GridTop + 1 : 5) + host.MiniMap.StackHeight + host.Btl.ChestListHeight;
        _button = (x, y, ButtonW, ButtonH);
        bool over = _window == null && In(_button, host._mouse.X, host._mouse.Y);
        host.UiFill(x, y, ButtonW, ButtonH, Running ? (over ? 0xFFB04030 : 0xFF803028) : over ? 0xFF3A62B8 : 0xFF2A4A8A);
        host.UiStroke(x, y, ButtonW, ButtonH, 0xFFB0B8E0);
        string text = Running ? $"멈추기 (Esc)  {_startLeft - Left().Count}/{_startLeft}" : "상자먹기";
        var (w, h) = (host.UiGetText(text, White, 12).W, host.UiGetText(text, White, 12).H);
        host.UiText(text, x + (ButtonW - w) / 2, y + (ButtonH - h) / 2, White, 12);
    }

    internal void DrawWindow()
    {
        _ok = _cancel = null;
        if (_window is not { } win) return;
        int h = 14 + win.Lines.Count * LineH + 40;
        int x = host._camX + (host.ViewWidth - WindowW) / 2, y = host._camY + (host.ViewHeight - h) / 2 + 12;
        host.UiFrame(x, y, WindowW, h, win.Title);
        for (int i = 0; i < win.Lines.Count; i++) host.UiText(win.Lines[i].Text, x + 18, y + 12 + i * LineH, win.Lines[i].Color, 12);
        int by = y + h - 32;
        if (win.Ask)
        {
            Button("시작 (Enter)", x + WindowW / 2 - 118, by, out _ok);
            Button("취소 (Esc)", x + WindowW / 2 + 8, by, out _cancel);
        }
        else Button("확인", x + WindowW / 2 - 55, by, out _ok);
    }

    private void Button(string text, int x, int y, out (int X, int Y, int W, int H)? box)
    {
        box = (x, y, 110, 22);
        host.UiFill(x, y, 110, 22, In(box, host._mouse.X, host._mouse.Y) ? 0xFF3A62B8 : 0xFF2A4A8A);
        host.UiStroke(x, y, 110, 22, 0xFFB0B8E0);
        var (w, h) = (host.UiGetText(text, White, 12).W, host.UiGetText(text, White, 12).H);
        host.UiText(text, x + (110 - w) / 2, y + (22 - h) / 2, White, 12);
    }

    /// <summary>창 폭에 맞춰 쉼표에서 줄을 나눈다.</summary>
    private List<string> Wrap(string text)
    {
        var lines = new List<string>();
        string line = "";
        foreach (string part in text.Split(", "))
        {
            string next = line.Length == 0 ? part : line + ", " + part;
            if (line.Length > 0 && host.UiGetText(next, White, 12).W > WindowW - 40) { lines.Add(line + ","); line = part; }
            else line = next;
        }
        lines.Add(line);
        return lines;
    }

    private string Name(UnitState u)
    {
        var person = host.MountDeploy.Person(u);
        return person.Data is { } c && host._db is { } db ? db.T(c.NameId) : host.UnitName(Array.IndexOf(host._units, u));
    }

    private void Log(string text)
    {
        if (BattleScene.Trace)
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dueldx_trace.log"), $"sweep turn {host.Btl._turnNo}: {text}" + Environment.NewLine);
    }
}
