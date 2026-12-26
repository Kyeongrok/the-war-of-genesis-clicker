using System.IO;
using System.Text.Json;

namespace DuelDx;

/// <summary>창토체스 기록 — 본편 세이브 슬롯과 따로 <c>autochess.json</c>. 가장 멀리 간 라운드와 깬 횟수만 적는다.</summary>
internal sealed class ChessSave
{
    public int BestRound { get; set; }
    public int Clears { get; set; }
    public int BestLife { get; set; }

    private static string FilePath => UserDataFolder.File("autochess.json");

    internal static ChessSave Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<ChessSave>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    internal void Record(ChessGame g)
    {
        BestRound = Math.Max(BestRound, g.Round);
        if (g.Won) { Clears++; BestLife = Math.Max(BestLife, g.Life); }
        try
        {
            Directory.CreateDirectory(UserDataFolder.Path);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
