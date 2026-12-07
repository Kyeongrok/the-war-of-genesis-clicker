using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WarOfGenesis.Assets;

namespace WarOfGenesis.Editor;

/// <summary>
/// 편집기 첫 화면 — 게임 폴더를 열면 캐릭터 스탯(<see cref="CharacterStatsView"/>)을 바로 보여 주고, 나머지 도구는 메뉴에서 연다.
/// 예전 첫 화면(이름 검색 · 몸짓 벌 · 한 컷씩 보기)은 지웠다(사용자 요청) — 모션 매핑·내보내기는 목록 우클릭으로 옮겼다.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WarOfGenesis.Editor", "gameroot.txt");

    private const string DefaultGameRoot = @"C:\Users\Administrator\Downloads\gen3pt2";

    private TxrTable? _txr;
    private string _chrFolder = "", _obsFolder = "", _gameRoot = "";
    private GameDatabase? _database;
    private List<ChrRecord> _allChrRecords = [];

    public MainWindow()
    {
        InitializeComponent();
        GameRootBox.Text = LoadSavedGameRoot() ?? DefaultGameRoot;
        Loaded += (_, _) =>
        {
            TryLoadGameRoot(GameRootBox.Text);
            // 게임의 타워 디펜스 「편집기」 단추가 --open=towerdefense 로 켜면 그 창을 바로 연다(사용자 요청 td-6).
            if (Environment.GetCommandLineArgs().Contains("--open=towerdefense")) TowerDefenseEditMenuItem_Click(this, new RoutedEventArgs());
        };
    }

    // ── 캐릭터 > 캐릭터 스탯 창 ─────────────────────────────────────────────

    private CharacterStatsWindow? _statsWindow;

    /// <summary>
    /// 스탯은 원본 게임 폴더가 아니라 저장소 <c>assets/data</c> 로 본다 — 우리 게임이 실제로 쓰는 자료라, 뺀 레코드(Chr 0006)는 안 보이고
    /// 편집기에서 고친 스킬·직업 JSON 도 곧바로 반영된다. 모션 매핑·내보내기는 여전히 원본 폴더(Obs·Chr pak)를 쓴다.
    /// </summary>
    private void CharacterStatsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_statsWindow is { IsLoaded: true }) { _statsWindow.Activate(); return; }
        try
        {
            var window = new CharacterStatsWindow { Owner = this };
            window.View.MotionMappingRequested += ShowMotionMapping;
            window.View.ExportRequested += ExportCharacter;
            window.View.Load(GameDatabase.Load(GameFiles.FromFolder(AssetsFolder.Find("data"))), Enumerable.Range(0, 1000));
            window.Show();
            _statsWindow = window;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or DirectoryNotFoundException)
        {
            StatusText.Text = $"assets/data 를 읽지 못했습니다: {ex.Message}";
        }
    }

    /// <summary>첫 화면의 스킬 편집에 저장 안 한 것이 있으면 닫기 전에 묻는다.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!Skills.ConfirmClose()) e.Cancel = true;
        base.OnClosing(e);
    }

    // ── 게임 폴더 ────────────────────────────────────────────────────────────

    internal static string? LoadSavedGameRoot()
    {
        try { return File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath).Trim() : null; }
        catch (IOException) { return null; }
    }

    private static void SaveGameRoot(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, path);
        }
        catch (IOException) { /* 저장 못 해도 이번 판 쓰는 데는 지장 없다 */ }
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "창세기전3 파트2 폴더를 고르세요 (Chr·Obs·TXR 이 든 곳)",
            InitialDirectory = Directory.Exists(GameRootBox.Text) ? GameRootBox.Text : "",
        };
        if (dialog.ShowDialog(this) == true) GameRootBox.Text = dialog.FolderName;
    }

    private void LoadButton_Click(object sender, RoutedEventArgs e) => TryLoadGameRoot(GameRootBox.Text);

    private void TryLoadGameRoot(string root)
    {
        string txrPath = Path.Combine(root, "TXR", "Txr.dat");
        string chrFolder = Path.Combine(root, "Chr");
        string obsFolder = Path.Combine(root, "Obs");

        if (!File.Exists(txrPath) || !Directory.Exists(chrFolder) || !Directory.Exists(obsFolder))
        {
            StatusText.Text = $"'{root}' 에서 TXR\\Txr.dat · Chr · Obs 를 못 찾았습니다.";
            return;
        }

        try
        {
            _txr = TxrTable.Open(txrPath);
            _chrFolder = chrFolder;
            _obsFolder = obsFolder;

            // 낱장과 Chr.pak 안의 레코드를 합쳐 읽는다 — 게임 폴더에는 낱장이 일부(86개)만 있어, 낱장만 읽으면 살라딘 0219 같은
            // 이야기용 레코드가 빠지고 0006·0075 같은 시험·다른 판 살라딘만 보였다(사용자 보고). 게임 폴더에는 아무것도 안 쓴다.
            _allChrRecords = ChrTable.ScanAll(GameFiles.FromGameRoot(root));
            _gameRoot = root;
            _database = null;
            SaveGameRoot(root);
            // 실린 assets 에 원본 자료가 없으면(따로 받은 편집기) 이 폴더에서 차린다 — 저장소에서 돌릴 때는 아무 일도 없다.
            if (OriginalAssets.NeedsGame) OriginalAssets.Prepare(root);
            StatusText.Text = $"열었습니다 — 인물 레코드 {_allChrRecords.Count}개. 캐릭터 > 캐릭터 스탯 목록을 우클릭하면 모션 매핑 보기·내보내기.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            StatusText.Text = $"여는 중 문제가 생겼습니다: {ex.Message}";
        }
    }

        // ── 모션 매핑 창 ─────────────────────────────────────────────────────────

    private ChrRecord? RecordOf(int code) => _allChrRecords.FirstOrDefault(r => r.ChrCode == code);

    private string NameOf(ChrRecord r)
    {
        string name = _txr?.TextOf(r.NameCode) ?? "";
        return name.Length > 0 ? name : _txr?.TextOf(r.AltNameCode) ?? "";
    }

    /// <summary>목록 우클릭 — 고른 캐릭터의 몸짓 파일(Obs) 모션표를 연다.</summary>
    private void ShowMotionMapping(int code)
    {
        if (RecordOf(code) is not { } record) { StatusText.Text = $"Chr {code:D4} 레코드를 못 찾았습니다."; return; }

        string? path = EnsureObsPath(record.SpriteCode);
        if (path == null) { StatusText.Text = $"몸짓 그림 {record.SpriteCode:D4}.obs 를 못 찾았습니다."; return; }

        // 색만 다른 그림(일반병사 232 · 233)은 바탕 그림(231 의 0841)의 모션을 함께 쓴다 — 여기서 고치면 셋 다 바뀐다(SharedSprites, asset-4).
        int sprite = record.SpriteCode;
        string shared = "";
        var (motions, table) = SharedSprites.Load(ref path);
        if (int.TryParse(Path.GetFileNameWithoutExtension(path), out int baseObs) && baseObs != sprite) (sprite, shared) = (baseObs, $", 그림 {baseObs} 을 함께 씀");
        if (table is null)
        {
            StatusText.Text = $"{record.SpriteCode:D4}.obs 에서 모션표를 못 읽었습니다.";
            return;
        }
        new MotionMappingWindow($"{NameOf(record)} (Chr {record.ChrCode:D4}, sprite {record.SpriteCode}{shared})", table, motions,
                                sprite, ObsMotionTable.Load(path, applyEdits: false)) { Owner = this }.Show();
    }

    // ── 모션 메뉴 ──────────────────────────────────────────────────────────

    /// <summary>모션 &gt; 그림 파일 모션 보기 — 아무 Obs(사용자 그림 %APPDATA%\DuelDx\sprites 의 것도)를 골라 모션 매핑 창으로 연다(ed-4).</summary>
    private void ObsMotionMenuItem_Click(object sender, RoutedEventArgs e)
    {
        string sprites = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DuelDx", "sprites");
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "전투 그림 (*.obs)|*.obs", InitialDirectory = Directory.Exists(sprites) ? sprites : "" };
        if (dialog.ShowDialog(this) != true) return;
        if (ObsMotionTable.Load(dialog.FileName) is not { } table) { StatusText.Text = $"{Path.GetFileName(dialog.FileName)} 에서 모션표를 못 읽었습니다."; return; }
        int obs = int.TryParse(Path.GetFileNameWithoutExtension(dialog.FileName).Split('_')[0], out int n) ? n : 0;
        new MotionMappingWindow(Path.GetFileName(dialog.FileName), table, ObsSprite.Decode(dialog.FileName), obs, ObsMotionTable.Load(dialog.FileName, applyEdits: false)) { Owner = this }.Show();
    }

    /// <summary>
    /// 모션 &gt; 파트1 캐릭터 모션 보기 — 파트1 폴더 <c>Chars\NNNN.chr</c> 인물을 골라 그 전투 그림(<c>Obss</c>, 인물 칸 3)을 게임이 읽는 꼴로 바꿔
    /// 모션 매핑 창으로 연다(사용자 요청 ed-10). 그림 번호는 게임 안 번호(20000 + Obs)라 고친 모션은 게임의 파트1 인물에 든다.
    /// </summary>
    private void Part1MotionMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (Part1Game.Root is not { } root) { StatusText.Text = "파트1 폴더를 못 찾았습니다 — 게임 설정에서 파트1 폴더를 정해 주세요."; return; }
        var people = new List<(Part1Chr Chr, string Label)>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "Chars"), "*.chr").Order())
            if (int.TryParse(Path.GetFileNameWithoutExtension(file), out int code) && Part1Chr.Load(code) is { SpriteId: > 0 } chr)
                people.Add((chr, $"{code:D4}  {(chr.Name.Length > 0 ? chr.Name : chr.EnglishName)}  (그림 {chr.SpriteId})"));
        if (people.Count == 0) { StatusText.Text = "파트1 인물을 못 읽었습니다."; return; }

        var filter = new TextBox { Margin = new Thickness(0, 0, 0, 6) };
        var list = new ListBox { ItemsSource = people.Select(p => p.Label).ToList() };
        var dock = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(filter, Dock.Top);
        dock.Children.Add(filter);
        dock.Children.Add(list);
        var picker = new Window { Title = "파트1 캐릭터 모션 보기 — 두 번 눌러 열기", Width = 360, Height = 560, Owner = this, Content = dock, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        filter.TextChanged += (_, _) => list.ItemsSource = people.Select(p => p.Label).Where(l => l.Contains(filter.Text, StringComparison.OrdinalIgnoreCase)).ToList();
        void Open()
        {
            if (list.SelectedItem is not string label || people.FirstOrDefault(p => p.Label == label) is not { Chr: { } chr }) return;
            int obs = Part1Game.ObsBase + chr.SpriteId;
            string cache = Path.Combine(Path.GetTempPath(), "WarOfGenesis.Editor", "part1");
            if (Part1Game.FilePath($"{obs}.obs", cache) is not { } path || ObsMotionTable.Load(path) is not { } table)
            {
                StatusText.Text = $"파트1 그림 {chr.SpriteId:D4}.obs 를 못 읽었습니다.";
                return;
            }
            new MotionMappingWindow($"(파트1) {(chr.Name.Length > 0 ? chr.Name : chr.EnglishName)} (Chr {chr.Code:D4}, sprite {obs})", table, ObsSprite.Decode(path),
                                    obs, ObsMotionTable.Load(path, applyEdits: false)) { Owner = this }.Show();
        }
        list.MouseDoubleClick += (_, _) => Open();
        list.KeyDown += (_, k) => { if (k.Key == Key.Enter) Open(); };
        picker.Show();
    }

    /// <summary>모션 &gt; 사용자 그림 만들기 — PNG 시트를 게임 전투 그림으로(<see cref="CustomSpriteWindow"/>, ed-4).</summary>
    private void CustomSpriteMenuItem_Click(object sender, RoutedEventArgs e) => new CustomSpriteWindow { Owner = this }.Show();

    // ── 요소 > 직업 창 ───────────────────────────────────────────────────────

    private void JobViewerMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_gameRoot.Length == 0) { StatusText.Text = "먼저 게임 폴더를 여세요."; return; }
        try
        {
            _database ??= GameDatabase.Load(GameFiles.FromGameRoot(_gameRoot));
            new JobViewerWindow(_database) { Owner = this }.Show();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            StatusText.Text = $"게임 자료를 읽지 못했습니다: {ex.Message}";
        }
    }

    // ── 개발 > 체질(배울 수 있는 어빌리티) 창 ───────────────────────────────

    /// <summary>계열 × 형마다 배울 수 있는 어빌리티를 더하고 뺀다. 저장은 저장소 assets/data/jobs/*.json 에 — 게임 폴더는 안 건드린다.</summary>
    private void BodyAbilitiesMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_gameRoot.Length == 0) { StatusText.Text = "먼저 게임 폴더를 여세요."; return; }
        try
        {
            _database ??= GameDatabase.Load(GameFiles.FromGameRoot(_gameRoot));
            string jobs = Path.Combine(AssetsFolder.Find("data"), JobBook.Folder);
            if (!Directory.Exists(jobs)) { StatusText.Text = $"저장소 자료가 없습니다: {jobs}"; return; }
            new BodyAbilitiesWindow(_database, jobs) { Owner = this }.Show();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or DirectoryNotFoundException)
        {
            StatusText.Text = $"게임 자료를 읽지 못했습니다: {ex.Message}";
        }
    }

    // ── 전투 목록(챕터별) 창 ─────────────────────────────────────────────────

    /// <summary>분석-전투목록(ba-7) 의 표 — 챕터별 전투 목록. 줄을 두 번 누르면 전투 보기 창이 그 전투를 연다.</summary>
    private void BattleListMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_gameRoot.Length == 0) { StatusText.Text = "먼저 게임 폴더를 여세요."; return; }
        try
        {
            _database ??= GameDatabase.Load(GameFiles.FromGameRoot(_gameRoot));
            new BattleListWindow(_gameRoot, _database) { Owner = this }.Show();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            StatusText.Text = $"게임 자료를 읽지 못했습니다: {ex.Message}";
        }
    }

    // ── 챕터(모세스) 보기 창 ─────────────────────────────────────────────────

    /// <summary>분석-모세스 의 챕터 자료 — 항성계·행성·장소 나무와 상점·메일·성도 점 표.</summary>
    private void ChapterMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_gameRoot.Length == 0) { StatusText.Text = "먼저 게임 폴더를 여세요."; return; }
        try
        {
            _database ??= GameDatabase.Load(GameFiles.FromGameRoot(_gameRoot));
            new ChapterWindow(_gameRoot, _database) { Owner = this }.Show();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            StatusText.Text = $"게임 자료를 읽지 못했습니다: {ex.Message}";
        }
    }

    // ── 필드(Fld) 편집 창 ──────────────────────────────────────────────────

    /// <summary>필드 파일 — 배경 위 물체·인물 미리보기와 머리·물체·인물·스크립트 고치기. 저장소 assets/data/Fld 를 고친다.</summary>
    private void FieldMenuItem_Click(object sender, RoutedEventArgs e)
    {
        // 필드는 저장소 assets 에서 읽으니 게임 폴더가 없어도 연다 — 있으면 인물 이름·그림을 게임 자료에서 가져온다.
        try
        {
            if (_gameRoot.Length > 0) _database ??= GameDatabase.Load(GameFiles.FromGameRoot(_gameRoot));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            StatusText.Text = $"게임 자료를 읽지 못했습니다(이름 없이 엽니다): {ex.Message}";
        }
        new FieldWindow(_gameRoot, _database) { Owner = this }.Show();
    }

    // ── 스크립트 명령 사전 ─────────────────────────────────────────────────

    /// <summary>전투·필드·챕터 스크립트의 조건·행동 코드(200 증원, 909 베라모드 폭주 …)의 뜻과 쓰인 곳. 게임 폴더 없이 연다.</summary>
    private void ScriptOpsMenuItem_Click(object sender, RoutedEventArgs e) => new ScriptOpsWindow { Owner = this }.Show();

    // ── 군단 편집 ──────────────────────────────────────────────────────────

    /// <summary>군단(For.dat) — 부하·진형·보정·군단기. 저장소 assets/data 를 읽고 고친 것은 assets/data/legions 에 적는다.</summary>
    private void ItemEditMenuItem_Click(object sender, RoutedEventArgs e)
    {
        try { new ItemEditWindow { Owner = this }.Show(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or DirectoryNotFoundException)
        {
            StatusText.Text = $"assets/data 를 읽지 못했습니다: {ex.Message}";
        }
    }

    private void Part1AttackEditMenuItem_Click(object sender, RoutedEventArgs e)
    {
        try { new Part1AttackEditWindow { Owner = this }.Show(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or DirectoryNotFoundException)
        {
            StatusText.Text = $"파트1 기술을 읽지 못했습니다: {ex.Message}";
        }
    }

    private void LegionEditMenuItem_Click(object sender, RoutedEventArgs e)
    {
        try { new LegionEditWindow { Owner = this }.Show(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or DirectoryNotFoundException)
        {
            StatusText.Text = $"assets/data 를 읽지 못했습니다: {ex.Message}";
        }
    }

    /// <summary>타워 디펜스 스테이지 · 타워 편집(사용자 요청 td-4).</summary>
    private void TowerDefenseEditMenuItem_Click(object sender, RoutedEventArgs e)
    {
        try { new TowerDefenseEditWindow { Owner = this }.Show(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or DirectoryNotFoundException)
        {
            StatusText.Text = $"assets/data 를 읽지 못했습니다: {ex.Message}";
        }
    }

    // ── 이펙트 보기 ────────────────────────────────────────────────────────

    /// <summary>기술이 쓰는 이펙트와 Obs 모션을 재생해 본다. 게임 폴더가 열려 있으면 기술 이름과 assets 에 없는 Obs 도 보인다.</summary>
    private void EffectViewerMenuItem_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_gameRoot.Length > 0) _database ??= GameDatabase.Load(GameFiles.FromGameRoot(_gameRoot));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            StatusText.Text = $"게임 자료를 읽지 못했습니다(이름 없이 엽니다): {ex.Message}";
        }
        new EffectViewerWindow(_gameRoot, _database) { Owner = this }.Show();
    }

    // ── 에셋: 소리(배경음악 · 효과음 · 인물 대사) 창 ────────────────────────

    private SoundWindow? _soundWindow;

    private void MusicMenuItem_Click(object sender, RoutedEventArgs e) => OpenSoundWindow(SoundWindow.Page.Music);

    private void EffectSoundMenuItem_Click(object sender, RoutedEventArgs e) => OpenSoundWindow(SoundWindow.Page.Effect);

    private void VoiceMenuItem_Click(object sender, RoutedEventArgs e) => OpenSoundWindow(SoundWindow.Page.Voice);

    private void Part1VoiceMenuItem_Click(object sender, RoutedEventArgs e) => OpenSoundWindow(SoundWindow.Page.Part1Voice);

    /// <summary>소리 창은 하나만 띄운다 — 이미 떠 있으면 그 탭으로 옮겨 앞으로 가져온다.</summary>
    private void OpenSoundWindow(SoundWindow.Page page)
    {
        if (_gameRoot.Length == 0) { StatusText.Text = "먼저 게임 폴더를 여세요."; return; }
        string folder = page == SoundWindow.Page.Effect ? SoundCatalog.SndFolder : SoundCatalog.BgmFolder;
        if (!Directory.Exists(Path.Combine(_gameRoot, folder)))
        {
            StatusText.Text = $"'{_gameRoot}' 에 {folder} 폴더가 없습니다.";
            return;
        }
        if (_soundWindow is { IsLoaded: true })
        {
            _soundWindow.ShowPage(page);
            _soundWindow.Activate();
            return;
        }
        _soundWindow = new SoundWindow(_gameRoot, page) { Owner = this };
        _soundWindow.Closed += (_, _) => _soundWindow = null;
        _soundWindow.Show();
    }

    // ── 전투맵 보기 창 ───────────────────────────────────────────────────────

    /// <summary>게임 폴더의 모든 전투(Btl)·맵(Obt) 목록 창을 연다.</summary>
    private void BattleMapMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_gameRoot.Length == 0) { StatusText.Text = "먼저 게임 폴더를 여세요."; return; }
        try
        {
            _database ??= GameDatabase.Load(GameFiles.FromGameRoot(_gameRoot));
            new BattleMapWindow(_gameRoot, _database) { Owner = this }.Show();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            StatusText.Text = $"게임 자료를 읽지 못했습니다: {ex.Message}";
        }
    }

    // ── 편집 자료 내보내기 · 가져오기(버그 리포트 #145) ─────────────────────────

    /// <summary>
    /// 편집기로 고친 자료(<c>assets/data/</c> 밑 JSON 가운데 실은 것과 다르거나 새로 만든 것 — <see cref="UserEdits.Changed"/>)를 zip 하나로 내보낸다.
    /// PC 를 옮기거나 남과 나눌 때 쓴다. 업데이트는 고친 파일을 덮지 않지만(OriginalAssets.LayOutShipped) 따로 남겨 둘 수도 있게.
    /// </summary>
    private void ExportEditsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        string root;
        try { root = Path.GetDirectoryName(AssetsFolder.Find("data"))!; }
        catch (DirectoryNotFoundException ex) { StatusText.Text = ex.Message; return; }
        if (UserEdits.Changed(root) is not { } changed)
        {
            MessageBox.Show(this, "이 assets 폴더에는 실은 자료의 기록이 없어 고친 것을 가려낼 수 없습니다(저장소에서 돌릴 때).", "고친 자료 내보내기", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (changed.Count == 0)
        {
            MessageBox.Show(this, "고친 자료가 없습니다.", "고친 자료 내보내기", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "고친 자료 내보내기", Filter = "zip 파일 (*.zip)|*.zip", FileName = $"창세기전-편집-{DateTime.Now:yyyyMMdd}.zip",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            UserEdits.Export(root, changed, dialog.FileName);
            StatusText.Text = $"고친 자료 {changed.Count}개를 내보냈습니다 — {dialog.FileName}";
            MessageBox.Show(this, $"고친 자료 {changed.Count}개를 내보냈습니다.\n\n{string.Join("\n", changed.Take(15))}{(changed.Count > 15 ? $"\n… 모두 {changed.Count}개" : "")}",
                            "고친 자료 내보내기", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"내보내지 못했습니다: {ex.Message}";
        }
    }

    /// <summary>내보낸 zip(또는 업데이트가 베껴 둔 <c>edit-backups\…zip</c>)의 <c>data/</c> JSON 을 assets 에 푼다 — 같은 이름은 덮는다. 게임을 다시 켜면 반영된다.</summary>
    private void ImportEditsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        string root;
        try { root = Path.GetDirectoryName(AssetsFolder.Find("data"))!; }
        catch (DirectoryNotFoundException ex) { StatusText.Text = ex.Message; return; }
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "고친 자료 가져오기", Filter = "zip 파일 (*.zip)|*.zip" };
        if (Directory.Exists(UserEdits.BackupRoot)) dialog.InitialDirectory = UserEdits.BackupRoot;
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var entries = UserEdits.ImportEntries(dialog.FileName);
            if (entries.Count == 0)
            {
                MessageBox.Show(this, "이 zip 에는 가져올 자료(data 폴더의 JSON)가 없습니다.", "고친 자료 가져오기", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string list = string.Join("\n", entries.Take(15)) + (entries.Count > 15 ? $"\n… 모두 {entries.Count}개" : "");
            if (MessageBox.Show(this, $"자료 {entries.Count}개를 넣습니다. 같은 이름의 파일은 덮어씁니다.\n\n{list}", "고친 자료 가져오기",
                                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            int n = UserEdits.Import(root, dialog.FileName);
            StatusText.Text = $"자료 {n}개를 가져왔습니다 — 편집 창과 게임을 다시 열면 반영됩니다.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            StatusText.Text = $"가져오지 못했습니다: {ex.Message}";
        }
    }

    // ── 내보내기 ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 고른 인물의 몸짓·초상 그림을 전부 PNG + <c>character.json</c> 자리표로 뽑는다.
    /// </summary>
    /// <remarks>
    /// PNG 로 안 굽는다 — <c>&lt;ChrCode&gt;.chr</c> 와 <c>&lt;SpriteCode&gt;.obs</c>
    /// (초상 번호가 다르면 그것도)를 게임 폴더에서 <b>그대로 복사</b>한다. 그러면
    /// <see cref="ObsSprite"/>·<see cref="ChrTable"/> 를 한 글자도 안 고치고 이 폴더에도
    /// 그대로 쓸 수 있다. 한 번 뽑아서 저장소에 커밋해 두면, 원본 게임
    /// (<see cref="GameRootBox"/> 의 폴더)이 없는 컴퓨터에서도 그 인물을 다시 그릴 수
    /// 있다 — duel-dx 같은 데모가 게임 없이 돌아가게 하려는 것이다.
    /// </remarks>
    private void ExportCharacter(int code)
    {
        if (RecordOf(code) is not { } record) { StatusText.Text = $"Chr {code:D4} 레코드를 못 찾았습니다."; return; }
        string name = NameOf(record);

        string chrPath = Path.Combine(_chrFolder, CharacterExport.ChrFileName(record.ChrCode));
        // pak 에만 있는 레코드(살라딘 0219 따위)는 낱장으로 꺼내 둔다 — Obs 를 꺼내는 것과 같은 길.
        if (!File.Exists(chrPath)) PakArchive.EnsureFile(_chrFolder, "Chr", Path.GetFileName(chrPath));
        if (!File.Exists(chrPath))
        {
            StatusText.Text = $"{Path.GetFileName(chrPath)} 을(를) 못 찾았습니다.";
            return;
        }

        string? spritePath = EnsureObsPath(record.SpriteCode);
        string? facePath = record.FaceCode == record.SpriteCode ? spritePath : EnsureObsPath(record.FaceCode);
        if (spritePath == null && facePath == null)
        {
            StatusText.Text = "내보낼 그림(Obs)이 없습니다.";
            return;
        }

        string assetsRoot = GuessAssetsRoot();
        Directory.CreateDirectory(assetsRoot);
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "내보낼 곳을 고르세요 (보통 저장소의 assets/characters)",
            InitialDirectory = assetsRoot,
        };
        if (dialog.ShowDialog(this) != true) return;

        string outDir = Path.Combine(dialog.FolderName, CharacterExport.FolderNameFor(record.ChrCode, name));
        Directory.CreateDirectory(outDir);

        File.Copy(chrPath, Path.Combine(outDir, Path.GetFileName(chrPath)), overwrite: true);
        if (spritePath != null) File.Copy(spritePath, Path.Combine(outDir, Path.GetFileName(spritePath)), overwrite: true);
        if (facePath != null && facePath != spritePath)
            File.Copy(facePath, Path.Combine(outDir, Path.GetFileName(facePath)), overwrite: true);

        CharacterExport.SaveManifest(outDir, new ExportedCharacter(name, record.ChrCode, record.SpriteCode, record.FaceCode));

        StatusText.Text = $"내보냈습니다: {outDir}";
    }

    /// <summary>그 번호의 <c>.obs</c> 를 게임 폴더에 갖춰(없으면 pak 에서 풀어) 그 자리를 준다.</summary>
    private string? EnsureObsPath(int code)
    {
        if (code == 0) return null;
        string name = CharacterExport.ObsFileName(code);
        return PakArchive.EnsureFile(_obsFolder, "Obs", name) ? Path.Combine(_obsFolder, name) : null;
    }

    /// <summary>저장소 뿌리를 거슬러 올라가 <c>assets/characters</c> 를 찍어 준다 — 못 찾으면 바탕화면.</summary>
    private static string GuessAssetsRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int up = 0; up < 8 && dir != null; up++, dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "duel-dx")))
                return Path.Combine(dir.FullName, "assets", "characters");
        }
        return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
    }
}
