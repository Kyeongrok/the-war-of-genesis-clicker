using System.IO;
using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>
/// 사용자 차례 목소리 — 내 PC 의 <c>%APPDATA%\DuelDx\turn-voices\&lt;인물 이름&gt;\*.wav</c> 를 그 이름의 인물 차례에 낸다(사용자 요청 menu-144).
/// 원본 · 리메이크의 차례 목소리보다 먼저다. 여럿이면 차례마다 하나씩 고르되 바로 앞의 것은 피한다. 내 폴더에 없으면 게임에 실린 것(<c>assets/turn-voices</c>)을 낸다.
/// 실린 것은 git 에 없고 릴리즈 빌드가 <c>assets-voices-1</c> 릴리즈의 zip 을 풀어 싣는다 — 빼려면 그 릴리즈를 지운다.
/// </summary>
/// <remarks>
/// 같은 사람이 판마다 다른 Chr 번호로 나와 번호가 아니라 <b>이름</b>으로 찾는다. WAV 는 PCM(8 · 16비트)만. 크기는 원본 차례 목소리에 맞춘 뒤(<see cref="VoiceLevel"/>) <see cref="Boost"/> 만큼 키운다.
/// 폴더는 인물마다 처음 부를 때 한 번 읽는다 — 파일을 바꾸면 게임을 다시 켠다.
/// </remarks>
internal sealed class UserTurnVoice(GameWindow host)
{
    /// <summary>원본 차례 목소리보다 +6 dB — 맞춘 크기로는 너무 작다(사용자 요청 menu-147).</summary>
    private const float Boost = 2f;

    private static string Folder => UserDataFolder.File("turn-voices");

    private readonly Dictionary<string, List<(string File, PcmSound Pcm, float Level)>> _byName = [];
    private readonly Dictionary<string, int> _last = [];
    private readonly Random _rng = new();

    /// <summary>그 인물의 사용자 목소리를 낸다 — 없으면 false(부른 쪽이 원래 목소리를 낸다).</summary>
    internal bool Play(UnitState u, int tag, float volume)
    {
        if (u.Data is not { } c || host._db?.T(c.NameId).Trim() is not { Length: > 0 } name) return false;
        if (!_byName.TryGetValue(name, out var clips)) _byName[name] = clips = Load(name);
        if (clips.Count == 0) return false;
        int pick = _rng.Next(clips.Count);
        if (clips.Count > 1 && _last.TryGetValue(name, out int before) && pick == before) pick = (pick + 1) % clips.Count;
        _last[name] = pick;
        var (file, pcm, level) = clips[pick];
        host.PlayUserVoice(pcm, level * volume, tag, $"{name} / {file}");
        return true;
    }

    private static List<(string, PcmSound, float)> Load(string name)
    {
        var clips = new List<(string, PcmSound, float)>();
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return clips;
        string folder = Path.Combine(Folder, name);
        if (!Directory.Exists(folder)) folder = Path.Combine(AssetsFolder.Shipped() ?? "", "turn-voices", name);
        if (!Directory.Exists(folder)) return clips;
        foreach (string path in Directory.EnumerateFiles(folder, "*.wav").Order())
            try
            {
                var pcm = WaveSound.Parse(File.ReadAllBytes(path));
                if (pcm.Samples.Length > 0) clips.Add((Path.GetFileName(path), pcm, VoiceLevel.GainFor(pcm) * Boost));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException) { }   // 못 푸는 파일은 건너뛴다
        return clips;
    }
}
