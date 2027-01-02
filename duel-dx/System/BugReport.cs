using System.Net.Http;
using System.Text;
using System.Text.Json;
using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>
/// 버그 리포트(사용자 요청 menu-118) — 타이틀 · 파트1 타이틀 · 시스템 메뉴의 「버그 리포트」와 어느 화면에서나 F12(컷신 · 이야기 장면 중에도, menu-128)가 글 쓰는 창을 띄우고, 쓴 글을
/// 전투 통계를 받는 곳(<c>tools/stats-worker</c> 의 <c>POST /v1/bug</c>)으로 보낸다.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>창은 WinForms 의 여러 줄 글 칸이다 — 한글 IME · 붙여 넣기 · 여러 줄이 그대로 된다. 게임 화면 위에 게임 창을 주인으로 뜬다(파트1 폴더 묻기 창과 같은 길).</item>
/// <item>게임이 저절로 붙이는 것(<see cref="Context"/>): 판 번호 · OS · 기기 갈래 · 지금 화면(장면 꼬리표) · 전투 · 챕터 · 난이도 · 켠 모드 · 오류 기록의 끝.
/// 창 아래에 그 요약을 보인다. 전체 경로 · 사용자 이름은 싣지 않는다(<see cref="Scrub"/>).</item>
/// <item>창을 열 때 지금 화면을 찍어 두고(<see cref="CaptureShot"/>), 「스크린샷 함께 보내기」를 고르면 JPEG 로 같이 보낸다 — 받는 곳은 따로 된 표에 30일만 둔다.</item>
/// <item>사용자가 「보내기」를 눌렀으니 「익명 전투 통계 보내기」가 꺼져 있어도 보낸다. 못 보내면 줄(<see cref="QueueFolder"/>)에 두었다가 다음에 켤 때 다시 보낸다(<see cref="BattleStats"/> 와 같은 꼴).</item>
/// <item>화면 밖 시험(<c>DUELDX_OFFSCREEN=1</c>)에서는 창을 안 띄운다 — <c>DUELDX_BUGREPORT_TEXT</c> 에 글이 있으면 그 글을 바로 보낸다(시험 문).
/// 시험 실행에서는 <c>DUELDX_STATS_URL</c>(로컬 <c>wrangler dev</c> 주소도 된다)을 줄 때만 실제로 보낸다.</item>
/// </list>
/// </remarks>
internal sealed class BugReport(GameWindow host)
{
    internal const int MaxText = 8000;
    private const int LogTailBytes = 20 * 1024, LogTailLines = 200;

    internal static string QueueFolder => UserDataFolder.File("bug-queue");

    /// <summary>원본 오류 기록 — 게임이 죽을 때 <c>Program.ReportCrash</c> 가 적는 곳.</summary>
    internal static string CrashLogPath => Path.Combine(Path.GetTempPath(), "dueldx_crash.log");

    /// <summary>
    /// 받는 곳 — <c>DUELDX_STATS_URL</c> 이 있으면 그것(시험용, http://127.0.0.1 · localhost 도 된다), 없으면 <see cref="BattleStats.UploadUrl"/>.
    /// 화면 밖 시험 · 시험 실행은 <c>DUELDX_STATS_URL</c> 을 줄 때만 보낸다(시험이 진짜 받는 곳에 글을 남기지 않게).
    /// </summary>
    internal static string Url
    {
        get
        {
            string over = Environment.GetEnvironmentVariable("DUELDX_STATS_URL")?.Trim() ?? "";
            if (over.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || over.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase) || over.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
                return over;
            return GameWindow.Offscreen || GameWindow.TestRun ? "" : BattleStats.UploadUrl;
        }
    }

    /// <summary>메뉴의 「버그 리포트」 — 글 쓰는 창을 띄우고, 보내기를 누르면 보낸다.</summary>
    internal void Open()
    {
        var context = Context();
        // 창이 뜨기 전에 찍는다 — 창이 화면을 가리기 전, 사용자가 본 그대로.
        var shot = CaptureShot();
        if (GameWindow.Offscreen)
        {
            // 화면 밖 시험 — 창을 안 띄운다. 시험 문의 글이 있으면 그 글로 보내는 길을 탄다.
            if (Environment.GetEnvironmentVariable("DUELDX_BUGREPORT_TEXT") is { Length: > 0 } text)
            {
                // DUELDX_BUGREPORT_SAVE=1 이면 창의 「세이브 함께 보내기」를 고른 것처럼 마지막 세이브를 싣는다. _SHOT=1 이면 스크린샷도.
                if (Environment.GetEnvironmentVariable("DUELDX_BUGREPORT_SAVE") == "1" && LatestSavePath() is { } save) AttachSave(context, save);
                if (Environment.GetEnvironmentVariable("DUELDX_BUGREPORT_SHOT") == "1" && shot is { } s)
                {
                    File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "dueldx_bugshot.jpg"), s.Jpeg);   // 시험이 무엇이 갔는지 보게
                    Submit(text, context, s.Jpeg);
                }
                else Submit(text, context);
            }
            else host.Toast("화면 밖 시험에서는 버그 리포트 창을 띄우지 않습니다");
            return;
        }
        var owner = new System.Windows.Forms.NativeWindow();
        owner.AssignHandle(host._hwnd);
        try
        {
            string? save = LatestSavePath();
            string? saveLabel = save == null ? null : $"{Path.GetFileName(save)} · {File.GetLastWriteTime(save):yyyy-MM-dd HH:mm}";
            string? shotLabel = shot is { } s ? $"{s.W}×{s.H} · {(s.Jpeg.Length + 1023) / 1024}KB" : null;
            if (BugReportDialog.Ask(owner, Summary(context), saveLabel, shotLabel, out bool attach, out bool attachShot) is { } written)
            {
                if (attach && save != null) AttachSave(context, save);
                Submit(written, context, attachShot ? shot?.Jpeg : null);
            }
        }
        finally { owner.ReleaseHandle(); }
    }

    /// <summary>
    /// 붙일 세이브의 압축 글자 수 한도 — 받는 쪽은 context 를 32KB 까지 받는다(tools/stats-worker BUG_MAX_CONTEXT). 오류 기록 · 모드 목록 몫을 남긴다.
    /// 보통 세이브(30~170KB JSON)는 gzip 뒤 base64 로 3~13KB 다.
    /// </summary>
    internal const int MaxSaveChars = 20000;

    /// <summary>
    /// 가장 최근에 적힌 세이브(전투 · 파트1 · 자동 저장 모두) — 없으면 null. 버그 리포트에 붙여, 멈춤처럼 그 판 상태에서만 나는 일을 재현한다(버그 리포트 #118).
    /// </summary>
    internal static string? LatestSavePath()
    {
        try
        {
            return Directory.EnumerateFiles(UserDataFolder.Path, "*battle-save*.json")
                .Select(p => new FileInfo(p)).Where(f => f.Length > 0)
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// 세이브를 gzip 해 base64 로 context["save"] 에 싣는다 — 받는 쪽 표를 바꾸지 않고 리포트 한 건에 담긴다. 너무 크면 싣지 않고 그 까닭만 적는다.
    /// 꺼내기: tools/stats-worker/bugs.ps1 -Id N -Save.
    /// </summary>
    internal static void AttachSave(Dictionary<string, object?> context, string path)
    {
        try
        {
            byte[] raw = File.ReadAllBytes(path);
            using var packed = new MemoryStream();
            using (var gz = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true)) gz.Write(raw);
            string data = Convert.ToBase64String(packed.ToArray());
            var info = new Dictionary<string, object?> { ["name"] = Path.GetFileName(path), ["at"] = File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm:ss"), ["bytes"] = raw.Length };
            if (data.Length <= MaxSaveChars) info["gz"] = data;
            else info["skipped"] = $"압축해도 {data.Length}자라 싣지 않음(한도 {MaxSaveChars})";
            context["save"] = info;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context["save"] = new Dictionary<string, object?> { ["name"] = Path.GetFileName(path), ["skipped"] = ex.GetType().Name };
        }
    }

    /// <summary>스크린샷 JPEG 한도 — 받는 곳(tools/stats-worker BUG_MAX_SHOT)은 base64 560,000자(약 420KB)까지 받는다.</summary>
    internal const int MaxShotBytes = 400 * 1024;

    /// <summary>스크린샷 가로 최대 — 2560×1440 전체 화면도 글이 읽힐 만큼만 줄인다.</summary>
    private const int ShotMaxWidth = 1600;

    /// <summary>
    /// 지금 화면을 찍어 JPEG 로 — 가로 <see cref="ShotMaxWidth"/> 까지 줄이고, <see cref="MaxShotBytes"/> 를 넘으면 질을 낮춰 다시. 못 찍으면 null.
    /// </summary>
    internal (byte[] Jpeg, int W, int H)? CaptureShot()
    {
        try
        {
            using var frame = host.CaptureFrame();
            int w = Math.Min(ShotMaxWidth, frame.Width), h = Math.Max(1, (int)Math.Round(frame.Height * (double)w / frame.Width));
            using var small = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(frame, 0, 0, w, h);
            }
            var codec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
            foreach (long quality in new long[] { 80, 65, 50, 35 })
            {
                using var parameters = new System.Drawing.Imaging.EncoderParameters(1);
                parameters.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                using var stream = new MemoryStream();
                small.Save(stream, codec, parameters);
                if (stream.Length <= MaxShotBytes) return (stream.ToArray(), w, h);
            }
            return null;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or ArgumentException or InvalidOperationException or OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine($"[Bug] shot {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private bool _keyHinted;

    /// <summary>이야기 장면이 처음 열릴 때 한 번 — 「F12 로 버그 리포트」를 알린다(메뉴가 없는 장면에서도 보낼 수 있다는 것을 알게).</summary>
    internal void HintKeyOnce()
    {
        if (_keyHinted) return;
        _keyHinted = true;
        host.Toast("F12 — 어느 화면에서나 버그 리포트");
    }

    /// <summary>글 하나를 줄에 세우고 뒤에서 보낸다 — 결과는 토스트로 알린다.</summary>
    internal void Submit(string text, Dictionary<string, object?> context, byte[]? shot = null)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        if (text.Length > MaxText) text = text[..MaxText];
        try
        {
            Directory.CreateDirectory(QueueFolder);
            var body = new Dictionary<string, object?>
            {
                ["v"] = 1, ["install"] = BattleStats.InstallId(), ["version"] = GameWindow.AppVersion.TrimStart('v'), ["text"] = text, ["context"] = context,
            };
            if (shot != null) body["shot"] = Convert.ToBase64String(shot);   // 받는 곳이 따로 된 표(bug_shots)에 30일 둔다
            // 이름은 적은 때 — 오래된 것부터 보낸다.
            string name = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.json";
            File.WriteAllText(Path.Combine(QueueFolder, name), JsonSerializer.Serialize(body));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            host.Toast("버그 리포트를 적어 두지 못했습니다");
            return;
        }
        UploadInBackground(announce: true);
    }

    private static readonly object Gate = new();
    private static bool _uploading, _again, _announce;

    /// <summary>
    /// 줄에 선 버그 리포트를 뒤에서 보낸다 — 켤 때와 보내기를 누른 뒤. 받은 것 · 받는 쪽이 못 쓴다고 한 것(4xx, 429 빼고)은 지우고,
    /// 그 밖의 실패는 남겨 다음에 다시. <paramref name="announce"/> 면 「보냈습니다」 · 「나중에 다시 보냅니다」를 알린다.
    /// 이미 보내는 중이면 그 일이 끝난 뒤 줄을 한 번 더 훑는다(방금 세운 글도 같이 간다).
    /// </summary>
    internal void UploadInBackground(bool announce = false)
    {
        string url = Url;
        if (url.Length == 0 || !Directory.Exists(QueueFolder))
        {
            if (announce) host.Toast("나중에 다시 보냅니다");
            return;
        }
        lock (Gate)
        {
            _announce |= announce;
            if (_uploading) { _again = true; return; }
            _uploading = true;
        }
        _ = Task.Run(async () =>
        {
            while (true)
            {
                bool sent = await UploadQueue(url);
                bool tell;
                lock (Gate)
                {
                    if (_again) { _again = false; continue; }
                    tell = _announce;
                    _announce = _uploading = false;
                }
                if (tell) host.Toast(sent ? "보냈습니다 — 고맙습니다" : "나중에 다시 보냅니다");
                return;
            }
        });
    }

    /// <summary>내 리포트 한 건 — 받는 곳이 돌려준 것(글은 앞 300자).</summary>
    internal sealed record Mine(long Id, string CreatedAt, string Version, string Text, string Status, string? Reply);

    /// <summary>못 보낸 채 줄에 남은 리포트 수 — 「내 리포트」 창이 「아직 못 보낸 것」으로 알린다.</summary>
    internal static int QueuedCount()
    {
        try { return Directory.Exists(QueueFolder) ? Directory.GetFiles(QueueFolder, "*.json").Length : 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>
    /// 이 설치가 보낸 리포트의 상태 · 답 — 받는 곳 <c>GET /v1/bugs/mine?install=</c>(관리자 키 없이 제 설치 번호로만).
    /// 받을 곳이 없거나(화면 밖 시험에 DUELDX_STATS_URL 이 없을 때) 못 받으면 null.
    /// </summary>
    internal static async Task<List<Mine>?> LoadMine()
    {
        string url = Url;
        if (url.Length == 0) return null;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var reply = await http.GetAsync($"{url.TrimEnd('/')}/v1/bugs/mine?install={Uri.EscapeDataString(BattleStats.InstallId())}");
            if (!reply.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await reply.Content.ReadAsStringAsync());
            var list = new List<Mine>();
            foreach (var b in doc.RootElement.GetProperty("bugs").EnumerateArray())
            {
                string Str(string key) => b.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                list.Add(new Mine(b.GetProperty("id").GetInt64(), Str("created_at"), Str("version"), Str("text"), Str("status"),
                    Str("reply") is { Length: > 0 } r ? r : null));
            }
            return list;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or IOException)
        {
            System.Diagnostics.Debug.WriteLine($"[Bug] mine {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>줄을 한 번 훑어 보낸다 — 남은 것 없이 다 보냈으면 true.</summary>
    private static async Task<bool> UploadQueue(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var files = new DirectoryInfo(QueueFolder).GetFiles("*.json").OrderBy(f => f.Name).ToList();
            foreach (var old in files.SkipLast(30)) old.Delete();   // 오래 못 보낸 것이 한없이 쌓이지 않게 새 것 30 개만 둔다
            bool all = true;
            foreach (var file in files.TakeLast(30))
            {
                using var content = new StringContent(await File.ReadAllTextAsync(file.FullName), Encoding.UTF8, "application/json");
                using var reply = await http.PostAsync(url.TrimEnd('/') + "/v1/bug", content);
                int code = (int)reply.StatusCode;
                // 받는 쪽이 「못 쓸 글」이라 하면(4xx) 다시 보내도 같다 — 지운다. 너무 잦다(429) · 받는 쪽 고장(5xx)은 다음에 다시.
                if (reply.IsSuccessStatusCode || code is >= 400 and < 500 and not 429) file.Delete();
                if (code is 429 or >= 500) { all = false; break; }
            }
            return all;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"[Bug] {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>게임이 저절로 붙이는 것 — 받는 곳의 <c>bug_reports.context</c> 에 JSON 으로 들어간다.</summary>
    internal Dictionary<string, object?> Context()
    {
        bool battle = host._battleLoaded && !host.TitleScr._titleOpen;
        var c = new Dictionary<string, object?>
        {
            ["game"] = GameWindow.AppVersion,
            ["os"] = $"{Environment.OSVersion.VersionString}{(Environment.Is64BitOperatingSystem ? " x64" : "")}",
            ["platform"] = PlatformInfo.Current.Kind,
            ["screen"] = PlatformInfo.Current.Screen,
            ["where"] = host.SceneTagText() ?? (host.Part1TitleScr._open ? "P1 타이틀" : host.TitleScr._titleOpen ? "타이틀" : "?"),
            ["part"] = host.Part1TitleScr._open || battle && host._scene.IsPart1 ? 1 : 2,
            ["battle"] = battle ? host._scene.Id : null,
            ["battleTitle"] = battle ? host._scene.Title : null,
            ["turn"] = battle ? host.Btl._turnNo : null,
            ["field"] = host.Fld._field?.Id,
            ["chapter"] = host.Mos._mosesChp?.Id,
            ["part1Chapter"] = host.Part1.ChapterId >= 0 ? host.Part1.ChapterId : null,
            ["difficulty"] = host.Btl._difficulty,
            ["mods"] = host.TuningScr.EnabledMods(),
            ["res"] = $"{host._viewW}x{host._viewH}",
            ["fullscreen"] = host._fullscreen,
            ["hiResUi"] = host._hiResUi,
            ["part1Only"] = OriginalGameSetup.Part1Only,
            ["part2Dir"] = BattleStats.DirName(OriginalGame.Root),
            ["part1Dir"] = BattleStats.DirName(Part1Game.Root),
        };
        // 컷신 · 이야기 장면(F12 로 어디서나 연다, 버그 리포트 #47 요청) — 어느 장면 · 지금 대사 · 건너뛰는 중인지.
        if (Cutscene() is { } cut) c["cutscene"] = cut;
        // 소리 상태 — 「소리가 안 난다」 제보를 가르려고(버그 리포트 #47): 걸린 곡 · 논리 크기 · 멈춤 · 장치를 다시 연 수.
        c["audio"] = new Dictionary<string, object?>
        {
            ["bgm"] = host._musicId,
            ["gain"] = Math.Round(host._musicGain, 2),
            ["paused"] = host._musicPaused,
            ["silenced"] = host.MusicSilenced,
            ["bgmOn"] = host.Sys._bgmOn,
            ["bgmVolume"] = host.Sys._bgmVolume,
            ["seVolume"] = host.Sys._seVolume,
            ["p1TalkVoice"] = host.TuningScr._talkVoiceVolume,
            ["p1TurnVoice"] = host.TuningScr._voiceVolume,
            ["focus"] = Math.Round(host._mixer.MusicFocus, 2),
            ["deviceResets"] = host._mixer.DeviceResets,
            ["underruns"] = host._mixer.Underruns,
            ["queue"] = host._mixer.QueueLength,
        };
        if (host._loadError.Length > 0) c["loadError"] = Scrub(host._loadError);
        if (CrashLogTail() is { } crash) { c["crashLogAt"] = crash.At; c["crashLog"] = crash.Tail; }
        return c;
    }

    /// <summary>컷신 · 이야기 장면 정보 — 기술 영상 · 파트1 필드(이야기 장면) · 파트2 필드. 아니면 null.</summary>
    private Dictionary<string, object?>? Cutscene()
    {
        if (host.Cut.Playing) return new() { ["kind"] = "기술 영상" };
        var shell = host.Part1TitleScr;
        if (shell._open && shell.Field is { _open: true, _field: { } field } screen)
        {
            var script = screen.Script;
            return new()
            {
                ["kind"] = "파트1 이야기 장면",
                ["field"] = field.Id,
                ["background"] = field.Background,
                ["place"] = script.Place is ( >= 0, >= 0) p ? $"사건 {p.Event} · 줄 {p.Line}" : null,
                ["talk"] = script.Talk is { } t ? Clip($"{t.Speaker}: {t.Text}") : null,
                ["choice"] = script.Choice?.Text is { } q ? Clip(q) : null,
            };
        }
        if (host.Fld._field is { } f) return new() { ["kind"] = "이야기 장면", ["field"] = f.Id };
        if (host.Mos._mosesOpen && host.Mos._mosesChp is { } chp) return new() { ["kind"] = "모세스 장면", ["chapter"] = chp.Id };
        return null;

        static string Clip(string s) { s = s.Replace('\n', ' ').Trim(); return s.Length > 120 ? s[..120] + "…" : s; }
    }

    /// <summary>오류 기록(<see cref="CrashLogPath"/>)의 끝 — 마지막 200 줄 · 20KB 까지. 없으면 null.</summary>
    internal static (string At, string Tail)? CrashLogTail()
    {
        try
        {
            var info = new FileInfo(CrashLogPath);
            if (!info.Exists || info.Length == 0) return null;
            using var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long start = Math.Max(0, stream.Length - LogTailBytes);
            stream.Seek(start, SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string text = reader.ReadToEnd();
            if (start > 0 && text.IndexOf('\n') is var nl and >= 0) text = text[(nl + 1)..];   // 잘린 첫 줄은 버린다
            var lines = text.Split('\n');
            if (lines.Length > LogTailLines) text = string.Join('\n', lines[^LogTailLines..]);
            text = Scrub(text);
            if (Encoding.UTF8.GetByteCount(text) > LogTailBytes) text = text[^(LogTailBytes / 3)..];   // 경로를 바꿔 늘어난 만큼
            return (info.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ"), text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>개인 정보를 지운다 — 사용자 폴더 · 임시 폴더 · 저장 폴더 경로와 사용자 이름을 자리 이름으로 바꾼다.</summary>
    internal static string Scrub(string text)
    {
        static string Trim(string p) => Path.TrimEndingDirectorySeparator(p);
        foreach (var (path, label) in new[]
                 {
                     (Trim(UserDataFolder.Path), "%DUELDX%"), (Trim(Path.GetTempPath()), "%TEMP%"),
                     (Trim(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "%USERPROFILE%"),
                 })
            if (path.Length > 3) text = text.Replace(path, label, StringComparison.OrdinalIgnoreCase);
        string user = Environment.UserName;
        if (user.Length >= 3) text = text.Replace(user, "<user>", StringComparison.OrdinalIgnoreCase);
        return text;
    }

    /// <summary>창 아래에 보이는 요약 — 무엇을 같이 보내는지.</summary>
    internal static string Summary(Dictionary<string, object?> c)
    {
        var lines = new List<string>
        {
            $"게임 {c["game"]} · {c["os"]} · {c["platform"]} · 화면 {c["res"]}{(c["fullscreen"] is true ? " 전체화면" : "")}",
            $"지금 자리: {c["where"]} · 파트{c["part"]} · 난이도 {c["difficulty"]}",
        };
        if (c["mods"] is List<string> { Count: > 0 } mods) lines.Add("켠 모드: " + string.Join(", ", mods));
        if (c.TryGetValue("cutscene", out var cutscene) && cutscene is Dictionary<string, object?> cut)
            lines.Add("장면: " + string.Join(" · ", cut.Where(kv => kv.Value != null).Select(kv => kv.Key == "kind" ? $"{kv.Value}" : $"{kv.Key} {kv.Value}")));
        if (c.TryGetValue("loadError", out var err)) lines.Add($"읽기 오류: {err}");
        if (c.TryGetValue("crashLogAt", out var at)) lines.Add($"오류 기록(dueldx_crash.log)의 끝 — {at} 에 적힌 것");
        lines.Add("이름 · 폴더 경로는 보내지 않습니다(세이브 · 스크린샷은 아래에서 고른 것만). 설치마다 하나인 무작위 번호만 같이 갑니다.");
        lines.Add("F12 로 컷신 · 이야기 장면 중에도 이 창을 엽니다.");
        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>버그 리포트 글 쓰는 창 — 여러 줄 글 칸 · 같이 보내는 것 요약 · 보내기 / 취소.</summary>
internal static class BugReportDialog
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    /// <summary>창을 띄워 글을 받는다 — 취소하거나 비워 두면 null.</summary>
    /// <param name="saveLabel">붙일 수 있는 마지막 세이브(이름 · 시각). 없으면 null — 체크 칸을 안 둔다.</param>
    /// <param name="attachSave">「마지막 세이브 파일 함께 보내기」를 골랐는지.</param>
    /// <param name="shotLabel">찍어 둔 스크린샷(크기 · 용량). 못 찍었으면 null — 체크 칸을 안 둔다.</param>
    /// <param name="attachShot">「스크린샷 함께 보내기」를 골랐는지.</param>
    internal static string? Ask(System.Windows.Forms.IWin32Window owner, string summary, string? saveLabel, string? shotLabel, out bool attachSave, out bool attachShot)
    {
        attachSave = attachShot = false;
        // 4K 처럼 배율이 큰 화면에서 글이 잘렸다(v1.0.44 · 45) — 칸 높이를 정하지 않고 글 크기에 맞춰 늘어나는 배치(TableLayoutPanel · AutoSize)로,
        // 글꼴은 창 DPI 의 점(px)으로 정해 모든 칸이 같은 크기 글을 쓴다. 폭과 글 칸 높이만 DPI 로 키운다.
        float k = Math.Max(1f, GetDpiForWindow(owner.Handle) / 96f);
        int S(int v) => (int)Math.Round(v * k);
        using var font = new Font("Malgun Gothic", 12f * k, GraphicsUnit.Pixel);
        int width = S(540);
        using var form = new System.Windows.Forms.Form
        {
            Text = "버그 리포트", FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog,
            StartPosition = System.Windows.Forms.FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            Font = font, AutoScaleMode = System.Windows.Forms.AutoScaleMode.None,
            AutoSize = true, AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink, Padding = new System.Windows.Forms.Padding(S(12)),
        };
        var layout = new System.Windows.Forms.TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink };
        var head = new System.Windows.Forms.Label
        {
            AutoSize = true, MaximumSize = new Size(width, 0), Margin = new System.Windows.Forms.Padding(0, 0, 0, S(6)),
            Text = "어떤 일이 있었는지 적어 주세요 — 무엇을 하다가(어느 전투 · 어떤 기술), 무엇이 보였고, 원래는 어땠어야 하는지.",
        };
        var box = new System.Windows.Forms.TextBox
        {
            Width = width, Height = S(220), Multiline = true, AcceptsReturn = true, AcceptsTab = false, Margin = new System.Windows.Forms.Padding(0),
            ScrollBars = System.Windows.Forms.ScrollBars.Vertical, MaxLength = BugReport.MaxText, WordWrap = true,
        };
        var count = new System.Windows.Forms.Label { AutoSize = true, Text = $"0 / {BugReport.MaxText}", ForeColor = Color.DimGray, Margin = new System.Windows.Forms.Padding(0, S(4), 0, S(6)) };
        var info = new System.Windows.Forms.TextBox
        {
            Width = width, Height = S(110), Multiline = true, ReadOnly = true, TabStop = false, Margin = new System.Windows.Forms.Padding(0),
            ScrollBars = System.Windows.Forms.ScrollBars.Vertical, Text = "같이 보내는 것:" + Environment.NewLine + summary,
            BackColor = System.Drawing.SystemColors.Control, ForeColor = Color.DimGray,
        };
        var send = new System.Windows.Forms.Button { Text = "보내기", AutoSize = true, MinimumSize = new Size(S(96), 0), Enabled = false, DialogResult = System.Windows.Forms.DialogResult.OK };
        var cancel = new System.Windows.Forms.Button { Text = "취소", AutoSize = true, MinimumSize = new Size(S(96), 0), DialogResult = System.Windows.Forms.DialogResult.Cancel };
        var hint = new System.Windows.Forms.Label { AutoSize = true, Text = "Ctrl+Enter 로도 보냅니다", ForeColor = Color.DimGray, Anchor = System.Windows.Forms.AnchorStyles.Left };
        // 내 리포트 — 이 PC 에서 보낸 리포트의 상태 · 답을 본다(MyBugReportsDialog).
        var mine = new System.Windows.Forms.Button { Text = "내 리포트", AutoSize = true, MinimumSize = new Size(S(96), 0), Margin = new System.Windows.Forms.Padding(0, S(3), S(10), S(3)) };
        mine.Click += (_, _) => MyBugReportsDialog.Show(form);
        // 아래 줄 — 왼쪽 내 리포트 · 안내, 오른쪽 보내기 · 취소
        var bottom = new System.Windows.Forms.TableLayoutPanel { ColumnCount = 4, AutoSize = true, Width = width, Margin = new System.Windows.Forms.Padding(0, S(10), 0, 0) };
        bottom.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
        bottom.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
        bottom.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
        bottom.Controls.Add(mine, 0, 0);
        bottom.Controls.Add(hint, 1, 0);
        bottom.Controls.Add(send, 2, 0);
        bottom.Controls.Add(cancel, 3, 0);
        bottom.Dock = System.Windows.Forms.DockStyle.Fill;
        box.TextChanged += (_, _) =>
        {
            count.Text = $"{box.TextLength} / {BugReport.MaxText}";
            send.Enabled = box.Text.Trim().Length > 0;
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == System.Windows.Forms.Keys.Enter && send.Enabled) { e.SuppressKeyPress = true; form.DialogResult = System.Windows.Forms.DialogResult.OK; }
        };
        // 마지막 세이브 붙이기 — 멈춤 · 진행 막힘처럼 그 판 상태에서만 나는 일은 세이브가 있어야 재현된다(버그 리포트 #118). 기본으로 고른다.
        var save = saveLabel == null ? null : new System.Windows.Forms.CheckBox
        {
            AutoSize = true, Checked = true, Margin = new System.Windows.Forms.Padding(0, S(8), 0, 0),
            Text = $"마지막 세이브 파일 함께 보내기 ({saveLabel})",
        };
        // 스크린샷 — 리포트 창을 열기 직전의 게임 화면. 글로 적기 어려운 화면 문제(잘림 · 겹침)를 보게(버그 리포트 #163 요청). 기본으로 고른다.
        var shot = shotLabel == null ? null : new System.Windows.Forms.CheckBox
        {
            AutoSize = true, Checked = true, Margin = new System.Windows.Forms.Padding(0, S(8), 0, 0),
            Text = $"지금 게임 화면 스크린샷 함께 보내기 ({shotLabel})",
        };
        var controls = new List<System.Windows.Forms.Control> { head, box, count, info };
        if (save != null) controls.Add(save);
        if (shot != null) controls.Add(shot);
        controls.Add(bottom);
        layout.Controls.AddRange([.. controls]);
        form.Controls.Add(layout);
        form.CancelButton = cancel;
        form.Shown += (_, _) => box.Focus();
        if (form.ShowDialog(owner) != System.Windows.Forms.DialogResult.OK) return null;
        attachSave = save?.Checked == true;
        attachShot = shot?.Checked == true;
        string text = box.Text.Trim();
        return text.Length > 0 ? text : null;
    }
}
