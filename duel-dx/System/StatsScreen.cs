using DuelDx.Native;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 도구 &gt; 전투 통계 — 어느 어빌리티를 가장 많이 썼고 어느 것이 피해를 가장 많이 넣었는지 본다(사용자 요청 menu-14, 원본에 없다).
/// </summary>
/// <remarks>
/// 「행동 기록」 탭은 우리 편이 행동할 때마다 한 줄(<see cref="ActionLog"/>, 새것이 위 — 사용자 요청 menu-140)이고, 전투 중 L 키로 바로 연다.
/// 나머지 셈은 <see cref="BattleStats"/> 가 한다. 위 탭으로 「이번 전투」와 「누적」을, 표 머리(횟수 · 피해 · 처치 · 회복)를 눌러 줄 세우는 기준을 바꾼다.
/// 한 줄은 어빌리티 하나다 — 인물과 레벨은 합친다.
/// </remarks>
internal sealed unsafe class StatsScreen(GameWindow host)
{
    internal const int MenuStats = 1163;
    internal const int W = 632, H = 440, RowH = 20, ListY = 96, Rows = (H - ListY - 50) / RowH;

    /// <summary>DUELDX_STATS 가 있으면 열어 둔 채 시작한다(화면 밖 시험용) — 값이 total 이면 누적, log · people 이면 행동 기록 · 인물별 탭.</summary>
    internal bool _open = Environment.GetEnvironmentVariable("DUELDX_STATS") != null;
    /// <summary>0 행동 기록 · 1 인물별(DPT) · 2 이번 전투 · 3 누적.</summary>
    internal int _tab = Environment.GetEnvironmentVariable("DUELDX_STATS") switch { null or "log" => 0, "people" => 1, "total" => 3, _ => 2 };
    private int _logTab;   // 단축키로 열 탭 — 행동 기록과 인물별 가운데 마지막에 본 것
    private bool Total => _tab == 3;
    private static readonly string[] Tabs = ["행동 기록", "인물별", "이번 전투", "누적"];
    private const int TabStep = 80;
    /// <summary>행동 기록 탭의 머리 — 이름과 자리.</summary>
    private static readonly (string Label, int X)[] LogColumns =
        [("턴", 14), ("인물", 78), ("어빌리티", 166), ("대상", 298), ("명중", 404), ("피해", 442), ("처치", 494), ("회복", 530), ("EXP", 578)];
    /// <summary>행동 기록 한 줄 — 초상이 들어가 높다(사용자 요청).</summary>
    private const int FaceSize = 34, LogRowH = 36, LogRows = (H - ListY - 46) / LogRowH, NoFaceObs = 229;
    internal int _sort;             // 0 횟수 · 1 피해 · 2 처치 · 3 회복
    internal int _top;

    internal static readonly (string Label, int X)[] Columns = [("횟수", 300), ("명중", 360), ("피해", 420), ("처치", 490), ("회복", 540)];
    /// <summary>표 머리 칸 → 줄 세우는 기준(명중은 기준이 아니다).</summary>
    internal static readonly int[] SortOfColumn = [0, -1, 1, 2, 3];

    internal (int X, int Y) Origin() => (host._camX + (host.ViewWidth - W) / 2, host._camY + (host.ViewHeight - H) / 2);

    internal string NameOf(int ability, int work) =>
        ability > 0 ? host._db != null && host._db.Abilities.TryGetValue(ability, out var ab) && host._db.T(ab.NameId) is { Length: > 0 } name ? name : $"어빌리티 {ability}"
        : work == 0 ? "일반 공격" : $"아이템·기타 (work {work})";

    /// <summary>보이는 줄 — 어빌리티마다 합쳐서 고른 기준의 큰 것부터.</summary>
    internal List<(string Name, BattleStats.Row Sum)> Lines()
    {
        var source = Total ? host.Stats.Total().Skills : host.Stats._battle;
        var lines = source.GroupBy(p => (p.Key.Ability, p.Key.Work)).Select(g =>
        {
            var sum = new BattleStats.Row();
            foreach (var p in g) sum.Add(p.Value);
            return (Name: NameOf(g.Key.Ability, g.Key.Work), Sum: sum);
        });
        return [.. lines.OrderByDescending(l => _sort switch { 1 => l.Sum.Damage, 2 => l.Sum.Kills, 3 => l.Sum.Heal, _ => l.Sum.Uses }).ThenByDescending(l => l.Sum.Damage)];
    }

    internal bool In(int bx, int by, int x, int y, int w, int h) => bx >= x && bx < x + w && by >= y && by < y + h;

    /// <summary>열려 있으면 클릭을 먹는다.</summary>
    internal bool OnClick(int bx, int by)
    {
        if (!_open) return false;
        var (x, y) = Origin();
        if (In(bx, by, x + W - 116, y + H - 40, 100, 28)) { _open = false; return true; }
        for (int tab = 0; tab < Tabs.Length; tab++)
            if (In(bx, by, x + 16 + tab * TabStep, y + 38, TabStep - 4, 24)) 
            {
                (_tab, _top) = (tab, 0);
                if (tab < 2) _logTab = tab;
                return true;
            }
        if (_tab < 2) return true;
        for (int i = 0; i < Columns.Length; i++)
            if (SortOfColumn[i] >= 0 && In(bx, by, x + Columns[i].X - 8, y + 72, 56, 20)) { (_sort, _top) = (SortOfColumn[i], 0); return true; }
        return true;
    }

    internal void OnWheel(int delta) => _top = Math.Clamp(_top - delta, 0, Math.Max(0, _tab switch { 0 => host.Actions._entries.Count - LogRows, 1 => host.Actions.People().Count - LogRows, _ => Lines().Count - Rows }));

    /// <summary>행동 기록 · 인물별 가운데 마지막에 본 탭으로 연다(단축키).</summary>
    internal void OpenLog() => (_open, _tab, _top) = (true, _logTab, 0);

    internal void OnKey(int key)
    {
        if (key == Win32.VK_ESCAPE || _tab < 2 && host._keys.ActionFor(key) == KeyAction.ActionLog) _open = false;
    }

    internal void Draw()
    {
        if (!_open) return;
        var (x, y) = Origin();
        host.UiFill(x - 4, y - 4, W + 8, H + 8, 0x80000000);
        host.UiFill(x, y, W, H, StatusScreen.PanelBg);
        host.UiStroke(x, y, W, H, StatusScreen.BoxLine);
        host.UiFill(x, y, W, 28, StatusScreen.HeadBg);
        host.UiText("전투 통계 — " + (_tab == 0 ? "우리 편이 한 행동" : _tab == 1 ? "인물별 턴당 피해(DPT)" : "내 인물이 쓴 어빌리티"), x + 10, y + 6, White);

        for (int tab = 0; tab < Tabs.Length; tab++)
        {
            bool on = tab == _tab;
            host.UiFill(x + 16 + tab * TabStep, y + 38, TabStep - 4, 24, on ? 0xFF2A4A8A : StatusScreen.BoxBg);
            host.UiStroke(x + 16 + tab * TabStep, y + 38, TabStep - 4, 24, StatusScreen.BoxLine);
            host.UiText(Tabs[tab], x + 16 + tab * TabStep + (TabStep - 4 - host.UiGetText(Tabs[tab], White, 12).W) / 2, y + 42, White, 12);
        }
        if (Total)
        {
            var (battles, wins, _) = host.Stats.Total();
            host.UiText($"끝낸 전투 {battles}판 · 승리 {wins}판", x + 340, y + 43, DimGray, 12);
        }

        if (_tab == 0) { DrawLog(x, y); DrawFoot(x, y, "Esc: 닫기 · 휠: 지난 행동"); return; }
        if (_tab == 1) { DrawPeople(x, y); DrawFoot(x, y, "DPT = 피해 ÷ 받은 턴 · 기대(흰 눈금) = 명중 · 크리티컬 운을 뺀 평균"); return; }

        host.UiText("어빌리티", x + 20, y + 74, DimGray, 12);
        for (int i = 0; i < Columns.Length; i++)
            host.UiText(Columns[i].Label + (SortOfColumn[i] == _sort ? " ▼" : ""), x + Columns[i].X, y + 74, SortOfColumn[i] == _sort ? 0xFFFFE070 : DimGray, 12);
        host.UiFill(x + 12, y + ListY - 4, W - 24, 1, StatusScreen.BoxLine);

        var lines = Lines();
        _top = Math.Clamp(_top, 0, Math.Max(0, lines.Count - Rows));
        if (lines.Count == 0)
            host.UiText(Total ? "아직 끝낸 전투가 없습니다." : "이번 전투에서 아직 쓴 것이 없습니다.", x + 20, y + ListY + 4, DimGray, 12);
        for (int i = 0; i < Rows && _top + i < lines.Count; i++)
        {
            var (name, sum) = lines[_top + i];
            int ry = y + ListY + i * RowH;
            host.UiText($"{_top + i + 1}", x + 20, ry, DimGray, 12);
            host.UiText(name, x + 46, ry, White, 12);
            string[] cells = [$"{sum.Uses}", $"{sum.Hits}", $"{sum.Damage}", $"{sum.Kills}", $"{sum.Heal}"];
            for (int c = 0; c < cells.Length; c++) host.UiText(cells[c], x + Columns[c].X, ry, SortOfColumn[c] == _sort ? 0xFFFFE070 : White, 12);
        }

        DrawFoot(x, y, "Esc: 닫기 · 표 머리: 줄 세우기 · 휠: 목록");
    }

    /// <summary>행동 기록 — 새것이 위. 위 오른쪽에는 이번 전투의 합.</summary>
    private void DrawLog(int x, int y)
    {
        var log = host.Actions._entries;
        foreach (var (label, cx) in LogColumns) host.UiText(label, x + cx, y + 74, DimGray, 12);
        host.UiFill(x + 12, y + ListY - 4, W - 24, 1, StatusScreen.BoxLine);
        _top = Math.Clamp(_top, 0, Math.Max(0, log.Count - LogRows));
        if (log.Count == 0) { host.UiText("이번 전투에서 아직 한 행동이 없습니다.", x + 20, y + ListY + 4, DimGray, 12); return; }
        string sum = $"행동 {log.Count}번 · 피해 {log.Sum(e => e.Damage)} · 처치 {log.Sum(e => e.Kills)} · EXP {log.Sum(e => e.Exp)}";
        host.UiText(sum, x + W - 16 - host.UiGetText(sum, White, 12).W, y + 43, DimGray, 12);
        for (int i = 0; i < LogRows && _top + i < log.Count; i++)
        {
            var e = log[log.Count - 1 - _top - i];
            int ry = y + ListY + i * LogRowH;
            Face(e.Unit, x + LogColumns[1].X - FaceSize - 6, ry);
            string kills = e.Kills > 0 ? $"{e.Kills}" : e.Broken > 0 ? "물체" : "";
            // 0 은 비워 둔다 — 준 피해 · 처치 · 경험치가 눈에 띄게.
            string[] cells = [$"{e.Turn}", e.Who, e.What, e.TargetText, e.Hits > 0 ? $"{e.Hits}" : "", e.Damage > 0 ? $"{e.Damage}" : e.Hits == 0 && e.Misses > 0 ? "빗나감" : "", kills, e.Heal > 0 ? $"{e.Heal}" : "", e.Exp > 0 ? $"+{e.Exp}" : ""];
            for (int c = 0; c < cells.Length; c++)
            {
                if (cells[c].Length == 0) continue;
                uint color = c switch { 0 or 3 => DimGray, 6 => 0xFFFFE070, 8 => 0xFF90D0FF, _ => White };
                int room = (c + 1 < LogColumns.Length ? LogColumns[c + 1].X : W - 4) - LogColumns[c].X - 6;
                host.UiText(Fit(cells[c], room), x + LogColumns[c].X, ry + (FaceSize - 16) / 2, color, 12);
            }
        }
    }

    private static readonly (string Label, int X)[] PeopleColumns =
        [("인물", 56), ("DPT", 232), ("기대", 284), ("턴", 332), ("피해", 360), ("비중", 414), ("명중", 454), ("처치", 496), ("회복", 530), ("EXP", 580)];
    private const int BarX = 144, BarW = 80;

    /// <summary>인물별 — 턴당 피해(DPT)가 큰 차례로, 막대는 가장 큰 DPT 에 견준 길이(사용자 요청 menu-141).</summary>
    private void DrawPeople(int x, int y)
    {
        var people = host.Actions.People();
        for (int c = 0; c < PeopleColumns.Length; c++) host.UiText(PeopleColumns[c].Label, x + PeopleColumns[c].X, y + 74, c == 1 ? 0xFFFFE070 : DimGray, 12);
        host.UiFill(x + 12, y + ListY - 4, W - 24, 1, StatusScreen.BoxLine);
        _top = Math.Clamp(_top, 0, Math.Max(0, people.Count - LogRows));
        if (people.Count == 0) { host.UiText("이번 전투에서 아직 받은 턴이 없습니다.", x + 20, y + ListY + 4, DimGray, 12); return; }
        long damage = people.Sum(p => p.Damage);
        int turns = people.Sum(p => p.Turns);
        string sum = $"팀 DPT {(double)damage / Math.Max(1, turns):0} · 기대 {people.Sum(p => p.Expected) / Math.Max(1, turns):0} · 턴 {turns} · 피해 {damage}";
        host.UiText(sum, x + W - 16 - host.UiGetText(sum, White, 12).W, y + 43, DimGray, 12);
        double best = Math.Max(1, people.Max(p => Math.Max(p.Dpt, p.ExpectedDpt)));
        for (int i = 0; i < LogRows && _top + i < people.Count; i++)
        {
            var p = people[_top + i];
            int ry = y + ListY + i * LogRowH, ty = ry + (FaceSize - 16) / 2;
            Face(p.Unit, x + 14, ry);
            host.UiFill(x + BarX, ry + 11, BarW, 12, StatusScreen.BoxBg);
            if (p.Dpt > 0) host.UiFill(x + BarX, ry + 11, Math.Max(1, (int)(BarW * p.Dpt / best)), 12, 0xFFD08030);
            if (p.ExpectedDpt > 0) host.UiFill(x + BarX + Math.Min(BarW - 2, (int)(BarW * p.ExpectedDpt / best)), ry + 8, 2, 18, White);   // 흰 눈금 = 기대 DPT
            string[] cells = [p.Who, $"{p.Dpt:0}", $"{p.ExpectedDpt:0}", $"{p.Turns}", $"{p.Damage}", damage > 0 ? $"{p.Damage * 100 / damage}%" : "", p.HitPercent >= 0 ? $"{p.HitPercent}%" : "",
                              p.Kills > 0 ? $"{p.Kills}" : "", p.Heal > 0 ? $"{p.Heal}" : "", p.Exp > 0 ? $"+{p.Exp}" : ""];
            for (int c = 0; c < cells.Length; c++)
            {
                if (cells[c].Length == 0) continue;
                int room = c == 0 ? BarX - PeopleColumns[0].X - 6 : (c + 1 < PeopleColumns.Length ? PeopleColumns[c + 1].X : W - 4) - PeopleColumns[c].X - 4;
                host.UiText(Fit(cells[c], room), x + PeopleColumns[c].X, ty, c switch { 1 => 0xFFFFE070, 9 => 0xFF90D0FF, _ => White }, c == 1 ? 14 : 12);
            }
        }
    }

    /// <summary>인물 초상 — 상태 창과 같은 그림(없으면 「얼굴 없음」 229)을 칸에 맞춰 줄인다.</summary>
    private void Face(UnitState u, int x, int y)
    {
        if (host.UiFor(u.Data is { FaceId: > 0 } c ? c.FaceId : NoFaceObs)?.FrameAt(0, 0) is { W: > 0, H: > 0 } f)
        {
            if (!host._hiResUi) host.BlitScaled(f, x, y, FaceSize, FaceSize);
            else
            {
                double scale = Math.Min((double)FaceSize / f.W, (double)FaceSize / f.H);
                int w = Math.Max(1, (int)(f.W * scale)), h = Math.Max(1, (int)(f.H * scale));
                host.Hi.DrawImage(f.Px, f.W, f.W, f.H, x + (FaceSize - w) / 2, y + (FaceSize - h) / 2, w, h);
            }
        }
        host.UiStroke(x, y, FaceSize, FaceSize, StatusScreen.BoxLine);
    }

    /// <summary>칸 너비를 넘으면 끝을 「…」로 줄인다.</summary>
    private string Fit(string text, int room)
    {
        while (text.Length > 2 && host.UiGetText(text, White, 12).W > room) text = text[..^2] + "…";
        return text;
    }

    private void DrawFoot(int x, int y, string help)
    {
        int fy = y + H - 40;
        host.UiFill(x + W - 116, fy, 100, 28, StatusScreen.HeadBg);
        host.UiText("닫기", x + W - 80, fy + 6, White);
        host.UiText(help, x + 16, fy + 7, DimGray);
    }
}
