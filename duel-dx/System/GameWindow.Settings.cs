using System.Text.Json;

namespace DuelDx;

/// <summary>
/// 메뉴에서 켜고 끄는 것들 — 다음에 켤 때도 그대로 남게 <c>%APPDATA%\DuelDx\settings.json</c> 에 적는다.
/// 모드(동맹을 AI 가 움직임)·격자·체력바.
/// </summary>
/// <param name="ZoomPercent">화면 배율 % — 0 이면 자동(모니터에 맞춤, 최대 200%). 100·150·200·300·400 을 고를 수 있다.</param>
/// <param name="ViewW">창 너비(화면 픽셀) — 원본 640. 배율 자동이면 모세스·타이틀은 이 크기를 채우고, 큰 맵은 이만큼 보인다.</param>
/// <param name="ViewH">창 높이(화면 픽셀, 머리줄 제외) — 원본 480.</param>
/// <param name="ShowHints">조작 안내 글(「…을(를) 노립니다 — 클릭·Enter…」 따위)을 보일지. 설정 > 안내 글 켜기·끄기.</param>
/// <param name="ShowLevelUp">레벨업 창을 띄울지. 꺼도 <b>레벨은 그대로 오른다</b> — 창만 안 뜬다(사용자 요청).</param>
/// <param name="ShowStatusBar">화면 맨 위 상태 줄(전투 이름·아군/적군 수·차례 인물 HP/TP/SOUL·조작 안내)을 보일지. 원본에 없는 데모 줄이라 기본은 끔(사용자 요청).</param>
/// <param name="GameSpeed">게임 속도 % — 100 이 원본(33ms 타이머 = 30틱/초, <c>0x100081f0</c>). 150·200 이면 모션·걷기·이펙트가 그만큼 빨리 돈다(사용자 요청).</param>
/// <param name="TalkPauseSeconds">대사와 대사 사이의 멈춤(행동 2, 보통 1초 — 클릭 뒤 배경만 보이는 틈)을 몇 초로 줄일지. 음수면 원본대로 스크립트 값.
/// 스크립트 값보다 길게는 안 늘린다. 기본 0.1초(사용자 요청).</param>
/// <param name="SceneTagOn">화면 왼쪽 아래에 지금 장면 번호(Fld·Btl·Chp, 사건·줄)를 보일지 — 대화할 때 짚기 쉽게(사용자 요청). 기본 끔(사용자 요청) — 옛 이름 ShowSceneTag 는 늘 true 로 적혀 있어 이름을 바꿔 모두 꺼진 채로 시작한다.</param>
/// <param name="SoulWeight">일반 공격 소울 기여도 % — 100 이 원본(모드 &gt; 조정, GameWindow.Tuning.cs).</param>
/// <param name="Difficulty">난이도 — 0 보통(원본) · 1 어려움 · 2 매우 어려움(GameWindow.Difficulty.cs).</param>
/// <param name="DropExpOnJobChange">전직할 때 남은 EXP 를 비울지 — 원본은 비운다. 기본은 남긴다(사용자 요청: 「경험치 없애는 건 모드에 넣고 기본은 안 없애는 걸로」).
/// 예전 칸 KeepExpOnJobChange(기본 끔 = 비움)는 읽지 않는다 — 기본이 바뀌어서 새 이름으로 둔다.</param>
/// <param name="SkipEnemyAction">적(과 AI 가 움직이는 편)이 행동하는 동안 클릭하면 그 행동의 모션·이펙트를 건너뛰고 결과만 보인다(사용자 요청 — 원본에 없다).</param>
/// <param name="SendStats">전투가 끝날 때 어빌리티 통계(쓴 횟수 · 피해)를 익명으로 보낼지 — 기본 켬, 모드 &gt; 편의성에서 끈다(BattleStats.cs).</param>
/// <param name="StatsAskedAt">통계 알림이나 켜기 권유를 마지막으로 띄운 때(UTC) — 꺼 두었으면 이레 뒤에 다시 권한다(StatsConsentScreen.cs).</param>
/// <param name="PlanetMarks">항행에서 전투·필드 장소가 있는 행성의 표시에 테두리를 두를지 — 모드 &gt; 편의성에서 끈다(기본 켬).</param>
/// <param name="TalkFillFirst">대사 첫 클릭·키가 흐르는 글을 <b>채우기만</b> 하고 두 번째에 닫을지. 원본(<c>0x1003bfe0</c>)은 첫 클릭에 곧바로 닫는다 —
/// 기본 끔(원본대로), 켜면 예전 데모 동작(감사 3 T1).</param>
/// <param name="FontScalePercent">설정 &gt; 화면 &gt; 글자 크기 % — 게임이 쓰는 모든 글에 곱한다. 100 이 기본.</param>
/// <param name="TimedAim">모드 &gt; 밸런스 &gt; 타이밍 명중 — 명중률이 있는 어빌리티 앞에 띠를 띄워 맞춘 박자마다 명중률을 올릴지(사용자 요청 fg-34, 기본 끔).</param>
/// <param name="HiResMoses">모드 &gt; 실험 &gt; 고해상도 모세스 — 모세스 배경을 업스케일 모델로 4배 키워 쓸지(사용자 요청 menu-74, 기본 끔).</param>
/// <param name="MiniMapFolded">전투 화면 왼쪽 위 미니맵을 접어 두었나 — 기본은 접힘(사용자 요청: 「미니맵, 상자는 접히는게 기본」), 접기 단추로 바꾸고 다음 전투 · 다음 실행에도 이어진다(BattleMiniMap.cs).</param>
/// <param name="Part1Difficulty">파트1 난이도 — 0 쉬움(원본 그대로, 기본) · 1 보통 · 2 어려움. 단계마다 적이 내 편을 칠 때 빗나갈 확률이 절반(사용자 요청, BattleScene.Difficulty.cs).</param>
/// <param name="TachyrionRework">타키리온 체질 개편(자료 모드 <c>assets/data/mods/tachyrion</c>)을 쓸지 — 모드 &gt; 밸런스, 기본 끔(원본대로).</param>
/// <param name="Part1TurnVoice">모드 &gt; 일반 &gt; 파트1 차례 목소리 — 파트1 인물(크리스티앙 …)의 차례에 필드 대사 음성 한 마디를 낼지(원본에 없음, 사용자 요청, 기본 켬).</param>
/// <param name="Part1TurnOutline">모드 &gt; 일반 &gt; 파트1 차례 테두리 — 파트1 전투에서 차례인 유닛에 주황 · 노랑으로 반짝이는 1픽셀 테두리를 두를지(원본 <c>0x10034bd9~</c> 을 따르되 빛깔 · 빠르기는 사용자 요청대로, 기본 끔, Part1TurnOutline.cs).</param>
/// <param name="CoverGhost">모드 &gt; 일반 &gt; 파트2 가려진 캐릭터 반투명 — 파트2 전투에서 기둥 · 벽 · 건물 · 맵 물체(파트2 는 맵 덧그림, 버그 리포트 #102-3)에 가려진 유닛과 그 체력바를 45% 로 비쳐 보일지(원본은 그냥 가린다, 사용자 요청 fa-84, 기본 끔).</param>
/// <param name="Part1TutorialSave">모드 &gt; 일반 &gt; 튜토리얼에서도 저장 — 파트1 튜토리얼(챕터 79 · 80) 전투에서 SAVE 를 할지(원본은 막는다, 사용자 요청 menu-104 · menu-105, 기본 켬).</param>
/// <param name="Part1ChestRollAtStart">모드 &gt; 일반 &gt; 무작위 상자는 전투 시작 때 — 파트1 무작위 상자(든 것 0)의 아이템을 판을 세울 때 굴려 세이브에 둘지(끄면 열 때 굴린다, 사용자 요청 fg-59 · fg-60, 기본 켬).</param>
/// <param name="EggChaosCube">모드 &gt; 일반 &gt; 카오스 큐브 · 나야트레이 — 파트1 세이브 이스터에그(깃발 185, MosesEasterEggs.cs, 사용자 요청 menu-113, 기본 끔).</param>
/// <param name="EggUnknownMap">모드 &gt; 일반 &gt; 알 수 없는 지도 — 깃발 186(기본 끔).</param>
/// <param name="EggUnknownSeed">모드 &gt; 일반 &gt; 알 수 없는 씨앗 — 깃발 187(기본 끔).</param>
/// <param name="Part1VoiceVolume">모드 &gt; 일반(파트1) &gt; 파트1 차례 목소리 크기 %(S.E 에 곱한다, 사용자 요청 menu-121, 기본 80).</param>
/// <param name="Part1TalkVoiceVolume">모드 &gt; 일반(파트1) &gt; 파트1 대사 목소리 크기 %(원본 VoiceVol 처럼 S.E 와 따로, 버그 리포트 #60, 기본 100).</param>
/// <param name="QuietFoeCamera">모드 &gt; 일반 &gt; 안 움직이는 먼 적은 안 비춤 — 화면 밖 적의 차례에 카메라를 안 보내고 걷거나 기술을 쓸 때만 비출지(원본은 늘 비춘다, 사용자 요청 fg-86, 기본 켬).</param>
/// <param name="OpeningMovie">모드 &gt; 엔딩 영상 &gt; 파트2 오프닝 영상 — 게임을 켤 때 파트2 타이틀 앞에 원본 오프닝 영상(<c>Mov 0008</c>)을 틀지(사용자 요청, 기본 끔 — TitleScreen.cs).</param>
/// <param name="Part1RouteMarks">모드 &gt; 편의성 &gt; 파트1 지도 길목 표시 — 파트1 챕터 지도에서 닿으면 사건이 일어나는데 원본 표지(마을 이름 · 칼 그림)가 없는 길목에 이름과 깜빡이는 느낌표를 그릴지(원본에 없음, 버그 리포트 #90 후속 fg-159, 기본 켬).</param>
/// <param name="MosesWarpMovie">모드 &gt; 엔딩 영상 &gt; 모세스 워프 영상 — 파트2 모세스에서 다른 항성계로 옮길 때 원본처럼 떠나는 · 오는 영상(<c>Mov 0016~0031</c>)을 틀지(버그 리포트 #70, 기본 켬 — MosesScene.StepMosesSystemSwitch).</param>
/// <param name="TurnRegenNumbers">모드 &gt; 편의성 &gt; 차례 회복 숫자 보이기 — 파트1 차례 시작에 장비 보정 400 · 401(요정의 팔찌 · 천사의 목걸이 · 사이킥 · 포스 써크렛)로 찬 HP · 소울을 그 유닛 위에 숫자로 띄울지(원본 0x10036433 은 안 띄운다, 버그 리포트 #99, 기본 켬).</param>
/// <param name="BrightCellFill">모드 &gt; 가독성 향상 &gt; 밝은 칸 범위 진하게 — 이동 · 사거리 · 효과 범위의 원본 가산이 눈밭처럼 밝은 바탕에서 255 에 붙어(포화해) 잘리는 칸은 그만큼 곱하기(바탕 × 층색)로 섞어 물들일지(원본에 없음, 기본 켬 — 안 잘리는 칸은 원본 가산 그대로, BattleScene.PaintCell · CellBlendWeight).</param>
/// <param name="RangeOutline">모드 &gt; 가독성 향상 &gt; 범위 테두리 — 이동 범위(파랑) · 사거리(주황)의 바깥 가장자리에 2px 선과 1px 어두운 외곽선을 두를지(원본에 없음, 기본 끔 — BattleScene.DrawRangeEdges). 처음엔 「RangeEdges」 기본 켬이었는데 어색하다고 해 기본을 끔으로 바꾸며 이름도 바꿔, 이미 켬으로 적힌 설정도 한 번 끔으로 돌아간다.</param>
/// <param name="Part1TurnButtons">모드 &gt; 일반 &gt; 파트1 원본 턴 메뉴 — 파트1 차례 메뉴를 원본처럼 틀 없는 글 단추 넷(0x10090420)으로 그릴지(끄면 파트2 링 아이콘, 기본 켬 — BattleScene.DrawPart1Buttons).</param>
/// <param name="Part1FieldMarks">모드 &gt; 가독성 향상 &gt; 얼음 · 땅불 칸 표시 — 파트1 프로즌 아이스 얼음 덩이가 남은 칸을 하늘색, 땅불 칸을 주황으로 물들일지(범위 칸과 같은 가산 → 포화하면 곱하기, 원본에 없음, 기본 켬 — Part1MapObjects.DrawLingering).</param>
/// <param name="TemperatureDisplay">모드 &gt; 가독성 향상 &gt; 온도 표시 — 파트1 판의 기온(기본 80 과 다를 때, 미니맵 머리 줄 · 미니맵이 없으면 오른쪽 위 정보 창 옆)과 파트1 상태 창의 몸 온도 · 그로 깎인 SPD 를 보일지(원본에 없음, 기본 켬 — BattleMiniMap.DrawAmbient · Part1StatusPanel).</param>
/// <param name="TalkWaits">모드 &gt; 파트2 대사는 눌러서 넘기기 — 대사창(600 · 601 · 602)이 다 나온 뒤 저절로 닫지 않고 누를 때까지 기다릴지(버그 리포트 #102, 기본 끔 — TalkBox.UpdateTalk).</param>
/// <param name="FontFace">설정 &gt; 화면 &gt; 글꼴 — 게임 글 전부를 이 윈도우 글꼴로 그린다(버그 리포트 #144). 빈 글이면 기본(맑은 고딕 · 파트1 꾸밈은 원본 꼴), TextRaster.Override.</param>
/// <param name="Part1CoverGhost">모드 &gt; 일반 &gt; 파트1 가려진 캐릭터 반투명 — 파트1 판에서 기둥 · 벽 · 나무 같은 맵 띠와 맵 물체에 가려진 유닛과 체력바를 비쳐 보일지.
/// 원본은 바탕 띠도 (줄, 높이) 깊이로 유닛과 함께 정렬해(alpha.dll 0x1009761a → 0x1001bc60) 기둥 열 띠에 섞인 풀밭 · 숲 가장자리까지 유닛을 덮는다 —
/// 제보가 이어져(버그 리포트 #170~#173) 파트1 만 따로 두고 기본 켬. 파트2 는 <c>CoverGhost</c>(기본 끔).</param>
/// <param name="Part1MoveCandidates">모드 &gt; 편의성 &gt; 파트1 이동 후보지 표시 — 파트1 챕터 지도의 이동 고르기에서, 표지(마우스 쪽 이웃 하나)가 안 선 다른 갈 곳에도 회색 고리와 선을 그릴지(원본에 없음, 사용자 요청, 기본 켬).</param>
/// <param name="Part1AskEndTurn">모드 &gt; 편의성 &gt; 파트1 할 일 없으면 턴종료 묻기 — 파트1 챕터 지도에서 이동을 마쳤는데 더 움직이거나 들어갈 팀이 없으면 「턴을 종료하시겠습니까?」를 띄울지(원본에 없음, 사용자 요청, 기본 켬).</param>
/// <param name="Part1ButtonsX">파트1 지도 오른쪽 단추 상자의 자리(지도 화면 왼위에서 가운데 x · 위 y, −1 = 처음 자리 오른위) — 머리줄을 끌어 옮긴다(사용자 요청).</param>
/// <param name="QuickCast">모드 &gt; 편의성 &gt; 빠른 주문 시전 — 마법(준비 2·3·5·6)을 쓰기 전 시전 동작과 마법진을 두 배 빠르게 틀지(원본에 없음, 사용자 요청, 기본 끔, BattleScene.CastRate). 기술 이펙트는 그대로.</param>
/// <param name="Part1PrivateerDays">모드 &gt; 일반 &gt; 사략해적 일수 +10 — 파트1 챕터 4 · 5(사략해적)의 지도 턴 한도를 10 일 늘릴지(버그 리포트 #143, 기본 끔, Part1ChapterScreen.DayLimit).</param>
/// <param name="TurnListFolded">전투 화면 왼쪽 차례 목록을 접어 두었나 — 기본은 폄(fa-94, BattleTurnList).</param>
internal sealed record UserSettings(bool AllyAi = true, bool ShowGrid = false, bool ShowGauges = false, int ZoomPercent = 0,
                                    int ViewW = 1280, int ViewH = 960, bool ShowHints = true, bool ShowLevelUp = true,
                                    bool DropExpOnJobChange = false, bool ShowStatusBar = false, int GameSpeed = 100,
                                    double TalkPauseSeconds = 0.1, bool SceneTagOn = false, bool ShowChestContents = false,
                                    bool FullSoulAtStart = false, int Difficulty = 0, int SoulWeight = 100,
                                    int BgmVolume = 90, int SeVolume = 100, bool BgmOn = true, bool TalkFillFirst = true,
                                    bool SkipEnemyAction = true, bool SendStats = true, string StatsAskedAt = "", bool PlanetMarks = true,
                                    bool SkillMovies = true, bool TimedHit = false, bool Fullscreen = false, int BattleZoomPercent = -1, int BubbleScalePercent = 100, bool HiResUi = true,
                                    bool HighlightChests = false, bool TachyrionRework = false, int FontScalePercent = 100, bool TimedAim = false,
                                    bool HiResMoses = false, bool MiniMapFolded = true, int Part1Difficulty = 0,
                                    bool Part1TurnVoice = true, bool Part1TurnOutline = false, bool Part1TutorialSave = true,
                                    bool Part1ChestRollAtStart = true,
                                    bool EggChaosCube = false, bool EggUnknownMap = false, bool EggUnknownSeed = false,
                                    bool QuietFoeCamera = true, int Part1VoiceVolume = 80, bool RightClickSkipsTalk = true, bool Part1TalkWaits = false,
                                    bool OpeningMovie = false, int Part1TalkVoiceVolume = 100, bool CoverGhost = false,
                                    bool MosesWarpMovie = true, bool Part1RouteMarks = true, bool TurnRegenNumbers = true,
                                    bool BrightCellFill = true, bool RangeOutline = false, bool Part1FieldMarks = true,
                                    bool TemperatureDisplay = true, bool TalkWaits = false, bool Part1TurnButtons = true,
                                    string FontFace = "", bool Part1PrivateerDays = false, bool Part1CoverGhost = true, bool Part1MoveCandidates = true, bool Part1AskEndTurn = true, bool QuickCast = false,
                                    int Part1ButtonsX = -1, int Part1ButtonsY = -1, bool TurnListFolded = false)
{
    internal static string FilePath => UserDataFolder.File("settings.json");

    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>켤 때 한 번 읽는다 — 파일이 없거나 깨졌으면 기본값.</summary>
    public static UserSettings Current { get; private set; } = Load();

    internal static UserSettings Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(FilePath), Json) is { } loaded)
                return loaded;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return new UserSettings();
    }

    /// <summary>바뀐 값을 바로 적는다. 못 적어도 게임은 그대로 간다.</summary>
    public static void Save(UserSettings settings)
    {
        Current = settings;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
