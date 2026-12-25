using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace WarOfGenesis.Assets;

/// <summary>
/// 게임에 실린 파트1 능력치 · 전투 배치 자료(<c>Part1RuleData.zip</c>, <c>tools/make_part1_rules.py</c>) — 인물 <c>.chr</c> · <c>Dats</c> 표 · 전투 <c>.btl</c>.
/// </summary>
/// <remarks>
/// 파트1 원본은 판마다 이 자료가 달라 같은 전투의 적 · HP 가 사람마다 달랐다(버그 리포트 #193 — 사이럽스 항구 0138 의 캡틴 스켈톤이 489 가 아니라
/// 제 자신을 태운 296, 해적 스켈톤 9 → 15). 그래서 규칙이 되는 자료는 사용자의 폴더 대신 이것을 쓴다(사용자 결정).
/// 그림 · 소리 · 맵 · 대사는 싣지 않고 늘 사용자의 원본 폴더에서 읽는다. <c>WAROFGENESIS_PART1_OWNDATA=1</c> 이면 전처럼 폴더의 자료를 쓴다(판끼리 견줄 때).
/// </remarks>
public static class Part1RuleData
{
    private static readonly Lazy<Dictionary<string, byte[]>> Files = new(Load);
    private static readonly Lazy<Dictionary<string, string>> Dialogues = new(() =>
        Files.Value.TryGetValue("dlg.txt", out var text)
            ? Encoding.ASCII.GetString(text).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ')).ToDictionary(p => p[0], p => p[1].Trim())
            : []);

    /// <summary>실린 파일 — 안 싣는 갈래거나 없으면 null.</summary>
    public static byte[]? Read(string folder, string name) => Files.Value.GetValueOrDefault($"{folder}/{name}".ToLowerInvariant());

    /// <summary>그 폴더의 실린 파일 이름들.</summary>
    public static IEnumerable<string> Names(string folder)
    {
        string head = folder.ToLowerInvariant() + "/";
        return Files.Value.Keys.Where(k => k.StartsWith(head, StringComparison.Ordinal)).Select(k => k[head.Length..]);
    }

    /// <summary>사용자의 대사 파일이 실린 전투 자료와 같은 판인가 — 사건은 대사를 줄 번호로 부르므로 다르면 사건을 바꿔 끼울 수 없다.</summary>
    public static bool SameDialogue(string name, byte[]? own) =>
        own == null || Dialogues.Value.TryGetValue(name.ToLowerInvariant(), out var hash) && hash == Convert.ToHexStringLower(SHA256.HashData(own));

    /// <summary>
    /// 실린 전투(<paramref name="ours"/>)와 사용자 폴더의 전투(<paramref name="own"/>) 가운데 쓸 것 — 대사가 같은 판이면 실린 것 그대로.
    /// 대사가 다르면 사건은 사용자 것을 두고 인물 배치만 실린 것으로 바꾼다. 사건이 인물을 레코드 차례(10000+N)나 Chr 로 부르므로,
    /// 인물 수가 다르거나 바뀌어 사라질 Chr 를 사건이 부르면 사용자 것을 그대로 쓴다.
    /// </summary>
    public static Part1Battle? Choose(Part1Battle? ours, Part1Battle? own, bool sameDialogue)
    {
        if (ours is null || own is null || sameDialogue) return ours ?? own;
        if (ours.Units.Count != own.Units.Count) return own;
        var gone = own.Units.SelectMany(Codes).Except(ours.Units.SelectMany(Codes)).ToHashSet();
        bool named = own.Events.SelectMany(e => e.Conditions.Concat(e.Actions)).Any(c => c.Args.Any(a => gone.Contains(a)));
        return named ? own : own with { Units = ours.Units };

        static IEnumerable<int> Codes(Part1BattleUnit u) => new[] { u.ChrCode, u.MountChr }.Where(c => c > 0);
    }

    private static Dictionary<string, byte[]> Load()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (Environment.GetEnvironmentVariable("WAROFGENESIS_PART1_OWNDATA") == "1") return files;
        using var stream = typeof(Part1RuleData).Assembly.GetManifestResourceStream("Part1RuleData.zip");
        if (stream == null) return files;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        foreach (var entry in zip.Entries)
        {
            using var from = entry.Open();
            using var to = new MemoryStream();
            from.CopyTo(to);
            files[entry.FullName] = to.ToArray();
        }
        return files;
    }
}
