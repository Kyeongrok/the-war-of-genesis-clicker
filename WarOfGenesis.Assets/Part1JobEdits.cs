using System.Text.Json;

namespace WarOfGenesis.Assets;

/// <summary>
/// 사용자가 직업 에디터에서 고친 파트1 직업 어빌리티(버그 리포트 #201) — 고친 직업만 어빌리티 목록을 통째로 갈아 끼운다.
/// 무기를 다루는 것도 어빌리티(<see cref="Part1Weapon.Kind.Mastery"/>)라 이 목록 하나로 기술과 무기 갈래를 다 고친다.
/// </summary>
public static class Part1JobEdits
{
    private static Dictionary<int, (int Ability, int Level)[]> _edits = [];

    /// <summary>고치기 앞의 표 — 원본 <c>Job.dat</c> + 리메이크가 더한 것(<see cref="Part1JobAdditions"/>).</summary>
    public static IReadOnlyList<Part1Job> Base => _base is { Count: > 0 } b ? b : _base = Part1JobAdditions.Apply(Part1Job.ParseAll(Part1Game.Read("Dats", "Job.dat")));
    private static IReadOnlyList<Part1Job>? _base;

    public static IReadOnlyList<Part1Job> Apply(IReadOnlyList<Part1Job> jobs) =>
        _edits.Count == 0 ? jobs : [.. jobs.Select(j => _edits.TryGetValue(j.Id, out var list) ? j with { Abilities = list } : j)];

    public static bool IsEdited(int job) => _edits.ContainsKey(job);

    /// <summary>
    /// 그 어빌리티를 올릴 수 있는 끝 — 어느 직업이든 가르치는 가장 높은 레벨(아무도 안 가르치면 1). 그 위 레벨은 기술 자료가 없을 수 있다.
    /// </summary>
    public static int MaxLevel(int ability) =>
        Math.Max(1, Base.SelectMany(j => j.Abilities).Where(a => a.Ability == ability).Select(a => a.Level).DefaultIfEmpty(1).Max());

    /// <summary>그 직업이 그 어빌리티를 그 레벨까지 가르치게 한다 — 0 이면 뺀다. 처음과 같아지면 고친 것에서 지운다. 표를 다시 읽게 한다.</summary>
    public static void Set(int job, int ability, int level)
    {
        if (Part1Job.ById(Base, job) is not { } original) return;
        var list = (_edits.GetValueOrDefault(job) ?? original.Abilities).ToList();
        int at = list.FindIndex(a => a.Ability == ability);
        level = Math.Clamp(level, 0, MaxLevel(ability));
        if (level == 0) { if (at >= 0) list.RemoveAt(at); }
        else if (at >= 0) list[at] = (ability, level);
        else list.Add((ability, level));
        if (list.OrderBy(a => a.Ability).SequenceEqual(original.Abilities.OrderBy(a => a.Ability))) _edits.Remove(job);
        else _edits[job] = [.. list];
        Part1Tables.ForgetJobs();
    }

    public static void Reset(int job)
    {
        if (_edits.Remove(job)) Part1Tables.ForgetJobs();
    }

    public static string ToJson() => JsonSerializer.Serialize(
        _edits.OrderBy(e => e.Key).ToDictionary(e => e.Key.ToString(), e => e.Value.Select(a => new[] { a.Ability, a.Level }).ToArray()),
        new JsonSerializerOptions { WriteIndented = true });

    /// <summary>적어 둔 것을 읽는다 — 꼴이 틀린 칸은 버린다. 깨진 글이면 <see cref="JsonException"/>.</summary>
    public static void Load(string json)
    {
        var raw = JsonSerializer.Deserialize<Dictionary<string, int[][]>>(json) ?? [];
        var edits = new Dictionary<int, (int, int)[]>();
        foreach (var (key, list) in raw)
            if (int.TryParse(key, out int job) && list != null)
                edits[job] = [.. list.Where(a => a is { Length: 2 } && a[0] is > 0 and < 200 && a[1] is > 0 and < 100).Select(a => (a[0], a[1])).DistinctBy(a => a.Item1)];
        _edits = edits;
        Part1Tables.ForgetJobs();
    }
}
