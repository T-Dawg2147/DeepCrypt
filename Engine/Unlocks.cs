using System.Security.Cryptography;
using System.Text.Json;

namespace DeepCrypt.Engine;

public enum Unlock { IronSkin, DeepQuiver, ThickSkin, KeenEyes, Scavenger, Vampirism, Blink, SecondWind,Shockwave, }

public enum RunEnd { Died, Extracted, Escaped }

public sealed record UnlockDef(string Name, string Description, int Cost, bool IsActive, int Cooldown = 0);

public static class UnlockCatalog
{
    public static IReadOnlyList<Unlock> All { get; } = Enum.GetValues<Unlock>();

    private static UnlockDef Lookup(Unlock u) => u switch
    {
        Unlock.IronSkin => new("Iron Skin", "+1 defense every run", 40, false),
        Unlock.DeepQuiver => new("Deep Quiver", "start with 10 extra arrows", 50, false),
        Unlock.ThickSkin => new("Thick Skin", "+10 max HP every run", 60, false),
        Unlock.KeenEyes => new("Keen Eyes", "see 2 cells further in the crypt", 70, false),
        Unlock.Scavenger => new("Scavanger", "monsters drio 50% more gold", 80, false),
        Unlock.Vampirism => new("Vampirism", "heal 1 HP for every kill", 100, false),
        Unlock.Blink => new("Blink", "ACTIVE: teleport (cooldown 40 turns)", 60, true, 40),
        Unlock.SecondWind => new("Second Wind", "ACTIVE: heal 40% of max HP (cooldown 60)", 90, true, 60),
        Unlock.Shockwave => new("Shockwave", "ACTIVE: 6 damage to adjacent foes (cooldown 25)", 120, true, 25),
        _ => throw new ArgumentOutOfRangeException(nameof(u))
    };

    extension(Unlock u)
    {
        public UnlockDef Def => Lookup(u);
    }
}

public sealed record ProfileData
{
    public int Bank { get; init; }
    public Unlock[] Unlocked { get; init; } = [];
    public int Runs { get; init; }
    public int BestDepth { get; init; }
    public int Escapes { get; init; }

    public bool Has(Unlock u) => Unlocked.Contains(u);
    public bool CanBuy(Unlock u) => !Has(u) && Bank >= u.Def.Cost;

    public ProfileData Buy(Unlock u) =>
        CanBuy(u) ? this with { Bank = Bank - u.Def.Cost, Unlocked = [.. Unlocked, u] } : this;

    public static int Payout(int gold, RunEnd end) => end == RunEnd.Died ? gold / 2 : gold;

    public ProfileData EndRun(int gold, RunEnd end, int depth) => this with
    {
        Bank = Bank + Payout(gold, end),
        Runs = Runs + 1,
        BestDepth = Math.Max(BestDepth, depth),
        Escapes = Escapes + (end == RunEnd.Escaped ? 1 : 0),
    };

    public IReadOnlySet<Unlock> Perks() => Unlocked.ToHashSet();
}

public enum LoadStatus { New, Ok, Damaged }

/// <summary>
/// Stores the profile in an ENCRYPTED file. AES-GCM both hides the contents and detects any
/// change: flip one bit and decryption fails. The key loves inside the game, so this stops
/// casual editing, not a determined reverse-engineer.
/// </summary>
public static class ProfileStore
{
    private static readonly byte[] Magic = "DCUI"u8.ToArray();
    private static readonly byte[] Key = SHA256.HashData("DeepCrypt/unlocks/v1/heathmoor-vault"u8);

    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCrypt", "unlocks.dat");

    public static byte[] Encrypt(ProfileData profile)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(profile, SaveJsonContext.Default.ProfileData);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var tag = new byte[TagSize];
        var cipher = new byte[plain.Length];

        using var aes = new AesGcm(Key, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag, Magic);
        return [.. Magic, .. nonce, .. tag, .. cipher];
    }

    public static ProfileData? Decrypt(byte[] file)
    {
        if (file.Length < 4 + NonceSize + TagSize || !file.AsSpan(0, 4).SequenceEqual(Magic)) return null;

        var nonce = file.AsSpan(4 + NonceSize);
        var tag = file.AsSpan(4 + NonceSize, TagSize);
        var cipher = file.AsSpan(4 + NonceSize + TagSize);
        var plain = new byte[cipher.Length];

        try
        {
            using var aes = new AesGcm(Key, TagSize);
            aes.Decrypt(nonce, cipher, tag, plain, Magic);
            var profile = JsonSerializer.Deserialize(plain, SaveJsonContext.Default.ProfileData);
            return profile is null ? null : profile with { Bank = Math.Max(0, profile.Bank) };
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            return null;
        }
    }

    public static (ProfileData Data, LoadStatus Status) Load(string path)
    {
        if (!File.Exists(path)) return (new ProfileData(), LoadStatus.New);

        try
        {
            if (Decrypt(File.ReadAllBytes(path)) is { } profile) return (profile, LoadStatus.Ok);

            File.Move(path, path + ".bad", overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) {  }

        return (new ProfileData(), LoadStatus.Damaged);
    }

    public static void Save(string path, ProfileData profile)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Encrypt(profile));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) {  }
    }
}
