using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 전투 화면 왼쪽의 <b>차례 목록</b> — 내 인물들의 초상화 · 이름과 차례(「지금 차례」 · 「n번째」 · 「대기 중」, 내 인물끼리의 순서 — fa-95)를 먼저 오는 차례로 세운다.
/// 원본에 없는 도움 기능이다(사용자 요청 fa-94). 미니맵 · 상자 목록 아래에 쌓인다.
/// </summary>
/// <remarks>
/// 순서를 세우는 남은 틱은 <see cref="BattleScene.AdvanceTick"/> 과 같은 셈이다 — 파트1 은 시간 틱이 행동 간격(TpDivisor)으로 나누어떨어질 때, 파트2 는 TP 가 가득 찰 때.
/// 줄을 누르면 차례를 기다리는(▼) 인물이면 그 인물에게 차례를 넘기고, 아니면 카메라만 그 인물로 간다. 접은 상태는 설정에 남는다.
/// </remarks>
internal sealed class BattleTurnList(GameWindow host)
{
    private const int W = 138, HeaderH = 17, RowH = 31, FaceSize = 25;

    private const uint NowColor = 0xFFFFE070, ReadyColor = 0xFF70E090, WaitColor = 0xFF8090B0, StuckColor = 0xFFFF7060, ExpColor = 0xFFF0C060;

    /// <summary>접어 두었나 — 머리 줄만 남긴다. 설정 파일에 남는다.</summary>
    internal bool Folded = UserSettings.Current.TurnListFolded;

    /// <summary>지난 그리기에서 놓인 자리(판 좌표) — 안 떴으면 null.</summary>
    private (int X, int Y, int W, int H)? _box, _fold;

    private readonly List<(int Y, UnitState Unit)> _rows = [];

    /// <summary>지난 틀에 그린 자리(판 좌표) — 안 그렸으면 null. 타이밍 바가 이것을 비킨다.</summary>
    internal (int X, int Y, int W, int H)? Box => _box;

    internal bool Contains(int bx, int by) => _box is var (x, y, w, h) && bx >= x && bx < x + w && by >= y && by < y + h;

    /// <summary>차례까지 남은 시간 틱 — 지금 차례 −1, 차례를 기다리는 중(▼) 0, 마비 · 빙결처럼 차례를 못 받으면 <see cref="int.MaxValue"/>.</summary>
    internal int TicksLeft(UnitState u)
    {
        var btl = host.Btl;
        if (btl._turn >= 0 && btl._turn < host._units.Length && host._units[btl._turn] == u) return -1;
        if (!btl.CanTakeTurn(u)) return int.MaxValue;
        if (u.HasTurn) return 0;
        if (host._scene.IsPart1)
        {
            int every = Math.Max(1, (int)(u.Data?.TpDivisor ?? 1));
            return every - btl._tick % every;
        }
        int gain = u.Stp + (u.HasStatus(38) ? u.Status(38) : 0);
        if (u.Tp >= u.MaxTp) return 1;
        return gain <= 0 ? int.MaxValue : (u.MaxTp - u.Tp + gain - 1) / gain;
    }

    /// <summary>
    /// 레벨과 다음 레벨까지 찬 경험치(0~100) — 발밑 레벨 동그라미와 같은 값. 두 파트 다 100 마다 한 레벨이고,
    /// 파트1 은 유닛 자료가 아니라 파트1 진행의 누적 경험치에 있다(<see cref="BattleScene.GrantPart1Exp"/>). 모르면 null.
    /// </summary>
    private (int Level, int Exp)? Growth(UnitState u)
    {
        if (host._scene.IsPart1) return host.Btl.Part1.Fighter(u)?.Chr is { } p ? (p.Level, p.Experience % 100) : null;
        return u.Data is { } c ? (c.Level, Math.Clamp(c.CumExp - c.Level * 100, 0, 100)) : null;
    }

    /// <summary>목록을 눌렀으면 true — 밑의 판으로 안 내려보낸다.</summary>
    internal bool OnClick(int bx, int by)
    {
        if (!Contains(bx, by)) return false;
        if (_fold is var (fx, fy, fw, fh) && bx >= fx && bx < fx + fw && by >= fy && by < fy + fh)
        {
            Folded = !Folded;
            host.SaveSettings();
            return true;
        }
        foreach (var (y, unit) in _rows)
            if (by >= y && by < y + RowH)
            {
                int index = Array.IndexOf(host._units, unit);
                if (index >= 0 && unit is { Alive: true, OnField: true } && host.Btl.EdgeScrollAllowed && !host.Btl.TrySwitchTurnTo(index)) host.Btl.CenterOnUnit(unit);
                break;
            }
        return true;
    }

    internal void Draw()
    {
        _box = _fold = null;
        _rows.Clear();
        if (!host.MiniMap.HudVisible) return;
        // 군단 부하 · 용병은 제 차례가 없어 뺀다. 같은 틱이면 자리 번호 차례(BattleScene 의 고르기와 같다).
        var list = host._units.Where(u => u is { Alive: true, OnField: true, PlayerControlled: true, LeaderIndex: < 0 })
                              .Select(u => (Unit: u, Left: TicksLeft(u))).OrderBy(t => t.Left).ToList();
        if (list.Count == 0) return;

        int x = host._camX + 4, y = host._camY + (host._showStatusBar ? GridTop + 1 : 5) + host.MiniMap.StackHeight + host.Btl.ChestListHeight + host.Sweep.StackHeight;
        int fit = (host._camY + host.ViewHeight - 8 - y - HeaderH - 4) / RowH;
        if (!Folded && fit < 1) return;            // 상자 목록을 길게 펴 자리가 없다
        int shown = Folded ? 0 : Math.Min(list.Count, fit);
        int h = HeaderH + (shown > 0 ? shown * RowH + 3 : 2);
        _box = (x, y, W, h);
        host.UiFill(x, y, W, h, 0xB0000000);
        host.UiText(shown > 0 && shown < list.Count ? $"차례 {shown}/{list.Count}" : "차례", x + 6, y + 3, 0xFFFFE070, 12);

        // 접기 단추 — 미니맵 · 상자 목록과 같은 꼴(− 접기 · + 펴기).
        var fold = (X: x + W - 19, Y: y + 2, W: 16, H: 15);
        _fold = fold;
        bool over = host._mouse.X >= fold.X && host._mouse.X < fold.X + fold.W && host._mouse.Y >= fold.Y && host._mouse.Y < fold.Y + fold.H;
        host.UiFill(fold.X, fold.Y, fold.W, fold.H, over ? 0xFF2A4A8A : 0xFF303030);
        host.UiStroke(fold.X, fold.Y, fold.W, fold.H, 0xFF909090);
        host.UiFill(fold.X + 4, fold.Y + 7, 8, 1, White);
        if (Folded) host.UiFill(fold.X + 7, fold.Y + 4, 1, 8, White);

        for (int i = 0; i < shown; i++)
        {
            var (u, left) = list[i];
            int ry = y + HeaderH + 2 + i * RowH;
            _rows.Add((ry, u));
            bool hover = Contains(host._mouse.X, host._mouse.Y) && host._mouse.Y >= ry && host._mouse.Y < ry + RowH;
            if (left < 0 || hover) host.UiFill(x + 2, ry, W - 4, RowH - 1, left < 0 ? 0xFF2A4A8A : 0xFF24324C);
            uint colour = left < 0 ? NowColor : left == 0 ? ReadyColor : left == int.MaxValue ? StuckColor : WaitColor;
            // 파트1 탈것을 탄 인물은 탄 사람의 얼굴 · 이름으로.
            var person = host._scene.IsPart1 ? host.MountDeploy.Person(u) : u;
            host.Btl.DrawFaceBox(person, x + 4, ry + 1, FaceSize, colour, border: 1);
            // 초상화 오른쪽 아래 가장자리에 레벨, 초상화 밑에 경험치 얇은 줄(사용자 요청 fa-96).
            if (Growth(person) is var (level, exp))
            {
                string lv = level.ToString();
                // 네모를 깔면 얼굴을 반쯤 가려 검은 외곽선만 두른다.
                var (lw, lh) = (host.UiGetText(lv, White, 8).W, host.UiGetText(lv, White, 8).H);
                int bx = x + 4 + FaceSize - lw, by = ry + 1 + FaceSize - lh + 1;
                foreach (var (dx, dy) in (ReadOnlySpan<(int, int)>)[(-1, 0), (1, 0), (0, -1), (0, 1)]) host.UiText(lv, bx + dx, by + dy, 0xFF000000, 8);
                host.UiText(lv, bx, by, White, 8);
                host.UiFill(x + 4, ry + 1 + FaceSize + 1, FaceSize, 2, 0xFF404040);
                if (exp > 0) host.UiFill(x + 4, ry + 1 + FaceSize + 1, Math.Max(1, FaceSize * exp / 100), 2, ExpColor);
            }
            int tx = x + 4 + FaceSize + 5, room = x + W - 5 - tx;
            string name = person.Data is { } c && host._db is { } db ? db.T(c.NameId) : host.UnitName(Array.IndexOf(host._units, person));
            float size = 11;
            while (size > 8 && host.UiGetText(name, White, size).W > room) size -= 0.5f;
            host.UiText(name, tx, ry + 1, White, size);
            host.UiText(left < 0 ? "지금 차례" : left == int.MaxValue ? "행동 불가" : left == 0 ? $"{i + 1}번째 · 대기 중" : $"{i + 1}번째", tx, ry + 14, colour, 10);
        }
    }
}
