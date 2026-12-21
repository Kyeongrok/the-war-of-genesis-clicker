using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 전투 중 아이템 쓰기(링 ITEM, 하위 메뉴 모드 2) — 목록 창과 쓰기.
/// </summary>
/// <remarks>
/// 옵시디안 분석-전투 「전투 중 아이템 쓰기」: 목록은 <c>0x100d3830</c>(창 0x455, 줄 0x456) —
/// <b>1열 × 보이는 줄 8, 줄 182×22</b>, 안쪽 너비 206, 링 중심에 가운데 맞춘다. 줄 하나는
/// 바탕 <c>Obs 0471 모션 4</c> @(−4,0) · 아이콘 <c>Obs 0326</c>(모션 = 아이템 그림) @(8,2) ·
/// 이름 오른끝 <c>줄너비−46</c> · 개수 <c>"(x%d)"</c> 오른끝 <c>줄너비−6</c>. 잠기는 줄은 없고, 목록이 비면 TXR 0 「없음」 한 줄.
/// <para>
/// 쓸 수 있는 것은 <b>종류 7(캡슐)이고 쓰는 work(파일 42)이 있는 것</b>뿐이다. 고르면 어빌리티와 똑같이 대상 고르기로 가고,
/// 대상을 확정하는 순간 <b>개수가 하나 준다</b>(고르다 취소하면 안 준다). TP 는 work 값(80)을 work 이 끝날 때 물고, <b>차례는 끝나지 않는다</b>.
/// 회복 캡슐은 몸짓 없이 이펙트 <c>Obs 0297</c>·<c>Obs 0312</c> 와 <c>Snd 85</c> 로 나타난다(회복량 = 최대 HP × work 위력 / 100).
/// </para>
/// </remarks>
internal sealed unsafe partial class BattleScene
{
    internal const int ItemRowW = 182, ItemRowH = 22, ItemRows = 8, ItemMenuW = 206;
    internal const int ItemIconObs = 326, ItemRowObs = 471, ItemRowMotion = 4;

    internal bool _itemMenu;
    internal int _itemTop;

    /// <summary>대상을 고르는 중인 아이템 — 쓰면 개수가 하나 준다. 0 이면 아이템이 아니다.</summary>
    internal int _targetItem;

    /// <summary>방금 대상을 확정해 쓰는 아이템 — 그 행동의 이름표에 쓴다. 개수를 줄이며 <see cref="_targetItem"/> 이 비어도 남는다.</summary>
    internal int _usedItem;

    /// <summary>가방에서 전투에 쓸 수 있는 것만 — (아이템, 개수).</summary>
    internal List<(ItemData Item, int Count)> ItemRowsList()
    {
        if (host._db is not { } db) return [];
        // 파트1 판에서는 파트2 가방을 안 보인다 — 파트1 가방의 약은 Part1ItemRows 가 따로 든다.
        if (host._scene.IsPart1) return [];
        var list = new List<(ItemData Item, int Count)>();
        // 원본 목록(0x100d39a6~0x100d39fc)은 가방에서 <b>종류 7 을 모두</b> 줄로 넣는다 — 쓰는 work 이 0 인 것도 보인다(고르면 쓸 수 없다고만 알린다).
        // 전에는 work 이 있는 것만 보였다(원본차이-전투규칙 25).
        // 줄 차례는 가방에 <b>들어온 차례</b>(i = 0 … +0x108 을 그대로 훑는다) — 전에는 번호 차례로 늘어놓았다(감사3 I4).
        foreach (var (id, count) in host.StatusScr._inventory)
            if (count > 0 && db.Items.GetValueOrDefault(id) is { Type: 7 } item) list.Add((item, count));
        return list;
    }

    /// <summary>
    /// 파트1 가방에서 전투에 쓸 것 — 약(갈래 20 · 25: 보정 100 = HP 회복, 9999 면 가득)과 상태 치료(24). 들어온 차례대로 (아이템, 개수).
    /// </summary>
    internal List<(Part1Item Item, int Count)> Part1ItemRows()
    {
        var items = Part1Item.LoadAll();
        return [.. host.Part1.Bag.GroupBy(id => id).Select(g => (Part1Item.ById(items, g.Key), g.Count()))
                    .Where(r => r.Item1 is { Type: 20 or 24 or 25 }).Select(r => (r.Item1!, r.Item2))];
    }

    /// <summary>
    /// 파트1 약 쓰기 — 지금 차례의 인물에게 보정 100(HP 회복, 9999 = 가득)을 주고 하나 덜고 차례를 끝낸다.
    /// 상태 치료는 짝을 아는 것만(102 버서커 · 104 중독 · 107 모두).
    /// </summary>
    /// <summary>
    /// 대상 고르기 중인 파트1 약(0 이면 아님). 원본은 약을 고르면 「아이템 힐 · 큐어 · 소울」(Attack 390~392 — 반경 6칸 · 같은 편)로
    /// 대상 고르기에 가고 누른 사람에게 쓴다(0x1002e34c, 분석-파트1-전투 24절 D). 범위 칠하기는 같은 사거리의 힐 Lv1(work 20162)을 빌린다.
    /// </summary>
    internal int _part1TargetItem;

    internal const int Part1ItemAimWork = Part1Game.ChrBase + 162;

    /// <summary>약을 고르면 — 범위를 칠하고 대상을 기다린다. 빌릴 work 가 없으면 예전처럼 자기에게 바로 쓴다.</summary>
    internal void BeginPart1ItemTargeting(Part1Item item)
    {
        if (Work(Part1ItemAimWork) is not { } w) { UsePart1Item(item); return; }
        CommitMoveForAction();
        _targetWork = w.Id;
        _targetIsBasicAttack = false;
        _part1TargetItem = item.Id;
        host.Hint($"{item.Name} — 노란 칸 안의 아군을 클릭하세요 (우클릭·Esc 취소)");
    }

    /// <summary>대상 칸을 눌렀다 — 사거리 안의 같은 편이면 그 사람에게 쓴다.</summary>
    internal bool OnPart1ItemTarget(int col, int row)
    {
        var user = host._units[_turn];
        if (Work(_targetWork) is not { } w || Part1Item.ById(Part1Item.LoadAll(), _part1TargetItem) is not { } item) { CancelTargeting(); return true; }
        if (!InWorkRange(w, user.Col, user.Row, col, row, user)) { host.Hint("사거리 밖입니다 — 노란 칸을 고르세요 (우클릭·Esc 취소)"); return true; }
        if (LiveUnitAt(col, row) is not { } t || Hostile(user, t)) { host.Hint("아군을 고르세요 (우클릭·Esc 취소)"); return true; }
        CancelTargeting();
        UsePart1Item(item, t);
        return true;
    }

    internal void UsePart1Item(Part1Item item, UnitState? target = null)
    {
        var u = target ?? host._units[_turn];
        CommitMoveForAction();
        int heal = item.Bonus(100), before = u.Hp;
        if (heal > 0)
        {
            u.Hp = heal >= 9999 ? u.MaxHp : Math.Min(u.MaxHp, u.Hp + heal);
            ShowNumber(u, host._db?.T(159) ?? "", HealColor2, rise: false, count: (before, u.Hp));
        }
        // 상태 치료 — 보정 102 · 104 는 짝지은 파트2 상태(Part1Item.Part2Status: 버써크 4 · 중독 3)를, 103 · 105 · 106 은 파트1 상태
        // 혼란 · 최면 · 컨디션이상(Part1Rules.Ailments, 0x1003ead2~)을 지우고, 107 은 모두 지운다(0x10042150 — 쇼크(2)는 원본대로 남는다).
        bool cured = false;
        if (item.Bonus(107) > 0) { cured = u.StatusId.Any(id => id != 0); u.ClearStatus(); cured |= Part1.CureAilments(u); }
        foreach (var (code, p1) in new[] { (103, Part1Rules.Confusion), (105, Part1Rules.Hypnosis), (106, Part1Rules.Condition) })
            if (item.Bonus(code) > 0 && Part1.ClearAilment(u, p1)) cured = true;
        foreach (int code in new[] { 102, 103, 104, 105, 106 })
            if (item.Bonus(code) > 0 && Part1Item.Part2Status(code) is > 0 and var status && u.HasStatus(status))
            {
                int k = Array.IndexOf(u.StatusId, (byte)status);   // byte 배열이라 byte 로 찾아야 한다(int 로 찾으면 늘 -1)
                u.StatusId[k] = 0; u.StatusValue[k] = 0;
                cured = true;
            }
        host.Part1.Bag.Remove(item.Id);
        host.Toast(heal > 0 ? $"{item.Name} — HP +{u.Hp - before}" : cured ? $"{item.Name} — 상태 회복" : $"{item.Name} — 썼다");
        EndTurn();
    }

    internal int ItemRowCount => host._scene.IsPart1 ? Part1ItemRows().Count : ItemRowsList().Count;

    internal (int X, int Y, int H) ItemMenuRect()
    {
        int shown = Math.Clamp(ItemRowCount, 1, ItemRows);
        int h = shown * ItemRowH + 24;
        var (cx, cy) = RingCenter(host._units[Math.Max(_turn, 0)]);
        int x = Math.Clamp(cx - ItemMenuW / 2, host._camX + 8, host._camX + host.ViewWidth - ItemMenuW - 8);
        int y = Math.Clamp(cy - h / 2, host._camY + GridTop + 28, host._camY + host.ViewHeight - h - 8);
        return (x, y, h);
    }

    /// <summary>목록이 열려 있으면 클릭을 처리하고 true. 밖을 누르면 닫는다.</summary>
    internal bool OnItemMenuClick(int bx, int by)
    {
        if (!_itemMenu) return false;
        _itemMenu = false;
        if (!IsPlayerTurn) return true;

        var rows = ItemRowsList();
        var (x, y, h) = ItemMenuRect();
        int index = _itemTop + (by - y - 12) / ItemRowH;
        if (bx < x || bx >= x + ItemMenuW || by < y + 12 || by >= y + 12 + ItemRows * ItemRowH || index < 0 || index >= ItemRowCount)
        {
            CancelTargeting(refund: true);
            return true;
        }
        if (host._scene.IsPart1) { BeginPart1ItemTargeting(Part1ItemRows()[index].Item); return true; }

        var (item, _) = rows[index];
        if (Work(item.UseWork) is not { } w) { _itemMenu = true; host.Toast($"{host._db?.T(item.NameId)} — 쓸 수 없습니다"); return true; }
        _targetWork = w.Id;
        _targetIsBasicAttack = false;
        _targetItem = item.Id;
        // 겨누지 않는 아이템(방식 0·2 — 라이징스톰·블리자드캡슐)도 원본은 늘 대상 고르기(상태 11, 0x10068c60)로 가 범위를 보인 뒤
        // 확정 클릭(0x10069b95)에 쓰고 하나 준다 — 우클릭이면 안 쓴다(0x10069c20). 전에는 목록에서 누르자마자 썼다(감사3 I3).
        // 확정은 OnTargetClick 의 제자리 기술 갈래가 받는다(UseSelfCentredWork 가 그때 하나 뺀다).
        if (w.SelfCentred)
        {
            var self = host._units[_turn];
            _aimCell = (self.Col, self.Row);
            host.Hint($"{host._db?.T(item.NameId)} — 주황 칸이 효과 범위입니다 (범위 안 클릭·Enter: 쓰기, 우클릭·Esc 취소)");
            return true;
        }
        host.Hint($"{host._db?.T(item.NameId)} — 노란 칸 안의 대상을 클릭하세요 (우클릭·Esc 취소)");
        return true;
    }

    /// <summary>대상을 확정했을 때 — 개수를 하나 줄인다(0 이면 목록에서 사라진다).</summary>
    internal void ConsumeTargetItem()
    {
        if (_targetItem == 0) return;
        _usedItem = _targetItem;
        if (host.StatusScr._inventory.TryGetValue(_targetItem, out int count))
        {
            if (count <= 1) host.StatusScr._inventory.Remove(_targetItem);
            else host.StatusScr._inventory[_targetItem] = count - 1;
        }
        _targetItem = 0;
    }

    internal void DrawItemMenu()
    {
        if (!_itemMenu || _turn < 0 || host._db is not { } db) return;
        if (host._hiResUi && host.BattleCovered) return;   // 층에 그리는 창은 판을 덮은 화면(모세스 · 필드 …)이 가려 주지 못한다
        var rows = ItemRowsList();
        var part1Rows = host._scene.IsPart1 ? Part1ItemRows() : null;
        var (x, y, h) = ItemMenuRect();

        host.UiDarken(x - 1, y - 21, ItemMenuW + 2, h + 22);
        host.UiFrame(x, y, ItemMenuW, h, db.T(4) is { Length: > 0 } t ? t : "ITEM");

        if (ItemRowCount == 0)
        {
            string none = db.T(0) is { Length: > 0 } n ? n : "없음";
            var (_, nw, _) = host.UiGetText(none, DimGray);
            host.UiText(none, x + (ItemMenuW - nw) / 2, y + 16, DimGray);
            return;
        }

        for (int r = 0; r < ItemRows; r++)
        {
            int index = _itemTop + r;
            if (index >= ItemRowCount) break;
            int rx = x + 12, ry = y + 12 + r * ItemRowH;
            if (part1Rows != null)
            {
                // 파트1 약 — 아이콘(파트1 아이템 그림 Obs 12, 사용자 요청) · 이름 · 개수.
                var (p1, p1Count) = part1Rows[index];
                if (host._mouse.X >= rx - 4 && host._mouse.X < rx - 4 + ItemRowW + 8 && host._mouse.Y >= ry && host._mouse.Y < ry + ItemRowH)
                    host.UiSprite(ItemRowObs, ItemRowMotion, 0, rx - 4, ry, loop: false);
                int nameX = rx + 8;
                if (host.UiFor(Part1Game.ObsBase + 12)?.FrameAt(p1.Icon, 0) is { W: > 0 } icon)
                {
                    int size = ItemRowH - 2;
                    double sc = Math.Min(1.0, Math.Min((double)size / icon.W, (double)size / icon.H));
                    int dw = Math.Max(1, (int)(icon.W * sc)), dh = Math.Max(1, (int)(icon.H * sc)), ix = rx + 4 + (size - dw) / 2, iy = ry + 1 + (size - dh) / 2;
                    if (sc >= 1) host.UiSprite(Part1Game.ObsBase + 12, p1.Icon, 0, ix - icon.X, iy - icon.Y);
                    else if (host._hiResUi) host.Hi.DrawImage(icon.Px, icon.W, icon.W, icon.H, ix, iy, dw, dh);
                    else host.BlitScaled(icon, ix, iy, dw, dh);
                    nameX = rx + 8 + size + 4;
                }
                host.UiText(p1.Name, nameX, ry + 4, White, 12);
                string many = $"(x{p1Count})";
                host.UiText(many, rx + ItemRowW - 6 - host.UiGetText(many, White, 12).W, ry + 4, White, 12);
                continue;
            }
            var (item, count) = rows[index];
            // 줄 바탕(밝은 띠)은 마우스를 올린 줄에만 — 전에는 모든 줄에 그려 다 올린 것처럼 보였다(사용자 보고). 어빌리티 목록과 같은 꼴
            // — 원본도 그렇다: 줄에 0x10043810(−4, 0, Obs 0471, 모션 4)로 단 덧그림(0x100d393c · 0x100d3b3e)이고, 그것은 줄 +0x58(마우스 올림)일 때만 그려진다(0x10043040).
            bool over = host._mouse.X >= rx - 4 && host._mouse.X < rx - 4 + ItemRowW + 8 && host._mouse.Y >= ry && host._mouse.Y < ry + ItemRowH;
            if (over) host.UiSprite(ItemRowObs, ItemRowMotion, 0, rx - 4, ry, loop: false);
            host.UiSprite(ItemIconObs, item.PictureMotion, 0, rx + 8, ry + 2, loop: false);

            string name = db.T(item.NameId);
            var (_, nw, _) = host.UiGetText(name, White, 12);
            host.UiText(name, rx + ItemRowW - 46 - nw, ry + 4, White, 12);
            string amount = $"(x{count})";
            var (_, aw, _) = host.UiGetText(amount, White, 12);
            host.UiText(amount, rx + ItemRowW - 6 - aw, ry + 4, White, 12);
        }
    }
}

/// <summary>
/// 파티 가방 — 아이템 번호 → 개수를 <b>들어온 차례대로</b> 든다. 원본 파티 객체의 가방은 (아이템, 개수) 배열 <c>+0x110</c> 과 칸 수 <c>+0x108</c> 이라
/// 새 아이템은 끝에 붙고(<c>0x1004de60</c>), 전투 아이템 목록(<c>0x100d39a6</c>~<c>0x100d39fc</c>)·상점 가방 목록도 그 차례로 훑는다(감사3 I4).
/// </summary>
/// <remarks>
/// .NET <see cref="Dictionary{TKey,TValue}"/> 는 지운 칸을 다음 넣기가 메워 차례가 흐트러지므로, 지울 때마다 남은 것을 다시 채워 빈칸을 없앤다.
/// 개수를 0 이하로 적으면 그 줄을 지운다(개수 0 인 줄이 102 「아이템 있음」 조건에 걸리지 않게).
/// </remarks>
internal sealed class ItemBag : Dictionary<int, int>
{
    public new int this[int id]
    {
        get => base[id];
        set { if (value <= 0) Remove(id); else base[id] = value; }
    }

    public new bool Remove(int id)
    {
        if (!base.Remove(id)) return false;
        var rest = this.ToArray();
        base.Clear();
        foreach (var (k, v) in rest) base.Add(k, v);
        return true;
    }
}
