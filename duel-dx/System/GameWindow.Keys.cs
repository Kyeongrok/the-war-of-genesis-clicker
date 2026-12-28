using System.IO;
using System.Text.Json;
using DuelDx.Native;

namespace DuelDx;

/// <summary>단축키로 바꿀 수 있는 동작.</summary>
internal enum KeyAction { MoveUp, MoveDown, MoveLeft, MoveRight, Ring, Attack, Ability, Rest, Status, Item, System, NextUnit, Grid, Gauges, March, JobTree, PartyTable, MiniMap, KeyHelp, ActionLog }

/// <summary>
/// 동작 ↔ 가상 키 표. <c>%APPDATA%\DuelDx\keys.json</c> 에 저장한다. 방향키(걷기)와 Esc(취소)는 늘 고정.
/// </summary>
/// <remarks>원본 링 커맨드 키는 Q 어빌·W 공격·E 휴식·Z 아이템·X 시스템·C 상태(분석-링커맨드)지만, 기본값은 사용자가 정한 E 공격·Q 휴식을 따른다.</remarks>
internal sealed class KeyBindings
{
    public static readonly (KeyAction Action, string Label, int DefaultKey)[] All =
    [
        (KeyAction.MoveUp, "위로 걷기", 'W'),
        (KeyAction.MoveDown, "아래로 걷기", 'S'),
        (KeyAction.MoveLeft, "왼쪽으로 걷기", 'A'),
        (KeyAction.MoveRight, "오른쪽으로 걷기", 'D'),
        (KeyAction.Ring, "링 커맨드 열기·닫기", Win32.VK_SPACE),
        (KeyAction.Attack, "공격", 'E'),
        (KeyAction.Ability, "어빌리티", 'R'),
        (KeyAction.Rest, "휴식", 'Q'),
        (KeyAction.Status, "상태(Status)", 'C'),
        (KeyAction.Item, "아이템", 'Z'),
        (KeyAction.System, "시스템 메뉴", 'X'),
        (KeyAction.NextUnit, "다음 인물 보기", Win32.VK_TAB),
        (KeyAction.Grid, "격자 켜기·끄기", 'G'),
        (KeyAction.Gauges, "체력바 켜기·끄기", 'H'),
        (KeyAction.March, "행군(파트1)", 'F'),
        (KeyAction.JobTree, "전직 트리(파트1)", 'T'),
        (KeyAction.PartyTable, "동료 정보(파트1)", 'P'),
        (KeyAction.MiniMap, "미니맵 접기·펴기", 'M'),
        (KeyAction.KeyHelp, "단축키 목록", 'J'),
        (KeyAction.ActionLog, "행동 기록(전투 통계)", 'L'),
    ];

    internal readonly Dictionary<KeyAction, int> _keys = [];

    internal static string FilePath => UserDataFolder.File("keys.json");

    public KeyBindings() => ResetDefaults();

    public int this[KeyAction action] => _keys[action];

    public void ResetDefaults()
    {
        foreach (var (action, _, key) in All) _keys[action] = key;
    }

    public KeyAction? ActionFor(int vk) => _keys.FirstOrDefault(p => p.Value == vk) is { Value: not 0 } hit ? hit.Key : null;

    /// <summary>동작에 키를 준다. 그 키를 쓰던 동작은 이 동작의 옛 키를 받는다(맞바꿈).</summary>
    public void Assign(KeyAction action, int vk)
    {
        int old = _keys[action];
        if (ActionFor(vk) is { } other && other != action) _keys[other] = old;
        _keys[action] = vk;
    }

    public static KeyBindings Load()
    {
        var keys = new KeyBindings();
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(FilePath)) is { } saved)
                foreach (var (name, vk) in saved)
                    if (Enum.TryParse<KeyAction>(name, out var action) && vk > 0) keys._keys[action] = vk;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return keys;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_keys.ToDictionary(p => p.Key.ToString(), p => p.Value)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static string KeyName(int vk) => vk switch
    {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)vk).ToString(),
        Win32.VK_SPACE => "Space",
        Win32.VK_TAB => "Tab",
        Win32.VK_RETURN => "Enter",
        0x10 => "Shift",
        0x11 => "Ctrl",
        0x08 => "Backspace",
        >= 0x70 and <= 0x7B => $"F{vk - 0x6F}",
        >= 0x60 and <= 0x69 => $"Num {vk - 0x60}",
        0xBA => ";", 0xBB => "=", 0xBC => ",", 0xBD => "-", 0xBE => ".", 0xBF => "/", 0xC0 => "`",
        0xDB => "[", 0xDC => "\\", 0xDD => "]", 0xDE => "'",
        _ => $"키 {vk:X2}",
    };
}

/// <summary>상단 메뉴(설정 > 단축키 설정 …)와 단축키 설정 창.</summary>
internal sealed unsafe partial class GameWindow
{
    internal readonly KeyBindings _keys = KeyBindings.Load();

    /// <summary>파트1 전직 트리(T) — 전투 · 챕터 지도 위에 뜬다(<see cref="Part1JobTree"/>).</summary>
    internal Part1JobTree JobTree => _jobTree ??= new(this);
    private Part1JobTree? _jobTree;

    /// <summary>파트1 일행 한눈에(P) — 전투 · 챕터 지도 위에 뜨는 일행 표(<see cref="Part1PartyTable"/>).</summary>
    internal Part1PartyTable PartyTable => _partyTable ??= new(this);
    private Part1PartyTable? _partyTable;

    /// <summary>전직 트리 · 일행 표가 떠 있나 — 그 위의 누름은 끌어서 밀기가 아니다(<see cref="BattleDragScroll"/>).</summary>
    internal bool Part1TablesOpen => _jobTree is { _open: true } || _partyTable is { _open: true };
    internal bool _keysOpen;
    internal int _keysCapture = -1;

    internal const int MenuKeys = 1001, MenuGrid = 1002, MenuGauges = 1003, MenuExit = 1004, MenuChapters = 1005;
    internal const int MenuAllyAi = 1006, MenuHints = 1007, MenuLevelUpWindow = 1009, MenuKeepJobExp = 1100, MenuStatusBar = 1101;

    /// <summary>「대사 사이 멈춤」 줄 번호 — 1130 + <see cref="TalkPauseChoices"/> 순번.</summary>
    internal const int MenuTalkPauseBase = 1130;

    internal const int MenuSceneTag = 1103, MenuProgress = 1104, MenuChestContents = 1105, MenuFullSoul = 1106, MenuTalkClickFills = 1108, MenuChestGlow = 1175;

    /// <summary>대사 사이 멈춤(초) 고르기 — −1 은 원본대로(스크립트 값, 보통 1초).</summary>
    internal static readonly double[] TalkPauseChoices = [0, 0.1, 0.2, 0.3, 0.5, -1];
    /// <summary>도구 > 적 정리 — 시험용: 적을 다 쓰러뜨리고 경험치를 내가 움직이는 동료끼리 나눈다.</summary>
    internal const int MenuClearEnemies = 1008;

    /// <summary>개발 &gt; 어빌리티 반영 — 편집기에서 고친 스킬 파일을 게임을 끄지 않고 다시 읽는다.</summary>
    internal const int MenuReloadSkills = 1107;

    /// <summary>「게임 속도」 줄 번호 — 1110 + <see cref="SpeedChoices"/> 순번.</summary>
    internal const int MenuSpeedBase = 1110;

    internal static readonly int[] SpeedChoices = [100, 150, 200];

    /// <summary>「다녀온 장소 다시 열기」 하위 메뉴 줄 번호 — 2000 + 목록 순번.</summary>
    /// <remarks>2000~2499 를 쓴다 — 전에는 1200 이라 둘째 · 셋째 장소가 「대사 중 우클릭으로 건너뛰기」(1201) · 「파트1 대사는 눌러서 넘기기」(1202)와 겹쳤다(menu-129).</remarks>
    internal const int MenuReplayBase = 2000;

    /// <summary>「다녀온 장소 다시 열기」 하위 메뉴 — 펼칠 때마다 지금 챕터에서 다녀온 장소로 다시 채운다.</summary>
    internal static IntPtr _replayMenu;

    /// <summary>하위 메뉴에 지금 올라 있는 장소들(줄 순번 차례).</summary>
    internal readonly List<(int Chapter, int Place)> _replayItems = [];
    /// <summary>설정 > 해상도 — 자동, 100·150·200·300·400 %.</summary>
    internal const int MenuZoomAuto = 1010;
    internal static readonly int[] ZoomChoices = [0, 100, 150, 200, 300, 400, 500, 600, 800];

    /// <summary>전투 배율 고르기(사용자 요청 menu-52) — 첫 칸 −1 은 「배율과 같게」, 나머지는 %.</summary>
    /// <remarks>번호 아홉 칸(1900~1908)을 통째로 쓴다. 전에는 1180~1188 이라 파트2 오프닝 영상(1181) · 세이브 이스터에그(1185~1187)와 겹쳐,
    /// 150% 에서 ◀ 를 누르면 100%(1181) 대신 오프닝 영상이 켜고 꺼졌다(버그 리포트 #56, menu-129). 1900 대는 비어 있다.</remarks>
    internal const int MenuBattleZoom = 1900;
    internal static readonly int[] BattleZoomChoices = [-1, 100, 150, 200, 300, 400, 500, 600, 800];

    /// <summary>전투 말풍선 크기 고르기(사용자 요청 menu-54).</summary>
    internal const int MenuBubbleScale = 1190;

    /// <summary>모드 > 실험 > 새 UI — 창을 화면 해상도로 그려 큰 배율에서도 글자가 또렷하다(지금은 설정 창). 끄면 이전 UI(사용자 요청 menu-55).</summary>
    internal bool _hiResUi = UserSettings.Current.HiResUi;
    internal const int MenuHiResUi = 1196;

    /// <summary>모드 > 실험 > 고해상도 모세스 — 모세스 배경을 4배로 키워 판 밑에 깐다(<see cref="HiResBackdrop"/>, 사용자 요청 menu-74, 기본 끔).</summary>
    internal bool _hiResMoses = UserSettings.Current.HiResMoses;
    internal const int MenuHiResMoses = 1197;
    internal static readonly int[] BubbleScaleChoices = [100, 125, 150, 175, 200];

    /// <summary>글자 크기 고르기(사용자 요청 menu-60).</summary>
    internal const int MenuFontScale = 1800;
    internal static readonly int[] FontScaleChoices = [80, 90, 100, 110, 120];
    /// <summary>설정 > 해상도 — 보이는 영역 크기. 원본 640×480 부터.</summary>
    internal const int MenuResBase = 1020;
    /// <summary>화면 비율 초기화 — 해상도와 배율을 처음 값(1280×960 · 자동)으로. 배율을 크게 잡아 설정 창이 잘려도 누를 수 있게 메뉴 막대의 개발 아래에 있다.</summary>
    internal const int MenuResetView = 1167;

    /// <summary>
    /// 어빌리티 개편(지금은 타키리온 체질) — 모드 > 밸런스(기본 끔, 사용자 요청 menu-64). 켜면 자료 모드 <c>assets/data/mods/tachyrion</c> 이 바탕 스킬 · 체질 자료를 덮는다:
    /// 소울 블레스트가 범위 SOUL 흡수기가 되고, 락킹 필드 · 배리어 · 리콜이 바뀌고, 리미트 캐스트 · 파워드 배리어 · 마인드 콘트롤이 목록에서 빠진다.
    /// </summary>
    internal const int MenuTachyrionRework = 1177;
    internal const string TachyrionMod = "tachyrion";
    internal bool _tachyrionRework = UserSettings.Current.TachyrionRework;

    /// <summary>모드 창의 값대로 자료 모드를 켜고 끈다 — 자료를 읽기 전에(켤 때), 그리고 값을 바꾼 뒤 <see cref="WarOfGenesis.Assets.GameDatabase.ReloadSkills"/> 앞에서 부른다.</summary>
    internal void ApplyDataMods()
    {
        if (_tachyrionRework) WarOfGenesis.Assets.GameDatabase.DataMods.Add(TachyrionMod);
        else WarOfGenesis.Assets.GameDatabase.DataMods.Remove(TachyrionMod);
    }
    internal static readonly (int W, int H)[] ResChoices =
        [(640, 480), (800, 600), (1024, 768), (1280, 720), (1280, 960), (1600, 900), (1920, 1080), (2560, 1440), (2560, 1600), (3440, 1440), (3840, 2160)];

    /// <summary>동맹(편 3)을 AI 가 움직이나 — 끄면 내가 직접 움직인다(설정 > 모드).</summary>
    internal bool _allyAi = UserSettings.Current.AllyAi;

    /// <summary>창 위 메뉴 막대 — 설정(단축키 설정·격자·체력바·끝내기).</summary>
    internal static IntPtr CreateMenuBar()
    {
        // 「게임」 메뉴는 없앴다 — 하나뿐이던 「챕터 고르기」는 개발 메뉴 아래로(사용자 요청).
        // 설정도 모드처럼 누르면 곧바로 창이 뜬다 — 해상도 · 배율 · 난이도 · 게임 속도 · 단축키 · 패드 · 끝내기는 그 창 안에(사용자 요청, SettingsScreen).
        IntPtr bar = Win32.CreateMenu();
        // 모드는 펼침 메뉴가 아니라 누르면 곧바로 창이 뜬다 — 네 항목(동맹 AI·상자 내용물·소울 가득·소울 기여도)은 그 창 안에(사용자 요청).
        Win32.AppendMenuW(bar, Win32.MF_STRING, TuningScreen.MenuTuning, "모드(&M)");
        Win32.AppendMenuW(bar, Win32.MF_STRING, SettingsScreen.MenuSettings, "설정(&S)");
        IntPtr tools = Win32.CreatePopupMenu();
        Win32.AppendMenuW(tools, Win32.MF_STRING, CharEditScreen.MenuCharEdit, "캐릭터 에디터(&C)...");
        Win32.AppendMenuW(tools, Win32.MF_STRING, Part1JobEditScreen.MenuJobEdit, "파트1 직업 에디터(&J)...");   // 직업이 다루는 기술 · 무기(버그 리포트 #201)
        Win32.AppendMenuW(tools, Win32.MF_STRING, LegionEditScreen.MenuLegionEdit, "군단 에디터(&L)...");   // 파트2 군단의 리더 · 부하 · 진형(사용자 요청 menu-116)
        Win32.AppendMenuW(tools, Win32.MF_STRING, StatsScreen.MenuStats, "전투 통계(&S)...");
        Win32.AppendMenuW(tools, Win32.MF_STRING, SkillBookScreen.MenuSkillBook, "체질별 어빌리티(&A)...");
        Win32.AppendMenuW(tools, Win32.MF_STRING, ItemBookScreen.MenuItemBook, "아이템 보기(&I)...");
        _replayMenu = Win32.CreatePopupMenu();
        Win32.AppendMenuW(tools, Win32.MF_POPUP, (nuint)_replayMenu, "다녀온 장소 다시 열기(&R)");
        Win32.AppendMenuW(tools, Win32.MF_STRING, MenuProgress, "진행 상태 보기(&P)");
        Win32.AppendMenuW(bar, Win32.MF_POPUP, (nuint)tools, "도구(&T)");
        // 개발도 모드처럼 누르면 곧바로 창이 뜬다 — 어빌리티 반영 · 챕터 고르기 · 편집기 열기와 폴더들은 그 창 안에(사용자 요청, DevScreen).
        // 개발 — 개발 창과 타이밍 어택 수정 창(사용자 요청 fg-32).
        IntPtr dev = Win32.CreatePopupMenu();
        Win32.AppendMenuW(dev, Win32.MF_STRING, DevScreen.MenuDev, "개발(&D)...");
        Win32.AppendMenuW(dev, Win32.MF_STRING, TimedHitEditScreen.MenuTimedEdit, "타이밍 어택 수정(&T)...");
        // 화면 비율 초기화는 개발 아래에서 뺐다 — 잘못 눌리면 불편하다(사용자 요청 menu-75). 설정 창 안의 줄로 누른다.
        // 패치 내역 — 업데이트 뒤 처음 켤 때 한 번 뜨는 릴리즈 노트를 언제든 다시 본다(사용자 요청 menu-75).
        Win32.AppendMenuW(dev, Win32.MF_STRING, ReleaseNotesScreen.MenuNotes, "패치 내역(&N)...");
        Win32.AppendMenuW(bar, Win32.MF_POPUP, (nuint)dev, "개발(&D)");
        return bar;
    }

    /// <summary>
    /// 「다녀온 장소 다시 열기」를 펼칠 때 — 지금 챕터에서 다녀온 장소(전투·필드)를 줄로 올린다.
    /// 이야기 사슬이 끊겨(예: 전멸 승리가 전투 137 의 필드 55 행을 건너뛰던 버그) 다시 해야 할 때 쓴다(사용자 요청).
    /// </summary>
    internal void RebuildReplayMenu()
    {
        while (Win32.GetMenuItemCount(_replayMenu) > 0) Win32.DeleteMenu(_replayMenu, 0, Win32.MF_BYPOSITION);
        _replayItems.Clear();
        if (Mos._mosesChp is { } chp)
            foreach (var place in chp.Places)
                if (Mos._placesUsed.Contains((chp.Id, place.No)) && _replayItems.Count < 500)
                {
                    string kind = place.Value >= 20000 ? "상점" : place.Value >= 10000 ? $"필드 {place.Value - 10000:D4}" : $"전투 {place.Value:D4}";
                    string name = _db?.T((ushort)place.NameText) is { Length: > 0 } n ? n : $"장소 {place.No}";
                    Win32.AppendMenuW(_replayMenu, Win32.MF_STRING, (nuint)(MenuReplayBase + _replayItems.Count), $"{name} — {kind}");
                    _replayItems.Add((chp.Id, place.No));
                }
        if (_replayItems.Count == 0)
            Win32.AppendMenuW(_replayMenu, Win32.MF_STRING | Win32.MF_GRAYED, 0, Mos._mosesChp == null ? "(챕터 안이 아닙니다)" : "(이 챕터에서 다녀온 장소가 없습니다)");
    }

    /// <summary>다녀온 장소의 표시를 지워 항행에서 다시 고를 수 있게 한다 — 진행 깃발은 건드리지 않는다.</summary>
    internal void ReopenPlace(int index)
    {
        if ((uint)index >= _replayItems.Count) return;
        var (chapter, place) = _replayItems[index];
        if (!Mos._placesUsed.Remove((chapter, place))) return;
        EpisodesScr._chapterDone = false;
        string name = Mos._mosesChp?.PlaceOf(place) is { } p && _db?.T((ushort)p.NameText) is { Length: > 0 } n ? n : $"장소 {place}";
        Toast($"「{name}」 을(를) 다시 열었습니다 — 항행에서 다시 고를 수 있습니다");
    }

    /// <summary>모드·격자·체력바를 바꾸면 바로 적어 다음에 켤 때도 그대로 두게 한다.</summary>
    internal void SaveSettings() => UserSettings.Save(new UserSettings(_allyAi, _showGrid, _showGauges, _zoomPercent, _viewW, _viewH, _showHints, Btl._showLevelUp, _dropJobExp, _showStatusBar, _gameSpeed, _talkPauseSeconds, _showSceneTag, _showChestContents, _fullSoulAtStart, Btl._difficulty, TuningScr._soulWeight, Sys._bgmVolume, Sys._seVolume, Sys._bgmOn, _talkClickFills, _skipEnemyAction, _sendStats, _statsAskedAt, _planetMarks, _skillMovies, _timedHit, _fullscreen, _battleZoomPercent, _bubbleScalePercent, _hiResUi, _highlightChests, _tachyrionRework, _fontScalePercent, _timedAim, _hiResMoses, _miniMap?.Folded ?? UserSettings.Current.MiniMapFolded, BattleScene.Part1Difficulty, _part1TurnVoice, _part1TurnOutline, _part1TutorialSave, _part1ChestRollAtStart, _eggChaosCube, _eggUnknownMap, _eggUnknownSeed, _quietFoeCamera, TuningScr._voiceVolume, _rightClickSkipsTalk, _part1TalkWaits, _openingMovie, TuningScr._talkVoiceVolume, _coverGhost, _mosesWarpMovie, _part1RouteMarks, _turnRegenNumbers, _brightCellFill, _rangeEdges, _part1FieldMarks, _temperatureDisplay, _talkWaits, _part1TurnButtons, TextRaster.Override ?? "", _part1PrivateerDays, _part1CoverGhost, _part1MoveCandidates, _part1AskEndTurn, _quickCast, _part1ButtonsAt?.X ?? -1, _part1ButtonsAt?.Y ?? -1, TurnList.Folded));

    /// <summary>항행의 행성 고르기에서 전투·필드 장소가 있는 행성을 표시하나 — 모드 > 편의성(기본 켬, 원본에 없다).</summary>
    internal bool _planetMarks = UserSettings.Current.PlanetMarks;

    internal const int MenuPlanetMarks = 1165;

    /// <summary>통계 알림이나 켜기 권유를 마지막으로 띄운 때(UTC, ISO 꼴) — 비었으면 아직 안 띄웠다(<see cref="StatsConsentScreen"/>).</summary>
    internal string _statsAskedAt = UserSettings.Current.StatsAskedAt;

    /// <summary>전투가 끝날 때 어빌리티 통계를 익명으로 보내나 — 모드 > 편의성(기본 켬, <see cref="BattleStats"/>).</summary>
    internal bool _sendStats = UserSettings.Current.SendStats;

    internal const int MenuSendStats = 1164;

    /// <summary>모드 > 적 행동 건너뛰기 — AI 가 행동하는 동안 클릭하면 모션을 건너뛰고 결과만 보인다(사용자 요청, 기본 켬).</summary>
    internal bool _skipEnemyAction = UserSettings.Current.SkipEnemyAction;

    /// <summary>지금 AI 행동을 건너뛰는 중인가 — 그 유닛의 차례가 끝날 때까지 한 틀에 여러 번 갱신한다. 그동안 효과음은 안 낸다.</summary>
    internal bool _skippingAction;

    /// <summary>건너뛰기를 시작한 때(게임 초) — 그 뒤에 뜬 숫자는 건너뛰기가 끝난 때로 다시 맞춰 결과가 보이게 한다.</summary>
    internal double _skipFrom;

    internal const int MenuSkipEnemy = 1109;

    /// <summary>모드 > 기술 영상 보기 — 헬 카이트·진무 천지파열처럼 원본이 전체 화면 영상을 트는 기술에서 영상을 본다(<see cref="CutscenePlayer"/>, 사용자 요청 menu-24).</summary>
    internal bool _skillMovies = UserSettings.Current.SkillMovies;

    internal const int MenuSkillMovies = 1170;

    /// <summary>모드 > 엔딩 영상 > 파트2 오프닝 영상 — 원본처럼 게임을 켤 때 파트2 타이틀 앞에 오프닝 영상(<c>Mov 0008</c>, 292초)을 튼다(사용자 요청, 기본 끔, <see cref="TitleScreen.OpenTitleIfAsked"/>).</summary>
    internal bool _openingMovie = UserSettings.Current.OpeningMovie;

    internal const int MenuOpeningMovie = 1181;

    /// <summary>모드 > 대사 중 우클릭으로 장면 건너뛰기 — 원본은 Esc · 우클릭 둘 다 장면을 통째로 넘긴다. 끄면 우클릭은 대사에서 아무 일도 안 한다(Esc 는 그대로, 버그 리포트 #15).</summary>
    internal bool _rightClickSkipsTalk = UserSettings.Current.RightClickSkipsTalk;
    internal const int MenuRightClickSkipsTalk = 1201;

    /// <summary>모드 > 파트1 대사는 눌러서 넘기기 — 원본 209 · 210 · 전투 대사의 저절로 넘김과 성우 뒤 넘김을 끈다(버그 리포트 #24, fa-77).</summary>
    internal bool _part1TalkWaits = UserSettings.Current.Part1TalkWaits;
    internal const int MenuPart1TalkWaits = 1202;

    /// <summary>
    /// 모드 > 파트2 대사는 눌러서 넘기기 — 글 · 음성이 끝나고 120틱 뒤 저절로 닫는 원본 넘김(<c>0x1003b9be</c>)을 끄고 누를 때까지 기다린다(버그 리포트 #102, 기본 끔).
    /// </summary>
    internal bool _talkWaits = UserSettings.Current.TalkWaits;
    internal const int MenuTalkWaits = 1203;

    /// <summary>모드 > 밸런스 > 타이밍 어택 — 기본공격 앞에 뜨는 단추 둘을 1초 안에 차례로 누르면 두 번 친다(<see cref="TimedHit"/>, 사용자 요청 fg-32, 기본 끔).</summary>
    internal bool _timedHit = UserSettings.Current.TimedHit;

    internal const int MenuTimedHit = 1172;

    /// <summary>모드 > 밸런스 > 타이밍 명중 — 명중률이 있는 어빌리티를 쓰기 앞에 띠가 뜨고, 박자를 맞춘 만큼 명중률이 오른다(<see cref="TimedHit.AimBonusFor"/> — 하나 10% · 둘 15%, 사용자 요청 fg-34 · fg-35, 기본 끔).</summary>
    internal bool _timedAim = UserSettings.Current.TimedAim;

    internal const int MenuTimedAim = 1178;

    /// <summary>
    /// 설정 > 화면 > 전체화면 — 테두리 없는 창으로 주 모니터를 가득 덮는다(사용자 요청 menu-38, 기본 끔). 메뉴 막대도 숨긴다(menu-42) —
    /// 설정 · 모드는 시스템 메뉴의 SETTING · MODE 로 간다. F11 로도 켜고 끈다.
    /// </summary>
    internal bool _fullscreen = UserSettings.Current.Fullscreen;

    internal const int MenuFullscreen = 1174;

    /// <summary>개발 > 편집기 열기 — 설치판에는 편집기가 없다. 처음 누르면 받아서 연다(<see cref="EditorLauncher"/>).</summary>
    internal const int MenuEditor = 1161;

    /// <summary>AI 행동 도중의 클릭 — 건너뛰기를 건다. 걸었으면 true.</summary>
    internal bool TrySkipEnemyAction()
    {
        if (!_skipEnemyAction || _skippingAction || !_battleLoaded || Mos._mosesOpen || FieldOpen || TitleScr._titleOpen || EpisodesScr._episodesOpen) return false;
        if (Btl.IsPlayerTurn || Btl._routine == null || Btl._outcome.Length > 0 || Btl.EventsBusy || Btl.LevelUpOpen || Sys.SystemOpen || Btl._deployOpen) return false;
        _skippingAction = true;
        _skipFrom = _lastTime;
        return true;
    }

    /// <summary>건너뛰는 중이면 갱신 한 번 뒤에 부른다 — 그 행동이 끝났거나 사람이 봐야 할 것(대사·사건·결과·레벨업·내 차례)이 생기면 멈춘다.</summary>
    internal void StepSkipEnemyAction()
    {
        if (!_skippingAction) return;
        if (Btl._routine != null && !Btl.IsPlayerTurn && Btl._outcome.Length == 0 && !Btl.EventsBusy && !Btl.LevelUpOpen && _lastTime - _skipFrom < 60) return;
        _skippingAction = false;
        // 건너뛰는 동안 뜬 숫자를 지금으로 다시 맞춘다 — 결과(피해·회복·Miss)는 보인다.
        for (int i = 0; i < Btl._numbers.Count; i++)
            if (Btl._numbers[i].Start >= _skipFrom) Btl._numbers[i] = Btl._numbers[i] with { Start = _lastTime };
        for (int i = 0; i < Btl._popups.Count; i++)   // 걸린 상태이상 글(「이동 불가 · 체력 소모」)도
            if (Btl._popups[i].Start >= _skipFrom) Btl._popups[i] = Btl._popups[i] with { Start = _lastTime };
        // 지나간 이펙트는 지운다(때가 지나 한 틀 번쩍이고 사라지지 않게).
        Btl._effects.RemoveAll(e => e.Start < _lastTime);
        Btl._effectMirrors.RemoveAll(e => e.Start < _lastTime);
        Btl._shots.Clear();
        Btl._movers.Clear(); Btl._fallers.Clear(); Btl._ringTrails.Clear(); Btl._chasers.Clear(); Btl._scripted.Clear(); Btl._pieces.Clear(); Btl._cheer.Clear();
        Btl._flyingEffects.Clear();
    }

    /// <summary>대사 첫 클릭은 글 채우기 — 설정 > 대사 첫 클릭은 글 채우기. 끄면(기본) 원본처럼 첫 클릭에 곧바로 닫는다(감사 3 T1).</summary>
    internal bool _talkClickFills = UserSettings.Current.TalkFillFirst;

    /// <summary>전투를 시작할 때 내 편 SOUL 을 가득 채우나 — 모드 > 전투 시작 시 소울 가득(원본에 없는 편의 기능, 기본 끔).</summary>
    internal bool _fullSoulAtStart = UserSettings.Current.FullSoulAtStart;

    /// <summary>지금 전투의 상자에 든 것을 왼쪽 위에 보이나 — 모드 > 상자 내용물 보기(원본에 없는 도움 기능, 기본 끔).</summary>
    internal bool _showChestContents = UserSettings.Current.ShowChestContents;

    /// <summary>파트1 인물의 차례 목소리(<see cref="Part1TurnCall"/>, 원본에 없음)를 내나 — 모드 > 일반 > 파트1 차례 목소리(사용자 요청, 기본 켬).</summary>
    internal bool _part1TurnVoice = UserSettings.Current.Part1TurnVoice;
    internal const int MenuPart1TurnVoice = 1199;

    /// <summary>화면 밖 적의 차례에 카메라를 그쪽으로 안 보내나(걷거나 기술을 쓸 때만 비춘다) — 모드 > 일반 > 안 움직이는 먼 적은 안 비춤(사용자 요청 fg-86, 기본 켬).</summary>
    internal bool _quietFoeCamera = UserSettings.Current.QuietFoeCamera;
    internal const int MenuQuietFoeCamera = 1700;   // 1100~1199 는 다 찼다 · 1900 전투 배율 · 2000 다시보기

    /// <summary>파트1 차례 유닛의 반짝이는 테두리(<see cref="Part1TurnOutline"/>)를 두르나 — 모드 > 일반 > 파트1 차례 테두리(사용자 요청, 기본 끔).</summary>
    internal bool _part1TurnOutline = UserSettings.Current.Part1TurnOutline;
    internal const int MenuPart1TurnOutline = 1168;

    /// <summary>기둥 · 벽 · 건물 · 맵 물체(파트2 는 맵 덧그림)에 가려진 유닛(과 체력바)을 반투명으로 비쳐 보이나 — 모드 > 일반 > 파트2 가려진 캐릭터 반투명(원본에 없음, 사용자 요청 fa-84, 기본 끔, Part1MapObjects.GhostOver). 파트1 판은 <see cref="_part1CoverGhost"/>.</summary>
    internal bool _coverGhost = UserSettings.Current.CoverGhost;
    internal const int MenuCoverGhost = 1701;

    /// <summary>모드 > 엔딩 영상 > 모세스 워프 영상 — 다른 항성계로 옮길 때 원본처럼 떠나는 · 오는 영상을 튼다(버그 리포트 #70, 기본 켬). 끄면 영상 없이 크로스페이드만.</summary>
    internal bool _mosesWarpMovie = UserSettings.Current.MosesWarpMovie;
    internal const int MenuMosesWarpMovie = 1702;

    /// <summary>파트1 챕터 지도에서 사건이 걸린 표지 없는 길목(15장 「사막」 따위)에 이름 · 느낌표를 그리나 — 모드 &gt; 편의성(원본에 없음, 버그 리포트 #90 후속 fg-159, 기본 켬, Part1ChapterScreen.DrawRouteMarks).</summary>
    internal bool _part1RouteMarks = UserSettings.Current.Part1RouteMarks;
    internal const int MenuPart1RouteMarks = 1703;

    /// <summary>파트1 차례 시작에 장비로 찬 HP · 소울을 숫자로 띄우나 — 모드 &gt; 편의성(원본에 없음, 버그 리포트 #99, 기본 켬, BattleScene.StartTurn).</summary>
    internal bool _turnRegenNumbers = UserSettings.Current.TurnRegenNumbers;
    internal const int MenuTurnRegenNumbers = 1704;

    // ── 모드 > 가독성 향상 — 흰 눈밭 판(파트1 Btl 20031 빙원 따위)에서 범위 칸 · 얼음 덩이가 잘 안 보인다는 요청. 셋 다 원본에 없다, 범위 테두리만 기본 끔. ──
    /// <summary>범위 칸의 가산이 포화하는(밝은 바탕) 만큼 곱하기로 섞어 물들이나(BattleScene.PaintCell · CellBlendWeight).</summary>
    internal bool _brightCellFill = UserSettings.Current.BrightCellFill;
    internal const int MenuBrightCellFill = 1705;

    /// <summary>이동 · 사거리 범위의 바깥 가장자리에 선을 두르나(BattleScene.DrawRangeEdges).</summary>
    internal bool _rangeEdges = UserSettings.Current.RangeOutline;
    internal const int MenuRangeEdges = 1706;

    /// <summary>파트1 얼음 덩이 · 땅불 칸을 하늘색 · 주황으로 물들이나(Part1MapObjects.DrawLingering).</summary>
    internal bool _part1FieldMarks = UserSettings.Current.Part1FieldMarks;
    internal const int MenuPart1FieldMarks = 1707;

    /// <summary>파트1 기온(미니맵 머리 줄 · 정보 창 옆)과 상태 창의 몸 온도 · 깎인 SPD 를 보이나(BattleMiniMap.DrawAmbient · Part1StatusPanel).</summary>
    internal bool _temperatureDisplay = UserSettings.Current.TemperatureDisplay;
    internal const int MenuTemperatureDisplay = 1708;

    /// <summary>파트1 차례 메뉴를 원본 글 단추 넷으로 그리나(BattleScene.DrawPart1Buttons) — 끄면 파트2 링 아이콘.</summary>
    internal bool _part1TurnButtons = UserSettings.Current.Part1TurnButtons;
    internal const int MenuPart1TurnButtons = 1709;

    /// <summary>파트1 챕터 4 · 5(사략해적)의 지도 턴 한도를 <see cref="Part1ChapterScreen.PrivateerExtraDays"/> 일 늘리나 — 모드 > 일반(버그 리포트 #143, 기본 끔).</summary>
    internal bool _part1PrivateerDays = UserSettings.Current.Part1PrivateerDays;
    internal const int MenuPart1PrivateerDays = 1710;

    /// <summary>파트1 판에서 맵 띠 · 물체에 가려진 유닛을 반투명으로 비추나 — 모드 > 일반(버그 리포트 #170~#173, 기본 켬). 파트2 는 <see cref="_coverGhost"/>.</summary>
    internal bool _part1CoverGhost = UserSettings.Current.Part1CoverGhost;
    internal const int MenuPart1CoverGhost = 1711;

    /// <summary>파트1 챕터 지도 이동 고르기에서 다른 갈 곳도 회색으로 보이나 — 모드 > 편의성(원본에 없음, 사용자 요청, 기본 켬).</summary>
    internal bool _part1MoveCandidates = UserSettings.Current.Part1MoveCandidates;
    internal const int MenuPart1MoveCandidates = 1712;

    /// <summary>파트1 챕터 지도에서 이동 뒤 할 일이 없으면 턴종료를 묻나 — 모드 > 편의성(원본에 없음, 사용자 요청, 기본 켬).</summary>
    internal bool _part1AskEndTurn = UserSettings.Current.Part1AskEndTurn;
    internal const int MenuPart1AskEndTurn = 1713;

    /// <summary>빠른 주문 시전 — 마법을 쓰기 전 시전 동작 · 마법진을 두 배로(모드 > 편의성, 원본에 없음, 사용자 요청, 기본 끔).</summary>
    internal bool _quickCast = UserSettings.Current.QuickCast;

    /// <summary>파트1 지도 단추 상자 자리(Part1ChapterScreen.ButtonsOrigin) — null 이면 처음 자리.</summary>
    internal (int X, int Y)? _part1ButtonsAt = UserSettings.Current.Part1ButtonsX >= 0 ? (UserSettings.Current.Part1ButtonsX, UserSettings.Current.Part1ButtonsY) : null;
    internal const int MenuQuickCast = 1714;

    /// <summary>설정 > 화면 > 글꼴 — 누르면 설치된 글꼴을 고르는 창(<see cref="FontPickDialog"/>, 버그 리포트 #144).</summary>
    internal const int MenuFontFace = 1810;

    /// <summary>파트1 튜토리얼(챕터 79 · 80) 전투에서도 SAVE 를 하나 — 모드 > 일반 > 튜토리얼에서도 저장(원본은 막는다, 사용자 요청 menu-105, 기본 켬).</summary>
    internal bool _part1TutorialSave = UserSettings.Current.Part1TutorialSave;
    internal const int MenuPart1TutorialSave = 1169;

    /// <summary>파트1 무작위 상자의 아이템을 전투 시작(판 세우기)에 굴리나 — 모드 > 일반(사용자 요청 fg-60, 기본 켬). 끄면 열 때 굴린다(Part1MapObjects).</summary>
    internal bool _part1ChestRollAtStart = UserSettings.Current.Part1ChestRollAtStart;
    internal const int MenuPart1ChestRoll = 1171;

    /// <summary>파트1 세이브 이스터에그(원본은 파트1 세이브의 아이템 개수로 깃발 185 · 186 · 187 을 넣는다, 0x1004b085~) — 모드 &gt; 일반(사용자 요청 menu-113, 기본 끔).
    /// 켜면 모세스를 열 때 그 깃발을 올린다(<see cref="MosesEasterEggs"/>). 명령 번호는 깃발 번호와 같게 1185 · 1186 · 1187.</summary>
    internal bool _eggChaosCube = UserSettings.Current.EggChaosCube;
    internal bool _eggUnknownMap = UserSettings.Current.EggUnknownMap;
    internal bool _eggUnknownSeed = UserSettings.Current.EggUnknownSeed;
    internal const int MenuEggChaosCube = 1185, MenuEggUnknownMap = 1186, MenuEggUnknownSeed = 1187;

    /// <summary>아직 안 연 상자에 깜박이는 테두리를 두르나 — 모드 > 편의성 > 상자 강조(원본에 없는 도움 기능, 기본 끔).</summary>
    internal bool _highlightChests = UserSettings.Current.HighlightChests;

    /// <summary>화면 맨 위 상태 줄을 보일지 — 설정 > 상단 상태 줄 보이기(기본 끔).</summary>
    internal bool _showStatusBar = UserSettings.Current.ShowStatusBar;

    /// <summary>대사와 대사 사이의 멈춤(초) — 설정 > 대사 사이 멈춤. 음수면 원본대로 스크립트 값.</summary>
    internal double _talkPauseSeconds = UserSettings.Current.TalkPauseSeconds;

    /// <summary>화면 왼쪽 아래 장면 번호를 보이나 — 설정 > 장면 번호 보이기.</summary>
    internal bool _showSceneTag = UserSettings.Current.SceneTagOn;

    /// <summary>그 값에 해당하는 메뉴 줄 — 목록에 없는 값(settings.json 을 손으로 고친 것)이면 −1(아무 줄도 체크 안 함).</summary>
    internal static int TalkPauseIndex(double seconds) =>
        Array.FindIndex(TalkPauseChoices, c => c < 0 ? seconds < 0 : Math.Abs(c - seconds) < 1e-6);

    internal static string TalkPauseLabel(double seconds) => seconds < 0 ? "원본대로(보통 1초)" : $"{seconds:0.0#}초";

    /// <summary>게임 속도 %(100 = 원본). 게임 시계가 실제 시간의 이만큼 흐른다.</summary>
    internal int _gameSpeed = UserSettings.Current.GameSpeed is 100 or 150 or 200 ? UserSettings.Current.GameSpeed : 100;

    /// <summary>전직할 때 EXP 를 남길지 — 설정 > 전직할 때 EXP 유지. 원본은 0 으로 비운다.</summary>
    internal bool _dropJobExp = UserSettings.Current.DropExpOnJobChange;

    internal bool _keepJobExp => !_dropJobExp;

    internal void OnMenuCommand(int id)
    {
        if (Btl.OnDifficultyMenu(id)) return;
        if (id == DevScreen.MenuDev) { DevScr._open = !DevScr._open; return; }
        if (id == ReleaseNotesScreen.MenuNotes) { NotesScr.ShowAll(); return; }
        if (id == TimedHitEditScreen.MenuTimedEdit) { TimedEditScr._open = !TimedEditScr._open; return; }
        if (id == SettingsScreen.MenuSettings) { if (SettingsScr._open) SettingsScr.Close(); else SettingsScr.Open(); return; }
        if (id == TuningScreen.MenuTuning) { TuningScr._tuningOpen = true; TuningScr._tuningListOpen = false; return; }
        switch (id)
        {
            case MenuChapters: ChaptersScr._chaptersOpen = true; ChaptersScr._chaptersHover = -1; break;
            case MenuClearEnemies: Btl.ClearEnemiesForTest(); break;
            case CharEditScreen.MenuCharEdit: CharEditScr.Toggle(); break;
            case Part1JobEditScreen.MenuJobEdit: JobEditScr.Toggle(); break;
            case LegionEditScreen.MenuLegionEdit: LegionEditScr.Toggle(); break;
            case StatsScreen.MenuStats: StatsScr._open = !StatsScr._open; break;
            case SkillBookScreen.MenuSkillBook: SkillBookScr.Toggle(); break;
            case ItemBookScreen.MenuItemBook: ItemBookScr.Toggle(); break;
            case MenuPlanetMarks:
                _planetMarks = !_planetMarks;
                SaveSettings();
                break;
            case MenuTalkWaits:
                _talkWaits = !_talkWaits;
                Toast(_talkWaits ? "파트2 대사는 누를 때까지 기다립니다" : "파트2 대사가 원본처럼 저절로 넘어갑니다");
                SaveSettings();
                break;
            case MenuPart1TalkWaits:
                _part1TalkWaits = !_part1TalkWaits;
                Toast(_part1TalkWaits ? "파트1 대사는 누를 때까지 기다립니다" : "파트1 대사가 원본처럼 저절로 넘어갑니다");
                SaveSettings();
                break;
            case MenuRightClickSkipsTalk:
                _rightClickSkipsTalk = !_rightClickSkipsTalk;
                Toast(_rightClickSkipsTalk ? "대사 중 우클릭으로 장면을 건너뜁니다" : "대사 중 우클릭을 받지 않습니다(Esc 로 건너뜁니다)");
                SaveSettings();
                break;
            case MenuOpeningMovie:
                _openingMovie = !_openingMovie;
                Toast(_openingMovie ? "다음에 게임을 켤 때 오프닝 영상이 나옵니다(클릭 · Esc 로 넘김)" : "게임을 켤 때 오프닝 영상을 틀지 않습니다");
                SaveSettings();
                break;
            case MenuMosesWarpMovie:
                _mosesWarpMovie = !_mosesWarpMovie;
                Toast(_mosesWarpMovie ? "모세스에서 다른 항성계로 옮길 때 워프 영상이 나옵니다(클릭 · Esc 로 넘김)" : "모세스 워프 영상을 틀지 않습니다");
                SaveSettings();
                break;
            case MenuSkillMovies:
                _skillMovies = !_skillMovies;
                Toast(_skillMovies ? "영상이 있는 기술을 쓰면 영상이 나옵니다(클릭 · Esc 로 넘김)" : "기술 영상을 보지 않습니다");
                if (_skillMovies) Cut.Prefetch(_units.Select(u => u.Data).OfType<WarOfGenesis.Assets.CharacterData>());
                SaveSettings();
                break;
            case MenuFullscreen:
                _fullscreen = !_fullscreen;
                SaveSettings();
                ApplyZoom(force: true);      // 창 꼴과 크기를 새로 잡는다
                Toast(_fullscreen ? "전체화면 — F11 이나 시스템 메뉴 > SETTING 에서 끕니다" : "창 화면으로 돌아왔습니다");
                break;
            case MenuHiResUi:
                _hiResUi = !_hiResUi;
                Toast(_hiResUi ? "새 UI — 설정 창을 화면 해상도로 그립니다" : "이전 UI 로 그립니다");
                SaveSettings();
                break;
            case MenuHiResMoses:
                _hiResMoses = !_hiResMoses;
                if (_hiResMoses) HiBack.Start(); else HiBack.Drop();
                Toast(!_hiResMoses ? "모세스 배경을 원본대로 그립니다"
                      : HiBack.Made == HiResBackdrop.MosesBackgrounds.Length ? "고해상도 모세스 배경을 씁니다"
                      : "고해상도 모세스 배경을 만듭니다 — 지금 화면의 배경부터, 다 된 것부터 바뀝니다");
                SaveSettings();
                break;
            case MenuTimedHit:
                _timedHit = !_timedHit;
                Toast(_timedHit ? "기본공격 앞에 띠가 뜹니다 — 박자 칸마다 Space(패드 LT → RT) — 둘 맞추면 두 번 공격, 하나면 크리티컬" : "타이밍 어택을 껐습니다");
                SaveSettings();
                break;
            case MenuTimedAim:
                _timedAim = !_timedAim;
                Toast(_timedAim ? $"명중률이 있는 어빌리티 앞에 띠가 뜹니다 — {TimedHit.AimGuide}" : "타이밍 명중을 껐습니다");
                SaveSettings();
                break;
            case MenuSendStats:
                (_sendStats, _statsAskedAt) = (!_sendStats, DateTime.UtcNow.ToString("o"));   // 여기서 고른 때부터 다시 센다
                Toast(_sendStats ? "전투가 끝나면 어빌리티 통계와 플레이 시간을 익명으로 보냅니다" : "전투 통계를 보내지 않습니다");
                SaveSettings();
                break;
            case >= MenuReplayBase and < MenuReplayBase + 500:
                ReopenPlace(id - MenuReplayBase);
                break;
            case MenuAllyAi:
                // 동맹(편 3)의 제어권을 AI 에 줄지 — 켜면 AI 가, 끄면 내가 움직인다.
                _allyAi = !_allyAi;
                Win32.CheckMenuItem(_menuBar, MenuAllyAi, Win32.MF_BYCOMMAND | (_allyAi ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_allyAi ? "동맹은 AI 가 움직입니다" : "동맹도 내가 움직입니다");
                SaveSettings();
                break;
            case MenuHints:
                _showHints = !_showHints;
                if (!_showHints) _toast = "";
                Toast(_showHints ? "조작 안내 글을 보입니다" : "조작 안내 글을 숨깁니다");
                SaveSettings();
                break;
            case MenuLevelUpWindow:
                Btl._showLevelUp = !Btl._showLevelUp;
                Win32.CheckMenuItem(_menuBar, MenuLevelUpWindow, Win32.MF_BYCOMMAND | (Btl._showLevelUp ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                if (!Btl._showLevelUp && Btl.LevelUpOpen) Btl.CloseLevelUp();
                Toast(Btl._showLevelUp ? "레벨업 창을 보입니다" : "레벨업 창을 숨깁니다 — 레벨은 그대로 오릅니다");
                SaveSettings();
                break;
            case >= MenuTalkPauseBase and < MenuTalkPauseBase + 6:
                _talkPauseSeconds = TalkPauseChoices[id - MenuTalkPauseBase];
                for (int i = 0; i < TalkPauseChoices.Length; i++)
                    Win32.CheckMenuItem(_menuBar, (uint)(MenuTalkPauseBase + i), Win32.MF_BYCOMMAND | (i == id - MenuTalkPauseBase ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast($"대사 사이 멈춤: {TalkPauseLabel(_talkPauseSeconds)}");
                SaveSettings();
                break;
            case MenuTalkClickFills:
                _talkClickFills = !_talkClickFills;
                Win32.CheckMenuItem(_menuBar, MenuTalkClickFills, Win32.MF_BYCOMMAND | (_talkClickFills ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_talkClickFills ? "대사: 첫 클릭은 글을 채우고, 다음 클릭에 닫습니다" : "대사: 클릭하면 곧바로 닫습니다(원본)");
                SaveSettings();
                break;
            case MenuProgress: ProgressScr.ToggleProgress(); break;
            case MenuReloadSkills:
                ReloadSkills();
                break;
            case MenuSkipEnemy:
                _skipEnemyAction = !_skipEnemyAction;
                Toast(_skipEnemyAction ? "적이 행동할 때 클릭하면 모션을 건너뜁니다" : "적 행동을 건너뛰지 않습니다");
                SaveSettings();
                break;
            case MenuEditor:
                EditorLauncher.Open(Toast);
                break;
            case MenuFullSoul:
                _fullSoulAtStart = !_fullSoulAtStart;
                Win32.CheckMenuItem(_menuBar, MenuFullSoul, Win32.MF_BYCOMMAND | (_fullSoulAtStart ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_fullSoulAtStart ? "다음 전투부터 내 편 소울을 가득 채워 시작합니다" : "전투를 원본대로 시작 소울로 시작합니다");
                SaveSettings();
                break;
            case MenuChestContents:
                _showChestContents = !_showChestContents;
                Win32.CheckMenuItem(_menuBar, MenuChestContents, Win32.MF_BYCOMMAND | (_showChestContents ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_showChestContents ? "상자 내용물을 왼쪽 위에 보입니다" : "상자 내용물을 숨깁니다");
                SaveSettings();
                break;
            case MenuTachyrionRework:
                _tachyrionRework = !_tachyrionRework;
                ApplyDataMods();
                _db?.ReloadSkills();
                Toast(_tachyrionRework ? "어빌리티 개편을 켰습니다 — 소울 블레스트가 범위 SOUL 흡수기가 됩니다" : "어빌리티를 원본대로 되돌렸습니다");
                SaveSettings();
                break;
            case MenuPart1TurnVoice:
                _part1TurnVoice = !_part1TurnVoice;
                Win32.CheckMenuItem(_menuBar, MenuPart1TurnVoice, Win32.MF_BYCOMMAND | (_part1TurnVoice ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_part1TurnVoice ? "원본에 차례 목소리가 없던 인물도 목소리를 냅니다" : "원본에 없던 차례 목소리를 끕니다");
                SaveSettings();
                break;
            case MenuQuietFoeCamera:
                _quietFoeCamera = !_quietFoeCamera;
                Win32.CheckMenuItem(_menuBar, MenuQuietFoeCamera, Win32.MF_BYCOMMAND | (_quietFoeCamera ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_quietFoeCamera ? "화면 밖 적은 움직이거나 기술을 쓸 때만 비춥니다" : "적 차례마다 카메라가 그 적에게 갑니다(원본대로)");
                SaveSettings();
                break;
            case MenuPart1ChestRoll:
                _part1ChestRollAtStart = !_part1ChestRollAtStart;
                Win32.CheckMenuItem(_menuBar, MenuPart1ChestRoll, Win32.MF_BYCOMMAND | (_part1ChestRollAtStart ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_part1ChestRollAtStart ? "무작위 상자는 다음 전투부터 시작할 때 정합니다" : "무작위 상자는 열 때 정합니다");
                SaveSettings();
                break;
            case MenuEggChaosCube:
                _eggChaosCube = !_eggChaosCube;
                Win32.CheckMenuItem(_menuBar, MenuEggChaosCube, Win32.MF_BYCOMMAND | (_eggChaosCube ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_eggChaosCube ? "카오스 큐브 이스터에그를 켭니다 — 샤이닝 스타에서 메일이 오고, 블랙 레이븐에서 나야트레이가 합류합니다" : "카오스 큐브 이스터에그를 끕니다");
                SaveSettings();
                break;
            case MenuEggUnknownMap:
                _eggUnknownMap = !_eggUnknownMap;
                Win32.CheckMenuItem(_menuBar, MenuEggUnknownMap, Win32.MF_BYCOMMAND | (_eggUnknownMap ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_eggUnknownMap ? "알 수 없는 지도 이스터에그를 켭니다 — 의혹에서 파치나에 동굴이 열립니다" : "알 수 없는 지도 이스터에그를 끕니다");
                SaveSettings();
                break;
            case MenuEggUnknownSeed:
                _eggUnknownSeed = !_eggUnknownSeed;
                Win32.CheckMenuItem(_menuBar, MenuEggUnknownSeed, Win32.MF_BYCOMMAND | (_eggUnknownSeed ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_eggUnknownSeed ? "알 수 없는 씨앗 이스터에그를 켭니다 — 의혹에서 빅 도그마 메일이 옵니다" : "알 수 없는 씨앗 이스터에그를 끕니다");
                SaveSettings();
                break;
            case MenuPart1TutorialSave:
                _part1TutorialSave = !_part1TutorialSave;
                Win32.CheckMenuItem(_menuBar, MenuPart1TutorialSave, Win32.MF_BYCOMMAND | (_part1TutorialSave ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_part1TutorialSave ? "튜토리얼 전투에서도 저장합니다" : "튜토리얼 전투에서는 저장하지 않습니다(원본대로)");
                SaveSettings();
                break;
            case MenuPart1RouteMarks:
                _part1RouteMarks = !_part1RouteMarks;
                Toast(_part1RouteMarks ? "파트1 지도에서 사건이 걸린 길목을 표시합니다" : "파트1 지도 길목을 원본대로 표시 없이 둡니다");
                SaveSettings();
                break;
            case MenuTurnRegenNumbers:
                _turnRegenNumbers = !_turnRegenNumbers;
                Toast(_turnRegenNumbers ? "차례마다 장비로 찬 HP · 소울을 숫자로 띄웁니다" : "장비로 찬 HP · 소울을 원본대로 숫자 없이 채웁니다");
                SaveSettings();
                break;
            case MenuBrightCellFill:
                _brightCellFill = !_brightCellFill;
                Toast(_brightCellFill ? "밝은 바탕에서도 범위 칸을 물들입니다" : "범위를 원본대로 밝히기만 합니다");
                SaveSettings();
                break;
            case MenuRangeEdges:
                _rangeEdges = !_rangeEdges;
                Toast(_rangeEdges ? "이동 · 공격 범위 가장자리에 테두리를 두릅니다" : "범위를 원본대로 테두리 없이 칠합니다");
                SaveSettings();
                break;
            case MenuPart1FieldMarks:
                _part1FieldMarks = !_part1FieldMarks;
                Toast(_part1FieldMarks ? "얼음 덩이 · 땅불 칸을 물들입니다" : "얼음 덩이 · 땅불을 원본대로 표시 없이 둡니다");
                SaveSettings();
                break;
            case MenuPart1PrivateerDays:
                _part1PrivateerDays = !_part1PrivateerDays;
                Toast(_part1PrivateerDays ? $"사략해적 챕터의 남은 일수를 {Part1ChapterScreen.PrivateerExtraDays}일 늘립니다" : "사략해적 챕터의 일수를 원본대로 둡니다");
                SaveSettings();
                break;
            case MenuFontFace:
                if (FontPickDialog.Pick(_hwnd, TextRaster.Override) is { } face)
                {
                    TextRaster.SetOverride(face.Length == 0 ? null : face);
                    Toast(face.Length == 0 ? "글꼴을 기본으로 돌립니다" : $"글꼴을 「{face}」(으)로 바꿉니다");
                    SaveSettings();
                }
                break;
            case MenuPart1TurnButtons:
                _part1TurnButtons = !_part1TurnButtons;
                Toast(_part1TurnButtons ? "파트1 차례 메뉴를 원본처럼 글 단추로 그립니다" : "파트1 차례 메뉴를 파트2 링으로 그립니다");
                SaveSettings();
                break;
            case MenuTemperatureDisplay:
                _temperatureDisplay = !_temperatureDisplay;
                Toast(_temperatureDisplay ? "파트1 기온과 몸 온도를 보입니다" : "온도를 원본대로 보이지 않습니다");
                SaveSettings();
                break;
            case MenuCoverGhost:
                _coverGhost = !_coverGhost;
                Toast(_coverGhost ? "파트2 구조물에 가려진 캐릭터를 반투명으로 비춥니다" : "파트2 구조물에 가려진 캐릭터를 원본대로 가립니다");
                SaveSettings();
                break;
            case MenuQuickCast:
                _quickCast = !_quickCast;
                Toast(_quickCast ? "마법을 쓰기 전 주문 시전(마법진)을 두 배 빠르게 합니다" : "주문 시전을 원본 빠르기로 합니다");
                SaveSettings();
                break;
            case MenuPart1AskEndTurn:
                _part1AskEndTurn = !_part1AskEndTurn;
                Toast(_part1AskEndTurn ? "파트1 지도에서 할 일이 없으면 턴종료를 묻습니다" : "파트1 지도 턴종료는 손으로 누릅니다");
                SaveSettings();
                break;
            case MenuPart1MoveCandidates:
                _part1MoveCandidates = !_part1MoveCandidates;
                Toast(_part1MoveCandidates ? "파트1 지도에서 이동할 수 있는 곳을 모두 회색으로 표시합니다" : "파트1 지도 이동 표지를 원본대로 하나만 둡니다");
                SaveSettings();
                break;
            case MenuPart1CoverGhost:
                _part1CoverGhost = !_part1CoverGhost;
                Toast(_part1CoverGhost ? "파트1 구조물에 가려진 캐릭터를 반투명으로 비춥니다" : "파트1 구조물에 가려진 캐릭터를 원본대로 가립니다");
                SaveSettings();
                break;
            case MenuPart1TurnOutline:
                _part1TurnOutline = !_part1TurnOutline;
                Win32.CheckMenuItem(_menuBar, MenuPart1TurnOutline, Win32.MF_BYCOMMAND | (_part1TurnOutline ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_part1TurnOutline ? "파트1 차례 유닛에 반짝이는 테두리를 두릅니다" : "파트1 차례 테두리를 끕니다");
                SaveSettings();
                break;
            case MenuChestGlow:
                _highlightChests = !_highlightChests;
                Toast(_highlightChests ? "아직 안 연 상자에 테두리를 두릅니다" : "상자를 원본대로 그립니다");
                SaveSettings();
                break;
            case MenuSceneTag:
                _showSceneTag = !_showSceneTag;
                Win32.CheckMenuItem(_menuBar, MenuSceneTag, Win32.MF_BYCOMMAND | (_showSceneTag ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                SaveSettings();
                break;
            case MenuStatusBar:
                _showStatusBar = !_showStatusBar;
                Win32.CheckMenuItem(_menuBar, MenuStatusBar, Win32.MF_BYCOMMAND | (_showStatusBar ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                SaveSettings();
                break;
            case MenuKeepJobExp:
                _dropJobExp = !_dropJobExp;
                Win32.CheckMenuItem(_menuBar, MenuKeepJobExp, Win32.MF_BYCOMMAND | (_dropJobExp ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                Toast(_dropJobExp ? "전직하면 EXP 를 비웁니다(원본대로)" : "전직해도 EXP 를 남깁니다"); 
                SaveSettings();
                break;
            case MenuKeys: _keysOpen = true; _keysCapture = -1; Btl._heldMoveKeys.Clear(); break;
            case MenuGrid: _showGrid = !_showGrid; SaveSettings(); break;
            case MenuGauges: _showGauges = !_showGauges; SaveSettings(); break;
            case >= MenuSpeedBase and < MenuSpeedBase + 3:
                _gameSpeed = SpeedChoices[id - MenuSpeedBase];
                for (int i = 0; i < SpeedChoices.Length; i++)
                    Win32.CheckMenuItem(_menuBar, (uint)(MenuSpeedBase + i), Win32.MF_BYCOMMAND | (i == id - MenuSpeedBase ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                SaveSettings();
                Toast(_gameSpeed == 100 ? "게임 속도: 보통(원본)" : $"게임 속도: {_gameSpeed / 100.0:0.#}배");
                break;
            case >= MenuResBase and < MenuResBase + 11:
            {
                (_viewW, _viewH) = ResChoices[id - MenuResBase];
                for (int i = 0; i < ResChoices.Length; i++)
                    Win32.CheckMenuItem(_menuBar, (uint)(MenuResBase + i), Win32.MF_BYCOMMAND | (i == id - MenuResBase ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                SaveSettings();
                ApplyZoom(force: true);      // 보이는 영역이 바뀌면 텍스처·창을 새로 잡는다
                Toast($"해상도: {_viewW}×{_viewH}");
                break;
            }
            case >= MenuZoomAuto and < MenuZoomAuto + 9:   // ZoomChoices 아홉 — 해상도 차례(MenuResBase 1020) 앞까지
            {
                _zoomPercent = ZoomChoices[id - MenuZoomAuto];
                for (int i = 0; i < ZoomChoices.Length; i++)
                    Win32.CheckMenuItem(_menuBar, (uint)(MenuZoomAuto + i), Win32.MF_BYCOMMAND | (i == id - MenuZoomAuto ? Win32.MF_CHECKED : Win32.MF_UNCHECKED));
                SaveSettings();
                ApplyZoom();
                Toast(_zoomPercent == 0 ? "배율: 자동(창을 채움)" : $"배율: {_zoomPercent}%");
                break;
            }
            case >= MenuFontScale and < MenuFontScale + 5:
                _fontScalePercent = FontScaleChoices[id - MenuFontScale];
                SaveSettings();
                break;
            case >= MenuBubbleScale and < MenuBubbleScale + 5:
                _bubbleScalePercent = BubbleScaleChoices[id - MenuBubbleScale];
                SaveSettings();
                break;
            case >= MenuBattleZoom and < MenuBattleZoom + 9:
            {
                _battleZoomPercent = BattleZoomChoices[id - MenuBattleZoom];
                SaveSettings();
                ApplyZoom();
                Toast(_battleZoomPercent < 0 ? "전투 배율: 배율과 같게" : $"전투 배율: {_battleZoomPercent}%");
                break;
            }
            case MenuResetView:
            {
                var first = new UserSettings();
                _battleZoomPercent = first.BattleZoomPercent;
                (_viewW, _viewH, _zoomPercent) = (first.ViewW, first.ViewH, first.ZoomPercent);
                SaveSettings();
                ApplyZoom(force: true);
                Toast($"화면을 처음 값으로 되돌렸습니다 — 해상도 {_viewW}×{_viewH} · 배율 자동");
                break;
            }
            case MenuExit: _running = false; break;
        }
    }

    // ── 단축키 설정 창 ───────────────────────────────────────────────────────

    internal const int KeysW = 420, KeysRowH = 26, KeysTop = 40;

    /// <summary>창에 다 안 들어가면 보이는 줄만큼만 띄우고 굴린다(사용자 요청: J 목록이 길어 잘린다) — 첫 줄 번호.</summary>
    internal int _keysScroll;

    /// <summary>화면 높이에 들어가는 줄 수.</summary>
    internal int KeysVisibleRows => Math.Clamp((ViewHeight - GridTop - 16 - KeysTop - 56) / KeysRowH, 1, KeyBindings.All.Length);

    internal (int X, int Y, int H) KeysPanel()
    {
        int h = KeysTop + KeysVisibleRows * KeysRowH + 56;
        return (_camX + (ViewWidth - KeysW) / 2, _camY + GridTop + (ViewHeight - GridTop - h) / 2, h);
    }

    /// <summary>휠 · 위아래 키로 줄을 굴린다.</summary>
    internal void ScrollKeys(int rows) => _keysScroll = Math.Clamp(_keysScroll + rows, 0, KeyBindings.All.Length - KeysVisibleRows);

    internal void OnKeysKey(int key)
    {
        if (_keysCapture < 0)
        {
            if (key == Win32.VK_ESCAPE || _keys.ActionFor(key) == KeyAction.KeyHelp) _keysOpen = false;   // 단축키 목록 키(J)로 열고 닫는다
            else if (key == Win32.VK_UP) ScrollKeys(-1);
            else if (key == Win32.VK_DOWN) ScrollKeys(1);
            return;
        }
        if (key != Win32.VK_ESCAPE)
        {
            _keys.Assign(KeyBindings.All[_keysCapture].Action, key);
            _keys.Save();
        }
        _keysCapture = -1;
    }

    internal bool OnKeysClick(int bx, int by)
    {
        if (!_keysOpen) return false;
        var (x, y, h) = KeysPanel();
        int row = (by - y - KeysTop) / KeysRowH;
        if (by >= y + KeysTop && row < KeysVisibleRows && _keysScroll + row < KeyBindings.All.Length && bx >= x && bx < x + KeysW) { _keysCapture = _keysScroll + row; return true; }

        int buttonsY = y + h - 40;
        if (by >= buttonsY && by < buttonsY + 28)
        {
            if (bx >= x + 16 && bx < x + 136) { _keys.ResetDefaults(); _keys.Save(); _keysCapture = -1; }
            else if (bx >= x + KeysW - 116 && bx < x + KeysW - 16) _keysOpen = false;
        }
        return true;
    }

    internal void DrawKeysPanel()
    {
        if (!_keysOpen) return;
        var (x, y, h) = KeysPanel();
        UiFill(x, y, KeysW, h, StatusScreen.PanelBg);
        UiStroke(x, y, KeysW, h, StatusScreen.BoxLine);
        UiFill(x, y, KeysW, 28, StatusScreen.HeadBg);
        UiText("단축키 설정 — 줄을 누르고 새 키를 누르세요 (Esc: 그만)", x + 10, y + 6, White);

        ScrollKeys(0);   // 창 크기가 바뀌었으면 굴림을 다시 맞춘다
        int rows = KeysVisibleRows;
        for (int i = _keysScroll; i < KeyBindings.All.Length && i < _keysScroll + rows; i++)
        {
            var (action, label, _) = KeyBindings.All[i];
            int ry = y + KeysTop + (i - _keysScroll) * KeysRowH;
            bool capturing = i == _keysCapture;
            if (capturing) UiFill(x + 4, ry - 2, KeysW - 8, KeysRowH - 2, 0xFF2A4A8A);
            UiText(label, x + 16, ry + 3, White);
            string key = capturing ? "키를 누르세요…" : KeyBindings.KeyName(_keys[action]);
            if (action is KeyAction.MoveUp or KeyAction.MoveDown or KeyAction.MoveLeft or KeyAction.MoveRight && !capturing) key += "  (방향키도)";
            UiFill(x + 220, ry, 184, KeysRowH - 6, StatusScreen.BoxBg);
            UiStroke(x + 220, ry, 184, KeysRowH - 6, StatusScreen.BoxLine);
            UiText(key, x + 228, ry + 3, capturing ? 0xFFFFE070 : White);
        }

        int by = y + h - 40;
        UiFill(x + 16, by, 120, 28, StatusScreen.HeadBg);
        UiText("기본값으로", x + 42, by + 6, White);
        UiFill(x + KeysW - 116, by, 100, 28, StatusScreen.HeadBg);
        UiText("닫기", x + KeysW - 80, by + 6, White);
        UiText(rows < KeyBindings.All.Length ? $"휠·↑↓ 굴리기 {_keysScroll + 1}-{_keysScroll + rows}/{KeyBindings.All.Length}" : "Esc: 취소(고정)", x + 150, by + 7, DimGray);
    }

    /// <summary>
    /// 개발 &gt; 어빌리티 반영 — 스킬 파일과 군단 덮어쓰기(assets/data/legions)를 다시 읽는다. 비용·범위·위력 등은 다음에 쓰는 기술부터,
    /// 군단 구성(부하·진형·보정)은 다음 전투부터 새 값이다.
    /// </summary>
    internal void ReloadSkills()
    {
        if (_db is not { } db) { Toast("게임 자료가 아직 없습니다"); return; }
        int n = db.ReloadSkills();
        Mos._legions = null;
        Toast(n > 0 ? $"어빌리티 {n}개·체질·군단을 다시 읽었습니다" : "스킬 파일(assets/data/skills)이 없어 군단만 다시 읽었습니다");
    }
}
