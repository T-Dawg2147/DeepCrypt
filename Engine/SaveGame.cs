using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeepCrypt.Engine;

public sealed record SaveData(
    int Seed,
    int Depth,
    int Turns,
    int Hp,
    int MaxHp,
    int Attack,
    int Defense,
    int Level,
    int Xp,
    int Gold, 
    int Arrows,
    ItemKind[] Inventory,
    RunStats? Stats = null);

// SOURCE-GENERATED JSON. The compiler writes the serialisation code for SaveData at
// build time, so there is no runtime reflection (faster, and trimming/AOT friendly).
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(SaveData))]
[JsonSerializable(typeof(List<HighScoreEntry>))]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(ProfileData))]
internal sealed partial class SaveJsonContext : JsonSerializerContext;

public static class SaveGame
{
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCrypt", "save.json");

    public static void Write(string path, Game game)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(game.ToSave(), SaveJsonContext.Default.SaveData));
    }

    public static SaveData? Read(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), SaveJsonContext.Default.SaveData);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }
}