using System.Text.Json;
using DuelDx.Native;

namespace DuelDx;

/// <summary>
/// 플레이 시간 — 게임을 켜 두고 손을 댄 시간을 파트1 · 파트2 로 나눠 초로 센다. 따로 보내지 않고 전투 통계(<see cref="BattleStats"/>)가 갈 때 얹는다.
/// </summary>
/// <remarks>
/// 키 · 마우스 · 패드를 <see cref="IdleSeconds"/> 초 넘게 안 대면 세지 않는다(켜 두고 자리를 비운 것 — 용의기사2 와 같은 기준).
/// 게임 속도와 상관없는 실제 시간이고 전투 밖(이벤트 · 모세스 · 메뉴)도 센다. 못 실은 시간은 <c>play-time.json</c> 에 남아 다음 전투에 실린다.
/// 「통계 보내기」를 껐거나 보낼 수 없는 판이면 세지도 적지도 않는다. 설치 번호는 안 보낸다 — 그날 처음 보내는지(first)만 붙여 받는 쪽이 이용자 수를 센다.
/// </remarks>
internal sealed class PlayClock(GameWindow host)
{
    internal const double IdleSeconds = 180;
    private const double SaveEvery = 60;

    /// <summary>파일의 꼴 — 아직 안 실은 초(파트1 · 파트2)와 마지막으로 실은 날(이 PC 의 날짜).</summary>
    internal sealed record Saved(double P1, double P2, string LastDay);

    /// <summary>전투 통계에 얹는 꼴.</summary>
    internal sealed record Share(int p1, int p2, bool first);

    internal static string FilePath => UserDataFolder.File("play-time.json");

    private double _p1, _p2, _last = -1, _touchedAt, _savedAt;
    private string _lastDay = "";
    private bool _loaded;
    private IntPtr _mouseAt = -1;

    private static string Today => DateTime.Now.ToString("yyyy-MM-dd");

    /// <summary>창 메시지가 손댄 것인가 — 마우스 이동은 자리가 바뀐 것만(Windows 는 가만히 있어도 이동을 보낼 때가 있다).</summary>
    internal void OnMessage(uint msg, IntPtr lParam)
    {
        if (msg == Win32.WM_MOUSEMOVE)
        {
            if (lParam == _mouseAt) return;
            _mouseAt = lParam;
        }
        else if (msg is not (Win32.WM_KEYDOWN or Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN or Win32.WM_MOUSEWHEEL)) return;
        Touch();
    }

    internal void Touch() => _touchedAt = host._realTime;

    /// <summary>주 루프가 틀마다 — <paramref name="real"/> 은 실제 시각(초). 오래 멈췄던 틀(창 끌기 · 절전)은 1초까지만.</summary>
    internal void Tick(double real)
    {
        double dt = _last < 0 ? 0 : Math.Clamp(real - _last, 0, 1);
        _last = real;
        if (!host.Stats.CanUpload || real - _touchedAt > IdleSeconds) return;
        Load();
        if (host.Part1TitleScr._open || host._battleLoaded && host._scene.IsPart1) _p1 += dt; else _p2 += dt;
        if (real - _savedAt >= SaveEvery) { _savedAt = real; Save(); }
    }

    /// <summary>아직 안 실은 시간 — 보낼 줄에 다 적은 뒤 <see cref="Clear"/> 를 부른다.</summary>
    internal Share Pending()
    {
        Load();
        return new Share((int)_p1, (int)_p2, _lastDay != Today);
    }

    /// <summary>실은 만큼 뺀다 — 1초가 안 되는 끝은 남긴다.</summary>
    internal void Clear(Share sent)
    {
        (_p1, _p2, _lastDay) = (_p1 - sent.p1, _p2 - sent.p2, Today);
        Save();
    }

    private void Load()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath)) is { } s)
                (_p1, _p2, _lastDay) = (_p1 + Math.Max(0, s.P1), _p2 + Math.Max(0, s.P2), s.LastDay ?? "");
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { /* 못 읽으면 처음부터 */ }
    }

    /// <summary>1분마다와 게임을 끌 때 적는다.</summary>
    internal void Save()
    {
        if (!_loaded || !host.Stats.CanUpload) return;
        try
        {
            Directory.CreateDirectory(UserDataFolder.Path);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new Saved(_p1, _p2, _lastDay)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* 못 적어도 게임은 그대로 간다 */ }
    }
}
