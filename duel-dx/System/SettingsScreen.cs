using DuelDx.Native;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>
/// 설정 창 — 메뉴 막대의 「설정」을 누르면 모드 창처럼 뜬다(사용자 요청 menu-19). 왼쪽에 갈래(화면 · 게임 · 키보드 · 패드), 오른쪽에 그 갈래의 항목.
/// </summary>
/// <remarks>
/// 전에 펼침 메뉴에 있던 것(해상도 · 배율 · 격자 · 상단 상태 줄 · 장면 번호 · 난이도 · 게임 속도 · 단축키 설정 · 끝내기)을 옮겼다 —
/// 값을 바꾸는 일은 예전 메뉴 명령(<see cref="GameWindow.OnMenuCommand"/>)을 그대로 돌린다. 패드 갈래는 단추 묶음(<see cref="GamePad"/>)을 바꾼다:
/// 줄을 누르고 패드 단추를 누르면 그 동작에 묶인다. 원본에 없는 창이다.
/// </remarks>
internal sealed unsafe class SettingsScreen(GameWindow host)
{
    internal const int MenuSettings = 1166;
    internal const int W = 620, H = 440, SideW = 130, SideRowH = 34, RowH = 34, PadRowH = 26;   // 패드 동작이 열둘이라 28 이면 「기본값으로」 단추에 닿는다

    /// <summary>DUELDX_SETTINGS=&lt;갈래&gt; 면 그 갈래로 열어 둔 채 시작한다(화면 밖 시험용).</summary>
    internal bool _open = Environment.GetEnvironmentVariable("DUELDX_SETTINGS") != null;
    internal int _page = int.TryParse(Environment.GetEnvironmentVariable("DUELDX_SETTINGS"), out int start) ? Math.Clamp(start, 0, 3) : 0;

    internal static readonly string[] Pages = ["화면", "게임", "키보드", "패드"];

    internal void Open()
    {
        _open = true;
        host.Pad._capture = null;
        host.Btl._heldMoveKeys.Clear();
    }

    internal void Close()
    {
        _open = false;
        host.Pad._capture = null;
    }

    /// <summary>줄 하나 — 고르기(◀ 값 ▶)면 <see cref="Step"/>, 켜고 끄기면 <see cref="Toggle"/>, 단추면 <see cref="Press"/>.</summary>
    /// <param name="NoPrev">◀ 가 꺼져 있나 — 더 내릴 값이 없다.</param>
    /// <param name="NoNext">▶ 가 꺼져 있나 — 더 올릴 값이 없다(배율: 창에 들어가는 데까지 이미 키웠다).</param>
    internal sealed record Row(string Label, string Value, Action<int>? Step = null, Action? Toggle = null, bool On = false, Action? Press = null, string Note = "",
                               bool NoPrev = false, bool NoNext = false);

    /// <summary>파트1 을 하는 중인가 — 파트1 타이틀 · 지도 · 필드(저장 칸이 파트1 것)이거나 파트1 전투 판.</summary>
    private bool InPart1 => SlotsScreen.Part1Slots || (host._battleLoaded && host._scene.IsPart1);

    private static int Cycle(int index, int delta, int count) => ((index + delta) % count + count) % count;

    internal Row[] Rows()
    {
        switch (_page)
        {
            case 0:
            {
                int res = Math.Max(0, Array.FindIndex(ResChoices, r => r.W == host._viewW && r.H == host._viewH));
                int zoom = Math.Max(0, Array.IndexOf(ZoomChoices, host._zoomPercent));
                // 배율은 「창에 들어가는 가장 큰 배율」을 처음 넘는 값까지만 고른다 — 그 위는 골라도 똑같이 줄여 쓰므로 ▶ 를 끈다(사용자 요청 menu-44).
                // 자동(0)에서 더 내리는 것도 없다 — 끝에서 돌지 않는다.
                int zoomTop = Array.FindIndex(ZoomChoices, z => z / 100.0 > host.MaxUsableZoom + 1e-6);
                if (zoomTop < 0) zoomTop = ZoomChoices.Length - 1;
                // 전투 배율 — 첫 칸이 「배율과 같게」(기본), 그 뒤는 배율과 같은 값들이고 같은 데서 ▶ 가 멈춘다(사용자 요청 menu-52).
                // Ctrl+휠(fa-91)로 고른 값은 표에 없을 수 있다 — 바로 밑의 값에 선 것으로 보고, ◀ 는 그 값으로 ▶ 는 그 위로 간다.
                int battleZoom = Math.Max(0, Array.FindLastIndex(BattleZoomChoices, z => z <= host._battleZoomPercent));
                bool battleBetween = BattleZoomChoices[battleZoom] != host._battleZoomPercent;
                int battleTop = Array.FindIndex(BattleZoomChoices, z => z / 100.0 > host.MaxUsableZoom + 1e-6);
                if (battleTop < 0) battleTop = BattleZoomChoices.Length - 1;
                int bubble = Math.Max(0, Array.IndexOf(BubbleScaleChoices, host._bubbleScalePercent));
                int font = Math.Max(0, Array.IndexOf(FontScaleChoices, host._fontScalePercent));
                double battleReal = Math.Min(host._battleZoomPercent / 100.0, host.MaxUsableZoom);
                return
                [
                    new("해상도", res == 0 ? $"{host._viewW}×{host._viewH} (원본)" : $"{host._viewW}×{host._viewH}",
                        Step: d => host.OnMenuCommand(MenuResBase + Cycle(res, d, ResChoices.Length))),
                    // 고른 배율이 창에 비해 커서 줄여 쓰는 중이면 실제 배율을 함께 적는다.
                    new("배율", host._zoomPercent == 0 ? "자동(화면에 맞춤)"
                              : host._zoom < host._zoomPercent / 100.0 - 1e-6 ? $"{host._zoomPercent}% (창에 맞춰 {host._zoom * 100:0}%)" : $"{host._zoomPercent}%",
                        Step: d => host.OnMenuCommand(MenuZoomAuto + Math.Clamp(zoom + d, 0, zoomTop)), NoPrev: zoom == 0, NoNext: zoom >= zoomTop),
                    new("전투 배율", host._battleZoomPercent < 0 ? "배율과 같게"
                              : battleReal < host._battleZoomPercent / 100.0 - 1e-6 ? $"{host._battleZoomPercent}% (창에 맞춰 {battleReal * 100:0}%)" : $"{host._battleZoomPercent}%",
                        Step: d => host.OnMenuCommand(MenuBattleZoom + Math.Clamp(battleZoom + (battleBetween && d < 0 ? 0 : d), 0, battleTop)), NoPrev: battleZoom == 0 && !battleBetween, NoNext: battleZoom >= battleTop),
                    new("전투 말풍선 크기", host._bubbleScalePercent == 100 ? "100% (원본)" : $"{host._bubbleScalePercent}%",
                        Step: d => host.OnMenuCommand(MenuBubbleScale + Math.Clamp(bubble + d, 0, BubbleScaleChoices.Length - 1)),
                        NoPrev: bubble == 0, NoNext: bubble >= BubbleScaleChoices.Length - 1),
                    new("글자 크기", host._fontScalePercent == 100 ? "100% (기본)" : $"{host._fontScalePercent}%",
                        Step: d => host.OnMenuCommand(MenuFontScale + Math.Clamp(font + d, 0, FontScaleChoices.Length - 1)),
                        NoPrev: font == 0, NoNext: font >= FontScaleChoices.Length - 1),
                    // 글꼴 — 깔린 윈도우 글꼴 가운데 고른다(버그 리포트 #144). 누르면 고르기 창(FontPickDialog).
                    new("글꼴: " + (TextRaster.Override ?? "기본"), "", Press: () => host.OnMenuCommand(MenuFontFace), Note: "이 PC 에 깔린 글꼴에서 고른다"),
                    new("전체화면", "", Toggle: () => host.OnMenuCommand(MenuFullscreen), On: host._fullscreen, Note: "모니터를 가득 채운다 (F11)"),
                    new("격자 보이기", "", Toggle: () => host.OnMenuCommand(MenuGrid), On: host._showGrid),
                    new("상단 상태 줄 보이기", "", Toggle: () => host.OnMenuCommand(MenuStatusBar), On: host._showStatusBar),
                    new("장면 번호 보이기", "", Toggle: () => host.OnMenuCommand(MenuSceneTag), On: host._showSceneTag, Note: "왼쪽 아래 Fld · Btl · Chp 번호"),
                    new("화면 비율 초기화", "", Press: () => host.OnMenuCommand(MenuResetView), Note: "해상도 · 배율을 처음 값으로"),
                ];
            }
            case 1:
            {
                int speed = Math.Max(0, Array.IndexOf(SpeedChoices, host._gameSpeed));
                int hard = host.Btl._difficulty;
                var (name, hp, damage) = BattleScene.DifficultyChoices[hard];
                // 난이도는 지금 하는 쪽 것만 — 파트1(타이틀 · 지도 · 전투)이면 파트1 난이도, 그 밖에는 파트2 난이도(사용자 요청).
                int p1 = BattleScene.Part1Difficulty;
                Row difficulty = InPart1
                    ? new("난이도", BattleScene.Part1DifficultyChoices[p1] + p1 switch { 0 => " (원본)", 1 => " (적 빗나감 ½)", _ => " (적 빗나감 ¼)" },
                        Step: d => host.Btl.SetPart1Difficulty(Cycle(p1, d, BattleScene.Part1DifficultyChoices.Length)))
                    : new("난이도", name, Step: d => host.OnMenuCommand(BattleScene.MenuDifficultyBase + Cycle(hard, d, BattleScene.DifficultyChoices.Length)),
                        Note: hard == 0 ? "" : $"적 HP {hp}% · 적 피해 {damage}% · AI 강화");
                return
                [
                    difficulty,
                    new("게임 속도", host._gameSpeed == 100 ? "보통(원본)" : $"{host._gameSpeed / 100.0:0.#}배",
                        Step: d => host.OnMenuCommand(MenuSpeedBase + Cycle(speed, d, SpeedChoices.Length))),
                    // 음량 — 시스템 메뉴 VOLUME 창과 같은 값. 파트1 은 그 창이 전투에서만 열려 여기에도 둔다(버그 리포트 #168).
                    new("배경음악 음량", $"{host.Sys._bgmVolume}", Step: d => host.Sys.StepVolume(bgm: true, d),
                        NoPrev: host.Sys._bgmVolume <= 5, NoNext: host.Sys._bgmVolume >= 100),
                    new("효과음 음량", $"{host.Sys._seVolume}", Step: d => host.Sys.StepVolume(bgm: false, d),
                        NoPrev: host.Sys._seVolume <= 5, NoNext: host.Sys._seVolume >= 100),
                    new("배경음악 켜기", "", Toggle: host.Sys.ToggleBgm, On: host.Sys._bgmOn),
                    new("게임 끝내기", "", Press: () => host.OnMenuCommand(MenuExit)),
                ];
            }
            case 2:
                return [new("단축키 설정 창 열기…", "", Press: () => { Close(); host.OnMenuCommand(MenuKeys); }, Note: "동작마다 키를 바꾼다")];
            default:
                return [];
        }
    }

    /// <summary>값 칸 아래에 붙는 설명 글의 자리(줄 윗변에서) · 글 크기.</summary>
    private const int NoteDy = 25;
    private const float NoteSize = 10f;

    /// <summary>
    /// 줄마다 윗변 y — 줄 높이는 <see cref="RowH"/> 가 바탕이고, 고르기 줄 아래에 설명 글이 붙으면 그 글 높이를 재어 그만큼 다음 줄을 내린다.
    /// 전에는 줄 간격을 34 로 박아 두어 「난이도」 설명(적 HP · 적 피해 · AI 강화)이 다음 줄 「게임 속도」 칸에 겹쳤다 — 글자 크기 · 배율이 크면 더 심했다(버그 리포트 #107).
    /// 누르는 칸(<see cref="OnClick"/>) · 그리기(<see cref="Draw"/>) · 패드 초점(GamePad.Focus)이 같은 값을 쓴다.
    /// </summary>
    internal int[] RowTops(Row[] rows, int top)
    {
        var tops = new int[rows.Length];
        int y = top;
        for (int i = 0; i < rows.Length; i++)
        {
            tops[i] = y;
            int h = RowH;
            if (rows[i].Step != null && rows[i].Note.Length > 0) h = Math.Max(RowH, NoteDy + Measure(rows[i].Note, DimGray, NoteSize).H + 6);
            y += h;
        }
        return tops;
    }

    internal (int X, int Y) Origin() => (host._camX + (host.ViewWidth - W) / 2, host._camY + (host.ViewHeight - H) / 2);

    private bool In(int bx, int by, int x, int y, int w, int h) => bx >= x && bx < x + w && by >= y && by < y + h;

    private bool Over(int x, int y, int w, int h) => In(host._mouse.X, host._mouse.Y, x, y, w, h);

    /// <summary>열려 있으면 클릭을 먹는다.</summary>
    internal bool OnClick(int bx, int by)
    {
        if (!_open) return false;
        var (x, y) = Origin();
        if (In(bx, by, x + W - 116, y + H - 40, 100, 28)) { Close(); return true; }
        for (int i = 0; i < Pages.Length; i++)
            if (In(bx, by, x + 12, y + 40 + i * SideRowH, SideW, SideRowH - 4)) { _page = i; host.Pad._capture = null; return true; }

        int px = x + SideW + 30, top = y + 44;
        if (_page == 3)
        {
            for (int i = 0; i < GamePad.All.Length; i++)
                if (In(bx, by, px, top + 26 + i * PadRowH, W - SideW - 46, PadRowH - 4)) { host.Pad._capture = GamePad.All[i].Action; return true; }
            if (In(bx, by, px, y + H - 40, 120, 28)) { host.Pad.ResetDefaults(); host.Pad._capture = null; }
            return true;
        }
        var rows = Rows();
        var tops = RowTops(rows, top);
        for (int i = 0; i < rows.Length; i++)
        {
            int ry = tops[i];
            var row = rows[i];
            if (row.Step != null)
            {
                if (In(bx, by, px + 170, ry, 24, 24)) { if (!row.NoPrev) row.Step(-1); return true; }
                if (In(bx, by, px + 170 + 24 + 184, ry, 24, 24)) { if (!row.NoNext) row.Step(1); return true; }
            }
            else if (row.Toggle != null && In(bx, by, px, ry, 200, 24)) { row.Toggle(); return true; }
            else if (row.Press != null && In(bx, by, px, ry, 200, 26)) { row.Press(); return true; }
        }
        return true;
    }

    internal void OnKey(int key)
    {
        if (key != Win32.VK_ESCAPE) return;
        if (host.Pad._capture != null) host.Pad._capture = null;   // 단추를 기다리는 중이면 그것만 그만둔다
        else Close();
    }

    // 그리기는 여기를 거친다 — 새 UI(모드 > 실험 > 새 UI, 기본 켬)면 창 해상도 층(HiCanvas)에, 끄면 전처럼 판에 그린다(사용자 요청 menu-55).
    // 자리 · 크기는 어느 쪽이든 판 좌표라 누르는 칸은 그대로다.
    private bool Hi => host._hiResUi;
    private void Fill(int x, int y, int w, int h, uint color) { if (Hi) host.Hi.FillRect(x, y, w, h, color); else host.FillRect(x, y, w, h, color); }
    private void Stroke(int x, int y, int w, int h, uint color) { if (Hi) host.Hi.StrokeRect(x, y, w, h, color); else host.StrokeRect(x, y, w, h, color); }
    private void Text(string text, int x, int y, uint color, float size = 13f) { if (Hi) host.Hi.DrawText(text, x, y, color, size); else host.DrawText(text, x, y, color, size); }
    private (int W, int H) Measure(string text, uint color, float size = 13f)
    {
        if (Hi) return host.Hi.Measure(text, color, size);
        var (_, w, h) = host.GetText(text, color, size);
        return (w, h);
    }

    private void Button(int x, int y, int w, int h, string text)
    {
        Fill(x, y, w, h, Over(x, y, w, h) ? 0xFF2A4A8A : StatusScreen.BoxBg);
        Stroke(x, y, w, h, StatusScreen.BoxLine);
        var (tw, th) = Measure(text, White, 12);
        Text(text, x + (w - tw) / 2, y + (h - th) / 2, White, 12);
    }

    internal void Draw()
    {
        if (!_open) return;
        var (x, y) = Origin();
        Fill(x - 4, y - 4, W + 8, H + 8, 0x80000000);
        Fill(x, y, W, H, StatusScreen.PanelBg);
        Stroke(x, y, W, H, StatusScreen.BoxLine);
        Fill(x, y, W, 28, StatusScreen.HeadBg);
        Text("설정", x + 10, y + 6, White);

        for (int i = 0; i < Pages.Length; i++)
        {
            int ry = y + 40 + i * SideRowH;
            bool on = i == _page;
            Fill(x + 12, ry, SideW, SideRowH - 4, on ? 0xFF2A4A8A : Over(x + 12, ry, SideW, SideRowH - 4) ? 0xFF1C2F5A : StatusScreen.BoxBg);
            Stroke(x + 12, ry, SideW, SideRowH - 4, StatusScreen.BoxLine);
            Text(Pages[i], x + 24, ry + 7, on ? 0xFF00FFFF : White);
        }
        Fill(x + SideW + 20, y + 40, 1, H - 90, StatusScreen.BoxLine);

        int px = x + SideW + 30, top = y + 44;
        if (_page == 3) DrawPad(px, top, y);
        else
        {
            var rows = Rows();
            var tops = RowTops(rows, top);
            for (int i = 0; i < rows.Length; i++)
            {
                int ry = tops[i];
                var row = rows[i];
                if (row.Step != null)
                {
                    Text(row.Label, px, ry + 4, White);
                    Button(px + 170, ry, 24, 24, "◀");
                    Fill(px + 194, ry, 184, 24, StatusScreen.BoxBg);
                    Stroke(px + 194, ry, 184, 24, StatusScreen.BoxLine);
                    Text(row.Value, px + 194 + (184 - Measure(row.Value, White, 12).W) / 2, ry + 5, White, 12);
                    Button(px + 378, ry, 24, 24, "▶");
                    // 꺼진 화살표는 어둡게 덮는다.
                    if (row.NoPrev) Fill(px + 170, ry, 24, 24, 0xB0101828);
                    if (row.NoNext) Fill(px + 378, ry, 24, 24, 0xB0101828);
                    if (row.Note.Length > 0) Text(row.Note, px + 170, ry + NoteDy, DimGray, NoteSize);
                }
                else if (row.Toggle != null)
                {
                    Stroke(px, ry + 3, 16, 16, StatusScreen.BoxLine);
                    if (row.On) Fill(px + 3, ry + 6, 10, 10, 0xFF00D8FF);
                    Text(row.Label, px + 26, ry + 3, White);
                    if (row.Note.Length > 0) Text(row.Note, px + 200, ry + 5, DimGray, 12);
                }
                else
                {
                    Button(px, ry, 200, 26, row.Label);
                    if (row.Note.Length > 0) Text(row.Note, px + 214, ry + 6, DimGray, 12);
                }
            }
        }

        int fy = y + H - 40;
        Fill(x + W - 116, fy, 100, 28, StatusScreen.HeadBg);
        Text("닫기", x + W - 80, fy + 6, White);
        if (_page != 3) Text("Esc: 닫기", x + 16, fy + 7, DimGray);
    }

    /// <summary>패드 갈래 — 동작마다 묶인 단추. 줄을 누르면 다음에 누르는 패드 단추가 그 동작에 묶인다.</summary>
    private void DrawPad(int px, int top, int y)
    {
        var pad = host.Pad;
        Text(pad.Connected ? "패드 연결됨 — 줄을 누르고 패드 단추를 누르세요" : "패드가 연결되어 있지 않습니다 (연결하면 바로 잡힙니다)",
                      px, top, pad.Connected ? 0xFF90E0A0 : 0xFFFFB070, 12);
        int rowW = W - SideW - 46;
        for (int i = 0; i < GamePad.All.Length; i++)
        {
            var (action, label, _) = GamePad.All[i];
            int ry = top + 26 + i * PadRowH;
            bool capturing = pad._capture == action;
            if (capturing) Fill(px - 4, ry - 2, rowW + 8, PadRowH - 2, 0xFF2A4A8A);
            else if (Over(px, ry, rowW, PadRowH - 4)) Fill(px - 4, ry - 2, rowW + 8, PadRowH - 2, 0xFF1C2F5A);
            Text(label, px, ry + 3, White);
            Fill(px + 220, ry, rowW - 220, PadRowH - 6, StatusScreen.BoxBg);
            Stroke(px + 220, ry, rowW - 220, PadRowH - 6, StatusScreen.BoxLine);
            Text(capturing ? "패드 단추를 누르세요… (Esc: 그만)" : GamePad.ButtonLabel(pad.ButtonOf(action)), px + 228, ry + 3, capturing ? 0xFFFFE070 : White, 12);
        }
        Text("이동은 십자키 · 왼쪽 스틱(고정). 이미 쓰는 단추를 고르면 두 동작의 단추가 맞바뀝니다.", px, top + 26 + GamePad.All.Length * PadRowH + 4, DimGray, 11);
        Button(px, y + H - 40, 120, 28, "기본값으로");
    }
}
