using System.IO;
using System.Text;
using System.Text.Json;
using DuelDx.Native;
using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 도구 &gt; 파트1 직업 에디터 — 파트1 직업이 가르치는 어빌리티와 최대 레벨을 게임 안에서 고친다(버그 리포트 #201: 초필살기가 든 칼은 장검뿐인데
/// 크림슨 크루세이더는 대검만 쓴다 — 스킬 추가나 무기 종류 변경을 하게 해 달라는 건의).
/// </summary>
/// <remarks>
/// 무기를 끼는 것도 어빌리티다(장검 11 · 대검 13 …, <see cref="Part1Weapon"/>) — 그래서 「무기 · 방어구」만 거르는 단추를 두고 표는 하나로 고친다.
/// 고친 것은 누를 때마다 <c>%APPDATA%\DuelDx\part1-jobs.json</c> 에 적고(<see cref="Part1JobEdits"/>) 판 위의 인물에게도 바로 든다. 세이브가 아니라 게임에
/// 걸리는 것이라 모든 세이브 · 같은 직업의 적에게도 똑같이 든다. 올릴 수 있는 끝은 원본에서 가장 높이 가르치는 레벨이다 — 그 위는 기술 자료가 없다.
/// 가르치기만 하는 것이라 인물이 배워야(레벨업 · 캐릭터 에디터) 쓴다.
/// </remarks>
internal sealed class Part1JobEditScreen(GameWindow host)
{
    internal const int MenuJobEdit = 1240;
    private const int W = 632, H = 456, RowH = 20, ListW = 200, ListY = 62, ListRows = 16, AbY = 112, AbRows = 13;
    private const int RightX = 12 + ListW + 12, RightW = W - RightX - 12;
    private const uint Selected = 0xFF2A4A8A, Hover = 0xFF1C2E52, Gold = 0xFFFFE070, Cyan = 0xFF00FFFF, Green = 0xFF90E890;

    /// <summary>방어구 · 장비를 다루는 어빌리티(<see cref="Part1Item.CanEquip"/>) — 무기 갈래 말고 써크렛 21 · 갑옷 22 · 쌍검술 128.</summary>
    private static readonly Dictionary<int, string> GearNotes = new() { [21] = "써크렛 착용", [22] = "갑옷 착용", [128] = "칼 두 자루" };

    private static readonly string[] Filters = ["전체", "가르치는 것", "무기·방어구"];

    /// <summary>DUELDX_JOBEDIT=&lt;직업 번호&gt; 이면 그 직업을 연 채 시작한다(화면 밖 시험용).</summary>
    internal bool _open = Environment.GetEnvironmentVariable("DUELDX_JOBEDIT") != null;

    private int _job = int.TryParse(Environment.GetEnvironmentVariable("DUELDX_JOBEDIT"), out int start) ? start : 0;
    private int _jobTop, _abTop, _filter;
    private string _jobQuery = "", _abQuery = "", _imeComp = "";
    private bool _abFocus;

    /// <summary>어빌리티 줄의 차례 — 직업 · 거르기를 바꿀 때 한 번 정한다. 고칠 때마다 줄이 옮겨 다니지 않게.</summary>
    private (int Job, int Filter, List<int> Ids)? _rows;

    private readonly List<(int X, int Y, int W, int H, Action Act)> _hits = [];

    private static string FilePath => UserDataFolder.File("part1-jobs.json");

    /// <summary>적어 둔 것을 읽는다 — 게임을 켤 때 한 번. 깨졌으면 원본 표로 돌고 파일은 .bad 로 남긴다.</summary>
    internal static void LoadSaved()
    {
        try
        {
            if (File.Exists(FilePath)) Part1JobEdits.Load(File.ReadAllText(FilePath));
        }
        catch (JsonException)
        {
            try { File.Copy(FilePath, FilePath + ".bad", overwrite: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void Save()
    {
        try { File.WriteAllText(FilePath, Part1JobEdits.ToJson(), new UTF8Encoding(false)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { host.Toast($"저장하지 못했습니다: {ex.Message}"); }
        // 자란 모습 · 판 위 인물의 어빌리티 목록 · 능력치를 새 표로.
        host._db?.ForgetPart1Characters();
        host.CharEditScr.P1.Forget();
        host.Btl.Part1.Forget();
        if (!host._battleLoaded || !host._scene.IsPart1) return;
        foreach (int code in host._units.Select(u => u.ChrCode).Where(c => c >= Part1Game.ChrBase).Distinct().ToList()) host.Btl.RefreshPart1Abilities(code);
    }

    internal void Toggle()
    {
        if (_open) { _open = false; return; }
        if (Part1Tables.Jobs.Count == 0) { host.Toast("파트1 자료가 없습니다"); return; }
        _open = true;
        (_rows, _imeComp, _abFocus) = (null, "", false);
        // 지금 하고 있는 일행 첫 사람의 직업부터.
        if (Part1Job.ById(Part1Tables.Jobs, _job) == null && host.CharEditScr.P1.Active && host.CharEditScr.P1.People() is { Count: > 0 } people)
            _job = host.CharEditScr.P1.Chr(people[0])?.JobId ?? 0;
    }

    private Part1Job? Current => Part1Job.ById(Part1Tables.Jobs, _job) ?? Part1Tables.Jobs.FirstOrDefault();

    private List<Part1Job> JobView()
    {
        string q = (_abFocus ? _jobQuery : _jobQuery + _imeComp).Trim();
        return [.. Part1Tables.Jobs.Where(j => j.Name.Trim().Length > 0 && CharEditScreen.Matches(q, [j.Name, j.EnglishName], [j.Id]))];
    }

    private static int LevelOf(Part1Job job, int ability) => job.Abilities.Where(a => a.Ability == ability).Select(a => a.Level).FirstOrDefault();

    /// <summary>그 어빌리티로 끼는 것 — 「장검 · 필름 장검」. 장비와 상관없으면 null.</summary>
    private static string? GearOf(int ability)
    {
        var weapons = Enumerable.Range(1, 26).Select(Part1Weapon.Of).OfType<Part1Weapon.Kind>().Where(k => k.Mastery == ability).Select(k => k.Name).ToList();
        return weapons.Count > 0 ? string.Join(" · ", weapons) + " 착용" : GearNotes.GetValueOrDefault(ability);
    }

    /// <summary>줄 — 가르치는 것을 앞에. 아이템이 주는 기술 · 소환(갈래 2 · 4)은 직업을 안 보고 늘 쓰므로(<see cref="Part1Chr.JobLevel"/>) 뺀다.</summary>
    private List<int> Rows(Part1Job job)
    {
        if (_rows is not { } r || r.Job != job.Id || r.Filter != _filter)
        {
            r = (job.Id, _filter, [.. Part1Tables.Abilities
                .Where(a => a.Name.Trim().Length > 0 && (a.Kind is not (2 or 4) || LevelOf(job, a.Id) > 0))
                .Where(a => _filter == 0 || (_filter == 1 ? LevelOf(job, a.Id) > 0 : GearOf(a.Id) != null))
                .OrderBy(a => LevelOf(job, a.Id) > 0 ? 0 : 1).ThenBy(a => a.Id).Select(a => a.Id)]);
            _rows = r;
        }
        string q = (_abFocus ? _abQuery + _imeComp : _abQuery).Trim();
        return q.Length == 0 ? r.Ids : [.. r.Ids.Where(id => CharEditScreen.Matches(q, [NameOf(id), GearOf(id) ?? ""], [id]))];
    }

    private static string NameOf(int ability) => Part1Ability.ById(Part1Tables.Abilities, ability)?.Name.Trim() ?? $"어빌리티 {ability}";

    private void Change(Part1Job job, int ability, int delta)
    {
        int now = LevelOf(job, ability), next = now + delta;
        if (next < 0) return;
        if (next > Part1JobEdits.MaxLevel(ability)) { host.Toast($"{NameOf(ability)} 은(는) Lv{Part1JobEdits.MaxLevel(ability)} 까지입니다"); return; }
        Part1JobEdits.Set(job.Id, ability, next);
        Save();
    }

    private void Choose(int job)
    {
        (_job, _abTop) = (job, 0);
        var view = JobView();
        int at = view.FindIndex(j => j.Id == job);
        if (at >= 0) _jobTop = Math.Clamp(_jobTop, Math.Max(0, at - ListRows + 1), at);
    }

    // ── 입력 ──

    internal bool OnClick(int bx, int by)
    {
        if (!_open) return false;
        foreach (var (x, y, w, h, act) in _hits)
            if (bx >= x && bx < x + w && by >= y && by < y + h) { act(); break; }
        return true;
    }

    /// <summary>휠 — 마우스가 얹힌 쪽 목록을 굴린다. 넘친 값은 그릴 때 자른다.</summary>
    internal void OnWheel(int delta)
    {
        if (host._mouse.X < Origin().X + RightX - 6) _jobTop -= delta * 3;
        else _abTop -= delta * 3;
    }

    internal void OnChar(char ch)
    {
        ref string text = ref (_abFocus ? ref _abQuery : ref _jobQuery);
        if (ch == '\b') { if (text.Length > 0) text = text[..^1]; }
        else if (ch >= ' ' && text.Length < 20) text += ch;
        else return;
        if (_abFocus) _abTop = 0; else _jobTop = 0;
    }

    internal void OnComposition(string text) => _imeComp = text;

    internal void OnKey(int key)
    {
        switch (key)
        {
            case Win32.VK_ESCAPE:
                if (_abFocus && (_abQuery + _imeComp).Length > 0) (_abQuery, _imeComp, _abTop) = ("", "", 0);
                else if ((_jobQuery + _imeComp).Length > 0) (_jobQuery, _imeComp, _jobTop) = ("", "", 0);
                else _open = false;
                break;
            case Win32.VK_UP or Win32.VK_DOWN:
                var view = JobView();
                int at = view.FindIndex(j => j.Id == Current?.Id);
                if (view.Count > 0) Choose(view[Math.Clamp(at + (key == Win32.VK_UP ? -1 : 1), 0, view.Count - 1)].Id);
                break;
        }
    }

    // ── 그리기 ──

    private (int X, int Y) Origin() => (host._camX + (host.ViewWidth - W) / 2, host._camY + (host.ViewHeight - H) / 2);

    private bool Over(int x, int y, int w, int h) => host._mouse.X >= x && host._mouse.X < x + w && host._mouse.Y >= y && host._mouse.Y < y + h;

    private void Button(string label, int x, int y, int w, int h, Action act, bool on = false, bool enabled = true)
    {
        host.UiFill(x, y, w, h, on || (enabled && Over(x, y, w, h)) ? Selected : StatusScreen.BoxBg);
        host.UiStroke(x, y, w, h, StatusScreen.BoxLine);
        host.UiText(label, x + (w - host.UiGetText(label, White, 12).W) / 2, y + (h - 16) / 2, enabled ? White : DimGray, 12);
        if (enabled) _hits.Add((x, y, w, h, act));
    }

    private string Fit(string text, int width)
    {
        if (host.UiGetText(text, White, 12).W <= width) return text;
        while (text.Length > 1 && host.UiGetText(text + "…", White, 12).W > width) text = text[..^1];
        return text + "…";
    }

    private void SearchBox(int x, int y, int w, string text, bool ability, string hint)
    {
        bool focused = _abFocus == ability;
        host.UiFill(x, y, w, 20, StatusScreen.BoxBg);
        host.UiStroke(x, y, w, 20, focused ? Cyan : StatusScreen.BoxLine);
        string shown = Fit(focused ? text + _imeComp : text, w - 20);
        if (shown.Length > 0) host.UiText(shown, x + 6, y + 2, White, 12);
        else host.UiText(hint, x + 10, y + 2, 0xFF5A6A8A, 12);
        if (focused && (int)(host._lastTime * 2) % 2 == 0) host.UiFill(x + 7 + (shown.Length > 0 ? host.UiGetText(shown, White, 12).W : 0), y + 3, 1, 14, White);
        _hits.Add((x, y, w, 20, () => { if (_abFocus != ability) (_abFocus, _imeComp) = (ability, ""); }));
    }

    internal void Draw()
    {
        if (!_open) return;
        _hits.Clear();
        var (x, y) = Origin();
        host.UiFill(x - 4, y - 4, W + 8, H + 8, 0x80000000);
        host.UiFill(x, y, W, H, StatusScreen.PanelBg);
        host.UiStroke(x, y, W, H, StatusScreen.BoxLine);
        host.UiFill(x, y, W, 28, StatusScreen.HeadBg);
        host.UiText("파트1 직업 에디터 — 직업이 가르치는 기술 · 다루는 무기", x + 10, y + 6, White);
        Button("닫기", x + W - 116, y + H - 40, 100, 28, () => _open = false);
        if (Current is not { } job) { host.UiText("파트1 자료가 없습니다.", x + 20, y + 40, DimGray, 12); return; }

        // ── 왼쪽: 직업 ──
        int lx = x + 12;
        SearchBox(lx, y + 36, ListW, _jobQuery, ability: false, "찾기: 직업 이름이나 번호");
        var jobs = JobView();
        _jobTop = Math.Clamp(_jobTop, 0, Math.Max(0, jobs.Count - ListRows));
        for (int i = 0; i < ListRows && _jobTop + i < jobs.Count; i++)
        {
            var j = jobs[_jobTop + i];
            int ry = y + ListY + i * RowH;
            bool on = j.Id == job.Id, edited = Part1JobEdits.IsEdited(j.Id);
            if (on || Over(lx, ry, ListW, RowH)) host.UiFill(lx, ry, ListW, RowH - 1, on ? Selected : Hover);
            string no = $"{j.Id}";
            host.UiText(no, lx + 26 - host.UiGetText(no, DimGray, 11).W, ry + 3, DimGray, 11);
            host.UiText(Fit(j.Name, ListW - 36 - (edited ? 30 : 0)), lx + 32, ry + 2, on ? Cyan : White, 12);
            if (edited) host.UiText("고침", lx + ListW - 26, ry + 4, Gold, 10);
            _hits.Add((lx, ry, ListW, RowH, () => Choose(j.Id)));
        }
        host.UiText(jobs.Count == 0 ? "맞는 직업이 없습니다" : $"{_jobTop + 1}–{Math.Min(jobs.Count, _jobTop + ListRows)} / {jobs.Count}", lx, y + ListY + ListRows * RowH + 2, DimGray, 10);
        host.UiFill(x + RightX - 7, y + 36, 1, H - 84, StatusScreen.BoxLine);

        // ── 오른쪽: 그 직업의 어빌리티 ──
        int rx = x + RightX;
        host.UiText($"#{job.Id}  {job.Name}", rx, y + 34, Gold, 15);
        Button("원래대로", rx + RightW - 90, y + 33, 90, 22, () => { Part1JobEdits.Reset(job.Id); _rows = null; Save(); }, enabled: Part1JobEdits.IsEdited(job.Id));
        for (int f = 0; f < Filters.Length; f++)
        {
            int filter = f;
            Button(Filters[f], rx + f * 94, y + 60, 90, 22, () => (_filter, _abTop) = (filter, 0), on: _filter == f);
        }
        SearchBox(rx, y + 87, RightW, _abQuery, ability: true, "찾기: 어빌리티 이름 · 무기 이름 · 번호");
        var ids = Rows(job);
        var original = Part1Job.ById(Part1JobEdits.Base, job.Id)!;
        _abTop = Math.Clamp(_abTop, 0, Math.Max(0, ids.Count - AbRows));
        for (int i = 0; i < AbRows && _abTop + i < ids.Count; i++)
        {
            int id = ids[_abTop + i], ry = y + AbY + i * (RowH + 2), level = LevelOf(job, id), was = LevelOf(original, id);
            if (Over(rx, ry, RightW, RowH)) host.UiFill(rx, ry, RightW, RowH, Hover);
            string no = $"{id}";
            host.UiText(no, rx + 26 - host.UiGetText(no, DimGray, 11).W, ry + 3, DimGray, 11);
            string gear = GearOf(id) ?? "";
            int gearW = gear.Length > 0 ? host.UiGetText(gear, DimGray, 11).W + 8 : 0;
            host.UiText(Fit(NameOf(id), RightW - 32 - 158 - gearW), rx + 32, ry + 2, level > 0 ? White : DimGray, 12);
            if (gear.Length > 0) host.UiText(gear, rx + RightW - 158 - gearW + 4, ry + 3, 0xFF8FB0E0, 11);
            string text = level > 0 ? $"Lv{level}/{Part1JobEdits.MaxLevel(id)}" : "—";
            if (level != was) text += was > 0 ? $" (Lv{was})" : " (없음)";
            host.UiText(text, rx + RightW - 150, ry + 2, level != was ? Gold : level > 0 ? Green : DimGray, 12);
            Button("−", rx + RightW - 58, ry, 27, 20, () => Change(job, id, -1), enabled: level > 0);
            Button("+", rx + RightW - 28, ry, 28, 20, () => Change(job, id, +1), enabled: level < Part1JobEdits.MaxLevel(id));
        }
        string range = ids.Count == 0 ? "맞는 어빌리티가 없습니다" : $"{_abTop + 1}–{Math.Min(ids.Count, _abTop + AbRows)} / {ids.Count}";
        host.UiText(range, rx + RightW - host.UiGetText(range, DimGray, 10).W, y + AbY + AbRows * (RowH + 2) + 2, DimGray, 10);
        host.UiText("가르치기만 한다 — 레벨업이나 캐릭터 에디터로 배워야 쓴다", x + 12, y + H - 40, DimGray, 11);
        host.UiText("바로 저장 · 모든 세이브와 같은 직업의 적에게도 든다 · Esc: 닫기", x + 12, y + H - 24, DimGray, 11);
    }
}
