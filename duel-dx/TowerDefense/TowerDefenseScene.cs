using System.Collections.Concurrent;
using System.IO;
using DuelDx.Native;
using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 타워 디펜스(사용자 요청 td-1, 원본에 없다) — 타이틀의 「타워 디펜스」 단추로 연다. 파트2 전투 맵 한 네모 위로 파트1 병사들이 길을 따라 오고,
/// 적을 잡아 번 골드로 병종(용병) 타워와 영웅 타워를 짓는다. 영웅은 비싸고 하나씩만 지으며 둘레 타워를 세게 하는 오라를 두른다.
/// </summary>
/// <remarks>
/// <para>판은 640×480 틀(<see cref="MosesScene.MosesOrigin"/>) — 위 640×400 이 맵, 아래 80 이 짓기 칸(병종 · 영웅 탭)이다.
/// 길은 맵의 걸을 수 있는 칸(깃발 &amp; 9 = 0, 이웃 칸과 높이 차 1 이하)을 잇는다 — 맵에 거쳐 갈 칸이 안 적혀 있으면 왼쪽 끝 → 위 1/3 → 아래 2/3 → 오른쪽 끝의
/// 가장 가까운 칸을 BFS 로 이어 S 자로 만든다.</para>
/// <para>인물 그림은 전투와 같은 길로 읽는다(assets/characters 목록, 없으면 원본 · 받은 자료 — <see cref="GameWindow.LoadFromGameFolder"/>). 처음 열 때 뒤에서 읽고,
/// 다 읽기 전에는 그 자리에 이름표만 선다. 파트1 그림이 없는 PC 는 적마다 정해 둔 파트2 병사로 대신 선다.</para>
/// <para>저장은 본편 슬롯과 따로 — <c>towerdefense.json</c>(<see cref="TowerDefenseSave"/>)에 맵마다 가장 멀리 간 웨이브와 깬 횟수만 적는다.</para>
/// </remarks>
internal sealed class TowerDefenseScene(GameWindow host)
{
    internal bool Open;

    private const int FrameW = TowerDefenseLayout.FrameW, Top = TowerDefenseLayout.Top, Cell = ObtMap.CellWidth, CellH = ObtMap.CellHeight;
    private const int CardW = TowerDefenseLayout.CardW, CardH = TowerDefenseLayout.CardH;

    /// <summary>짓기 칸의 자리(아래 · 왼쪽 · 오른쪽, td-25)와 거기 따라 바뀌는 맵 칸.</summary>
    internal TowerDefenseLayout Layout { get; } = new();
    private int FieldX => Layout.FieldX;
    private int FieldW => Layout.FieldW;
    private int FieldBottom => Layout.FieldBottom;
    private int ViewH => Layout.ViewH;
    private const uint Gold = 0xFFFFD860, Red = 0xFFFF7070, Green = 0xFF80F080, Dim = 0xFF98A0B8;

    private enum Phase { Playing, Won, Lost, Select, Chapter }

    internal sealed class Tower(TdTowerDef def, int col, int row, double x, double y)
    {
        internal TdTowerDef Def = def;   // 올리면 바뀐다(td-12)
        internal int Col = col, Row = row;   // 옮기면 바뀐다(링 「이동」 · M)
        internal double X = x, Y = y;
        internal double Cooldown, AnimAt = -9;
        internal int Action;
        internal double AnimLen = 0.5, PendingAt = -1, PendingDamage;
        internal Enemy? PendingTarget;
        internal Facing Facing = Facing.Down;
        internal int Spent = def.Cost;
        internal int Kills;

        /// <summary>배운 어빌리티의 단계와, 다시 쓸 수 있는 판 시각(td-16) — 타워를 올려도 남는다.</summary>
        internal readonly Dictionary<TdSkill, int> Learned = [];
        internal readonly Dictionary<TdSkill, double> ReadyAt = [];
        internal int Level(TdSkill s) => Learned.GetValueOrDefault(s);
    }

    internal sealed class Enemy(TdEnemyDef def, int hp)
    {
        internal readonly TdEnemyDef Def = def;
        internal readonly int MaxHp = hp;
        internal double Hp = hp, Dist, X, Y, DeadAt = -1, HitAt = -9, SlowUntil = -1, Slow;
        internal Facing Facing = Facing.Right;
        internal bool Alive => DeadAt < 0;

        /// <summary>어빌리티가 건 상태(td-16) — 멈춤 · 약해짐(받는 피해가 는다) · 타는 중.</summary>
        internal double StunUntil = -99, WeakUntil = -1, Weak, BurnUntil = -1, BurnPerSecond;
        internal Tower? BurnFrom;

        /// <summary>큰 적(우두머리) — 늦추기 · 멈춤이 덜 먹는다.</summary>
        internal bool Big => MaxHp >= 800;

        internal void SlowDown(double slow, double now, double seconds)
        {
            if (now >= SlowUntil || slow >= Slow) Slow = slow;
            SlowUntil = Math.Max(SlowUntil, now + seconds);
        }
    }

    private sealed class Shot(double x, double y, Enemy target, Tower from, double damage)
    {
        internal double X = x, Y = y;
        internal readonly Enemy Target = target;
        internal readonly Tower From = from;
        internal readonly double Damage = damage;
        internal Part1Skill.BasicStyle Style;
        internal uint Color = 0xFFFFFFFF;
        internal int AttackId;
    }

    private TdStage _stage = TdData.Stages[0];
    private TdMap _map = TdData.Stages[0].Map;
    private ObtMapImage? _img;
    private int _camX, _camY;
    /// <summary>맵 칸의 배율(휠, td-21) — _camX/_camY 는 늘 맵 픽셀이고, 화면 자리는 <see cref="OnField"/> 로 바꾼다.</summary>
    private readonly TowerDefenseZoom _zoom = new(host);
    /// <summary>그림이 없는 인물의 이름표 — 글은 배율을 안 타게 맵을 옮긴 뒤 그린다(맵 픽셀 자리).</summary>
    private readonly List<(string Name, int X, int Y, uint Color)> _tags = [];
    /// <summary>싸움터 — 걸을 수 있는 칸 · 길 잇기(편집기와 같은 셈)와 싸움터 네모. 화면보다 크면 _camX/_camY 가 그 안을 굴러다닌다(td-8).</summary>
    private TdField? _field;
    private (int X, int Y, int W, int H) _area;
    private (int X, int Y) _mouse = (-1, -1);
    private double _scrollClock = -1;
    private readonly HashSet<(int, int)> _pathCells = [];
    private readonly List<(int Col, int Row)> _pathOrder = [];
    private readonly List<(double X, double Y)> _path = [];
    private readonly List<double> _pathLen = [];

    private readonly List<Tower> _towers = [];
    private readonly List<Enemy> _enemies = [];
    private readonly List<Shot> _shots = [];
    private readonly List<(double X, double Y, double At, int Kind)> _fx = [];
    private readonly List<(double X1, double Y1, double X2, double Y2, double At, uint Color)> _beams = [];
    private readonly Random _rng = new();
    private readonly List<(string Text, double X, double Y, double At, uint Color)> _floats = [];
    private readonly List<(double At, int Enemy)> _spawns = [];

    private int _gold, _lives, _wave;
    private TowerDefenseGoldMeter? _goldMeter;
    private TowerDefenseGoldMeter GoldMeter => _goldMeter ??= new(this);
    private double _sim, _lastClock = -1, _nextWaveIn = -1;
    private int _speed = 1;
    private Phase _phase;

    /// <summary>일시정지(Space, td-31) — 판의 시간만 선다. 짓기 · 올리기 · 팔기 · 맵 굴리기는 그대로 된다.</summary>
    private bool _paused;

    /// <summary>짓기 칸에서 고른 타워(<see cref="TdData.Towers"/> 차례), 판에서 고른 타워, 보는 탭(0 병종 · 1 영웅).</summary>
    private int _pick = -1, _tab, _hoverCard = -1;
    private Tower? _selected;
    private (int Col, int Row) _hoverCell = (-1, -1);
    private string? _hoverButton;

    private readonly ConcurrentDictionary<int, UnitSprite?> _sprites = new();
    private Task? _loading;
    private int _loaded, _toLoad;
    private Dictionary<int, ExportedCharacter>? _manifests;

    /// <summary>타워 인물의 기본 공격 — 이 게임 동작 번호 · 핸들러 갈래 · Attack 번호(파트1).</summary>
    private readonly ConcurrentDictionary<int, (int Action, Part1Skill.BasicStyle Style, int AttackId)> _attacks = new();

    private TowerDefenseSave _save = new();

    private TowerDefenseSkills? _skillsPart;
    private TowerDefenseSkills _skills => _skillsPart ??= new(host, this);

    // 어빌리티(TowerDefenseSkills)가 쓰는 판의 것
    internal double Sim => _sim;
    internal bool CanPay(int cost) => _gold >= cost;
    internal bool Pay(int cost)
    {
        if (_gold < cost) { host.Toast($"골드가 모자랍니다 ({cost - _gold} 더)"); return false; }
        _gold -= cost;
        host.Play(PlaceSound);
        return true;
    }
    internal void Float(string text, double x, double y, uint color) => _floats.Add((text, x, y, _sim, color));

    /// <summary>고른 타워의 어빌리티 칸이 짓기 칸 자리에 떠 있는가 — 지을 것을 고르거나 옮기는 중이면 짓기 칸.</summary>
    private Tower? SkillTower => _phase == Phase.Playing && _pick < 0 && _moving == null ? _selected : null;
    private int _hoverSkill = -1;

    /// <summary>고른 챕터(1~5, td-14) — 짓기 칸에 이 챕터 타워만 나온다. 고르는 창이 떠 있는 동안 <see cref="_stageIndex"/> 가 시작할 스테이지.</summary>
    private int _chapter = 1, _stageIndex;
    private TowerDefenseChapterPick? _chapterPickScreen;
    private TowerDefenseChapterPick _chapterPick => _chapterPickScreen ??= new(host, this);

    // ── 열기 · 닫기 ──

    /// <summary><c>DUELDX_TD=1</c> 이면 타이틀을 거치지 않고 바로 연다(화면 밖 시험). 값이 2 이상이면 그 웨이브 · 골드로 시작한다(<c>DUELDX_TD_GOLD</c>).</summary>
    internal void OpenIfAsked()
    {
        if (Environment.GetEnvironmentVariable("DUELDX_TD") is not { Length: > 0 } v || !int.TryParse(v, out int n) || n <= 0) return;
        int stage = int.TryParse(Environment.GetEnvironmentVariable("DUELDX_TD_STAGE"), out int st) ? st : 0;
        int chapter = int.TryParse(Environment.GetEnvironmentVariable("DUELDX_TD_CHAPTER"), out int ch) ? ch : 1;
        Start(stage);
        if (chapter <= 0) return;   // DUELDX_TD_CHAPTER=0 은 챕터 고르기 창에서 멈춘다
        StartStage(stage, chapter);
        if (int.TryParse(Environment.GetEnvironmentVariable("DUELDX_TD_GOLD"), out int g)) { _gold = g; GoldMeter.Reset(g); }
        if (n > 1) _wave = Math.Min(n - 1, _stage.Waves.Length - 1);
    }

    /// <summary>타워 디펜스를 연다 — <paramref name="stageIndex"/> 가 음수면 스테이지가 둘 이상일 때 고르는 창부터(편집기가 스테이지를 더한다, td-4).</summary>
    internal void Start(int stageIndex)
    {
        TdData.Reload();
        host.TitleScr._titleOpen = false;
        host.Mos._mosesOpen = false;
        if (host._part1TitleScr is { } p1) p1._open = false;
        if (host.Cols != TitleBoardCols || host.Rows != TitleBoardRows) { host.ResizeBoard(TitleBoardCols, TitleBoardRows); host._battleLoaded = false; }
        Open = true;
        _save = TowerDefenseSave.Load();
        Layout.Dock = _save.Dock;
        host.StopMusic();
        if (stageIndex < 0 && TdData.Stages.Length > 1)
        {
            _phase = Phase.Select;
            _img = null;
            host.PlayMusicFile(TdData.Stages[0].Map.Bgm, loop: true);
            host.EnterSceneFade();
            return;
        }
        PickChapter(Math.Max(0, stageIndex));
        host.PlayMusicFile(TdData.Stages[_stageIndex].Map.Bgm, loop: true);
        host.EnterSceneFade();
    }

    /// <summary>스테이지를 골랐으니 챕터를 고른다(td-14).</summary>
    private void PickChapter(int stageIndex)
    {
        _stageIndex = Math.Clamp(stageIndex, 0, TdData.Stages.Length - 1);
        _phase = Phase.Chapter;
        _img = null;
        LoadSprites([.. TowerDefenseChapterPick.Portraits()]);
    }

    private void StartStage(int index, int chapter)
    {
        _chapter = Math.Clamp(chapter, 1, TowerDefenseChapterPick.Count);
        _tab = 0;
        _stage = TdData.Stages[Math.Clamp(index, 0, TdData.Stages.Length - 1)];
        _map = _stage.Map;
        // 화면 밖 시험: DUELDX_TD_MAP=part1:0093 따위로 다른 맵을 본다.
        if (Environment.GetEnvironmentVariable("DUELDX_TD_MAP") is { Length: > 0 } test) _map = _map with { Name = "시험", File = test, Waypoints = [] };
        LoadMap();
        Reset();
        BeginLoadingSprites();
        host.StopMusic();
        host.PlayMusicFile(TowerDefenseRoster.BgmOf(_chapter, _map.Bgm), loop: true);   // 챕터마다 다른 곡(td-18)
    }

    private void Reset()
    {
        _towers.Clear(); _enemies.Clear(); _shots.Clear(); _fx.Clear(); _beams.Clear(); _floats.Clear(); _spawns.Clear();
        _gold = _stage.StartGold;
        GoldMeter.Reset(_gold);
        _lives = _stage.StartLives;
        _wave = 0;
        _sim = 0;
        _lastClock = -1;
        _nextWaveIn = -1;
        _speed = 1;
        _paused = false;
        _phase = Phase.Playing;
        _pick = -1;
        _selected = null;
        _moving = null;
        _skills.Reset();
    }

    private void Leave()
    {
        if (_phase == Phase.Playing && _wave > 0) Record(false);
        host.LeaveScene(() =>
        {
            Open = false;
            host.ResizeViewBoard(TitleBoardCols, TitleBoardRows);   // 넓힌 판(FitBoard)을 640 틀로
            host.StopMusic();
            host.TitleScr.OpenTitle();
        });
    }

    private void Record(bool won)
    {
        string key = _stage.Id;
        int reached = won ? _stage.Waves.Length : Math.Max(0, _wave - 1);
        if (reached > _save.BestWave.GetValueOrDefault(key)) _save.BestWave[key] = reached;
        if (won) _save.Clears[key] = _save.Clears.GetValueOrDefault(key) + 1;
        // 챕터마다의 기록도 따로(td-14) — 스테이지 고르기는 어느 챕터로든 가장 좋은 것을 보인다
        string own = ChapterKey(key, _chapter);
        if (reached > _save.BestWave.GetValueOrDefault(own)) _save.BestWave[own] = reached;
        if (won) _save.Clears[own] = _save.Clears.GetValueOrDefault(own) + 1;
        _save.Write();
    }

    private static string ChapterKey(string stageId, int chapter) => $"{stageId}#{chapter}";

    private string RecordText(string key, int waves) =>
        _save.Clears.GetValueOrDefault(key) is > 0 and var clears ? $"★{clears}" : _save.BestWave.GetValueOrDefault(key) is > 0 and var best ? $"최고 {best}/{waves}" : "";

    // ── 맵 · 길 ──

    private void LoadMap()
    {
        _img = null;
        _path.Clear(); _pathLen.Clear(); _pathCells.Clear(); _pathOrder.Clear();
        // 「part1:NNNN」 은 파트1 맵(동굴 · 무영릉 같은 좁은 길) — 파트1 이 없으면 못 연다.
        try
        {
            _img = _map.File.StartsWith(DemoScene.Part1MapPrefix, StringComparison.Ordinal)
                ? Part1Map.Load(int.Parse(_map.File[DemoScene.Part1MapPrefix.Length..])) ?? throw new InvalidDataException(_map.File)
                : ObtMap.Load(AssetPack.MapPath(_map.File));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or FormatException)
        {
            if (_map != TdData.FallbackMap) { _map = TdData.FallbackMap; LoadMap(); return; }
            host.Toast($"맵 {_map.File} 을 못 읽었습니다");
            return;
        }
        _area = TowerDefenseBook.Area(_img, _map.CamX, _map.CamY, _map.AreaW, _map.AreaH);
        _field = new TdField(_img, _area, _map.Open, _map.Blocked, _map.GroundOnly);
        _zoom.Reset(FieldW, ViewH, _area.W, _area.H);
        MoveCamera(_area.X, _area.Y);
        BuildPath();
        // 싸움터가 커서 첫 화면에 입구가 안 보이면 입구부터 비춘다(td-32)
        if (_pathOrder.Count > 0 && CellFoot(_pathOrder[0].Col, _pathOrder[0].Row) is var (inX, inY) && (inX > _area.X + FieldW || inY > _area.Y + ViewH))
            MoveCamera((int)inX - FieldW / 2, (int)inY - ViewH / 2);
    }

    /// <summary>칸 가운데(발 자리)의 맵 그림 좌표 — 판의 <c>CellTop</c> 과 같은 셈(그림 맨 윗줄 = 판 OriginY).</summary>
    private (double X, double Y) CellFoot(int col, int row)
    {
        int h = _img?.HeightAt(col, row) ?? 0;
        return (col * Cell + Cell / 2.0, row * CellH + CellH / 2.0 - h * HeightStep - (_img?.OriginY ?? 0));
    }

    private bool Walkable(int col, int row) => _field?.Walkable(col, row) == true;

    private void BuildPath()
    {
        if (_img is not { } m) return;
        // 경유점 → 걸을 수 있는 칸으로 잇기는 편집기와 같은 셈(TowerDefenseBook.BuildPath). 옛 꼴(보는 네모 안 칸)은 맵 칸으로 바꾼다.
        var marks = _map.Waypoints.Select(p => _map.ViewCells ? TowerDefenseBook.ViewToMap(m, _area.X, _area.Y, p.Col, p.Row) : p).ToList();
        _pathOrder.AddRange(_field!.BuildPath(marks));
        if (_pathOrder.Count == 0) return;
        foreach (var c in _pathOrder) _pathCells.Add(c);

        // 입구 · 출구 칸에서 가장 가까운 화면 가장자리 밖으로 들어오고 나간다(편집기 스테이지는 위 · 아래에서도 들어온다).
        _path.Add(Outside(CellFoot(_pathOrder[0].Col, _pathOrder[0].Row)));
        foreach (var (c, r) in _pathOrder) _path.Add(CellFoot(c, r));
        _path.Add(Outside(CellFoot(_pathOrder[^1].Col, _pathOrder[^1].Row)));
        _pathLen.Add(0);
        for (int i = 1; i < _path.Count; i++)
            _pathLen.Add(_pathLen[^1] + Math.Sqrt(Math.Pow(_path[i].X - _path[i - 1].X, 2) + Math.Pow(_path[i].Y - _path[i - 1].Y, 2)));
    }

    /// <summary>그 자리에서 가장 가까운 싸움터 가장자리의 30px 밖.</summary>
    private (double X, double Y) Outside((double X, double Y) p)
    {
        var (ax, ay, aw, ah) = _area;
        double left = p.X - ax, right = ax + aw - p.X, top = p.Y - ay, bottom = ay + ah - p.Y;
        double min = Math.Min(Math.Min(left, right), Math.Min(top, bottom));
        return min == left ? (ax - 30, p.Y) : min == right ? (ax + aw + 30, p.Y) : min == top ? (p.X, ay - 30) : (p.X, ay + ah + 30);
    }

    /// <summary>싸움터가 화면보다 크면 굴린다 — 마우스가 맵 가장자리 18px 안이면 그쪽으로(초당 420px). 화살표 키는 <see cref="OnKey"/>.</summary>
    private void Scroll()
    {
        double now = host._lastTime, dt = _scrollClock < 0 ? 0 : Math.Min(0.1, now - _scrollClock);
        _scrollClock = now;
        if (_phase != Phase.Playing || _mouse.X < 0) return;
        bool panel = Layout.OnPanel(_mouse.X, _mouse.Y);   // 짓기 칸 위에서는 안 굴린다 — 카드를 고르는데 맵이 밀린다
        int dx = panel ? 0 : _mouse.X < FieldX + 18 ? -1 : _mouse.X >= FieldX + FieldW - 18 ? 1 : 0;
        int dy = panel ? 0 : _mouse.Y >= Top && _mouse.Y < Top + 18 ? -1 : _mouse.Y >= FieldBottom - 18 && _mouse.Y < FieldBottom ? 1 : 0;
        if (dx != 0 || dy != 0) Pan(dx * 420 * dt / _zoom.Scale, dy * 420 * dt / _zoom.Scale);
        // 화살표 · WASD 를 누르고 있으면 — 첫 두 칸 뒤 0.25초부터 초당 420px 로 이어 굴린다.
        if (host.Focused && _panHeldSince >= 0 && now - _panHeldSince >= 0.25)
        {
            int kx = 0, ky = 0;
            foreach (int k in PanKeys)
                if ((Win32.GetKeyState(k) & 0x8000) != 0 && PanDir(k) is { } d) { kx += d.X; ky += d.Y; }
            if (kx == 0 && ky == 0 && PanKeys.All(k => (Win32.GetKeyState(k) & 0x8000) == 0)) _panHeldSince = -1;
            else Pan(Math.Sign(kx) * 420 * dt / _zoom.Scale, Math.Sign(ky) * 420 * dt / _zoom.Scale);
        }
    }

    private double _panHeldSince = -1;
    private static readonly int[] PanKeys = [Win32.VK_LEFT, Win32.VK_RIGHT, Win32.VK_UP, Win32.VK_DOWN, 'A', 'D', 'W', 'S'];

    /// <summary>굴리기 키의 쪽 — 화살표와 WASD. 아니면 null.</summary>
    private static (int X, int Y)? PanDir(int key) => key switch
    {
        Win32.VK_LEFT or 'A' => (-1, 0), Win32.VK_RIGHT or 'D' => (1, 0),
        Win32.VK_UP or 'W' => (0, -1), Win32.VK_DOWN or 'S' => (0, 1), _ => null,
    };

    /// <summary>맵 픽셀만큼 굴린다 — 한 픽셀이 안 되는 몫은 모아 둔다(키운 화면은 한 틀에 1px 도 안 된다).</summary>
    private void Pan(double dx, double dy)
    {
        _panRest = (_panRest.X + dx, _panRest.Y + dy);
        var (wx, wy) = ((int)_panRest.X, (int)_panRest.Y);
        _panRest = (_panRest.X - wx, _panRest.Y - wy);
        MoveCamera(_camX + wx, _camY + wy);
    }

    private (double X, double Y) _panRest;

    /// <summary>보는 자리를 옮긴다 — 싸움터가 보이는 넓이보다 작으면 가운데에, 크면 그 안에서.</summary>
    private void MoveCamera(int x, int y)
    {
        int w = _zoom.SeenW, h = _zoom.SeenH;
        _camX = _area.W > w ? Math.Clamp(x, _area.X, _area.X + _area.W - w) : _area.X - (w - _area.W) / 2;
        _camY = _area.H > h ? Math.Clamp(y, _area.Y, _area.Y + _area.H - h) : _area.Y - (h - _area.H) / 2;
    }

    /// <summary>맵 픽셀 → 맵 칸 안의 화면 자리.</summary>
    private (int X, int Y) OnField(double x, double y) => ((int)((x - _camX) * _zoom.Scale), (int)((y - _camY) * _zoom.Scale));

    /// <summary>휠 — 커서 밑의 맵 자리를 붙든 채 키우고 줄인다(td-21).</summary>
    internal void OnWheel(int notches)
    {
        if (_phase != Phase.Playing || _img == null || !Layout.OnMap(_mouse.X, _mouse.Y)) return;
        var (lx, ly) = (_mouse.X - FieldX, _mouse.Y - Top);
        double wx = _camX + lx / _zoom.Scale, wy = _camY + ly / _zoom.Scale;
        if (!_zoom.Turn(notches)) return;
        MoveCamera((int)Math.Round(wx - lx / _zoom.Scale), (int)Math.Round(wy - ly / _zoom.Scale));
        _hoverCell = CellAt(_mouse.X, _mouse.Y);
    }

    /// <summary>짓기 칸을 아래 → 왼쪽 → 오른쪽으로 옮긴다(td-25) — 보던 가운데와 배율은 두고, 고른 자리는 다음에도 쓴다.</summary>
    private void CycleDock()
    {
        int cx = _camX + _zoom.SeenW / 2, cy = _camY + _zoom.SeenH / 2;
        Layout.Dock = Layout.Dock switch { TdDock.Bottom => TdDock.Left, TdDock.Left => TdDock.Right, _ => TdDock.Bottom };
        _zoom.Resize(FieldW, ViewH, _area.W, _area.H);
        MoveCamera(cx - _zoom.SeenW / 2, cy - _zoom.SeenH / 2);
        _hoverCard = _hoverSkill = -1;
        _save.Dock = Layout.Dock;
        _save.Write();
    }

    private (double X, double Y, Facing Facing) PointAt(double dist)
    {
        int i = 1;
        while (i < _path.Count - 1 && _pathLen[i] < dist) i++;
        var (a, b) = (_path[i - 1], _path[i]);
        double seg = _pathLen[i] - _pathLen[i - 1], t = seg > 0 ? Math.Clamp((dist - _pathLen[i - 1]) / seg, 0, 1) : 1;
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var facing = Math.Abs(dx) >= Math.Abs(dy) ? (dx >= 0 ? Facing.Right : Facing.Left) : (dy >= 0 ? Facing.Down : Facing.Up);
        return (a.X + dx * t, a.Y + dy * t, facing);
    }

    // ── 그림 ──

    private void BeginLoadingSprites()
    {
        // 이 챕터의 타워와 거기서 올려 갈 수 있는 타워만(td-14) — 다섯 챕터를 다 읽으면 백 명이 넘는다
        var defs = new List<TdTowerDef>(TdData.Towers.Where(t => t.Buildable && t.In(_chapter)));
        for (int i = 0; i < defs.Count; i++) defs.AddRange(defs[i].Next.Where(n => !defs.Contains(n)).ToList());
        var enemies = _stage.Enemies;
        LoadSprites([.. defs.Select(t => t.Chr), .. enemies.Select(e => e.Chr)], () => Prepare(defs, enemies));

        void Prepare(List<TdTowerDef> defs, TdEnemyDef[] enemies)
        {
            // 타워의 기본 공격(파트1 인물 레코드)과 그 동작의 소리를 미리 — 처음 칠 때 조용하지 않게.
            foreach (var def in defs)
            {
                var (action, _, _) = AttackOf(def);
                if (_sprites.GetValueOrDefault(def.Chr) is { } sp)
                    host.PreloadSounds([.. new[] { action, 8, 9 }.SelectMany(a => new[] { Facing.Left, Facing.Up, Facing.Down }.Select(f => sp.Clip(a, f)))
                                                     .Where(c => c != null).SelectMany(c => c!.Sounds.Select(x => x.Sound))]);
            }
            // 탄 · 맞은 자리 소리(전투의 기본 공격 핸들러가 따로 내는 것) — 활 시위 56 · 화살 793 · 맞은 자리 183, CSound 2038 · 마법 6 · 81 · 80
            host.PreloadSounds([.. new[] { 2038, 6, 81, 80 }.Select(n => Part1Game.ObsBase + n),
                                .. new[] { (56, 1), (793, 4), (183, 0), (183, 1), (183, 2), (55, 1), (198, 0), (48, 0), (275, 4), (51, 0), (276, 0), (71, 0), (505, 9) }.SelectMany(o => host.UiFor(Part1Game.ObsBase + o.Item1)?.Clip(o.Item2)?.Sounds.Select(x => x.Sound) ?? [])]);
            // 파트1 그림이 없는 적은 파트2 병사로.
            foreach (var e in enemies.Where(e => _sprites.GetValueOrDefault(e.Chr) == null && !_sprites.ContainsKey(e.Fallback)))
                _sprites[e.Fallback] = LoadSprite(e.Fallback);
        }
    }

    /// <summary>인물 그림들을 뒤에서 읽는다 — 앞서 읽던 것이 있으면 그 뒤에 잇는다. 다 읽으면 <paramref name="then"/>.</summary>
    private void LoadSprites(int[] chrs, Action? then = null)
    {
        var wanted = chrs.Distinct().Where(c => !_sprites.ContainsKey(c)).ToList();
        if (wanted.Count == 0 && then == null) return;
        _toLoad = wanted.Count;
        _loaded = 0;
        _loading = (_loading ?? Task.CompletedTask).ContinueWith(_ =>
        {
            foreach (int chr in wanted)
            {
                if (!_sprites.ContainsKey(chr)) _sprites[chr] = LoadSprite(chr);
                Interlocked.Increment(ref _loaded);
            }
            then?.Invoke();
        }, TaskScheduler.Default);
    }

    /// <summary>서 있는 인물 하나(챕터 고르기 창) — 아직 안 읽혔거나 그림이 없으면 아무것도 안 그린다.</summary>
    internal void DrawStanding(int chr, int sx, int sy, double fade)
    {
        if (_sprites.GetValueOrDefault(chr) is { } s) DrawSprite(s, ObsMotionTable.ActionStand, Facing.Down, 0, true, sx, sy, fade);
    }

    internal UnitSprite? LoadSprite(int chr)
    {
        if (host._sprites.TryGetValue(chr, out var battle)) return battle;
        try
        {
            string root = FindRepoAssetsRoot();
            _manifests ??= CollectExportedManifests(root);
            string path = _manifests.TryGetValue(chr, out var m)
                ? Path.Combine(root, CharacterExport.FolderNameFor(chr, m.Name), CharacterExport.ObsFileName(m.SpriteCode))
                : host.LoadFromGameFolder(chr).ObsPath;
            path = CharacterFile(path, 30);
            var (motions, table) = SharedSprites.Load(ref path);
            return motions.Count > 0 ? new UnitSprite(motions, table) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or ArgumentException or NullReferenceException) { return null; }
    }

    private UnitSprite? SpriteOf(TdEnemyDef e) => _sprites.GetValueOrDefault(e.Chr) ?? _sprites.GetValueOrDefault(e.Fallback);

    /// <summary>인물 그림 한 컷을 발 자리 (sx, sy) 에 — 동작이 없으면 서기. 그린 컷의 윗끝(y)을 돌려준다.</summary>
    internal int DrawSprite(UnitSprite? s, int action, Facing facing, double seconds, bool loop, int sx, int sy, double fade = 1)
    {
        if (s == null) return sy - 50;
        int dir = ObsMotionTable.DirectionOf(facing);
        var clip = s._table?.Resolve(action, dir) ?? s._table?.Resolve(ObsMotionTable.ActionStand, dir);
        int tick = (int)(seconds * TicksPerSecond);
        var frame = clip?.KeyAt(tick, loop) is { } k && s._frames.TryGetValue((k.SubentryId, k.Slot), out var f) ? f : s._first;
        bool mirror = facing == Facing.Right;
        if (mirror && clip?.KeyAt(tick, loop) is { } mk)
        {
            if (!s._mirrored.TryGetValue((mk.SubentryId, mk.Slot), out var mf)) s._mirrored[(mk.SubentryId, mk.Slot)] = mf = frame.Mirrored();
            frame = mf;
        }
        host.DrawFrame(frame, sx, sy, UiBlend.Alpha, fade);
        host.Btl.DrawUnitLayers(clip, tick, sx, sy, mirror, fade, loop);
        return sy + frame.Y;
    }

    /// <summary>
    /// 타워 인물의 기본 공격 — 파트1 인물은 레코드 칸 9(없으면 무기 갈래)의 Attack 번호로 전투와 같은 표를 쓴다(<see cref="Part1Skill.BasicKind"/> ·
    /// 동작은 칼 1 = 2 · 3, 맨 갈래 2~5 = 2, 빔라이플 10 = 3, 용병 갈래 = 2 + 레벨 → <see cref="Part1Skill.Part2Action"/>).
    /// 파트2 인물은 무기 갈래로 근접 동작 8 · 쏘기 9.
    /// </summary>
    internal (int Action, Part1Skill.BasicStyle Style, int AttackId) AttackOf(TdTowerDef def)
    {
        if (_attacks.TryGetValue(def.Chr, out var known)) return known;
        var style = def.Weapon switch
        {
            TdWeapon.Gun => Part1Skill.BasicStyle.Shot, TdWeapon.Beam => Part1Skill.BasicStyle.Beam, TdWeapon.Bow => Part1Skill.BasicStyle.Arrow,
            TdWeapon.Magic or TdWeapon.Frost => Part1Skill.BasicStyle.Missile, _ => Part1Skill.BasicStyle.Melee,
        };
        // 파트2 인물의 마법 갈래(염력을 쓰는 이들)는 9 가 서 있는 컷이라 치는 동작 8 로 — 탄은 냉기면 얼음살(327), 나머지는 번개(330)
        bool psychic = style == Part1Skill.BasicStyle.Missile && def.Chr < Part1Game.ChrBase;
        var info = (style == Part1Skill.BasicStyle.Melee || psychic ? 8 : 9, style, !psychic ? 0 : def.Weapon == TdWeapon.Frost ? 327 : 330);
        try
        {
            if (def.Chr >= Part1Game.ChrBase && Part1Chr.Load(def.Chr - Part1Game.ChrBase) is { } c)
            {
                int id = c.BasicAttackId > 0 ? c.BasicAttackId : Part1Weapon.BasicAttack(c.Equipment[0] > 0 ? Part1Item.ById(Part1Tables.Items, c.Equipment[0]) : null);
                if (Part1Skill.BasicKind(id) is var kind and not Part1Skill.BasicStyle.None)
                {
                    int part1 = id switch { 1 or 2 or 3 or 4 or 5 => 2, 10 or 362 => 3, 280 => 20, _ => 2 + Part1Skill.BasicLevel(id) };
                    info = (Part1Skill.Part2Action(part1), kind, id);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException) { }
        return _attacks[def.Chr] = info;
    }

    /// <summary>탄의 빠르기(칸/초) — 총알이 가장 빠르고 마법탄이 가장 느리다.</summary>
    private static double ShotSpeed(Part1Skill.BasicStyle style) => style switch
    {
        Part1Skill.BasicStyle.Shot or Part1Skill.BasicStyle.Volley => 26,
        Part1Skill.BasicStyle.Arrow or Part1Skill.BasicStyle.Throw or Part1Skill.BasicStyle.Boomerang => 13,
        Part1Skill.BasicStyle.Cannon => 10,
        _ => 8,
    };

    /// <summary>탄 색 — 화이어 애로우 324~ 주황 · 아이스미사일 327~ 하늘 · 라이트닝볼츠 330~ 노랑, 총알 노랑, 화살 · 창 나무색.</summary>
    internal static uint ShotColorOf(Part1Skill.BasicStyle style, int attackId) => style switch
    {
        Part1Skill.BasicStyle.Missile => attackId switch { >= 330 and <= 332 => 0xFFFFFF80, >= 327 and <= 329 => 0xFF90E8FF, >= 324 and <= 326 => 0xFFFF9040, _ => 0xFF90C0FF },
        Part1Skill.BasicStyle.Shot or Part1Skill.BasicStyle.Volley => 0xFFFFF070,
        _ => 0xFFE8D8A0,
    };

    /// <summary>그 동작 모션의 소리 키(자식 그림의 소리까지)를 판 시계에 맞춰 건다 — 전투의 ScheduleActionSounds 와 같은 셈.</summary>
    private void QueueSounds(ObsMotionClip? clip, double x)
    {
        if (clip == null) return;
        var (ox, _) = host.Mos.MosesOrigin();
        float sx = ox + FieldX + OnField(x, 0).X;
        double t0 = host._lastTime;
        foreach (var (start, sound) in clip.Sounds) host._pendingSounds.Add((t0 + start / TicksPerSecond / _speed, sound, sx));
        foreach (var (start, obs, motion, _, _, _, _) in clip.Children)
            if (host.UiFor(obs)?.Clip(motion) is { } child)
                foreach (var (cs, sound) in child.Sounds) host._pendingSounds.Add((t0 + (start + cs) / TicksPerSecond / _speed, sound, sx));
    }

    /// <summary>파트1 그림(Obs 번호) 한 모션의 소리 키를 지금부터 건다.</summary>
    internal void ObsSounds(int part1Obs, int motion, double x) => QueueSounds(host.UiFor(Part1Game.ObsBase + part1Obs)?.Clip(motion), x);

    /// <summary>파트1 소리(CSound 번호) 하나를 지금 낸다.</summary>
    private void PlayPart1(int sound, double x)
    {
        var (ox, _) = host.Mos.MosesOrigin();
        host._pendingSounds.Add((host._lastTime, Part1Game.ObsBase + sound, ox + FieldX + OnField(x, 0).X));
    }

    /// <summary>탄이 닿을 때의 소리 — 화살 · 던지기는 CSound 2038, 화살 · 총알은 맞은 자리 그림(183)의 소리 키도(전투와 같다).</summary>
    private void Arrived(Shot s)
    {
        if (s.Style is Part1Skill.BasicStyle.Arrow or Part1Skill.BasicStyle.Throw or Part1Skill.BasicStyle.Boomerang) PlayPart1(2038, s.X);
        if (s.Style is Part1Skill.BasicStyle.Arrow or Part1Skill.BasicStyle.Shot or Part1Skill.BasicStyle.Volley) ObsSounds(183, _rng.Next(3), s.X);
        if (s.Style == Part1Skill.BasicStyle.Missile) ObsSounds(MissileParts(s.AttackId).Burst, 0, s.X);
    }

    /// <summary>
    /// 용병 마법 셋의 소리 · 그림(전투 BasicMissile 과 같은 표) — 화이어 애로우(소리 6 · 빛 55 · 불덩이 198 · 터짐 48), 아이스미사일(81 · 56 · 얼음살 275 · 51),
    /// 라이트닝볼츠(80 · 56 · 276 · 71). 아이스 마스터는 아이스미사일 327 이라 얼음 쏘는 소리 81 과 얼음살 · 터짐 소리 키가 난다(td-5).
    /// </summary>
    internal static (int Sound, int Glow, int Shot, int Burst) MissileParts(int attackId) => attackId switch
    {
        <= 326 => (6, 55, 198, 48),
        <= 329 => (81, 56, 275, 51),
        _ => (80, 56, 276, 71),
    };

    private Enemy? TargetFor(Tower t, double reach)
    {
        Enemy? target = null;
        foreach (var e in _enemies)
            if (e.Alive && Dist2(t.X, t.Y, e.X, e.Y) <= reach * reach && (target == null || e.Dist > target.Dist)) target = e;
        return target;
    }

    internal static bool HasAction(UnitSprite? s, int action) => s?._table?.Resolve(action, ObsMotionTable.DirectionSide) is { Keys.Count: > 0 };

    // ── 판 진행 ──

    private void Advance()
    {
        double now = host._lastTime;
        double dt = _lastClock < 0 ? 0 : Math.Clamp(now - _lastClock, 0, 0.1);
        _lastClock = now;
        if (_phase != Phase.Playing || _paused || host.SceneFading) return;
        for (int i = 0; i < _speed; i++) Step(dt);
    }

    private void Step(double dt)
    {
        _sim += dt;

        // 웨이브
        if (_nextWaveIn > 0 && (_nextWaveIn -= dt) <= 0) StartWave();
        while (_spawns.Count > 0 && _spawns[0].At <= _sim)
        {
            var def = _stage.Enemies[_spawns[0].Enemy];
            int hp = (int)(def.Hp * (1 + _stage.HpPerWave * (_wave - 1)));
            var e = new Enemy(def, hp);
            (e.X, e.Y, e.Facing) = PointAt(0);
            _enemies.Add(e);
            _spawns.RemoveAt(0);
            if (_spawns.Count == 0 && _wave < _stage.Waves.Length) _nextWaveIn = 18;
        }

        // 적 걷기
        double total = _pathLen.Count > 0 ? _pathLen[^1] : 0;
        foreach (var e in _enemies.Where(e => e.Alive))
        {
            e.Dist += e.Def.Speed * (_sim < e.StunUntil ? 0 : _sim < e.SlowUntil ? 1 - e.Slow : 1) * Cell * dt;
            (e.X, e.Y, e.Facing) = PointAt(e.Dist);
            if (e.Dist >= total)
            {
                e.DeadAt = _sim;
                e.Hp = 0;
                int leak = _skills.Leak(_towers, e.Def.Leak);
                _lives = Math.Max(0, _lives - leak);
                _floats.Add((leak > 0 ? $"-{leak}" : "막음", Math.Clamp(e.X, _camX + 20, _camX + _zoom.SeenW - 40), Math.Clamp(e.Y - 40, _camY + 10, _camY + _zoom.SeenH - 20), _sim, Red));
                if (_lives == 0) { _phase = Phase.Lost; Record(false); host.Play(GameOverSound); }
            }
        }
        _skills.Burn(_enemies, dt);
        _enemies.RemoveAll(e => !e.Alive && _sim - e.DeadAt > 0.8);

        // 타워 — 겨누면 공격 동작을 걸고, 그 모션의 타격 키(없으면 첫 소리 키 · 길이 절반)에서 친다 · 쏜다.
        // 간격은 모션 길이보다 짧지 않게 하고 그만큼 피해를 키워 초당 피해는 그대로 둔다(동작이 끊기지 않게).
        foreach (var t in _towers)
        {
            var (power, haste, _) = AuraOn(t);
            if (t.PendingAt >= 0 && _sim >= t.PendingAt) { t.PendingAt = -1; Release(t); }
            t.Cooldown -= dt * (1 + haste);
            if (t.Cooldown > 0 || t.PendingAt >= 0) continue;
            if (TargetFor(t, Reach(t)) is not { } target) continue;
            var sprite = _sprites.GetValueOrDefault(t.Def.Chr);
            var atk = AttackOf(t.Def);
            int action = atk.AttackId == 1 ? Part1Skill.Part2Action(_rng.Next(2) == 0 ? 2 : 3) : atk.Action;
            int plain = atk.Style == Part1Skill.BasicStyle.Melee ? 8 : 9;
            if (!HasAction(sprite, action)) action = HasAction(sprite, plain) ? plain : HasAction(sprite, 8) ? 8 : ObsMotionTable.ActionStand;
            double dx = target.X - t.X, dy = target.Y - t.Y;
            t.Facing = Math.Abs(dx) >= Math.Abs(dy) * 1.25 ? (dx >= 0 ? Facing.Right : Facing.Left) : (dy >= 0 ? Facing.Down : Facing.Up);
            var clip = sprite?.Clip(action, t.Facing);
            double len = sprite?.ActionSeconds(action, t.Facing) ?? 0;
            if (len <= 0) len = 0.5;
            double hit = clip is { Hits.Count: > 0 } ? clip.Hits[0].Start / TicksPerSecond : clip is { Sounds.Count: > 0 } ? clip.Sounds[0].Start / TicksPerSecond : len * 0.5;
            double interval = Math.Max(t.Def.Stats.Interval, len);
            t.Cooldown = interval;
            t.AnimAt = _sim;
            t.AnimLen = len;
            t.Action = action;
            t.PendingAt = _sim + Math.Min(hit, len);
            t.PendingTarget = target;
            t.PendingDamage = t.Def.Stats.Damage * t.Def.Power * (1 + power) * interval / t.Def.Stats.Interval;
            QueueSounds(clip, t.X);
        }

        // 탄
        foreach (var s in _shots.ToList())
        {
            double speed = ShotSpeed(s.Style) * Cell * dt;
            double tx = s.Target.X, ty = s.Target.Y - 22, d = Math.Sqrt(Dist2(s.X, s.Y, tx, ty));
            if (d <= speed || !s.Target.Alive)
            {
                _shots.Remove(s);
                if (s.Target.Alive) Strike(s.From, s.Target, s.Damage);
                Arrived(s);
                continue;
            }
            s.X += (tx - s.X) / d * speed;
            s.Y += (ty - s.Y) / d * speed;
        }

        _fx.RemoveAll(f => _sim - f.At > 0.6);
        _beams.RemoveAll(b => _sim - b.At > 0.3);
        _floats.RemoveAll(f => _sim - f.At > 1.0);

        if (_wave >= _stage.Waves.Length && _spawns.Count == 0 && !_enemies.Any(e => e.Alive) && _phase == Phase.Playing)
        {
            _phase = Phase.Won;
            Record(true);
        }
    }

    /// <summary>파트2 게임 오버 소리 대신 — 전투에서 진 때 쓰는 효과음이 따로 없어 짧은 알림음을 쓴다.</summary>
    private const int GameOverSound = 578;

    /// <summary>타격 키 — 칼은 그 자리에서 치고, 빔은 곧은 줄로 꿰뚫고, 나머지는 탄을 쏜다. 겨눈 적이 그새 죽거나 벗어났으면 다른 적을.</summary>
    private void Release(Tower t)
    {
        double reach = Reach(t) * 1.15;
        var target = t.PendingTarget is { Alive: true } p && Dist2(t.X, t.Y, p.X, p.Y) <= reach * reach ? p : TargetFor(t, reach);
        if (target == null) return;
        LaunchBasic(t, target);
        // 「연」 — 한 번 더. 탄은 조금 뒤에서 따라간다
        if (_rng.NextDouble() < TowerDefenseSkills.Passive(t, TdSkillKind.Combo) && target.Alive)
        {
            LaunchBasic(t, target, 14);
            _floats.Add(("연!", t.X + 8, t.Y - 44, _sim, 0xFFFFFFFF));
        }
        if (t.Learned.Count == 0) return;
        double dps = t.Def.Stats.Damage * t.Def.Power * (1 + AuraOn(t).Power) / t.Def.Stats.Interval;
        _skills.Cast(t, target, dps, Reach(t), _enemies);
    }

    private void LaunchBasic(Tower t, Enemy target, double behind = 0)
    {
        var atk = AttackOf(t.Def);
        double muzzle = t.Facing == Facing.Right ? 12 : t.Facing == Facing.Left ? -12 : 0;
        switch (atk.Style)
        {
            case Part1Skill.BasicStyle.Melee:
                Strike(t, target, t.PendingDamage);
                break;
            case Part1Skill.BasicStyle.Beam:
                ObsSounds(505, 9, t.X);   // 빔 줄 그림의 소리 키(전투 BasicBeam 과 같다)
                _beams.Add((t.X + muzzle, t.Y - 28, target.X, target.Y - 22, _sim, t.Def.Stats.ShotColor != 0 ? t.Def.Stats.ShotColor : 0xFF80FFFF));
                Strike(t, target, t.PendingDamage);
                break;
            default:
                _shots.Add(new Shot(t.X + muzzle, t.Y - 28 - behind, target, t, t.PendingDamage) { Style = atk.Style, Color = ShotColorOf(atk.Style, atk.AttackId), AttackId = atk.AttackId });
                // 쏘는 순간의 소리 — 활은 시위(56) · 화살(793) 그림의 소리 키, 마법탄은 불 6 · 얼음 81 · 번개 80(전투 BasicArrow · BasicMissile 과 같다)
                if (atk.Style == Part1Skill.BasicStyle.Arrow) { ObsSounds(56, 1, t.X); ObsSounds(793, 4, t.X); }
                else if (atk.Style == Part1Skill.BasicStyle.Missile)
                {
                    var (sound, glow, shot, _) = MissileParts(atk.AttackId);
                    PlayPart1(sound, t.X);
                    ObsSounds(glow, 1, t.X);
                    ObsSounds(shot, shot == 275 ? 4 : 0, t.X);
                }
                break;
        }
    }

    private void Strike(Tower t, Enemy target, double damage)
    {
        var w = t.Def.Stats;
        var hit = new List<Enemy> { target };
        if (w.Splash > 0)
            hit.AddRange(_enemies.Where(e => e != target && e.Alive && Dist2(e.X, e.Y, target.X, target.Y) <= Math.Pow(w.Splash * Cell, 2)));
        if (w.Pierce > 0)
            hit.AddRange(_enemies.Where(e => e != target && e.Alive).OrderBy(e => Dist2(e.X, e.Y, target.X, target.Y))
                                 .Where(e => Dist2(e.X, e.Y, target.X, target.Y) <= Cell * Cell * 1.2).Take(w.Pierce));
        foreach (var e in hit)
        {
            if (!e.Alive) continue;
            if (w.Slow > 0) e.SlowDown(e.Big ? w.Slow * 0.5 : w.Slow, _sim, w.SlowSeconds);
            // 「암살」 — 큰 적이 아니면 바로 쓰러뜨린다
            bool slain = !e.Big && _rng.NextDouble() < TowerDefenseSkills.Passive(t, TdSkillKind.Execute);
            Hurt(t, e, slain ? e.Hp + 1 : (e == target ? damage : damage * 0.6) - e.Def.Armor);
        }
        _fx.Add((target.X, target.Y - 20, _sim, w.Slow > 0 ? 2 : w.Splash > 0 ? 1 : 0));
    }

    /// <summary>적 하나에게 피해 — 쓰러지면 골드와 처치. <paramref name="tick"/> 은 타는 피해(맞는 동작을 안 하고 최소 1 도 없다).</summary>
    internal void Hurt(Tower t, Enemy e, double damage, bool tick = false)
    {
        if (!e.Alive) return;
        if (_sim < e.WeakUntil) damage *= 1 + e.Weak;
        e.Hp -= tick ? damage : Math.Max(1, damage);
        if (!tick) e.HitAt = _sim;
        if (e.Hp > 0) return;
        e.DeadAt = _sim;
        int gold = (int)Math.Round(e.Def.Bounty * (1 + TowerDefenseSkills.Passive(t, TdSkillKind.Loot)));
        _gold += gold;
        t.Kills++;
        _floats.Add(($"+{gold}", e.X, e.Y - 50, _sim, Gold));
    }

    /// <summary>둘레 영웅들의 오라 — (공격력 + 몫, 빠르기 + 몫, 사거리 + 몫). 같은 갈래는 가장 센 것 하나.</summary>
    private (double Power, double Haste, double Range) AuraOn(Tower t)
    {
        double p = 0, h = 0, r = 0, reach = TdData.AuraRange * Cell;
        foreach (var hero in _towers)
        {
            if (!hero.Def.Hero || Dist2(hero.X, hero.Y, t.X, t.Y) > reach * reach) continue;
            switch (hero.Def.Aura)
            {
                case TdAura.Power: p = Math.Max(p, hero.Def.AuraValue); break;
                case TdAura.Haste: h = Math.Max(h, hero.Def.AuraValue); break;
                case TdAura.Range: r = Math.Max(r, hero.Def.AuraValue); break;
            }
        }
        var (lp, lh) = TowerDefenseSkills.Aura(_towers, t);
        double focus = TowerDefenseSkills.Passive(t, TdSkillKind.Focus);   // 「집중」 — 자기 것이라 오라와 더한다
        return (p + lp + focus, h + lh, r + focus / 2);
    }

    private static double Dist2(double ax, double ay, double bx, double by) => (ax - bx) * (ax - bx) + (ay - by) * (ay - by);

    private double Reach(Tower t)
    {
        var (_, _, range) = AuraOn(t);
        return RangeOf(t.Def) * (1 + range) * Cell;
    }

    /// <summary>타워 사거리(칸) — 힘(올린 타워 · 영웅)은 피해에 다 먹고 사거리에는 4분의 1만(힘 2.4 = 1.35배) 먹는다. 근접이 멀리서 치지 않게(td-12).</summary>
    private static double RangeOf(TdTowerDef def) => def.Stats.Range * (1 + Math.Max(0, def.Power - 1) * 0.25);

    private void StartWave()
    {
        if (_wave >= _stage.Waves.Length || _phase != Phase.Playing) return;
        // 앞당겨 부르면 남은 초만큼 골드
        if (_nextWaveIn > 0)
        {
            int bonus = (int)Math.Ceiling(_nextWaveIn) * TdData.EarlyBonusPerSecond;
            _gold += bonus;
            if (bonus > 0) _floats.Add(($"앞당김 +{bonus}", _camX + _zoom.SeenW / 2, _camY + 60, _sim, Gold));
        }
        _nextWaveIn = -1;
        double at = _sim + 0.5;
        foreach (var group in _stage.Waves[_wave])
        {
            for (int i = 0; i < group.Count; i++) _spawns.Add((at + i * group.Every, group.Enemy));
            at += group.Count * group.Every * 0.6;
        }
        _spawns.Sort((a, b) => a.At.CompareTo(b.At));
        int heal = Math.Min(_skills.WaveStarted(_towers), _stage.StartLives - _lives);
        if (heal > 0 && _wave > 0)
        {
            _lives += heal;
            _floats.Add(($"생명 +{heal}", _camX + _zoom.SeenW / 2, _camY + 80, _sim, Green));
        }
        _wave++;
    }

    // ── 짓기 · 팔기 ──

    private IEnumerable<int> TabCards() => Enumerable.Range(0, TdData.Towers.Length).Where(i => TdData.Towers[i].Buildable && TdData.Towers[i].Hero == (_tab == 1) && TdData.Towers[i].In(_chapter));

    private bool HeroBuilt(TdTowerDef def) => def.Hero && _towers.Any(t => t.Def == def);

    private string? CannotBuild(TdTowerDef def) =>
        HeroBuilt(def) ? "영웅은 하나만 지을 수 있습니다" : _gold < def.Cost ? $"골드가 모자랍니다 ({def.Cost - _gold} 더)" : null;

    private bool CanPlace(int col, int row) =>
        Walkable(col, row) && !_pathCells.Contains((col, row)) && !OverPath(col, row) && !_towers.Any(t => t.Col == col && t.Row == row);

    /// <summary>
    /// 높이가 달라 화면에서 길 칸과 같은 자리에 그려지는 칸인가(지하 미궁의 구덩이 벽) — 길 위에 짓는 것처럼 보여 못 짓게 한다(td-15).
    /// 반 칸 넘게 겹칠 때만 — 길 옆의 한 단 낮은 · 높은 칸은 그대로 지을 수 있다.
    /// </summary>
    private bool OverPath(int col, int row)
    {
        double y = CellFoot(col, row).Y;
        foreach (var (c, r) in _pathOrder)
            if (c == col && Math.Abs(CellFoot(c, r).Y - y) <= CellH / 2.0) return true;
        return false;
    }

    private void Place(int col, int row)
    {
        if (_pick < 0) return;
        var def = TdData.Towers[_pick];
        if (CannotBuild(def) is { } why) { host.Toast(why); _pick = -1; return; }
        if (!CanPlace(col, row)) { host.Toast("여기에는 지을 수 없습니다"); return; }
        var (x, y) = CellFoot(col, row);
        _gold -= def.Cost;
        _towers.Add(new Tower(def, col, row, x, y));
        host.Play(PlaceSound);
        _floats.Add(($"-{def.Cost}", x, y - 76, _sim, Red));
        _pick = -1;   // 하나 지으면 고르기를 푼다(td-23) — 이어 지으려면 숫자 키나 카드를 다시
    }

    /// <summary>짓는 소리 — 모세스 단추 소리를 빌린다.</summary>
    private const int PlaceSound = 578;

    /// <summary>
    /// 타워 올리기(사용자 요청 td-12) — 파트1 전직표처럼 다음 타워 가운데 하나로 바꾼다. 값은 다음 타워의 값, 판 값(팔기)에 더한다.
    /// 영웅으로 올리는 갈래면 그 영웅이 이미 있으면 안 된다.
    /// </summary>
    private void Upgrade(Tower t, TdTowerDef next)
    {
        if (next.Hero && HeroBuilt(next)) { host.Toast("영웅은 하나만 둘 수 있습니다"); return; }
        if (_gold < next.Cost) { host.Toast($"골드가 모자랍니다 ({next.Cost - _gold} 더)"); return; }
        _gold -= next.Cost;
        t.Def = next;
        t.Spent += next.Cost;
        t.Cooldown = Math.Min(t.Cooldown, 0.2);
        _floats.Add(($"▲ {next.Name}", t.X - 20, t.Y - 60, _sim, Gold));
        host.Play(PlaceSound);
    }

    private void Sell(Tower t)
    {
        int back = (int)(t.Spent * TdData.SellRate);
        _gold += back;
        _towers.Remove(t);
        _floats.Add(($"+{back}", t.X, t.Y - 50, _sim, Gold));
        _selected = null;
        _moving = null;
    }

    /// <summary>옮기는 중인 타워 — 링 「이동」 이나 M 으로 들고, 지을 수 있는 칸을 누르면 그리로 옮긴다(값 없이). Esc · 오른클릭이면 그만둔다.</summary>
    private Tower? _moving;

    private void BeginMove(Tower t)
    {
        _pick = -1;
        _selected = t;
        _moving = t;
        host.Toast("옮길 칸을 누르세요 — Esc · 오른클릭 취소");
    }

    private void MoveTo(Tower t, int col, int row)
    {
        if (!CanPlace(col, row)) { host.Toast("여기로는 옮길 수 없습니다"); return; }
        (t.Col, t.Row) = (col, row);
        (t.X, t.Y) = CellFoot(col, row);
        t.PendingAt = -1;          // 옮기기 전에 겨눈 한 방은 버린다
        t.PendingTarget = null;
        t.AnimAt = -9;
        _moving = null;
        host.Play(PlaceSound);
    }

    // ── 링 커맨드 — 고른 타워 둘레의 둥근 단추(이동 · 올리기 · 팔기, 사용자 요청) ──

    private const int RingR = 40, RingBtn = 15;

    /// <summary>고른 타워의 링 항목 — (이름, 글, 화면 안 자리). 올리기는 갈래가 하나일 때만(여럿이면 아래 단추로 고른다).</summary>
    private IEnumerable<(string Id, string Label, int X, int Y)> RingItems()
    {
        if (_selected is not { } t || _moving != null || _phase != Phase.Playing) yield break;
        var items = new List<(string, string)> { ("move", "이동") };
        if (t.Def.Next.Length == 1) items.Add(("up", "올리기"));
        items.Add(("sell", "팔기"));
        var (tx, ty) = OnField(t.X, t.Y - 28);
        int cx = FieldX + Math.Clamp(tx, RingR + RingBtn, FieldW - RingR - RingBtn);
        int cy = Math.Clamp(Top + ty, Top + RingR + RingBtn, FieldBottom - RingBtn - 4);
        for (int i = 0; i < items.Count; i++)
        {
            // 위쪽 반원에 고르게 — 셋이면 −150° · −90° · −30°, 둘이면 −135° · −45°
            double a = Math.PI * (-1 + (i + 1.0) / (items.Count + 1));
            yield return (items[i].Item1, items[i].Item2, cx + (int)(RingR * Math.Cos(a)), cy + (int)(RingR * Math.Sin(a)));
        }
    }

    private string? RingAt(int lx, int ly) =>
        RingItems().FirstOrDefault(r => (lx - r.X) * (lx - r.X) + (ly - r.Y) * (ly - r.Y) <= RingBtn * RingBtn).Id;

    private void DoRing(string id)
    {
        if (_selected is not { } t) return;
        switch (id)
        {
            case "move": BeginMove(t); break;
            case "up": Upgrade(t, t.Def.Next[0]); break;
            case "sell": Sell(t); break;
        }
    }

    private void DrawRingMenu(int ox, int oy)
    {
        foreach (var (id, label, x, y) in RingItems())
        {
            bool hover = RingAt(_mouse.X, _mouse.Y) == id;
            host.FillCircle(ox + x, oy + y, RingBtn, hover ? 0xF0385890 : 0xE0142850);
            host.StrokeCircle(ox + x, oy + y, RingBtn, hover ? 0xFFFFFFFF : 0xFF8098C8, 1);
            string key = id switch { "move" => "M", "up" => "U", _ => "X" };
            Outlined(label, ox + x - label.Length * 6, oy + y - 9, 0xFFFFFFFF, 11);
            Outlined(key, ox + x - 3, oy + y + 2, Dim, 9);
        }
    }

    // ── 입력 ──

    private (int X, int Y) Local(int bx, int by)
    {
        var (ox, oy) = host.Mos.MosesOrigin();
        return (bx - ox, by - oy);
    }

    private (int Col, int Row) CellAt(int lx, int ly)
    {
        if (_img is not { } m || !Layout.OnMap(lx, ly)) return (-1, -1);
        int x = (int)((lx - FieldX) / _zoom.Scale) + _camX, y = (int)((ly - Top) / _zoom.Scale) + _camY, col = x / Cell;
        // 높이 때문에 겹치면 앞(아래) 줄이 이긴다 — 판의 RowAt 과 같은 셈.
        for (int row = m.Rows - 1; row >= 0; row--)
        {
            int top = row * CellH - m.HeightAt(col, row) * HeightStep - m.OriginY;
            if (y >= top && y < top + CellH) return (col, row);
        }
        return (-1, -1);
    }

    /// <summary>오른쪽 위 단추들 — (이름, x, y, 폭, 높이).</summary>
    private IEnumerable<(string Id, string Label, int X, int Y, int W, int H)> Buttons()
    {
        if (_phase == Phase.Select)
        {
            // 스테이지 고르기 — 한 줄에 8개, 넘치면 오른쪽 줄
            for (int i = 0; i < TdData.Stages.Length; i++)
            {
                var st = TdData.Stages[i];
                string mark = RecordText(st.Id, st.Waves.Length) is { Length: > 0 } r ? "  " + r : "";
                int col = i / 8, cols = Math.Min(2, (TdData.Stages.Length + 7) / 8), w = cols == 1 ? 360 : 290;
                yield return ($"stage:{i}", $"{i + 1}. {st.Map.Name}{mark}", FrameW / 2 - (cols * (w + 10) - 10) / 2 + col * (w + 10), 92 + i % 8 * 36, w, 28);
            }
            yield return ("editor", "편집기", FrameW / 2 - 130, 400, 120, 28);
            yield return ("leave", "타이틀로", FrameW / 2 + 10, 400, 120, 28);
            yield break;
        }
        if (_phase == Phase.Chapter)
        {
            foreach (var row in TowerDefenseChapterPick.Rows()) yield return row;
            bool back = TdData.Stages.Length > 1;
            if (back) yield return ("stages", "스테이지", FrameW / 2 - 195, 416, 120, 28);
            yield return ("editor", "편집기", FrameW / 2 - (back ? 60 : 130), 416, 120, 28);
            yield return ("leave", "타이틀로", FrameW / 2 + (back ? 75 : 10), 416, 120, 28);
            yield break;
        }
        if (_phase != Phase.Playing)
        {
            // 넷까지 — 판 결과 창(폭 340) 안에 나란히
            (string, string)[] ends = TdData.Stages.Length > 1
                ? [("again", "다시"), ("chapters", "챕터"), ("stages", "스테이지"), ("leave", "타이틀로")]
                : [("again", "다시 하기"), ("chapters", "챕터"), ("leave", "타이틀로")];
            int w = (330 - 6 * (ends.Length - 1)) / ends.Length;
            for (int i = 0; i < ends.Length; i++) yield return (ends[i].Item1, ends[i].Item2, FrameW / 2 - 165 + i * (w + 6), 250, w, 28);
            yield break;
        }
        string wave = _wave >= _stage.Waves.Length ? "마지막 웨이브" : _nextWaveIn > 0 ? $"다음 웨이브 {Math.Ceiling(_nextWaveIn)} (N)" : _wave == 0 ? "웨이브 시작 (N)" : "웨이브 진행 중";
        yield return ("editor", "편집기", FrameW - 374, 6, 50, 24);
        yield return ("wave", wave, FrameW - 322, 6, 126, 24);
        yield return ("pause", _paused ? "계속" : "멈춤", FrameW - 194, 6, 36, 24);
        yield return ("speed", $"속도 x{_speed}", FrameW - 156, 6, 72, 24);
        yield return ("leave", "나가기", FrameW - 78, 6, 72, 24);
        var dock = Layout.DockButton;
        yield return ("dock", $"UI {Layout.Dock switch { TdDock.Left => "왼쪽", TdDock.Right => "오른쪽", _ => "아래" }} (P)", dock.X, dock.Y, dock.W, dock.H);
        if (_selected != null)
        {
            yield return ("sell", $"팔기(X) +{(int)(_selected.Spent * TdData.SellRate)}", FieldX + FieldW - 132, FieldBottom - 34, 126, 26);
            // 올리기 — 팔기 위로 쌓는다(다음 타워마다 하나)
            var next = _selected.Def.Next;
            for (int i = 0; i < next.Length; i++)
                yield return ($"up:{i}", $"▲ {next[i].Name} {next[i].Cost}", FieldX + FieldW - 166, FieldBottom - 64 - i * 30, 160, 26);
        }
    }

    private string? ButtonAt(int lx, int ly) =>
        Buttons().FirstOrDefault(b => lx >= b.X && lx < b.X + b.W && ly >= b.Y && ly < b.Y + b.H).Id;

    private int CardAt(int lx, int ly)
    {
        int i = 0;
        foreach (int card in TabCards())
            if (TowerDefenseLayout.Inside(Layout.Card(i++), lx, ly)) return card;
        return -1;
    }

    private int TabAt(int lx, int ly) =>
        TowerDefenseLayout.Inside(Layout.Tab(0), lx, ly) ? 0 : TowerDefenseLayout.Inside(Layout.Tab(1), lx, ly) ? 1 : -1;

    internal bool OnClick(int bx, int by)
    {
        if (!Open) return false;
        var (lx, ly) = Local(bx, by);
        string? button = ButtonAt(lx, ly);
        if (button?.StartsWith("stage:", StringComparison.Ordinal) == true) { PickChapter(int.Parse(button[6..])); return true; }
        if (button?.StartsWith("chapter:", StringComparison.Ordinal) == true) { StartStage(_stageIndex, int.Parse(button[8..])); return true; }
        switch (button)
        {
            case "again": Reset(); return true;
            case "chapters": PickChapter(_stageIndex); return true;
            case "stages": _phase = Phase.Select; _img = null; return true;
            case "editor": EditorLauncher.Open(host.Toast, "--open=towerdefense"); return true;
            case "leave": Leave(); return true;
            case "wave": CallWave(); return true;
            case "pause": _paused = !_paused; return true;
            case "speed": _speed = _speed == 1 ? 2 : _speed == 2 ? 3 : 1; return true;
            case "dock": CycleDock(); return true;
            case "sell": if (_selected != null) Sell(_selected); return true;
            case { } up when up.StartsWith("up:", StringComparison.Ordinal):
                if (_selected is { } sel && int.Parse(up[3..]) is var ui && ui < sel.Def.Next.Length) Upgrade(sel, sel.Def.Next[ui]);
                return true;
        }
        if (_phase != Phase.Playing) return true;
        if (TabAt(lx, ly) is var tab and >= 0 and <= 1) { _tab = tab; _pick = -1; _selected = null; _moving = null; return true; }
        if (SkillTower is { } st)
        {
            if (_skills.CardAt(st, lx, ly) is var si and >= 0) { _skills.Learn(st, TowerDefenseSkills.Of(st)[si]); return true; }
            if (Layout.OnPanel(lx, ly)) return true;
        }
        if (CardAt(lx, ly) is var card and >= 0)
        {
            _selected = null;
            _moving = null;
            if (_pick == card) { _pick = -1; return true; }
            if (CannotBuild(TdData.Towers[card]) is { } why) { host.Toast(why); return true; }
            _pick = card;
            return true;
        }
        if (RingAt(lx, ly) is { } ring) { DoRing(ring); return true; }
        if (Layout.OnPanel(lx, ly) || ly >= FieldBottom || ly < Top) return true;
        var (col, row) = CellAt(lx, ly);
        if (_moving != null) { if (col >= 0) MoveTo(_moving, col, row); return true; }
        if (_pick >= 0) { Place(col, row); return true; }
        _selected = _towers.FirstOrDefault(t => t.Col == col && t.Row == row);
        return true;
    }

    /// <summary>다음 웨이브를 바로 부른다(N · 웨이브 단추). 멈춰 있었으면 다시 흐르게 한다.</summary>
    private void CallWave()
    {
        if (_phase != Phase.Playing || _wave >= _stage.Waves.Length || (_wave > 0 && _nextWaveIn <= 0)) return;
        _paused = false;
        StartWave();
    }

    internal bool OnRightClick()
    {
        if (!Open) return false;
        if (_moving != null) { _moving = null; return true; }   // 옮기기만 그만두고 고른 채로
        _pick = -1;
        _selected = null;
        return true;
    }

    internal bool OnKey(int key)
    {
        if (!Open) return false;
        if (_phase == Phase.Select)
        {
            if (key == Win32.VK_ESCAPE) Leave();
            else if (key is >= '1' and <= '9' && key - '1' < TdData.Stages.Length) PickChapter(key - '1');
            return true;
        }
        if (_phase == Phase.Chapter)
        {
            if (key == Win32.VK_ESCAPE) { if (TdData.Stages.Length > 1) _phase = Phase.Select; else Leave(); }
            else if (key >= '1' && key - '1' < TowerDefenseChapterPick.Count) StartStage(_stageIndex, key - '0');
            return true;
        }
        if (key == Win32.VK_ESCAPE)
        {
            if (_moving != null) _moving = null;
            else if (_pick >= 0 || _selected != null) { _pick = -1; _selected = null; }
            else Leave();
        }
        else if (key == Win32.VK_SPACE) { if (_phase == Phase.Playing) _paused = !_paused; }
        else if (key == 'N') CallWave();
        else if (key is >= '1' and <= '9')
        {
            int i = key - '1';
            if (SkillTower is { } st)
            {
                if (TowerDefenseSkills.Of(st) is var known && i < known.Count) _skills.Learn(st, known[i]);
                return true;
            }
            var cards = TabCards().ToList();
            if (i < cards.Count) { if (CannotBuild(TdData.Towers[cards[i]]) is { } why) host.Toast(why); else _pick = cards[i]; }
        }
        else if (key == Win32.VK_TAB) { if (SkillTower == null) _tab ^= 1; _pick = -1; _selected = null; _moving = null; }
        else if (PanDir(key) is { } d)
        {
            // 화살표 · WASD — 누른 순간 두 칸, 누르고 있으면 Scroll 이 이어 굴린다(사용자 요청: WASD 로도 스크롤).
            Pan(d.X * Cell * 2, d.Y * CellH * 2);
            _panHeldSince = host._lastTime;
        }
        else if (key == 'P' && _phase == Phase.Playing) CycleDock();
        else if (key == 'M' && _selected is { } mv) { if (_moving == mv) _moving = null; else BeginMove(mv); }
        else if (key is 'X' or 0x2E && _selected != null) Sell(_selected);   // 팔기 — S 는 스크롤에 내주었다
        else if (key == 'U' && _selected is { } sel && sel.Def.Next is { Length: > 0 } next) Upgrade(sel, next[0]);
        return true;
    }

    internal void UpdateHover(int bx, int by)
    {
        if (!Open) return;
        var (lx, ly) = Local(bx, by);
        _mouse = (lx, ly);
        _hoverButton = ButtonAt(lx, ly);
        _hoverSkill = SkillTower is { } st ? _skills.CardAt(st, lx, ly) : -1;
        _hoverCard = SkillTower == null ? CardAt(lx, ly) : -1;
        _hoverCell = CellAt(lx, ly);
    }

    // ── 그리기 ──

    /// <summary>열려 있는 동안 판을 창만큼 넓힌다 — 640 틀 판이면 넓은 창의 양옆 검은 곳에 아무것도 못 그린다(td-30).</summary>
    internal void FitBoard()
    {
        if (!Open) return;
        var (cols, rows) = host.WideBoardSize();
        host.ResizeViewBoard(cols, rows);   // 같으면 아무 일도 안 한다
    }

    /// <summary>640 틀 밖을 검게 덮는다 — 판이 넓어져(<see cref="FitBoard"/>) 맵 끝에 걸친 출구 칸이 여백으로 삐져나온다.</summary>
    private void CoverMargins(int ox, int oy)
    {
        int left = host._camX, top = host._camY, right = left + host.ViewWidth, bottom = top + host.ViewHeight, fx = ox + FrameW, fb = oy + TowerDefenseLayout.FrameH;
        if (ox > left) host.FillRect(left, top, ox - left, bottom - top, 0xFF000000);
        if (right > fx) host.FillRect(fx, top, right - fx, bottom - top, 0xFF000000);
        if (oy > top) host.FillRect(ox, top, FrameW, oy - top, 0xFF000000);
        if (bottom > fb) host.FillRect(ox, fb, FrameW, bottom - fb, 0xFF000000);
    }

    internal void Draw()
    {
        if (!Open) return;
        Advance();
        var (ox, oy) = host.Mos.MosesOrigin();
        int fy = oy + Top;   // 맵 칸의 윗끝 — 위 막대(골드 · 단추)가 적을 가리지 않게 그 아래부터 맵을 깐다(td-2)
        host.FillRect(host._camX, host._camY, host.ViewWidth, host.ViewHeight, 0xFF000000);
        if (_phase == Phase.Select) { DrawSelect(ox, oy); host.DrawToast(); return; }
        if (_phase == Phase.Chapter)
        {
            var st = TdData.Stages[_stageIndex];
            _chapterPick.Draw(ox, oy, st.Map.Name, _hoverButton, c => RecordText(ChapterKey(st.Id, c), st.Waves.Length));
            foreach (var (id, label, x, y, w, h) in Buttons().Where(b => !b.Id.StartsWith("chapter:", StringComparison.Ordinal)))
                host.Part1TitleScr.DrawButton(ox + x, oy + y, w, h, label, _hoverButton == id);
            host.DrawToast();
            return;
        }
        Scroll();
        _tags.Clear();
        _zoom.Render(ox + FieldX, fy, DrawField);
        DrawFieldLabels(ox + FieldX, fy);
        CoverMargins(ox, oy);

        DrawTopBar(ox, oy);
        DrawPanel(ox, oy);
        DrawInfo(ox, oy);
        DrawRingMenu(ox, oy);
        foreach (var (text, x, y, at, color) in _floats)
        {
            var (tx, ty) = OnField(x, y - (_sim - at) * 30);
            int sx = ox + FieldX + tx, sy = fy + ty;
            if (tx >= 0 && tx < FieldW && sy > fy && sy < oy + FieldBottom) Outlined(text, sx - text.Length * 3, sy, color, 12);
        }
        GoldMeter.Draw(_gold, host._lastTime, ox + 8, oy + 9);   // 떨어지는 「-값」이 맵 위로 내려와 맵보다 뒤에 그린다
        if (_phase != Phase.Playing) DrawResult(ox, oy);
        else if (_paused) Outlined("일시정지 (Space)", ox + FieldX + FieldW / 2 - 60, oy + Top + 10, Gold, 16);
        if (_loading is { IsCompleted: false }) Outlined($"인물 그림을 불러오는 중… {_loaded}/{_toLoad}", ox + FieldX + 8, oy + FieldBottom - 22, Dim, 11);
        host.DrawToast();
    }

    /// <summary>맵 · 길 · 유닛 · 탄 — 새 UI 층에 가는 글은 여기서 쓰지 않는다(<see cref="DrawFieldLabels"/>, <see cref="TowerDefenseZoom.Render"/>).</summary>
    private void DrawField(int ox, int oy)
    {
        DrawMap(ox, oy);
        DrawOutsideArea(ox, oy);
        var clipBefore = host._uiClip;
        host._uiClip = (ox, oy, _zoom.SeenW, _zoom.SeenH);
        DrawPath(ox, oy);
        DrawGates(ox, oy);
        DrawPlacement(ox, oy);
        DrawBodies(ox, oy);
        DrawShots(ox, oy);
        DrawBeams(ox, oy);
        _skills.DrawEffects(ox, oy, (_camX, _camY));
        host._uiClip = clipBefore;
    }

    /// <summary>맵 칸 위의 글 — 그림 없는 인물의 이름표, 배율.</summary>
    private void DrawFieldLabels(int ox, int oy)
    {
        var clipBefore = host._uiClip;
        host._uiClip = (ox, oy, FieldW, ViewH);
        foreach (var (name, x, y, color) in _tags)
            if (OnField(x, y) is var (tx, ty) && tx > -14 && tx < FieldW + 14 && ty > 14 && ty < ViewH - 28) NameTag(name, ox + tx, oy + ty, color);
        if (_zoom.Scale != 1) Outlined($"{_zoom.Scale * 100:0}%", ox + 6, oy + 4, 0xFFFFFFFF, 11);
        host._uiClip = clipBefore;
    }

    /// <summary>싸움터 밖(화면보다 작은 싸움터의 둘레)을 어둡게.</summary>
    private void DrawOutsideArea(int ox, int oy)
    {
        int l = _area.X - _camX, t = _area.Y - _camY, r = l + _area.W, b = t + _area.H;
        const uint Shade = 0xB0000000;
        if (t > 0) host.FillRect(ox, oy, _zoom.SeenW, Math.Min(t, _zoom.SeenH), Shade);
        if (b < _zoom.SeenH) host.FillRect(ox, oy + Math.Max(0, b), _zoom.SeenW, _zoom.SeenH - Math.Max(0, b), Shade);
        int top = Math.Max(0, t), bottom = Math.Min(_zoom.SeenH, b);
        if (bottom > top)
        {
            if (l > 0) host.FillRect(ox, oy + top, Math.Min(l, _zoom.SeenW), bottom - top, Shade);
            if (r < _zoom.SeenW) host.FillRect(ox + Math.Max(0, r), oy + top, _zoom.SeenW - Math.Max(0, r), bottom - top, Shade);
        }
    }

    private void DrawMap(int ox, int oy)
    {
        if (_img is not { } m) { host.UiText("맵을 못 읽었습니다", ox + 240, oy + 190, Red); return; }
        var src = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(m.Bgra.AsSpan());
        int x0 = Math.Max(0, _camX), x1 = Math.Min(m.Width, _camX + _zoom.SeenW);
        for (int y = 0; y < _zoom.SeenH; y++)
        {
            int my = _camY + y, by = oy + y;
            if (my < 0 || my >= m.Height || by < 0 || by >= host.BoardHeight || x0 >= x1) continue;
            int bx0 = ox + x0 - _camX, len = x1 - x0;
            if (bx0 < 0) { x0 -= bx0; len += bx0; bx0 = 0; }
            if (bx0 + len > host.BoardWidth) len = host.BoardWidth - bx0;
            if (len <= 0) continue;
            src.Slice(my * m.Width + x0, len).CopyTo(host._fb.AsSpan(by * host.BoardWidth + bx0, len));
        }
    }

    private (int X, int Y) CellTopLeft(int ox, int oy, int col, int row)
    {
        var (x, y) = CellFoot(col, row);
        return (ox + (int)x - Cell / 2 - _camX, oy + (int)y - CellH / 2 - _camY);
    }

    /// <summary>
    /// 길 — 입구(초록)에서 출구(빨강)로 색이 바뀌고, 칸마다 다음 칸 쪽 화살표, 그 위로 밝은 띠가 입구에서 출구로 흐른다(td-2: 「어디가 시작이고 끝인지 한눈에」).
    /// </summary>
    private void DrawPath(int ox, int oy)
    {
        int n = _pathOrder.Count, flow = (int)(_sim * 8) % Math.Max(1, n + 6);
        for (int i = 0; i < n; i++)
        {
            var (c, r) = _pathOrder[i];
            var (x, y) = CellTopLeft(ox, oy, c, r);
            double k = n > 1 ? i / (double)(n - 1) : 0;
            uint rr = (uint)(80 + 175 * k), gg = (uint)(220 - 150 * k), bb = 70;
            bool lit = i <= flow && i > flow - 3;
            host.FillRect(x + 2, y + 2, Cell - 4, CellH - 4, (lit ? 0x90000000u : 0x48000000u) | rr << 16 | gg << 8 | bb);
            var next = i + 1 < n ? _pathOrder[i + 1] : (c + 1, r);
            Arrow(x + Cell / 2, y + CellH / 2, Math.Sign(next.Item1 - c), Math.Sign(next.Item2 - r), lit ? 0xFFFFFFFF : 0xC0FFFFFF);
        }
    }

    /// <summary>(cx, cy) 가운데 (dx, dy) 쪽을 가리키는 작은 화살표.</summary>
    private void Arrow(int cx, int cy, int dx, int dy, uint color)
    {
        for (int i = 0; i < 6; i++)
            for (int j = -i; j <= i; j++)
            {
                int along = 3 - i, side = j;
                int px = cx + along * dx - side * dy, py = cy + along * dy + side * dx;
                if (InField(px, py)) host.SetPixel(px, py, color);
            }
    }

    /// <summary>입구 · 출구 깃발 — 칸 위에 이름표.</summary>
    private void DrawGates(int ox, int oy)
    {
        if (_pathOrder.Count == 0) return;
        Gate(ox, oy, _pathOrder[0], "입구", 0xFF40C060);
        Gate(ox, oy, _pathOrder[^1], "출구", 0xFFE04848);
    }

    private void Gate(int ox, int oy, (int Col, int Row) cell, string label, uint color)
    {
        var (x, y) = CellTopLeft(ox, oy, cell.Col, cell.Row);
        bool pulse = (int)(_sim * 3) % 2 == 0;
        host.StrokeRect(x, y, Cell, CellH, color);
        host.StrokeRect(x + 1, y + 1, Cell - 2, CellH - 2, pulse ? 0xFFFFFFFF : color);
        // 이름표는 유닛보다 먼저 판에 바로 그린다 — 새 UI 층의 글은 늘 유닛 위에 떠 들어오는 적을 가렸다(td-24)
        int lx = Math.Clamp(x + Cell / 2 - 18, ox + 2, ox + _zoom.SeenW - 40), ly = y - 20 < oy + 2 ? y + CellH + 2 : y - 20;
        if (ly + 17 > oy + _zoom.SeenH || x >= ox + _zoom.SeenW || x + Cell <= ox || y + CellH <= oy) return;   // 키워서 칸이 화면 밖이면 이름표도 없다
        host.FillRect(lx, ly, 36, 17, color);
        host.StrokeRect(lx, ly, 36, 17, 0xFFFFFFFF);
        host.DrawText(label, lx + 6, ly + 2, 0xFF000000, 11);
        host.DrawText(label, lx + 5, ly + 1, 0xFFFFFFFF, 11);
    }

    private void DrawPlacement(int ox, int oy)
    {
        if (_pick >= 0 || _moving != null)
        {
            var def = _moving?.Def ?? TdData.Towers[_pick];
            // 지을 수 있는 칸은 파랑 + 테 — 길이 초록(입구) → 빨강(출구)이라 겹치지 않는 색으로(td-15). 마우스 칸은 짙게 · 사거리
            for (int c = 0; c < (_img?.Cols ?? 0); c++)
                for (int r = 0; r < (_img?.Rows ?? 0); r++)
                    if (CanPlace(c, r)) 
                    {
                        var (x, y) = CellTopLeft(ox, oy, c, r);
                        host.FillRect(x + 1, y + 1, Cell - 2, CellH - 2, 0x383070FF);
                        host.StrokeRect(x + 1, y + 1, Cell - 2, CellH - 2, 0xFF4878D0);
                    }
            if (_hoverCell.Col >= 0)
            {
                var (x, y) = CellTopLeft(ox, oy, _hoverCell.Col, _hoverCell.Row);
                bool ok = CanPlace(_hoverCell.Col, _hoverCell.Row);
                host.FillRect(x, y, Cell, CellH, ok ? 0x9048A0FFu : 0x90FF3030u);
                host.StrokeRect(x, y, Cell, CellH, ok ? 0xFFFFFFFFu : 0xFFFF6060u);
                var (fx, fy) = CellFoot(_hoverCell.Col, _hoverCell.Row);
                double reach = RangeOf(def) * Cell;
                Circle(ox + (int)fx - _camX, oy + (int)fy - _camY, (int)reach, ok ? 0xC0A0D0FFu : 0xC0FF8080u);
                if (def.Hero) Circle(ox + (int)fx - _camX, oy + (int)fy - _camY, (int)(TdData.AuraRange * Cell), 0xA0FFD860);
            }
        }
        if (_selected is { } t)
        {
            int sx = ox + (int)t.X - _camX, sy = oy + (int)t.Y - _camY;
            Circle(sx, sy, (int)Reach(t), 0xE0FFFFFF);
            if (t.Def.Hero) Circle(sx, sy, (int)(TdData.AuraRange * Cell), 0xC0FFD860);
        }
    }

    private void DrawBodies(int ox, int oy)
    {
        // 발 자리 y 차례로 — 아래에 선 것이 앞에 온다.
        var items = new List<(double Y, Action Draw)>();
        foreach (var t in _towers)
        {
            var tower = t;
            items.Add((t.Y, () =>
            {
                int sx = ox + (int)tower.X - _camX, sy = oy + (int)tower.Y - _camY;
                // 영웅 발밑에는 금빛 테 — 오라가 있다는 표시
                if (tower.Def.Hero) Ellipse(sx, sy, 16, 6, 0xFFFFD860);
                else if (AuraOn(tower) is var a && a.Power + a.Haste + a.Range > 0) Ellipse(sx, sy, 13, 5, 0xA0FFE8A0);
                double age = _sim - tower.AnimAt;
                bool attacking = age < tower.AnimLen && tower.Action != ObsMotionTable.ActionStand;
                var sprite = _sprites.GetValueOrDefault(tower.Def.Chr);
                int top = DrawSprite(sprite, attacking ? tower.Action : ObsMotionTable.ActionStand, tower.Facing, attacking ? age : _sim, !attacking, sx, sy);
                if (sprite == null) _tags.Add((tower.Def.Name, (int)tower.X, (int)tower.Y - 30, tower.Def.Hero ? Gold : 0xFFFFFFFF));
                else if (tower == _selected) host.StrokeRect(sx - 18, top - 2, 36, sy - top + 6, 0xFFFFFFFF);
            }));
        }
        foreach (var e in _enemies)
        {
            var enemy = e;
            items.Add((e.Y, () =>
            {
                int sx = ox + (int)enemy.X - _camX, sy = oy + (int)enemy.Y - _camY;
                var sprite = SpriteOf(enemy.Def);
                if (!enemy.Alive)
                {
                    double fade = 1 - (_sim - enemy.DeadAt) / 0.8;
                    DrawSprite(sprite, BattleScene.HitAction, enemy.Facing, _sim - enemy.DeadAt, false, sx, sy, Math.Max(0, fade));
                    return;
                }
                bool hurt = _sim - enemy.HitAt < 0.2;
                int top = DrawSprite(sprite, hurt ? BattleScene.HitAction : ObsMotionTable.ActionWalk, enemy.Facing, hurt ? _sim - enemy.HitAt : _sim + enemy.MaxHp % 7, !hurt, sx, sy);
                if (sprite == null) _tags.Add((enemy.Def.Name, (int)enemy.X, (int)enemy.Y - 30, Red));
                // HP 막대
                int w = enemy.MaxHp >= 800 ? 40 : 26, barY = Math.Max(oy + 2, top - 6);
                host.FillRect(sx - w / 2 - 1, barY - 1, w + 2, 5, 0xFF000000);
                host.FillRect(sx - w / 2, barY, (int)(w * Math.Clamp(enemy.Hp / enemy.MaxHp, 0, 1)), 3, enemy.MaxHp >= 800 ? 0xFFFF9030u : 0xFFE04040u);
                _skills.DrawState(enemy, sx, sy, barY);
                // 늦춰진 적 — 발밑 하늘색 고리와 HP 막대 위 하늘색 줄
                if (_sim < enemy.SlowUntil)
                {
                    Ellipse(sx, sy, 14, 5, 0xC090E8FF);
                    host.FillRect(sx - w / 2, barY - 3, (int)(w * Math.Clamp((enemy.SlowUntil - _sim) / 2.0, 0, 1)), 2, 0xFF90E8FF);
                }
            }));
        }
        foreach (var (_, draw) in items.OrderBy(i => i.Y)) draw();

        foreach (var (x, y, at, kind) in _fx)
        {
            int sx = ox + (int)x - _camX, sy = oy + (int)y - _camY, tick = (int)((_sim - at) * TicksPerSecond);
            if (!host.DrawUi(BattleScene.HitEffectObs, kind == 1 ? 1 : 0, tick, sx, sy, UiBlend.Add, loop: false))
            {
                int r = 4 + tick;
                Circle(sx, sy, r, 0xC0FFE080);
            }
            if (kind == 2) Circle(sx, sy, (int)(TdData.Weapons[TdWeapon.Frost].Splash * Cell * Math.Min(1, (_sim - at) * 4)), 0x8090E8FF);
            if (kind == 1) Circle(sx, sy, (int)(TdData.Weapons[TdWeapon.Magic].Splash * Cell * Math.Min(1, (_sim - at) * 4)), 0x80A0C0FF);
        }
    }

    private void DrawShots(int ox, int oy)
    {
        foreach (var s in _shots)
        {
            int sx = ox + (int)s.X - _camX, sy = oy + (int)s.Y - _camY;
            uint color = s.Color;
            double tx = s.Target.X - s.X, ty = s.Target.Y - 22 - s.Y, d = Math.Max(1, Math.Sqrt(tx * tx + ty * ty));
            if (s.Style == Part1Skill.BasicStyle.Missile)
            {
                host.FillRect(sx - 5, sy - 5, 10, 10, (color & 0x00FFFFFF) | 0x50000000);
                host.FillRect(sx - 3, sy - 3, 6, 6, (color & 0x00FFFFFF) | 0xB0000000);
                host.FillRect(sx - 1, sy - 1, 3, 3, 0xFFFFFFFF);
            }
            else
            {
                int tail = s.Style is Part1Skill.BasicStyle.Shot or Part1Skill.BasicStyle.Volley ? 10 : 14;
                Line(sx, sy, sx - (int)(tx / d * tail), sy - (int)(ty / d * tail), color, s.Style == Part1Skill.BasicStyle.Throw ? 2 : 1);
            }
        }
    }

    private void DrawBeams(int ox, int oy)
    {
        foreach (var (x1, y1, x2, y2, at, color) in _beams)
        {
            double k = Math.Clamp(1 - (_sim - at) / 0.3, 0, 1);
            int ax = ox + (int)x1 - _camX, ay = oy + (int)y1 - _camY, bx = ox + (int)x2 - _camX, by = oy + (int)y2 - _camY;
            uint a = (uint)(k * 255) << 24, half = (uint)(k * 110) << 24;
            Line(ax, ay, bx, by, (color & 0x00FFFFFF) | half, 7);
            Line(ax, ay, bx, by, (color & 0x00FFFFFF) | a, 3);
            Line(ax, ay, bx, by, 0x00FFFFFF | a, 1);
        }
    }

    /// <summary>굵기 <paramref name="thick"/> 의 곧은 줄(맵 칸 안만).</summary>
    internal void Line(int x1, int y1, int x2, int y2, uint color, int thick)
    {
        int n = Math.Max(1, Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1)));
        bool flat = Math.Abs(x2 - x1) > Math.Abs(y2 - y1);
        for (int i = 0; i <= n; i++)
        {
            int x = x1 + (x2 - x1) * i / n, y = y1 + (y2 - y1) * i / n;
            for (int o = -(thick / 2); o <= thick / 2; o++)
            {
                int px = flat ? x : x + o, py = flat ? y + o : y;
                if (InField(px, py)) host.SetPixel(px, py, color);
            }
        }
    }

    private void DrawTopBar(int ox, int oy)
    {
        host.FillRect(ox, oy, FrameW, Top, 0xFF10141E);
        host.FillRect(ox, oy + Top - 1, FrameW, 1, 0xFF404C70);
        Outlined($"생명 {_lives}", ox + 100, oy + 9, _lives <= 5 ? Red : Green, 13);
        int best = _save.BestWave.GetValueOrDefault(ChapterKey(_stage.Id, _chapter));
        Outlined($"웨이브 {_wave}/{_stage.Waves.Length}", ox + 172, oy + (best > 0 ? 3 : 9), 0xFFFFFFFF, 13);
        if (best > 0) Outlined($"최고 {best}", ox + 174, oy + 21, Dim, 9);   // 웨이브 밑 — 오른쪽에 「편집기」 단추가 선다(td-6)
        foreach (var (id, label, x, y, w, h) in Buttons())
            if (y < Top && _phase == Phase.Playing) host.Part1TitleScr.DrawButton(ox + x, oy + y, w, h, label, _hoverButton == id);
    }

    private void DrawPanel(int ox, int oy)
    {
        var area = Layout.Panel;
        host.FillRect(ox + area.X, oy + area.Y, area.W, area.H, 0xFF141A2C);
        if (Layout.Side) host.FillRect(ox + (Layout.Dock == TdDock.Left ? area.X + area.W - 1 : area.X), oy + area.Y, 1, area.H, 0xFF6078A0);
        else host.FillRect(ox + area.X, oy + area.Y, area.W, 1, 0xFF6078A0);
        string[] tabs = ["병종", "영웅"];
        for (int i = 0; i < 2; i++)
        {
            var (tx, ty, tw, th) = Layout.Tab(i);
            (tx, ty) = (ox + tx, oy + ty);
            host.FillRect(tx, ty, tw, th, _tab == i ? 0xFF34407Au : 0xFF20283Eu);
            host.StrokeRect(tx, ty, tw, th, _tab == i ? 0xFFB0D0FFu : 0xFF404C70u);
            Outlined(tabs[i], tx + 12, ty + 12, _tab == i ? 0xFFFFFFFFu : Dim, 13);
            // 단축키 — Tab 이 두 탭을 오간다(td-20)
            host.FillRect(tx + 1, ty + 1, 22, 11, 0xD0000000);
            Outlined("Tab", tx + 3, ty, _tab == i ? Dim : 0xFFFFFFFFu, 9);
        }
        if (Buttons().FirstOrDefault(b => b.Id == "dock") is { Id: not null } dock)
        {
            bool hot = _hoverButton == dock.Id;
            host.FillRect(ox + dock.X, oy + dock.Y, dock.W, dock.H, hot ? 0xFF305080u : 0xFF20283Eu);
            host.StrokeRect(ox + dock.X, oy + dock.Y, dock.W, dock.H, hot ? 0xFFB0D0FFu : 0xFF404C70u);
            Outlined(dock.Label, ox + dock.X + (dock.W - dock.Label.Length * 8) / 2, oy + dock.Y + dock.H / 2 - 8, hot ? 0xFFFFFFFFu : Dim, 11);
        }
        if (SkillTower is { } st) { _skills.DrawCards(st, ox, oy, _hoverSkill); return; }
        var (hx, hy) = (ox + Layout.Title.X, oy + Layout.Title.Y);
        string chapter = TowerDefenseChapterPick.NameOf(_chapter);
        if (Layout.Side)
        {
            // 옆은 폭이 좁다 — 제목은 짧게, 고른 타워의 수치는 카드 밑에 한 줄씩
            Outlined($"{chapter} {(_tab == 0 ? "병종" : "영웅")}", hx, hy, Dim, 10);
            if (_pick >= 0)
            {
                var def = TdData.Towers[_pick];
                int below = oy + Layout.BelowCards(TabCards().Count());
                string[] stats = [$"{def.Name} · {TowerDefenseIcons.NameOf(def.Weapon)}", .. StatLine(def, 0, 0, 0).Split("  ·  "), "칸을 눌러 배치"];
                for (int i = 0; i < stats.Length && below + i * 14 + 14 < oy + Layout.DockButton.Y; i++) Outlined(stats[i], hx, below + i * 14, i == 0 ? 0xFFFFFFFFu : Dim, 11);
            }
        }
        else if (_pick >= 0) Outlined($"{TdData.Towers[_pick].Name} — {StatLine(TdData.Towers[_pick], 0, 0, 0)}  ·  칸을 눌러 배치, Esc 취소", hx, hy, 0xFFFFFFFF, 11);
        else Outlined(_tab == 0 ? $"{chapter} 병종" : $"{chapter} 영웅 — 하나씩만 · 둘레 타워를 세게 하는 오라", hx, hy, Dim, 11);
        int n = 0;
        foreach (int card in TabCards())
        {
            var def = TdData.Towers[card];
            var (x, y, _, _) = Layout.Card(n++);
            (x, y) = (ox + x, oy + y);
            bool built = HeroBuilt(def), poor = _gold < def.Cost;
            host.FillRect(x, y, CardW, CardH, _pick == card ? 0xFF3A5A30u : _hoverCard == card ? 0xFF2C3860u : 0xFF1E2640u);
            var clipBefore = host._uiClip;
            host._uiClip = (x + 1, y + 1, CardW - 2, CardH - 2);
            var sprite = _sprites.GetValueOrDefault(def.Chr);
            if (sprite != null) DrawSprite(sprite, ObsMotionTable.ActionStand, Facing.Down, 0, true, x + CardW / 2, y + CardH + 6, built || poor ? 0.45 : 1);
            host._uiClip = clipBefore;
            host.StrokeRect(x, y, CardW, CardH, _pick == card ? 0xFF90FF90u : def.Hero ? 0xFFB09040u : 0xFF404C70u);
            string cost = built ? "지음" : def.Cost.ToString();
            host.FillRect(x + 1, y + CardH - 14, CardW - 2, 13, 0xB0000000);
            Outlined(cost, x + CardW / 2 - cost.Length * 3 - 2, y + CardH - 14, built ? Dim : poor ? Red : Gold, 11);
            if (sprite == null) Outlined(def.Name.Length > 4 ? def.Name[..4] : def.Name, x + 4, y + 14, 0xFFFFFFFF, 10);
            // 단축키 — 왼쪽 위 숫자(OnKey 의 1~9 와 같은 차례, 열째부터는 키가 없다). n 은 위에서 이미 하나 늘었다
            if (n <= 9)
            {
                host.FillRect(x + 1, y + 1, 13, 14, 0xD0000000);
                Outlined(n.ToString(), x + 4, y + 1, built || poor ? Dim : 0xFFFFFFFFu, 11);
            }
            TowerDefenseIcons.Draw(host, def.Weapon, x + CardW - 1 - TowerDefenseIcons.Size, y + 1, built || poor);
        }
    }

    /// <summary>짚은 카드 · 고른 타워의 설명 — 짓기 칸 바로 위.</summary>
    private void DrawInfo(int ox, int oy)
    {
        int card = _hoverCard >= 0 ? _hoverCard : _pick;
        // 올리기 단추 위면 그 다음 타워를 보인다
        if (_selected is { } hs && _hoverButton is { } hb && hb.StartsWith("up:", StringComparison.Ordinal) && int.Parse(hb[3..]) is var hi && hi < hs.Def.Next.Length)
            card = Array.IndexOf(TdData.Towers, hs.Def.Next[hi]);
        string[]? lines = null;
        uint head = 0xFFFFFFFF;
        if (card >= 0)
        {
            var def = TdData.Towers[card];
            head = def.Hero ? Gold : 0xFFFFFFFF;
            lines = [$"{def.Name} — {def.Stats.Name}  ·  {def.Cost} 골드", StatLine(def, 0, 0, 0), WeaponNote(def)];
            if (def.Hero) lines = [.. lines, AuraText(def)];
        }
        else if (SkillTower is { } learner && _hoverSkill >= 0 && _hoverSkill < TowerDefenseSkills.Of(learner).Count)
        {
            lines = TowerDefenseSkills.Info(learner, _hoverSkill);
            head = 0xFF90E8FF;
        }
        else if (_selected is { } t)
        {
            head = t.Def.Hero ? Gold : 0xFFFFFFFF;
            var (p, h, r) = AuraOn(t);
            lines = [$"{t.Def.Name} — {t.Def.Stats.Name}  ·  처치 {t.Kills}  ·  이동(M)", StatLine(t.Def, p, h, r), WeaponNote(t.Def)];
            if (t.Def.Next.Length > 0) lines = [.. lines, $"올리기(U): {string.Join(" · ", t.Def.Next.Select(n => n.Name))}"];
            if (t.Def.Hero) lines = [.. lines, AuraText(t.Def)];
            if (p + h + r > 0) lines = [.. lines, $"오라 · 집중: {(p > 0 ? $"공격 +{p:P0} " : "")}{(h > 0 ? $"속도 +{h:P0} " : "")}{(r > 0 ? $"사거리 +{r:P0}" : "")}"];
        }
        if (lines == null) return;
        if (_selected != null) DrawTowerButtons(ox, oy);
        if (DrawInfoBeside(lines, head, ox, oy)) return;
        int w = _hoverSkill >= 0 && _selected != null ? 440 : 300, hgt = 8 + lines.Length * 16, x0 = ox + FieldX + 6, y0 = oy + FieldBottom - hgt - 6;
        // 옆에 두면 맵 칸이 좁아 넓은 상자(어빌리티)가 올리기 · 팔기 단추와 겹친다 — 단추 위로
        if (Layout.Side && _selected is { } up && card < 0 && w > 300) y0 -= 34 + up.Def.Next.Length * 30;
        // 맵에 대고 놓을 칸을 고르는 동안은 상자를 치운다 — 배치 칸 · 입구를 가렸다(td-22, 수치는 카드 위 제목 줄에). 고른 타워의 상자도 마우스가 그 밑을 짚으면 비킨다.
        bool onMap = Layout.OnMap(_mouse.X, _mouse.Y);
        bool placing = onMap && _hoverCard < 0 && (_pick >= 0 || _moving != null);
        bool under = onMap && _mouse.X >= FieldX + 6 && _mouse.X < FieldX + 6 + w && _mouse.Y >= y0 - oy;
        if (!placing && !under)
        {
            host.FillRect(x0, y0, w, hgt, 0xD0101828);
            host.StrokeRect(x0, y0, w, hgt, 0xFF6078A0);
            for (int i = 0; i < lines.Length; i++) host.UiText(lines[i], x0 + 8, y0 + 4 + i * 16, i == 0 ? head : 0xFFD8DCE8, i == 0 ? 12 : 11);
        }
    }

    /// <summary>고른 타워의 올리기 · 팔기 — 올리기를 짚어 다음 타워 설명이 떠 있는 동안에도 그린다. 안 그러면 짚는 순간 단추가 사라졌다(td-29).</summary>
    private void DrawTowerButtons(int ox, int oy)
    {
        foreach (var b in Buttons().Where(b => b.Id == "sell" || b.Id.StartsWith("up:", StringComparison.Ordinal)))
            host.Part1TitleScr.DrawButton(ox + b.X, oy + b.Y, b.W, b.H, b.Label, _hoverButton == b.Id);
    }

    /// <summary>
    /// 설명 상자를 화면 왼쪽 바깥 여백에 — 맵을 안 가린다(td-30). 좁은 폭에 맞춰 수치는 한 줄에 하나씩, 긴 글은 줄을 바꾼다.
    /// 창이 4:3 에 가까워 여백이 모자라면 거짓(전처럼 맵 왼쪽 아래에).
    /// </summary>
    private bool DrawInfoBeside(string[] lines, uint head, int ox, int oy)
    {
        const int Margin = 6, MinW = 90, MaxW = 200, Line = 16;
        int w = Math.Min(MaxW, ox - host._camX - 2 * Margin);
        if (w < MinW) return false;
        var rows = new List<(string Text, bool Head)>();
        for (int i = 0; i < lines.Length; i++)
            foreach (string part in lines[i].Split("  ·  "))
                foreach (string row in host.Mos.WrapText(part, w - 12, i == 0 ? 12 : 11)) rows.Add((row.Trim(), i == 0));
        int h = 8 + rows.Count * Line, x = ox - Margin - w, y = oy + TowerDefenseLayout.FrameH - h - Margin;
        host.FillRect(x, y, w, h, 0xFF101828);
        host.StrokeRect(x, y, w, h, 0xFF6078A0);
        for (int i = 0; i < rows.Count; i++) host.UiText(rows[i].Text, x + 6, y + 4 + i * Line, rows[i].Head ? head : 0xFFD8DCE8, rows[i].Head ? 12 : 11);
        return true;
    }

    private static string StatLine(TdTowerDef def, double power, double haste, double range)
    {
        var w = def.Stats;
        double reach = RangeOf(def) * (1 + range);
        return $"피해 {w.Damage * def.Power * (1 + power):0}  ·  간격 {w.Interval / (1 + haste):0.00}초  ·  사거리 {reach:0.0}칸";
    }

    private static string WeaponNote(TdTowerDef def) => def.Weapon switch
    {
        TdWeapon.Spear => $"창 — 겨눈 적 둘레 {def.Stats.Pierce}명까지 꿰뚫는다",
        TdWeapon.DualBlade => "쌍검 — 빠르게 여러 번 벤다",
        TdWeapon.Fist => "격투 — 맨몸으로 빠르게 여러 번 친다",
        TdWeapon.Whip => $"리본 · 요요 — 겨눈 적 둘레 {def.Stats.Pierce}명까지 휘둘러 친다",
        TdWeapon.GreatSword => "대검 — 둘레의 적까지 함께 벤다",
        TdWeapon.Bow => "활 — 멀리서 빠르게 쏜다",
        TdWeapon.Gun => "총 — 멀리서 세게 쏜다",
        TdWeapon.Beam => def.Stats.Pierce > 1 ? $"광선 — 겨눈 쪽 한 줄 {def.Stats.Pierce}명까지 꿰뚫는다" : "광선 — 멀리서 쏜다",
        TdWeapon.Magic => "마법 — 맞은 자리 둘레에 폭발",
        TdWeapon.Frost => $"냉기 — 맞은 자리 둘레 적을 {def.Stats.SlowSeconds:0}초 동안 {def.Stats.Slow:P0} 느리게",
        _ => "장검 — 고르게 센 근접 공격",
    };

    private static string AuraText(TdTowerDef def) => def.Aura switch
    {
        TdAura.Power => $"오라: 둘레 {TdData.AuraRange}칸 타워의 피해 +{def.AuraValue:P0}",
        TdAura.Haste => $"오라: 둘레 {TdData.AuraRange}칸 타워의 공격 속도 +{def.AuraValue:P0}",
        TdAura.Range => $"오라: 둘레 {TdData.AuraRange}칸 타워의 사거리 +{def.AuraValue:P0}",
        _ => "",
    };

    /// <summary>스테이지 고르기 — 편집기(타워 디펜스)에서 스테이지를 둘 이상 만들면 타이틀 단추가 이 창을 연다.</summary>
    private void DrawSelect(int ox, int oy)
    {
        host.FillRect(ox, oy, FrameW, 480, 0xFF0C1018);
        Outlined("타워 디펜스(개발중) — 스테이지", ox + FrameW / 2 - 110, oy + 40, Gold, 20);
        foreach (var (id, label, x, y, w, h) in Buttons()) host.Part1TitleScr.DrawButton(ox + x, oy + y, w, h, label, _hoverButton == id);
    }

    private void DrawResult(int ox, int oy)
    {
        host.FillRect(ox + FrameW / 2 - 170, oy + 150, 340, 145, 0xE0101828);
        host.StrokeRect(ox + FrameW / 2 - 170, oy + 150, 340, 145, _phase == Phase.Won ? Gold : Red);
        string title = _phase == Phase.Won ? "방어 성공!" : "방어 실패";
        Outlined(title, ox + FrameW / 2 - title.Length * 9, oy + 168, _phase == Phase.Won ? Gold : Red, 20);
        string sub = _phase == Phase.Won ? $"남은 생명 {_lives} · 타워 {_towers.Count}개" : $"웨이브 {_wave}/{_stage.Waves.Length} 에서 무너졌습니다";
        Outlined(sub, ox + FrameW / 2 - sub.Length * 5, oy + 208, 0xFFFFFFFF, 12);
        foreach (var (id, label, x, y, w, h) in Buttons()) host.Part1TitleScr.DrawButton(ox + x, oy + y, w, h, label, _hoverButton == id);
    }

    internal void Outlined(string text, int x, int y, uint color, float size)
    {
        host.UiText(text, x + 1, y + 1, 0xFF000000, size);
        host.UiText(text, x, y, color, size);
    }

    private void NameTag(string name, int sx, int sy, uint color)
    {
        host.FillRect(sx - 14, sy - 14, 28, 28, 0xA0203050);
        host.StrokeRect(sx - 14, sy - 14, 28, 28, color);
        Outlined(name.Length > 3 ? name[..3] : name, sx - 14, sy + 16, color, 10);
    }

    internal void Circle(int cx, int cy, int r, uint color)
    {
        if (r <= 0) return;
        int steps = Math.Max(24, r * 3);
        for (int i = 0; i < steps; i++)
        {
            double a = i * Math.PI * 2 / steps;
            int x = cx + (int)Math.Round(Math.Cos(a) * r), y = cy + (int)Math.Round(Math.Sin(a) * r * 0.8);
            if (InField(x, y)) host.SetPixel(x, y, color);
        }
    }

    internal void Ellipse(int cx, int cy, int rx, int ry, uint color)
    {
        for (int i = 0; i < 48; i++)
        {
            double a = i * Math.PI * 2 / 48;
            int x = cx + (int)Math.Round(Math.Cos(a) * rx), y = cy + (int)Math.Round(Math.Sin(a) * ry);
            if (InField(x, y)) host.SetPixel(x, y, color);
        }
    }

    private bool InField(int x, int y) => host._uiClip is not { } c || (x >= c.Left && x < c.Left + c.Width && y >= c.Top && y < c.Top + c.Height);
}
