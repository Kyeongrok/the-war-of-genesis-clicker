using DuelDx.Native;
using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>
/// 파트1 일행 — 일행 명단 · 고른 인물의 능력치와 장비 다섯 칸. 칸을 누르면 가방(<see cref="Part1Progress.Bag"/>)에서 그 칸에 맞는 것을 골라 바꿔 낀다.
/// </summary>
/// <remarks>
/// 장비 칸(인물 레코드 39~43): 0 무기 · 1 둘째 손(칼 · 방패 · 스코프) · 2 몸 · 3·4 장신구(분석-파트1-전투 9.1 — 살라딘 [다마스커스, 다마스커스, 방탄복]).
/// 낄 수 있나는 원본 규칙(<see cref="Part1Item.CanEquip"/> — 무기 갈래마다 다루는 어빌리티 · 칸마다 받는 갈래)대로.
/// </remarks>
internal sealed class Part1PartyScreen(GameWindow host, Part1TitleScreen shell)
{
    internal bool _open;
    private Action? _onLeave;
    private int _member;
    private int _slot = -1;
    private int _hover = -1;

    internal const int ListX = 24, ListY = 70, RowW = 170, RowH = 24, InfoX = 210, SlotY = 230, BagX = 420, ButtonHit = 1000, SlotHit = 2000, BagHit = 3000, RideHit = 4000;

    internal static readonly string[] SlotNames = ["무기", "보조", "갑옷", "장신구", "장신구"];

    /// <summary>
    /// 장비 칸 이름 — 칸 1 은 든 것에 따라 「무기 2」(칼 · 총 갈래 1~12 — 쌍검 · 쌍권총), 「방패」(13), 그 밖(스코프 16 · 필름 18)과 빈 칸은 「보조」
    /// (사용자 요청: 「둘째 손」은 어색하다).
    /// </summary>
    internal static string SlotName(int slot, Part1Item? item) =>
        slot != 1 || item == null ? SlotNames[slot] : item.Type switch { >= 1 and <= 12 => "무기 2", 13 => "방패", _ => "보조" };

    internal void Open(Action onLeave, int member = 0)
    {
        _onLeave = onLeave;
        _member = member;
        _slot = -1;
        _hover = -1;
        _open = true;
    }

    /// <summary>지금 무리의 사람(무리가 없으면 일행).</summary>
    private List<int> Members => host.Part1.GroupMembers();

    private Part1Chr? Member(int i) =>
        i >= 0 && i < Members.Count && Part1Chr.Load(Members[i] - Part1Game.ChrBase) is { } raw ? host.Part1.Apply(raw) : null;

    private List<int> BagFor(Part1Chr chr, int slot)
    {
        var items = Part1Item.LoadAll();
        return [.. host.Part1.Bag.Distinct().Where(id => Part1Item.ById(items, id) is { } item && item.CanEquipFreeingHand(chr, slot, chr.Equipment, items))];
    }

    /// <summary>
    /// 가방 줄 틀(판 원점 기준) — 고른 칸 오른쪽에서 시작하고, 나가기 단추 위까지 다 안 들면 능력치 아래로 올리고 그래도 넘치면
    /// 왼쪽으로 열을 늘린다(버그 리포트 #154 · #163: 아이템이 많으면 목록이 화면 아래로 잘렸다). <paramref name="count"/> 는 「빼기」까지.
    /// </summary>
    private static ChoiceGrid BagGrid(int count) =>
        ChoiceGrid.Fit(count, BagX, SlotY, 200, RowH, 0, 4, ListX, BagTopMin, BagX + 200, 446);

    /// <summary>가방 줄이 올라갈 수 있는 맨 위 — 능력치 두 줄(ListY + 30 + 22) 아래.</summary>
    private const int BagTopMin = ListY + 30 + 22 + 24;

    private int HitAt(int bx, int by)
    {
        var (ox, oy) = host.Mos.MosesOrigin();
        int x = bx - ox, y = by - oy;
        if (x >= 250 && x < 250 + Part1TitleScreen.ButtonW && y >= 446 && y < 446 + Part1TitleScreen.ButtonH) return ButtonHit;
        // 가방 줄을 먼저 — 넘쳐서 여러 열이면 사람 줄 · 장비 칸 위를 덮는다.
        if (_slot >= 0 && Member(_member) is { } picking)
        {
            int count = BagFor(picking, _slot).Count + 1;                   // 맨 끝 줄은 「빼기」
            var grid = BagGrid(count);
            for (int i = 0; i < count; i++)
            {
                var (cx, cy, cw, ch) = grid.Cell(i);
                if (x >= cx && x < cx + cw && y >= cy && y < cy + ch) return BagHit + i;
            }
            if (x >= grid.Left && x < grid.Left + grid.Width && y >= grid.Top && y < grid.Top + grid.Height) return -1;
        }
        for (int i = 0; i < Members.Count; i++)
            if (x >= ListX && x < ListX + RowW && y >= ListY + i * (RowH + 2) && y < ListY + i * (RowH + 2) + RowH) return i;
        for (int s = 0; s < 5; s++)
            if (x >= InfoX && x < InfoX + 200 && y >= SlotY + s * RowH && y < SlotY + (s + 1) * RowH - 2) return SlotHit + s;
        if (x >= InfoX && x < InfoX + 200 && y >= RideY && y < RideY + RowH - 2) return RideHit;
        return -1;
    }

    internal void UpdateHover(int bx, int by) => _hover = HitAt(bx, by);

    /// <summary>패드 자리(<see cref="HitAt"/> 와 같은 칸, 판 좌표) — 사람 줄 → 장비 다섯 칸 · 탑승 → 고른 칸의 가방 줄(맨 끝 「빼기」) → 나가기.</summary>
    internal void PadTargets(List<(int X, int Y, int W, int H)> list)
    {
        var (ox, oy) = host.Mos.MosesOrigin();
        for (int i = 0; i < Members.Count; i++) list.Add((ox + ListX, oy + ListY + i * (RowH + 2), RowW, RowH));
        for (int s = 0; s < 5; s++) list.Add((ox + InfoX, oy + SlotY + s * RowH, 200, RowH - 2));
        list.Add((ox + InfoX, oy + RideY, 200, RowH - 2));
        if (_slot >= 0 && Member(_member) is { } chr)
            for (int i = 0, count = BagFor(chr, _slot).Count + 1; i < count; i++)
            {
                var (cx, cy, cw, ch) = BagGrid(count).Cell(i);
                list.Add((ox + cx, oy + cy, cw, ch));
            }
        list.Add((ox + 250, oy + 446, Part1TitleScreen.ButtonW, Part1TitleScreen.ButtonH));
    }

    internal void OnClick(int bx, int by)
    {
        int hit = HitAt(bx, by);
        if (hit == ButtonHit) { Leave(); return; }
        if (hit == RideHit) { NextMount(); return; }
        if (hit >= BagHit) { Equip(hit - BagHit); return; }
        if (hit >= SlotHit) { _slot = hit - SlotHit; return; }
        if (hit >= 0 && hit < Members.Count) { _member = hit; _slot = -1; }
    }

    internal void OnKey(int key)
    {
        if (key == Win32.VK_ESCAPE) { if (_slot >= 0) _slot = -1; else Leave(); }
    }

    private void Leave()
    {
        var onLeave = _onLeave;
        _onLeave = null;
        host.LeaveScene(() => { _open = false; onLeave?.Invoke(); });
    }

    /// <summary>탑승 줄 — 장비 다섯 칸 아래.</summary>
    private const int RideY = SlotY + 5 * RowH + 6;

    /// <summary>이 사람이 탈 수 있고 남은 것이 있는 탈것(20000 + 파트1 번호) — 다른 사람이 정한 만큼은 뺀다.</summary>
    private List<int> MountsFor(Part1Chr chr)
    {
        var items = Part1Item.LoadAll();
        var equipment = chr.Equipment.Select(id => Part1Item.ById(items, id)).ToList();
        int code = Part1Game.ChrBase + chr.Code;
        return [.. host.Part1.Mounts.Where(m => m.Value - host.Part1.Riding.Count(r => r.Key != code && r.Value == m.Key) > 0
                                               && chr.CanRide(m.Key - Part1Game.ChrBase, equipment)).Select(m => m.Key).OrderBy(m => m)];
    }

    /// <summary>탑승 줄을 누르면 — 안 탐 → 탈 수 있는 탈것 차례로 → 안 탐.</summary>
    private void NextMount()
    {
        if (Member(_member) is not { } chr) return;
        int code = Part1Game.ChrBase + chr.Code;
        var options = MountsFor(chr);
        if (options.Count == 0) { host.Toast("탈 수 있는 탈것이 없다(탑승 어빌리티 · 남은 탈것)"); return; }
        int now = host.Part1.Riding.TryGetValue(code, out int m) ? options.IndexOf(m) : -1;
        if (now + 1 < options.Count) host.Part1.Riding[code] = options[now + 1];
        else host.Part1.Riding.Remove(code);
        shell.Chapter.SaveProgress();
    }

    /// <summary>가방의 i 번째 맞는 것을 그 칸에 낀다(끼던 것은 가방으로). 맨 끝 줄은 칸을 비운다.</summary>
    private void Equip(int i)
    {
        if (Member(_member) is not { } chr || _slot < 0) return;
        var options = BagFor(chr, _slot);
        int code = Part1Game.ChrBase + chr.Code;
        var slots = (int[])chr.Equipment.Clone();
        int old = slots[_slot];
        int next = i < options.Count ? options[i] : 0;
        if (next == old) return;
        if (next != 0) host.Part1.Bag.Remove(next);
        if (old != 0) host.Part1.Bag.Add(old);
        slots[_slot] = next;
        if (_slot == 0 && slots[1] != 0 && Part1Item.ById(Part1Item.LoadAll(), next) is { TwoHanded: true })
        {
            host.Part1.Bag.Add(slots[1]);
            slots[1] = 0;
        }
        host.Part1.Equipped[code] = slots;
        host._db?.ForgetPart1Characters();
        host.Btl.Part1.Forget(code);
        host.Btl.RefreshPart1Abilities(code);
        shell.Chapter.SaveProgress();
    }

    internal void Draw()
    {
        var (ox, oy) = host.Mos.MosesOrigin();
        host.FillRect(host._camX, host._camY, host.ViewWidth, host.ViewHeight, 0xFF000000);
        host.UiFill(ox, oy, MosesScene.MosesW, MosesScene.MosesH, 0xFF141A24);
        host.UiText("일행", ox + 24, oy + 18, GameWindow.White, 18);
        string eld = $"eld {host.Part1.Eld}";
        host.UiText(eld, ox + 616 - host.UiGetText(eld, 0xFFFFE080, 13).W, oy + 22, 0xFFFFE080, 13);
        var items = Part1Item.LoadAll();
        for (int i = 0; i < Members.Count; i++)
        {
            int y = oy + ListY + i * (RowH + 2);
            string name = Member(i)?.Name ?? $"Chr {Members[i]}";
            host.UiFill(ox + ListX, y, RowW, RowH, i == _member ? 0xF0305080u : _hover == i ? 0xE0283850u : 0xC0202838u);
            host.UiText(name, ox + ListX + 8, y + 4, GameWindow.White, 12);
        }
        if (Member(_member) is { } chr)
        {
            host.UiText($"{chr.Name}  Lv {chr.Level}  EXP {chr.Experience}  HP {chr.MaxHp}", ox + InfoX, oy + ListY, 0xFFFFE080, 13);
            int[] stats = [Part1Chr.Str, Part1Chr.Skill, Part1Chr.Dex, Part1Chr.Int, Part1Chr.Luck, Part1Chr.Spd, Part1Chr.Ac, Part1Chr.Mr];
            string[] labels = ["STR", "SKILL", "DEX", "INT", "LUCK", "SPD", "AC", "MR"];
            var fighter = Part1Fighter.From(chr, items);
            for (int k = 0; k < stats.Length; k++)
                host.UiText($"{labels[k]} {fighter.Stat(stats[k])}", ox + InfoX + k % 4 * 100, oy + ListY + 30 + k / 4 * 22, GameWindow.White, 12);
            host.UiText("장비 — 칸을 누르면 가방에서 고른다", ox + InfoX, oy + SlotY - 24, 0xFFB0C0D8, 12);
            for (int s = 0; s < 5; s++)
            {
                int y = oy + SlotY + s * RowH;
                var held = Part1Item.ById(items, chr.Equipment[s]);
                string item = held?.Name ?? "—";
                host.UiFill(ox + InfoX, y, 200, RowH - 2, s == _slot ? 0xF0305080u : _hover == SlotHit + s ? 0xE0283850u : 0xC0202838u);
                host.UiText($"{SlotName(s, held)}: {item}", ox + InfoX + 8, y + 4, GameWindow.White, 12);
            }
            {
                int code = Part1Game.ChrBase + chr.Code;
                string ride = host.Part1.Riding.TryGetValue(code, out int mount) && Part1Chr.Load(mount - Part1Game.ChrBase) is { } m
                    ? m.Name : "—";
                host.UiFill(ox + InfoX, oy + RideY, 200, RowH - 2, _hover == RideHit ? 0xE0283850u : 0xC0202838u);
                host.UiText($"탑승: {ride}", ox + InfoX + 8, oy + RideY + 4, GameWindow.White, 12);
            }
            if (_slot >= 0)
            {
                var options = BagFor(chr, _slot);
                var grid = BagGrid(options.Count + 1);
                if (grid.Cols > 1 || grid.Top < SlotY)   // 장비 칸 · 능력치 위를 덮을 때는 바탕을 먼저 깔아 밑글이 안 비치게
                    host.UiFill(ox + grid.Left - 4, oy + grid.Top - 4, grid.Width + 4, grid.Height + 6, 0xFF141A24);
                for (int i = 0; i <= options.Count; i++)
                {
                    var (cx, cy, cw, ch) = grid.Cell(i);
                    string label = i < options.Count ? $"{Part1Item.ById(items, options[i])?.Name} ×{host.Part1.Bag.Count(b => b == options[i])}" : "(빼기)";
                    host.UiFill(ox + cx, oy + cy, cw, ch, _hover == BagHit + i ? 0xF0305080u : 0xC0202838u);
                    host.UiText(label, ox + cx + 8, oy + cy + 4, GameWindow.White, 12);
                }
                if (options.Count == 0) host.UiText("가방에 맞는 것이 없다", ox + BagX, oy + SlotY - 24, 0xFFB0C0D8, 12);
            }
            // 짚은 장비 칸 · 가방 줄의 아이템 설명(이름 · 설명 · 효과).
            int tipId = _hover is >= SlotHit and < SlotHit + 5 ? chr.Equipment[_hover - SlotHit]
                : _slot >= 0 && _hover >= BagHit && _hover - BagHit < BagFor(chr, _slot).Count ? BagFor(chr, _slot)[_hover - BagHit] : 0;
            if (Part1ItemTip.Text(Part1Item.ById(items, tipId)) is { } tip)
                host.StatusScr.DrawDescriptionTip(tip, host._mouse.X, host._mouse.Y, ox, oy, 640, 480);
        }
        shell.DrawButton(ox + 250, oy + 446, Part1TitleScreen.ButtonW, Part1TitleScreen.ButtonH, "나가기", _hover == ButtonHit);
        host.DrawToast();
    }
}
