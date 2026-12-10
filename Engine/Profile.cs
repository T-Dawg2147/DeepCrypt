using System.Text.Json;

namespace DeepCrypt.Engine;

public sealed record RunStats
{
    public int Kills { get; set; }
    public int DamageDealt { get; set; }
    public int DamageTaken { get; set; }
    public int ArrowsShot { get; set; }
    public int GoldCollected { get; set; }
}

public sealed record HighScoreEntry(string Date, int Score, int Depth, bool Won, int Kills, int Turns, string Cause);

public static class HighScores
{
    public const int MaxEntries = 10;

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCrypt", "scores.json");

    public static List<HighScoreEntry> Load(string path)
    {
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), SaveJsonContext.Default.ListHighScoreEntry) ?? [];
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return [];
        }
    }

    public static int Add(string path, HighScoreEntry entry)
    {
        var table = Load(path);
        table.Add(entry);

        var best = table.OrderByDescending(e => e.Score).Take(MaxEntries).ToList();

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(best, SaveJsonContext.Default.ListHighScoreEntry));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) {  }

        return best.FindIndex(e => ReferenceEquals(e, entry));
    }
}

public sealed record Settings(double Volume = 0.5, bool SoundOn = true)
{
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCrypt", "settings.json");

    public Settings Normalised() =>
        this with { Volume = double.IsNaN(Volume) ? 0.5 : Math.Clamp(Volume, 0.0, 1.0) };

    public static Settings Load(string path)
    {
        if (!File.Exists(path)) return new Settings();
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), SaveJsonContext.Default.Settings)?.Normalised()
                   ?? new Settings();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return new Settings();
        }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, SaveJsonContext.Default.Settings));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) {  }
    }
}