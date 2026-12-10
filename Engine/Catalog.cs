using System.Collections.Frozen;

namespace DeepCrypt.Engine;

public enum MonsterKind { Rat, Bat, Goblin, Archer, Skeleton, Orc, Troll, Dragon }

public enum ItemKind { HealingPotion, Sword, Shield, TeleportScroll, Gold, Arrows }

// Plain immutable records hold the game data. (The old versions hung this off enum
// members with attributes and reflection; a lookup table is simpler and much faster.)
public sealed record MonsterDef(string Name, char Glyph, int Hp, int Attack, int Defense, int Xp, int MinDepth, int Range = 0);

public sealed record ItemDef(string Name, char Glyph, int MinDepth, int Weight);

public static class Catalog
{
    // FrozenDictionary: built once, then optimised purely for fast reads.
    private static readonly FrozenDictionary<MonsterKind, MonsterDef> Monsters =
        new Dictionary<MonsterKind, MonsterDef>
        {
            [MonsterKind.Rat] = new("rat", 'r', 4, 2, 0, 3, 1),
            [MonsterKind.Bat] = new("bat", 'b', 3, 3, 0, 4, 1),
            [MonsterKind.Goblin] = new("goblin", 'g', 8, 3, 1, 6, 2),
            [MonsterKind.Archer] = new("archer", 'a', 6, 3, 0, 8, 2, 5),
            [MonsterKind.Skeleton] = new("skeleton", 's', 10, 4, 1, 9, 3),
            [MonsterKind.Orc] = new("orc", 'o', 14, 5, 2, 14, 3),
            [MonsterKind.Troll] = new("troll", 'T', 22, 7, 3, 25, 4),
            [MonsterKind.Dragon] = new("dragon", 'D', 40, 8, 3, 100, 99),
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<ItemKind, ItemDef> Items =
        new Dictionary<ItemKind, ItemDef>
        {
            [ItemKind.HealingPotion] = new("healing potion", '!', 1, 10),
            [ItemKind.Sword] = new("sword", '/', 1, 3),
            [ItemKind.Shield] = new("shield", ']', 1, 3),
            [ItemKind.TeleportScroll] = new("teleport scroll", '?', 2, 3),
            [ItemKind.Gold] = new("gold", '$', 1, 8),
            [ItemKind.Arrows] = new("arrows", '}', 1, 5),
        }.ToFrozenDictionary();

    // NICHE (C# 14): EXTENSION BLOCKS. Unlike classic extension methods, a block can add
    // extension PROPERTIES. Anywhere in the code, `MonsterKind.Orc.Def` now works as if
    // Def were a real member of the enum, even though enums can't have members.
    extension(MonsterKind kind)
    {
        public MonsterDef Def => Monsters[kind];
    }

    extension(ItemKind kind)
    {
        public ItemDef Def => Items[kind];

        // The sprite name is derived from the display name: "healing potion" -> healing_potion.
        public string SpriteName => Items[kind].Name.Replace(' ', '_');
    }
}