using System.IO;
using DuelDx.Native;
using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 창토체스(사용자 요청 ct-1, 원본에 없다) — 타이틀의 「창토체스」 단추로 연다. 상점에서 파트1 · 파트2 인물을 사서 8×8 판의 아래쪽에 세우면
/// 저절로 싸운다. 같은 유닛 셋이 모이면 별이 오르고, 같은 세력 · 직업을 모으면 시너지가 켜진다. 정해진 적 라운드 20개를 이기면 끝.
/// </summary>
/// <remarks>규칙은 <see cref="ChessGame"/>, 싸움은 <see cref="ChessBattle"/>, 표는 <see cref="ChessData"/> — 여기는 입력과 그리기만 한다.</remarks>
internal sealed class ChessScene(GameWindow host)
{
    internal bool Open;

    // ── 화면 나누기(640×480 틀) ──
    private const int FrameW = 640, FrameH = 480, Top = 36, SideW = 112;
    private const int CellW = 52, CellH = 32, BoardX = SideW, BoardY = 74, BoardW = CellW * ChessData.Cols, BoardH = CellH * ChessData.Rows;
    private const int BenchY = 340, BenchH = 42, ShopY = 388, CardW = 82, CardH = 88;

    private const uint Gold = 0xFFFFD860, Red = 0xFFFF7070, Green = 0xFF80F080, Dim = 0xFF98A0B8, White = 0xFFFFFFFF;
    private static readonly uint[] CostColor = [0, 0xFFB0B8C8, 0xFF60D070, 0xFF60A0FF, 0xFFD070FF, 0xFFFFC040];
    private const int Bgm = 23, BuySound = 578;

    private enum Phase { Intro, Plan, Fight, Result, End }

    private Phase _phase;
    private ChessGame _game = new(new Random());
    private ChessBattle? _battle;
    private ChessSave _save = new();
    private readonly ChessArt _art = new(host);
    private readonly Random _rng = new();
    private ObtMapImage? _ground;

    private double _lastClock = -1, _rest, _resultAt, _leaveAsked = -99, _mergedAt = -99;
    private int _speed = 1;
    private bool _wonRound;
    private string _resultText = "";
    private ChessPiece? _held, _merged;
    private (int X, int Y) _mouse = (-1, -1), _pressed;

    private readonly Dictionary<ChessFighter, (double Length, double Rate)> _motion = [];
    private readonly List<(string Text, double X, double Y, double At, uint Color, float Size)> _floats = [];
    private readonly List<(double X, double Y, double At, int Obs, double Radius, uint Color)> _fx = [];
    private readonly List<(ChessFighter From, ChessFighter To, double At)> _lines = [];

    private TowerDefenseScene Paint => host.TowerDef;   // 테 두른 글 · 줄 · 원을 같이 쓴다

    // ── 열기 · 닫기 ──

    /// <summary><c>DUELDX_CHESS=N</c> 이면 타이틀을 거치지 않고 N 라운드로 바로 연다(화면 밖 시험). <c>DUELDX_CHESS_GOLD</c> · <c>DUELDX_CHESS_LEVEL</c> 로 골드 · 레벨.</summary>
    internal void OpenIfAsked()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("DUELDX_CHESS"), out int round) || round < 0) return;
        Start();
        if (round == 0) return;   // 0 은 설명 창에서 멈춘다
        NewGame();
        _game.Round = Math.Clamp(round, 1, ChessData.Rounds.Length);
        if (int.TryParse(Environment.GetEnvironmentVariable("DUELDX_CHESS_GOLD"), out int gold)) _game.Gold = gold;
        if (int.TryParse(Environment.GetEnvironmentVariable("DUELDX_CHESS_LEVEL"), out int level)) _game.Level = Math.Clamp(level, 1, ChessData.MaxLevel);
    }

    internal void Start()
    {
        host.TitleScr._titleOpen = false;
        host.Mos._mosesOpen = false;
        if (host._part1TitleScr is { } p1) p1._open = false;
        if (host.Cols != TitleBoardCols || host.Rows != TitleBoardRows) { host.ResizeBoard(TitleBoardCols, TitleBoardRows); host._battleLoaded = false; }
        Open = true;
        _save = ChessSave.Load();
        _phase = Phase.Intro;
        _art.Load();
        try { _ground ??= ObtMap.Load(AssetPack.MapPath(TdData.FallbackMap.File)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException) { }   // 바닥 그림이 없으면 단색
        host.StopMusic();
        host.PlayMusicFile(Bgm, loop: true);
        host.EnterSceneFade();
    }

    private void NewGame()
    {
        _game = new ChessGame(new Random());
        _game.Begin();
        _battle = null;
        _held = null;
        ClearEffects();
        _phase = Phase.Plan;
    }

    private void ClearEffects() { _floats.Clear(); _fx.Clear(); _lines.Clear(); _motion.Clear(); }

    /// <summary>타이틀로 — 하던 판이 있으면 한 번 더 눌러야 나간다(판은 저장되지 않는다).</summary>
    private void Leave()
    {
        bool playing = _phase is Phase.Plan or Phase.Fight or Phase.Result;
        if (playing && host._lastTime - _leaveAsked > 3)
        {
            _leaveAsked = host._lastTime;
            Say("한 번 더 누르면 나갑니다 — 하던 판은 저장되지 않습니다");
            return;
        }
        if (playing && _game.Round > 1) _save.Record(_game);
        host.LeaveScene(() =>
        {
            Open = false;
            host.StopMusic();
            host.TitleScr.OpenTitle();
        });
    }

    /// <summary>알림 한 줄 — 공용 알림(host.Toast)은 상점 카드를 가려, 벤치 바로 위에 따로 띄운다.</summary>
    private void Say(string text) => (_note, _noteAt) = (text, host._lastTime);
    private string _note = "";
    private double _noteAt = -99;

    private void DrawNote(int ox, int oy)
    {
        if (host._lastTime - _noteAt > 2.2) return;
        int w = host.UiGetText(_note, White, 13).W + 20, x = ox + (FrameW - w) / 2, y = oy + BenchY - 34;
        host.UiFill(x, y, w, 24, 0xE0101828);
        host.UiStroke(x, y, w, 24, 0xFF6078A0);
        host.UiText(_note, x + 10, y + 4, White, 13);
    }

    // ── 진행 ──

    private void BeginFight()
    {
        if (_phase != Phase.Plan) return;
        _held = null;
        _game.FillBoard();
        if (_game.BoardCount == 0) { Say("상점에서 유닛을 사서 판에 세우세요"); return; }
        ClearEffects();
        _battle = new ChessBattle(_game.Board, _game.Round, _rng);
        foreach (var f in _battle.Fighters)
        {
            // 모션이 공격 간격보다 길면 그만큼 빨리 돌리고, 타격 키에 맞춰 피해가 난다
            var (len, hit) = _art.Timing(f.Def, f.Mine ? Facing.Up : Facing.Down);
            double rate = Math.Max(1, len / f.Interval);
            _motion[f] = (len, rate);
            f.Windup = hit / rate;
        }
        _rest = 0;
        _phase = Phase.Fight;
    }

    private void Advance()
    {
        double now = host._lastTime, dt = _lastClock < 0 ? 0 : Math.Clamp(now - _lastClock, 0, 0.1);
        _lastClock = now;
        if (host.SceneFading) return;
        if (_phase == Phase.Fight && _battle is { } b)
        {
            _rest += dt * _speed;
            while (_rest >= ChessBattle.Tick && !b.Done)
            {
                _rest -= ChessBattle.Tick;
                b.Step();
                Show(b);
            }
            if (b.Done) EndFight(b);
        }
        else if (_phase == Phase.Result && now - _resultAt > 2.2) NextRound();
    }

    private void EndFight(ChessBattle b)
    {
        _wonRound = b.Won;
        int round = _game.Round, left = b.Alive(false);
        var (damage, income) = _game.Finish(b.Won, left);
        bool again = !b.Won && round == ChessData.Rounds.Length && !_game.Over;
        _resultText = b.Won ? $"골드 +{income}" : $"생명 -{damage}  ·  골드 +{income}{(b.Now >= ChessBattle.MaxSeconds ? "  ·  시간 초과" : "")}{(again ? "  ·  마지막 라운드 다시" : "")}";
        _resultAt = host._lastTime;
        if (_game.Over) { _save.Record(_game); _phase = Phase.End; }
        else _phase = Phase.Result;
    }

    private void NextRound()
    {
        if (_phase != Phase.Result) return;
        _battle = null;
        ClearEffects();
        _phase = Phase.Plan;
    }

    /// <summary>싸움에서 난 일을 소리 · 그림으로.</summary>
    private void Show(ChessBattle b)
    {
        foreach (var e in b.Events)
        {
            var (x, y) = Foot(e.From.X, e.From.Y);
            float pan = host.Mos.MosesOrigin().X + (float)x;
            switch (e.Kind)
            {
                case ChessEventKind.Attack:
                    _art.AttackSounds(e.From.Def, FacingOf(e.From), pan, _speed * _motion[e.From].Rate);
                    break;
                case ChessEventKind.Shoot:
                    _art.ShootSound(e.From.Def, pan);
                    break;
                case ChessEventKind.Skill:
                    _floats.Add((e.From.Stats.Skill, x, y - 58, b.Now, 0xFF90E8FF, 12));
                    if (e.From.Def.Class == ChessClass.Spear) _lines.Add((e.From, e.To!, b.Now));
                    if (e.From.Def.Class == ChessClass.Great) _fx.Add((x, y, b.Now, 0, CellW * 1.4, 0xFFC040));
                    if (e.From.Stats.Range == 1) _art.SkillSound(e.From.Def, pan);
                    break;
                case ChessEventKind.Hit:
                    var (tx, ty) = Foot(e.To!.X, e.To.Y);
                    _fx.Add((tx, ty - 18, b.Now, e.Crit ? _art.BurstObs(e.From.Def) : 0, 0, 0xFFE080));
                    if (e.Crit) _floats.Add(($"{e.Amount:0}", tx + _rng.Next(-8, 9), ty - 46, b.Now, e.To.Mine ? Red : Gold, 12));
                    break;
            }
        }
        b.Events.Clear();
        _fx.RemoveAll(f => b.Now - f.At > 0.6);
        _floats.RemoveAll(f => b.Now - f.At > 0.9);
        _lines.RemoveAll(l => b.Now - l.At > 0.35);
    }

    private static Facing FacingOf(ChessFighter f)
    {
        double dx, dy;
        if (f.X != f.Col || f.Y != f.Row) (dx, dy) = (f.Col - f.FromX, f.Row - f.FromY);
        else if (f.Target is { } t) (dx, dy) = (t.X - f.X, t.Y - f.Y);
        else return f.Mine ? Facing.Up : Facing.Down;
        return Math.Abs(dx) > Math.Abs(dy) ? dx > 0 ? Facing.Right : Facing.Left : dy > 0 ? Facing.Down : Facing.Up;
    }

    // ── 자리 ──

    /// <summary>판 칸의 발 자리(틀 좌표).</summary>
    private static (double X, double Y) Foot(double col, double row) => (BoardX + (col + 0.5) * CellW, BoardY + (row + 0.75) * CellH);

    private static (int X, int Y) BenchFoot(int col) => (BoardX + col * CellW + CellW / 2, BenchY + BenchH - 8);

    private static bool Inside(int x, int y, int w, int h, (int X, int Y) p) => p.X >= x && p.X < x + w && p.Y >= y && p.Y < y + h;

    /// <summary>마우스가 짚은 판 칸(줄 0~7)이나 벤치 칸(줄 −1). 아니면 null.</summary>
    private static (int Col, int Row)? SpotAt((int X, int Y) p) =>
        Inside(BoardX, BoardY, BoardW, BoardH, p) ? ((p.X - BoardX) / CellW, (p.Y - BoardY) / CellH)
        : Inside(BoardX, BenchY, BoardW, BenchH, p) ? ((p.X - BoardX) / CellW, -1) : null;

    private static (int X, int Y) Card(int i) => (BoardX + 1 + i * (CardW + 1), ShopY);

    private static int CardAt((int X, int Y) p)
    {
        for (int i = 0; i < ChessData.ShopSize; i++) if (Card(i) is var (x, y) && Inside(x, y, CardW, CardH, p)) return i;
        return -1;
    }

    private IEnumerable<(string Id, string Label, int X, int Y, int W, int H)> Buttons()
    {
        switch (_phase)
        {
            case Phase.Intro:
                yield return ("start", "시작 (Space)", 200, 392, 120, 28);
                yield return ("leave", "타이틀로", 330, 392, 110, 28);
                yield break;
            case Phase.End:
                yield return ("start", "다시 하기", 210, 258, 105, 28);
                yield return ("leave", "타이틀로", 325, 258, 105, 28);
                yield break;
        }
        yield return ("speed", $"속도 x{_speed}", FrameW - 150, 6, 70, 24);
        yield return ("leave", "나가기", FrameW - 76, 6, 70, 24);
        yield return ("exp", _game.Level >= ChessData.MaxLevel ? "최고 레벨" : $"경험치 {ChessData.ExpCost} (F)", 4, ShopY + 22, SideW - 8, 28);
        yield return ("reroll", $"새로 {ChessData.RerollCost} (D)", 4, ShopY + 54, SideW - 8, 28);
        yield return ("lock", _game.Locked ? "상점 잠김 (L)" : "상점 잠금 (L)", FrameW - SideW + 4, ShopY + 4, SideW - 8, 24);
        yield return ("fight", _phase == Phase.Plan ? "전투! (Space)" : _phase == Phase.Fight ? "전투 중" : "다음 (Space)", FrameW - SideW + 4, ShopY + 34, SideW - 8, 48);
        if (_held is { } p) yield return ("sell", $"팔기 +{p.Value} (E)", FrameW - SideW + 4, BenchY + 10, SideW - 8, 26);
    }

    private string? ButtonAt((int X, int Y) p) => Buttons().FirstOrDefault(b => Inside(b.X, b.Y, b.W, b.H, p)).Id;

    // ── 입력 ──

    private (int X, int Y) Local(int bx, int by) { var (ox, oy) = host.Mos.MosesOrigin(); return (bx - ox, by - oy); }

    internal void UpdateHover(int bx, int by) { if (Open) _mouse = Local(bx, by); }

    internal bool OnClick(int bx, int by)
    {
        if (!Open) return false;
        _mouse = _pressed = Local(bx, by);
        if (ButtonAt(_mouse) is { } id) { Press(id); return true; }
        if (_phase == Phase.Result && SpotAt(_mouse) is { Row: >= 0 }) { NextRound(); return true; }
        if (_phase is Phase.Intro or Phase.End) return true;
        if (CardAt(_mouse) is var card and >= 0) { Buy(card); return true; }
        if (SpotAt(_mouse) is not { } spot) { _held = null; return true; }
        if (_held != null) { Drop(spot); return true; }
        _held = spot.Row >= 0 && _phase != Phase.Plan ? null : _game.At(spot.Col, spot.Row);
        return true;
    }

    /// <summary>왼쪽 단추를 뗐다 — 집은 칸이 아닌 곳이면 끌어다 놓은 것이다(같은 칸이면 집은 채로, 다음 클릭에 놓는다).</summary>
    internal void OnRelease()
    {
        if (!Open || _held == null || SpotAt(_pressed) is not { } from || (from.Col, from.Row) != (_held.Col, _held.Row)) return;
        if (SpotAt(_mouse) is { } to) { if (to != from) Drop(to); }
        else if (Inside(BoardX, ShopY, BoardW, CardH, _mouse)) Sell();   // 상점 위로 끌면 판다
    }

    private void Drop((int Col, int Row) spot)
    {
        if (_held is not { } p) return;
        _held = null;
        if (_phase != Phase.Plan && spot.Row >= 0) { Say("전투 중에는 벤치만 옮길 수 있습니다"); return; }
        if (_game.Move(p, spot.Col, spot.Row) is { } why) Say(why);
    }

    private void Sell()
    {
        // 짚고 있는 유닛도 바로 판다(E)
        var p = _held ?? (SpotAt(_mouse) is { } s && (s.Row < 0 || _phase == Phase.Plan) ? _game.At(s.Col, s.Row) : null);
        _held = null;
        if (p == null) return;
        _game.Sell(p);
        host.Play(BuySound);
    }

    private void Buy(int slot)
    {
        if (_game.Shop[slot] < 0) return;
        if (_game.Buy(slot) is { } why) { Say(why); return; }
        host.Play(BuySound);
        if (_held != null && !_game.Pieces.Contains(_held)) _held = null;   // 합쳐져 사라졌다
        if (_game.JustMerged is not { } m) return;
        (_merged, _mergedAt, _game.JustMerged) = (m, host._lastTime, null);
        Say($"{m.Def.Name} {new string('★', m.Star)}");
    }

    private void Press(string id)
    {
        string? why = null;
        switch (id)
        {
            case "start": NewGame(); break;
            case "leave": Leave(); break;
            case "speed": _speed = _speed % 3 + 1; break;
            case "exp": why = _game.BuyExp(); break;
            case "reroll": why = _game.Reroll(); break;
            case "lock": _game.Locked = !_game.Locked; break;
            case "sell": Sell(); break;
            case "fight": if (_phase == Phase.Plan) BeginFight(); else if (_phase == Phase.Result) NextRound(); break;
        }
        if (why != null) Say(why);
    }

    internal bool OnRightClick()
    {
        if (!Open) return false;
        _held = null;
        return true;
    }

    internal bool OnKey(int key)
    {
        if (!Open) return false;
        if (key == Win32.VK_ESCAPE) { if (_held != null) _held = null; else Leave(); return true; }
        if (_phase is Phase.Intro or Phase.End) { if ((key is Win32.VK_SPACE or 0x0D) && (_phase == Phase.Intro || host._lastTime - _resultAt > 1)) NewGame(); return true; }   // 전투를 넘기려던 Space 가 끝난 창까지 넘기지 않게
        if (key is >= '1' and <= '5') Buy(key - '1');
        else if (key == Win32.VK_SPACE) Press("fight");
        else if (key == 'D') Press("reroll");
        else if (key == 'F') Press("exp");
        else if (key == 'L') Press("lock");
        else if (key is 'E' or 0x2E) Sell();
        else if (key == Win32.VK_TAB) Press("speed");
        return true;
    }

    // ── 그리기 ──

    internal void Draw()
    {
        if (!Open) return;
        Advance();
        var (ox, oy) = host.Mos.MosesOrigin();
        host.FillRect(host._camX, host._camY, host.ViewWidth, host.ViewHeight, 0xFF000000);
        DrawGround(ox, oy);
        if (_phase == Phase.Intro) { DrawIntro(ox, oy); DrawButtons(ox, oy); DrawNote(ox, oy); return; }

        DrawTiles(ox, oy);
        if (_battle != null) DrawBattle(ox, oy, _battle); else DrawPlan(ox, oy);
        DrawBench(ox, oy);
        DrawTopBar(ox, oy);
        DrawShop(ox, oy);
        DrawTraits(ox, oy);
        DrawInfo(ox, oy);
        if (_phase == Phase.Result) DrawBanner(ox, oy);
        if (_phase == Phase.End) DrawEnd(ox, oy);
        DrawButtons(ox, oy);
        if (_art.Loading) Paint.Outlined(_art.Progress, ox + BoardX + 6, oy + Top + 4, Dim, 11);
        DrawNote(ox, oy);
    }

    private void DrawButtons(int ox, int oy)
    {
        string? hot = ButtonAt(_mouse);
        foreach (var (id, label, x, y, w, h) in Buttons()) host.Part1TitleScr.DrawButton(ox + x, oy + y, w, h, label, hot == id || id == "lock" && _game.Locked);
    }

    /// <summary>바닥 — 사막 맵의 가운데를 어둡게 깐다.</summary>
    private void DrawGround(int ox, int oy)
    {
        if (_ground is { } m && m.Width >= FrameW && m.Height >= FrameH)
        {
            var src = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(m.Bgra.AsSpan());
            int mx = (m.Width - FrameW) / 2, my = (m.Height - FrameH) / 2;
            int x0 = Math.Max(0, -ox), len = Math.Min(FrameW, host.BoardWidth - ox) - x0;
            for (int y = 0; y < FrameH && len > 0; y++)
                if (oy + y >= 0 && oy + y < host.BoardHeight) src.Slice((my + y) * m.Width + mx + x0, len).CopyTo(host._fb.AsSpan((oy + y) * host.BoardWidth + ox + x0, len));
        }
        host.FillRect(ox, oy, FrameW, FrameH, 0xA0101420);
    }

    private void DrawTiles(int ox, int oy)
    {
        for (int r = 0; r < ChessData.Rows; r++)
            for (int c = 0; c < ChessData.Cols; c++)
            {
                bool mine = r >= ChessData.Rows / 2;
                uint tint = mine ? (c + r) % 2 == 0 ? 0x503868B0u : 0x502C5490u : (c + r) % 2 == 0 ? 0x50A04848u : 0x50843838u;
                host.FillRect(ox + BoardX + c * CellW, oy + BoardY + r * CellH, CellW - 1, CellH - 1, tint);
            }
        for (int c = 0; c < ChessData.BenchSize; c++)
        {
            host.FillRect(ox + BoardX + c * CellW, oy + BenchY, CellW - 1, BenchH, 0x90202840);
            host.StrokeRect(ox + BoardX + c * CellW, oy + BenchY, CellW - 1, BenchH, 0xFF404C70);
        }
        if (_held == null || SpotAt(_mouse) is not { } s || s.Row is >= 0 and < ChessData.Rows / 2) return;
        host.StrokeRect(ox + BoardX + s.Col * CellW, oy + (s.Row < 0 ? BenchY : BoardY + s.Row * CellH), CellW - 1, s.Row < 0 ? BenchH : CellH - 1, White);
    }

    private void DrawPlan(int ox, int oy)
    {
        var items = new List<(int Row, Action Draw)>();
        foreach (var f in _game.Enemy.Foes)
            items.Add((f.Row, () => { var (x, y) = Foot(f.Col, f.Row); Standing(ox + (int)x, oy + (int)y, ChessData.Units[f.Unit], f.Star, Facing.Down, 1, false); }));
        foreach (var p in _game.Board)
            items.Add((p.Row, () => { var (x, y) = Foot(p.Col, p.Row); Piece(ox + (int)x, oy + (int)y, p, Facing.Up); }));
        foreach (var (_, draw) in items.OrderBy(i => i.Row)) draw();
    }

    private void DrawBench(int ox, int oy)
    {
        foreach (var p in _game.Pieces.Where(p => !p.OnBoard)) { var (x, y) = BenchFoot(p.Col); Piece(ox + x, oy + y, p, Facing.Down); }
        // 집은 유닛은 마우스를 따라온다
        if (_held is { } h && _mouse.X >= 0) _art.Draw(h.Def, ObsMotionTable.ActionStand, Facing.Down, host._lastTime, true, ox + _mouse.X, oy + _mouse.Y + 20, 0.75);
    }

    private void Piece(int sx, int sy, ChessPiece p, Facing facing)
    {
        Standing(sx, sy, p.Def, p.Star, facing, p == _held ? 0.4 : 1, true);
        double age = host._lastTime - _mergedAt;
        if (p == _merged && age is >= 0 and < 0.8) Paint.Circle(sx, sy - 16, 8 + (int)(age * 50), 0x00FFD860 | (uint)((1 - age / 0.8) * 255) << 24);
    }

    private void Standing(int sx, int sy, ChessUnitDef def, int star, Facing facing, double fade, bool mine)
    {
        Paint.Ellipse(sx, sy, 15, 6, CostColor[def.Cost]);
        _art.Draw(def, ObsMotionTable.ActionStand, facing, host._lastTime, true, sx, sy, fade);
        Stars(sx, sy + 3, star, mine);
    }

    /// <summary>발밑의 별 — 작은 마름모. 내 것은 금빛, 적은 붉은빛.</summary>
    private void Stars(int cx, int y, int star, bool mine)
    {
        for (int i = 0; i < star; i++)
        {
            int x = cx - star * 4 + i * 8 + 4;
            for (int d = -3; d <= 3; d++)
            {
                int w = 3 - Math.Abs(d);
                host.FillRect(x - w, y + d, w * 2 + 1, 1, Math.Abs(d) == 3 ? 0xFF000000 : mine ? Gold : 0xFFFF9080);
            }
        }
    }

    private void DrawBattle(int ox, int oy, ChessBattle b)
    {
        foreach (var f in b.Fighters.Where(f => f.Alive || b.Now - f.DeadAt < 0.8).OrderBy(f => f.Y))
        {
            var (x, y) = Foot(f.X, f.Y);
            int sx = ox + (int)x, sy = oy + (int)y;
            var facing = FacingOf(f);
            if (!f.Alive)
            {
                _art.Draw(f.Def, BattleScene.HitAction, facing, b.Now - f.DeadAt, false, sx, sy, 1 - (b.Now - f.DeadAt) / 0.8);
                continue;
            }
            var (len, rate) = _motion[f];
            double age = (b.Now - f.AttackAt) * rate;
            Paint.Ellipse(sx, sy, 15, 6, f.Mine ? 0xFF60A0FFu : 0xFFFF6060u);
            int top = f.Moving(b.Now) ? _art.Draw(f.Def, ObsMotionTable.ActionWalk, facing, b.Now, true, sx, sy)
                    : age < len ? _art.Draw(f.Def, _art.Attack(f.Def).Action, facing, age, false, sx, sy)
                    : _art.Draw(f.Def, ObsMotionTable.ActionStand, facing, b.Now, true, sx, sy);
            Stars(sx, sy + 3, f.Star, f.Mine);
            if (b.Now < f.StunUntil) Paint.Ellipse(sx, top - 2, 9, 3, 0xFFFFFF60);
            int bar = Math.Max(oy + Top + 2, Math.Max(top, sy - 54) - 8);
            host.FillRect(sx - 18, bar - 1, 36, 7, 0xFF000000);
            host.FillRect(sx - 17, bar, (int)(34 * f.Hp / f.MaxHp), 3, f.Mine ? 0xFF50D060u : 0xFFE04848u);
            host.FillRect(sx - 17, bar + 4, (int)(34 * Math.Min(1, f.Mana / ChessBattle.FullMana)), 1, 0xFF60B0FF);
        }
        foreach (var s in b.Shots)
        {
            var (x, y) = Foot(s.X, s.Y);
            var (tx, ty) = Foot(s.Target.X, s.Target.Y);
            int sx = ox + (int)x, sy = oy + (int)y - 22;
            uint color = _art.ShotColor(s.From.Def) & 0x00FFFFFF;
            if (s.From.Def.Class == ChessClass.Mage || s.Skill)
            {
                int r = s.Skill ? 7 : 4;
                host.FillRect(sx - r, sy - r, r * 2, r * 2, color | 0x50000000);
                host.FillRect(sx - r / 2, sy - r / 2, r, r, color | 0xC0000000);
                host.FillRect(sx - 1, sy - 1, 3, 3, White);
                continue;
            }
            double dx = tx - x, dy = ty - y, d = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            Paint.Line(sx, sy, sx - (int)(dx / d * 12), sy - (int)(dy / d * 12), color | 0xFF000000, 1);
        }
        foreach (var (from, to, at) in _lines)
        {
            var (x1, y1) = Foot(from.X, from.Y);
            int dx = Math.Sign(to.Col - from.Col) * CellW * 3, dy = Math.Sign(to.Row - from.Row) * CellH * 3;
            uint a = (uint)((1 - (b.Now - at) / 0.35) * 220) << 24;
            Paint.Line(ox + (int)x1, oy + (int)y1 - 18, ox + (int)x1 + dx, oy + (int)y1 - 18 + dy, 0x00A0E0FF | a >> 1 & 0xFF000000, 7);
            Paint.Line(ox + (int)x1, oy + (int)y1 - 18, ox + (int)x1 + dx, oy + (int)y1 - 18 + dy, 0x00FFFFFF | a, 3);
        }
        foreach (var (x, y, at, obs, radius, color) in _fx)
        {
            int sx = ox + (int)x, sy = oy + (int)y, tick = (int)((b.Now - at) * TicksPerSecond);
            if (radius > 0) { Paint.Circle(sx, sy, (int)(radius * Math.Min(1, (b.Now - at) * 4)), color | (uint)((1 - (b.Now - at) / 0.6) * 220) << 24); continue; }
            if (obs > 0 && host.DrawUi(Part1Game.ObsBase + obs, 0, tick, sx, sy, UiBlend.Add, loop: false)) continue;
            host.DrawUi(BattleScene.HitEffectObs, 0, tick, sx, sy, UiBlend.Add, loop: false);
        }
        foreach (var (text, x, y, at, color, size) in _floats)
            Paint.Outlined(text, ox + (int)x - host.UiGetText(text, color, size).W / 2, oy + Math.Max(Top + 2, (int)(y - (b.Now - at) * 26)), color, size);
    }

    private void DrawTopBar(int ox, int oy)
    {
        host.FillRect(ox, oy, FrameW, Top, 0xFF10141E);
        host.FillRect(ox, oy + Top - 1, FrameW, 1, 0xFF404C70);
        Paint.Outlined($"생명 {_game.Life}", ox + 8, oy + 9, _game.Life <= 30 ? Red : Green, 14);
        Paint.Outlined($"골드 {_game.Gold}", ox + 90, oy + 9, Gold, 14);
        string streak = _game.Streak >= 2 ? $"{_game.Streak}연승" : _game.Streak <= -2 ? $"{-_game.Streak}연패" : "";
        Paint.Outlined($"이자 +{_game.Interest}{(_game.StreakGold > 0 ? $"  {streak} +{_game.StreakGold}" : "")}", ox + 172, oy + 11, Dim, 11);
        // 싸움이 끝나는 순간 규칙은 이미 다음 라운드다 — 보이는 판이 남아 있는 동안은 상대 이름을 안 바꾼다
        if (_phase is Phase.Result) return;
        var (name, boss, _) = _game.Enemy;
        Paint.Outlined($"라운드 {_game.Round}/{ChessData.Rounds.Length}", ox + 300, oy + 3, White, 13);
        Paint.Outlined(boss ? $"우두머리 — {name}" : name, ox + 300, oy + 19, boss ? Red : Dim, 11);
    }

    private void DrawShop(int ox, int oy)
    {
        host.FillRect(ox, oy + ShopY - 3, FrameW, FrameH - ShopY + 3, 0xFF141A2C);
        host.FillRect(ox, oy + ShopY - 3, FrameW, 1, 0xFF6078A0);
        bool max = _game.Level >= ChessData.MaxLevel;
        Paint.Outlined($"레벨 {_game.Level}{(max ? "" : $"  {_game.Exp}/{ChessData.ExpNeed[_game.Level]}")}", ox + 6, oy + ShopY + 2, White, 12);
        int hover = CardAt(_mouse);
        for (int i = 0; i < ChessData.ShopSize; i++)
        {
            var (x, y) = Card(i);
            (x, y) = (ox + x, oy + y);
            if (_game.Shop[i] < 0) { host.FillRect(x, y, CardW, CardH, 0xFF101624); host.StrokeRect(x, y, CardW, CardH, 0xFF2C3450); continue; }
            var def = ChessData.Units[_game.Shop[i]];
            bool poor = _game.Gold < def.Cost;
            int same = _game.Pieces.Count(p => p.Unit == _game.Shop[i] && p.Star == 1);
            host.FillRect(x, y, CardW, CardH, hover == i ? 0xFF2C3860u : 0xFF1E2640u);
            var clip = host._uiClip;
            host._uiClip = (x + 1, y + 1, CardW - 2, CardH - 2);
            _art.Draw(def, ObsMotionTable.ActionStand, Facing.Down, host._lastTime, true, x + CardW - 22, y + 62, poor ? 0.45 : 1);
            host._uiClip = clip;
            // 이미 가진 것은 테를 밝게 — 이걸로 셋이 되면 금빛
            host.StrokeRect(x, y, CardW, CardH, same >= 2 ? Gold : same == 1 ? White : CostColor[def.Cost]);
            Paint.Outlined($"{i + 1}", x + 4, y + 2, Dim, 10);
            Paint.Outlined($"{def.Cost}", x + 14, y + 1, poor ? Red : Gold, 13);
            Paint.Outlined(ChessData.Classes[def.Class].Name, x + 4, y + 20, Dim, 10);
            if (same > 0) Paint.Outlined($"보유 {same}", x + 4, y + 34, same >= 2 ? Gold : White, 10);
            host.FillRect(x + 1, y + CardH - 27, CardW - 2, 26, 0xC0000000);
            float size = 11;
            while (size > 8 && host.UiGetText(def.Name, White, size).W > CardW - 6) size -= 0.5f;   // 긴 이름은 줄여 카드 안에
            Paint.Outlined(def.Name, x + 4, y + CardH - 27, CostColor[def.Cost], size);
            Paint.Outlined(ChessData.Factions[def.Faction].Name, x + 4, y + CardH - 14, Dim, 9);
        }
    }

    private void DrawTraits(int ox, int oy)
    {
        host.FillRect(ox, oy + Top, SideW - 4, ShopY - 3 - Top, 0xC0101828);
        Paint.Outlined($"시너지  {_game.BoardCount}/{_game.Level}명", ox + 6, oy + Top + 4, _game.BoardCount < _game.Level ? Gold : Dim, 11);
        var traits = ChessData.Traits(_game.Board.Select(p => p.Unit));
        const int First = Top + 22, Line = 29;
        for (int i = 0; i < traits.Count; i++)
        {
            var (name, count, tiers, active, _) = traits[i];
            int y = oy + First + i * Line;
            uint color = active == 0 ? Dim : active == tiers.Length ? Gold : White;
            if (active > 0) host.FillRect(ox + 2, y - 1, SideW - 8, Line - 2, 0x603868B0);
            Paint.Outlined(name, ox + 6, y, color, 11);
            Paint.Outlined($"{count} / {string.Join("·", tiers.Select(t => t.Need))}", ox + 6, y + 13, color, 10);
        }
        int hover = _mouse.X is >= 0 and < SideW - 4 && _mouse.Y >= First ? (_mouse.Y - First) / Line : -1;
        if (hover < 0 || hover >= traits.Count) return;
        var h = traits[hover];
        int ty = oy + Math.Min(First + hover * Line, ShopY - 80);
        host.UiFill(ox + SideW, ty, 210, 24 + h.Tiers.Length * 16, 0xF0101828);
        host.UiStroke(ox + SideW, ty, 210, 24 + h.Tiers.Length * 16, 0xFF6078A0);
        host.UiText($"{h.Name} 유닛에게", ox + SideW + 8, ty + 4, Gold, 12);
        for (int i = 0; i < h.Tiers.Length; i++) host.UiText($"{h.Tiers[i].Need}명: {h.Tiers[i].Text}", ox + SideW + 8, ty + 21 + i * 16, i == h.Active - 1 ? White : Dim, 11);
    }

    /// <summary>짚은(집은) 유닛의 설명 — 없으면 싸우는 동안은 준 피해 순위, 아니면 도움말.</summary>
    private void DrawInfo(int ox, int oy)
    {
        int x = ox + FrameW - SideW + 4, y = oy + Top;
        host.FillRect(x, y, SideW - 4, ShopY - 3 - Top, 0xC0101828);
        x += 5;
        if (Pointed() is var (def, star))
        {
            var c = ChessData.Classes[def.Class];
            double k = ChessData.CostPower[def.Cost] * ChessData.StarPower[star];
            y += 4;
            Text($"{def.Name}", CostColor[def.Cost], 13);
            Text($"{new string('★', star)}  비용 {def.Cost}", Gold, 11);
            Text(ChessData.Factions[def.Faction].Name, White, 11);
            Text(c.Name, White, 11);
            y += 4;
            Text($"HP {c.Hp * k:0}", 0xFFD8DCE8, 11);
            Text($"공격 {c.Attack * k:0}", 0xFFD8DCE8, 11);
            Text($"간격 {c.Interval:0.00}초", 0xFFD8DCE8, 11);
            Text($"사거리 {c.Range}칸", 0xFFD8DCE8, 11);
            Text($"방어 {c.Armor}", 0xFFD8DCE8, 11);
            y += 4;
            Text($"기술: {c.Skill}", 0xFF90E8FF, 11);
            Text(c.SkillText, 0xFFD8DCE8, 11);
            return;
        }
        y += 4;
        if (_battle is { } b)
        {
            Text("준 피해", Dim, 11);
            var list = b.Fighters.Where(f => f.Mine).OrderByDescending(f => f.Dealt).ToList();
            double most = Math.Max(1, list[0].Dealt);
            foreach (var f in list)
            {
                host.FillRect(x, y + 14, (int)((SideW - 16) * f.Dealt / most), 3, f.Alive ? 0xFF50D060u : 0xFF607080u);
                Paint.Outlined($"{f.Def.Name} {f.Dealt:0}", x, y, f.Alive ? White : Dim, 10);
                y += 20;
            }
            return;
        }
        foreach (string s in (string[])["유닛을 끌어 아래쪽 파란 칸에 세웁니다.", "같은 유닛 셋이 모이면 별이 오릅니다.", "골드 10마다 이자 +1 (최대 5).", "E: 짚은 유닛 팔기", "상점으로 끌어도 팔립니다."])
        {
            Text(s, Dim, 11);
            y += 5;
        }

        void Text(string text, uint color, float size)
        {
            foreach (string row in host.Mos.WrapText(text, SideW - 14, size)) { Paint.Outlined(row.Trim(), x, y, color, size); y += 15; }
        }
    }

    private (ChessUnitDef Def, int Star)? Pointed()
    {
        if (_held is { } h) return (h.Def, h.Star);
        if (CardAt(_mouse) is var card and >= 0) return _game.Shop[card] < 0 ? null : (ChessData.Units[_game.Shop[card]], 1);
        if (SpotAt(_mouse) is not { } s) return null;
        if (s.Row >= 0 && _battle is { } b) return b.Fighters.FirstOrDefault(f => f.Alive && f.Col == s.Col && f.Row == s.Row) is { } f ? (f.Def, f.Star) : null;
        if (_game.At(s.Col, s.Row) is { } p) return (p.Def, p.Star);
        return s.Row >= 0 && _game.Enemy.Foes.FirstOrDefault(f => f.Col == s.Col && f.Row == s.Row) is { } foe ? (ChessData.Units[foe.Unit], foe.Star) : null;
    }

    private void Centered(string text, int cx, int y, uint color, float size) => Paint.Outlined(text, cx - host.UiGetText(text, color, size).W / 2, y, color, size);

    private void DrawBanner(int ox, int oy)
    {
        host.UiFill(ox + BoardX + 60, oy + 160, BoardW - 120, 70, 0xD0101828);
        host.UiStroke(ox + BoardX + 60, oy + 160, BoardW - 120, 70, _wonRound ? Gold : Red);
        Centered(_wonRound ? "승리!" : "패배", ox + FrameW / 2, oy + 166, _wonRound ? Gold : Red, 22);
        Centered(_resultText, ox + FrameW / 2, oy + 202, White, 13);
    }

    private void DrawEnd(int ox, int oy)
    {
        host.UiFill(ox + 170, oy + 150, 300, 150, 0xF0101828);
        host.UiStroke(ox + 170, oy + 150, 300, 150, _game.Won ? Gold : Red);
        Centered(_game.Won ? "모든 라운드를 이겼습니다!" : "생명이 다했습니다", ox + FrameW / 2, oy + 164, _game.Won ? Gold : Red, 18);
        Centered(_game.Won ? $"남은 생명 {_game.Life}  ·  레벨 {_game.Level}" : $"라운드 {_game.Round}/{ChessData.Rounds.Length}  ·  레벨 {_game.Level}", ox + FrameW / 2, oy + 202, White, 13);
        Centered(RecordText(), ox + FrameW / 2, oy + 226, Dim, 12);
    }

    private string RecordText() => _save.Clears > 0 ? $"기록: {_save.Clears}번 완주 · 최고 생명 {_save.BestLife}" : _save.BestRound > 0 ? $"기록: 라운드 {_save.BestRound}/{ChessData.Rounds.Length}" : "아직 기록이 없습니다";

    private void DrawIntro(int ox, int oy)
    {
        host.UiFill(ox + 70, oy + 40, 500, 400, 0xE0101828);
        host.UiStroke(ox + 70, oy + 40, 500, 400, 0xFF6078A0);
        Centered("창토체스", ox + FrameW / 2, oy + 56, Gold, 26);
        string[] lines =
        [
            "창세기전 인물들을 사서 세우면 저절로 싸웁니다. 적 20라운드를 모두 이기면 완주입니다.", "",
            "· 상점에서 유닛을 사고(1~5), 끌어서 아래쪽 파란 칸에 세웁니다. 세울 수 있는 수는 레벨과 같습니다.",
            "· 같은 유닛 셋이 모이면 별이 오르고 훨씬 강해집니다(최대 3성).",
            "· 같은 세력 · 직업의 서로 다른 유닛을 모으면 시너지가 켜집니다.",
            "· 라운드마다 골드를 받습니다. 10골드를 남길 때마다 이자가 1씩 붙고(최대 5), 연승 · 연패에도 보너스가 있습니다.",
            "· 지면 남은 적의 수만큼 생명이 깎입니다. 생명이 0이 되면 끝납니다.", "",
            "D 상점 새로 · F 경험치 · E 팔기 · L 상점 잠금 · Tab 속도 · Space 전투",
        ];
        int y = oy + 104;
        foreach (string line in lines)
        {
            if (line.Length == 0) { y += 8; continue; }
            foreach (string row in host.Mos.WrapText(line, 460, 13)) { host.UiText(row.Trim(), ox + 90, y, 0xFFD8DCE8, 13); y += 19; }
            y += 3;
        }
        Centered(RecordText(), ox + FrameW / 2, oy + 364, Dim, 12);
    }
}
