using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>
/// 전투판 위에 겹쳐 그리는 Status 화면과 알림(링 커맨드는 <c>GameWindow.Ring.cs</c>).
/// </summary>
internal sealed unsafe partial class GameWindow
{
    internal GameDatabase? _db;
    internal readonly Dictionary<int, SpriteFrame> _faces = [];

    /// <summary>
    /// 초상 Obs 에서 <b>60×60 얼굴 장</b>을 고른다 — 죠안·살라딘은 첫 장이 얼굴이지만 제이슨(Obs 0433)은 앞 네 장이
    /// 392×480 전신 그림의 네 조각이고 다섯째가 얼굴이다. 60×60 이 없으면 첫 장(가설: 원본 Status 초상은 60×60).
    /// </summary>
    internal static ObsFrame? DecodeFaceFrame(string path)
    {
        try
        {
            var face = ObsSprite.Decode(path).SelectMany(m => m.Frames).FirstOrDefault(f => f.Width == 60 && f.Height == 60);
            return face ?? ObsSprite.DecodeFirstFrame(path);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException) { return null; }
    }

    internal int _statusUnit = -1;
    internal string _toast = "";
    internal double _toastUntil;

    internal void Toast(string text) => Toast(text, 2.5);

    internal void Toast(string text, double seconds)
    {
        _toast = text;
        _toastUntil = _lastTime + seconds;
    }

    /// <summary>조작 안내 글 — 설정 > 안내 글 켜기·끄기로 숨길 수 있다(사용자 요청). 결과 알림(Toast)은 늘 보인다.</summary>
    internal void Hint(string text) { if (_showHints) Toast(Pad.Words(text)); }

    internal bool _showHints = UserSettings.Current.ShowHints;

    internal string UnitName(int index) => _names.GetValueOrDefault(_units[index].ChrCode, "");

    internal int UnitAtBoard(int bx, int by)
    {
        if (by < GridTop) return -1;
        int col = bx / TileW, row = RowAt(bx, by);
        if (row < 0) return -1;
        // 높은 벽 칸이 화면에서 겹쳐도 RowAt 이 설 수 있는 칸을 먼저 준다(Btl 0298 (21,12)) — 여기서 따로 겹친 칸의 유닛을 찾지는 않는다
        // (계단처럼 설 수 있는 두 칸이 겹칠 때 앞 칸 클릭이 뒤 칸 유닛으로 가면 안 된다).
        // 퇴장한 사람은 안 잡는다 · 파트1 큰 유닛은 둘레 3×3 어디를 눌러도 잡힌다(LiveUnitAt 과 같다, 버그 리포트 #55).
        return Btl.LiveUnitAt(col, row) is { } u ? Array.IndexOf(_units, u) : -1;
    }

    /// <summary>
    /// 오른쪽 클릭용 — 발밑 칸에 없으면 <b>그려진 그림</b>(투명 아닌 픽셀)을 눌렀는지로 찾는다. 앞에 그린(발이 아래인) 인물이 먼저다.
    /// 인물 그림은 두 칸쯤 높아 몸통을 누르면 윗칸이 잡혀, 적 정보 창 대신 차례인 아군의 링이 열렸다(사용자 보고).
    /// 왼쪽 클릭은 인물 뒤 칸으로 걷기도 하므로 발밑 칸(<see cref="UnitAtBoard"/>)만 본다.
    /// </summary>
    internal int UnitAtPoint(int bx, int by)
    {
        int onTile = UnitAtBoard(bx, by);
        if (onTile >= 0) return onTile;
        var units = _units;
        var sprites = _sprites;
        foreach (int i in Enumerable.Range(0, units.Length).OrderByDescending(i => units[i].Y))
        {
            var u = units[i];
            if (!u.Alive || !u.OnField || !sprites.TryGetValue(u.ChrCode, out var sprite)) continue;
            var f = sprite.FrameFor(u);
            var (footX, footY) = Btl.UnitFoot(u);
            int x = bx - (footX + f.X), y = by - (footY + f.Y);
            if ((uint)x < f.W && (uint)y < f.H && (f.Px[y * f.W + x] & 0xFF000000) != 0) return i;
        }
        return -1;
    }

    /// <summary>
    /// 왼쪽 클릭·칼 커서용 — 발밑 칸의 인물, 없으면 그림을 누른 <b>적</b>. 적 몸통을 눌러도 칠 수 있게 한다(사용자 보고: 네리사 차례).
    /// 아군 그림은 안 본다 — 아군 뒤 칸을 눌러 걸어가는 것을 막지 않으려고.
    /// </summary>
    internal int UnitOrFoeAt(int bx, int by)
    {
        int onTile = UnitAtBoard(bx, by);
        if (onTile >= 0) return onTile;
        int hit = UnitAtPoint(bx, by);
        return hit >= 0 && !_units[hit].IsAlly ? hit : -1;
    }

    // ── Status 화면 그리기 도구 (화면은 GameWindow.Status.cs) ──────────

    internal void Header(int x, int y, int w, string text)
    {
        FillRect(x, y, w, 20, StatusScreen.HeadBg);
        StrokeRect(x, y, w, 20, 0xFF7FA6E8);
        var (_, tw, _) = GetText(text, White);
        DrawText(text, x + (w - tw) / 2, y + 2, White);
    }

    internal void Box(int x, int y, int w, int h)
    {
        FillRect(x, y, w, h, StatusScreen.BoxBg);
        StrokeRect(x, y, w, h, StatusScreen.BoxLine);
    }

    internal void Stat(int x, int y, int w, string label, string value)
    {
        DrawText(label, x + 8, y, White);
        RightText(value, x + w - 8, y, White);
    }

    internal void StatBar(int x, int y, int w, string label, int value, int max)
    {
        Stat(x, y, w, label, $"{value} / {max}");
        FillRect(x + 8, y + 22, w - 16, 3, StatusScreen.Bar);
        if (max > 0) FillRect(x + 8, y + 22, (w - 16) * Math.Clamp(value, 0, max) / max, 3, StatusScreen.Red);
    }

    internal void AbilityRow(int x, int y, int w, string name, string cost, bool affordable = true)
    {
        DrawText(name, x + 10, y, White);
        if (cost.Length > 0) RightText(cost, x + w - 10, y, affordable ? StatusScreen.Red : 0xFF804848);
    }

    internal void RightText(string text, int right, int y, uint color, float size = 13f)
    {
        var (_, w, _) = GetText(text, color, size);
        DrawText(text, right - w, y, color, size);
    }

    internal void BlitClipped(SpriteFrame f, int x, int y, int w, int h)
    {
        int sx = Math.Max(0, (f.W - w) / 2), sy = Math.Max(0, (f.H - h) / 2);
        for (int yy = 0; yy < Math.Min(h, f.H); yy++)
            for (int xx = 0; xx < Math.Min(w, f.W); xx++)
            {
                uint px = f.Px[(sy + yy) * f.W + sx + xx];
                if ((px & 0xFF000000) != 0) SetPixel(x + xx, y + yy, px);
            }
    }

    /// <summary>
    /// 업데이트 알림(<see cref="Updater.Status"/>) — 화면 아래 가운데에 「업데이트 확인 중…」, 받는 중이면 그 밑에 진행 막대(사용자 요청 menu-90).
    /// 모든 화면 위에 그린다(타이틀 · 모세스 · 전투).
    /// </summary>
    internal void DrawUpdateNotice()
    {
        if (Updater.Status is not { Length: > 0 } text) return;
        // 작게 · 화면 맨 아래에(사용자 요청 — 전에는 220 폭 · 12 글씨로 아래 글을 가렸다). 받는 중이면 글 밑에 얇은 막대.
        const float size = 9;
        int progress = Updater.Progress, tw = UiGetText(text, White, size).W, barW = 120;
        int w = (progress >= 0 ? Math.Max(barW, tw) : tw) + 14, h = progress >= 0 ? 26 : 17;
        int x = _camX + (ViewWidth - w) / 2, y = _camY + ViewHeight - h - 2;
        UiFill(x, y, w, h, 0xC0101828);
        UiStroke(x, y, w, h, 0xFF3A4A70);
        UiText(text, x + (w - tw) / 2, y + 3, 0xFFD8DCE8, size);
        if (progress < 0) return;
        int bx = x + (w - barW) / 2, by = y + 18;
        UiFill(bx, by, barW, 4, 0xFF202838);
        UiFill(bx, by, barW * Math.Clamp(progress, 0, 100) / 100, 4, 0xFF58A8FF);
    }

    /// <param name="onLayer">새 UI 층에 그리나 — 새 UI 에서는 화면마다 부르는 판 그리기는 건너뛰고, 틀 끝에 층에 한 번만 그린다(모든 창 위).</param>
    internal void DrawToast(bool onLayer = false)
    {
        if (_toast.Length == 0 || _lastTime > _toastUntil || (_hiResUi && !onLayer)) return;
        if (onLayer)
        {
            var (lw, lh) = Hi.Measure(_toast, White);
            int lx = _camX + (ViewWidth - lw) / 2, ly = _camY + ViewHeight - lh - 24;
            Hi.FillRect(lx - 10, ly - 6, lw + 20, lh + 12, 0xD0101828);
            Hi.DrawText(_toast, lx, ly, White);
            return;
        }
        var (_, w, h) = GetText(_toast, White);
        int x = _camX + (ViewWidth - w) / 2, y = _camY + ViewHeight - h - 24;
        FillRect(x - 10, y - 6, w + 20, h + 12, 0xD0101828);
        DrawText(_toast, x, y, White);
    }

    // ── 새 UI 로 가는 그리기(사용자 요청 menu-55 · menu-56) ─────────────────────
    // 네모 · 테 · 글만으로 된 창(설정 · 모드 · 단축키 · 개발 창들 · 안내 창)은 이 넷으로 그린다 — 「새 UI」가 켜져 있으면 창 해상도 층(HiCanvas)에,
    // 꺼져 있으면 전처럼 판에. 자리 · 크기는 어느 쪽이든 판 좌표다. 원본 그림(Obs)을 쓰는 창은 아직 판에 그린다.

    internal void UiFill(int x, int y, int w, int h, uint color) { if (_hiResUi) Hi.FillRect(x, y, w, h, color); else FillRect(x, y, w, h, color); }

    internal void UiStroke(int x, int y, int w, int h, uint color) { if (_hiResUi) Hi.StrokeRect(x, y, w, h, color); else StrokeRect(x, y, w, h, color); }

    internal void UiText(string text, int x, int y, uint argb, float size = 13f, string? face = null, bool bold = true)
    {
        if (_hiResUi) Hi.DrawText(text, x, y, argb, size, face, bold); else DrawText(text, x, y, argb, size, face, bold);
    }

    /// <summary>
    /// 전투 판 위에 뜨는 글(피해 숫자 · 알림 글 · 체력바의 레벨) — 새 UI 에서는 층에 창 해상도로, 다만 다른 화면이 전투를 덮고 있으면 판에(그 화면에 가려진다).
    /// 층에서도 그린 차례대로 쌓이므로 뒤에 그리는 HUD · 목록 · Status 가 전처럼 이 글을 덮는다.
    /// </summary>
    internal void BattleText(string text, int x, int y, uint argb, float size = 13f)
    {
        if (_hiResUi && !BattleCovered) Hi.DrawText(text, x, y, argb, size); else DrawText(text, x, y, argb, size);
    }

    internal (int W, int H) BattleTextSize(string text, uint argb, float size = 13f)
    {
        if (_hiResUi && !BattleCovered) return Hi.Measure(text, argb, size);
        var (_, w, h) = GetText(text, argb, size);
        return (w, h);
    }

    /// <summary>글의 크기(판 좌표) — <see cref="GetText"/> 와 같은 꼴로 돌려주되 새 UI 에서는 픽셀이 비어 있다(크기만 쓴다).</summary>
    internal (uint[] Px, int W, int H) UiGetText(string text, uint argb, float size = 13f, string? face = null, bool bold = true)
    {
        if (!_hiResUi) return GetText(text, argb, size, face, bold);
        var (w, h) = Hi.Measure(text, argb, size, face, bold);
        return ([], w, h);
    }

    /// <summary>
    /// 지금 장면의 번호 — 화면 왼쪽 아래 작은 글(「Fld 0365 · 사건 3 · 줄 12」, 「Btl 0137 · 턴 4」, 「Chp 0011」).
    /// 원본에는 없다 — 어느 장면 이야기인지 서로 짚기 쉽게(사용자 요청). 설정 > 장면 번호 보이기.
    /// </summary>
    /// <summary>파트1 배경음악을 받는 중 · 못 받음(<see cref="Part1CdMusic.Notice"/>) — 오른쪽 아래 귀퉁이에 작게.</summary>
    internal void DrawMusicNotice()
    {
        if (Part1CdMusic.Notice is not { } notice) return;
        if (DateTime.UtcNow > notice.Item2) { Part1CdMusic.Notice = null; return; }
        var (_, w, h) = UiGetText(notice.Item1, White, 11f);
        int x = _camX + ViewWidth - w - 6, y = _camY + ViewHeight - h - 4;
        UiFill(x - 2, y - 1, w + 4, h + 2, 0x90000000);
        UiText(notice.Item1, x, y, 0xFFFFE080, 11f);
    }

    internal void DrawSceneTag()
    {
        if (!_showSceneTag || RecordsScr._recordsOpen) return;
        if (_hiResUi && _statusUnit >= 0) return;   // 화면 가득한 Status(층) 위로는 안 올린다 — 판에 그릴 때는 Status 에 가려졌다
        if (SceneTagText() is not { } tag) return;
        var (_, w, h) = UiGetText(tag, White, 11f);
        int x = _camX + 4, y = _camY + ViewHeight - h - 4;
        UiFill(x - 2, y - 1, w + 4, h + 2, 0x90000000);
        UiText(tag, x, y, 0xFFB0B8C8, 11f);
    }

    /// <summary>
    /// 지금 화면의 장면 번호 꼬리표(「Btl 0045 · 턴 3」 · 「Fld 0365 · 사건 3 · 줄 12」 · 「P1 Chp 0020」) — 타이틀이면 null.
    /// 왼쪽 아래 꼬리표(<see cref="DrawSceneTag"/>)와 버그 리포트(<see cref="BugReport"/>)가 쓴다.
    /// </summary>
    internal string? SceneTagText()
    {
        // 파트1 필드 · 마을 · 챕터 지도는 파트2 타이틀을 연 채 그 위에 그린다 — 타이틀보다 먼저 본다.
        string? part1 = _part1TitleScr is { _open: true } p1 ? p1.SceneTag() : null;
        if (part1 != null) return part1;
        if (TitleScr._titleOpen) return null;
        if (EpisodesScr._episodesOpen) return "연대표";
        if (Fld._field != null) return $"Fld {Fld._field.Id:D4}" + ScriptPlace(Fld._fieldEvent, Fld._fieldPc);
        if (Mos._mosesOpen) return Mos._mosesChp is { } chp ? $"Chp {chp.Id:D4}" + ScriptPlace(Fld._fieldEvent, Fld._fieldPc) : "모세스";
        if (_battleLoaded) return $"Btl {_scene.Id:D4} · 턴 {Btl._turnNo}" + (Btl._runningEvent >= 0 ? $" · 사건 {Btl._runningEvent}" : "");
        return null;

        static string ScriptPlace(int ev, int pc) => ev >= 0 ? $" · 사건 {ev} · 줄 {Math.Max(0, pc - 1)}" : "";
    }

    // ── 원 ───────────────────────────────────────────────────────────────────

    internal void FillCircle(int cx, int cy, int r, uint color)
    {
        for (int y = -r; y <= r; y++)
        {
            int half = (int)Math.Sqrt(r * r - y * y);
            for (int x = -half; x <= half; x++) SetPixel(cx + x, cy + y, color);
        }
    }

    internal void StrokeCircle(int cx, int cy, int r, uint color, int thickness)
    {
        int outer = r * r, inner = (r - thickness) * (r - thickness);
        for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                int d = x * x + y * y;
                if (d <= outer && d > inner) SetPixel(cx + x, cy + y, color);
            }
    }
}
