using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace WarOfGenesis.Assets;

/// <summary>
/// 편집기로 고친 자료 — 업데이트가 덮지 않게 지키고(<see cref="OriginalAssets.LayOutShipped"/>), 묶어 내보내고 가져온다(버그 리포트 #145).
/// </summary>
/// <remarks>
/// 지키는 것은 <c>assets/data/</c> 밑의 JSON 전부(스킬 · 직업 · 아이템 · 군단 · 인물 편집 · 파트1 기술 · 모션 편집 …)다.
/// 판마다 실은 파일의 해시를 <c>assets/.shipped-hashes.json</c> 에 적어, 지금 파일이 그것과 다르면 사용자가 고친 것으로 본다 —
/// 편집기가 새로 만든 파일(실은 적이 없는 것)도 고친 것이다.
/// </remarks>
public static class UserEdits
{
    public const string HashFile = ".shipped-hashes.json";

    /// <summary>세이브 폴더(<c>%APPDATA%\DuelDx</c>, <c>DUELDX_SAVEDIR</c> 로 옮기면 따라간다).</summary>
    private static string UserRoot => Path.GetDirectoryName(OriginalAssets.LocalFolder)!;

    /// <summary>예전 판에서 올라오며 덮기 전에 베낀 것 — <c>edit-backups\날짜-시각\data\…</c>.</summary>
    public static string BackupRoot => Path.Combine(UserRoot, "edit-backups");

    /// <summary>고친 파일을 지키느라 못 깐 새 판 파일 — <c>edit-updates\data\…</c>(견주어 보고 손으로 옮길 수 있게).</summary>
    public static string NewShippedFolder => Path.Combine(UserRoot, "edit-updates");

    /// <summary>이번에 켤 때 지킨 파일(<c>data/skills/0012.json</c> 꼴).</summary>
    public static List<string> Kept { get; } = [];

    /// <summary>이번에 켤 때 베껴 두고 새 판으로 덮은 파일 — 해시 기록이 없던 예전 판에서 올라올 때만.</summary>
    public static List<string> BackedUp { get; } = [];

    /// <summary>베낀 곳(이번 것) — 없으면 null.</summary>
    public static string? BackupFolder { get; internal set; }

    /// <summary>지키는 자리인가 — <c>data/</c> 밑 JSON.</summary>
    public static bool IsEditable(string rel) =>
        rel.StartsWith("data/", StringComparison.OrdinalIgnoreCase) && rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    /// <summary>지난번에 실은 파일의 해시 — 기록이 없으면(예전 판 · 저장소) null.</summary>
    public static Dictionary<string, string>? LoadHashes(string assetsRoot)
    {
        string path = Path.Combine(assetsRoot, HashFile);
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public static void SaveHashes(string assetsRoot, Dictionary<string, string> hashes) =>
        File.WriteAllText(Path.Combine(assetsRoot, HashFile), JsonSerializer.Serialize(hashes, new JsonSerializerOptions { WriteIndented = true }));

    /// <summary>
    /// 고친 자료 — <paramref name="assetsRoot"/>(<c>AssetsFolder.Find("data")</c> 의 윗 폴더) 밑 <c>data/</c> JSON 가운데 실은 것과 다르거나 새로 만든 것.
    /// 해시 기록이 없으면(저장소에서 돌릴 때) null.
    /// </summary>
    public static List<string>? Changed(string assetsRoot)
    {
        if (LoadHashes(assetsRoot) is not { } shipped) return null;
        string data = Path.Combine(assetsRoot, "data");
        var list = new List<string>();
        if (!Directory.Exists(data)) return list;
        foreach (string file in Directory.EnumerateFiles(data, "*.json", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(assetsRoot, file).Replace(Path.DirectorySeparatorChar, '/');
            if (!shipped.TryGetValue(rel, out var hash) || hash != Hash(file)) list.Add(rel);
        }
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    /// <summary>고친 자료를 zip 하나로 — 안의 자리는 <c>data/skills/0012.json</c> 꼴 그대로.</summary>
    public static void Export(string assetsRoot, IEnumerable<string> rels, string zipPath)
    {
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (string rel in rels)
            zip.CreateEntryFromFile(Path.Combine(assetsRoot, rel.Replace('/', Path.DirectorySeparatorChar)), rel, CompressionLevel.Optimal);
    }

    /// <summary>zip 안의 받을 수 있는 파일(<c>data/</c> 밑 JSON, 위로 거슬러 가는 자리 없음).</summary>
    public static List<string> ImportEntries(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        return [.. zip.Entries.Select(e => e.FullName.Replace('\\', '/')).Where(Safe)];
    }

    private static bool Safe(string rel) =>
        IsEditable(rel) && !rel.Split('/').Any(p => p is "" or "." or "..") && !Path.IsPathRooted(rel) && !rel.Contains(':');

    /// <summary>zip 의 고친 자료를 <paramref name="assetsRoot"/> 에 푼다(같은 이름은 덮는다) — 푼 수.</summary>
    public static int Import(string assetsRoot, string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        int n = 0;
        foreach (var entry in zip.Entries)
        {
            string rel = entry.FullName.Replace('\\', '/');
            if (!Safe(rel)) continue;
            string to = Path.Combine(assetsRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            entry.ExtractToFile(to, overwrite: true);
            n++;
        }
        return n;
    }
}
