namespace DeepCrypt.Engine;

public abstract class Entity(string name, char glyph, Pos pos, int maxHp, int attack, int defense)
{
    public string Name { get; } = name;
    public char Glyph { get; } = glyph;
    public Pos Pos { get; set; } = pos;
    public int MaxHp { get; set; } = maxHp;
    public int Attack { get; set; } = attack;
    public int Defense { get; set; } = defense;
    
    // The 'field' keyword. It is the compiler-generated backing field, so
    // you can add logic to one accessor without declaring a private field by hand.
    // Here HP can never drop below zero.
    public int Hp { get; set => field = Math.Max(0, value); } = maxHp;

    public bool IsAlive => Hp > 0;
}

public sealed class Monster(MonsterKind kind, Pos pos)
    : Entity(kind.Def.Name, kind.Def.Glyph, pos, kind.Def.Hp, kind.Def.Attack, kind.Def.Defense)
{
    public MonsterKind Kind { get; } = kind;
    public int XpValue => Kind.Def.Xp;

    public bool Alerted { get; set; }
}

public sealed record Item(ItemKind Kind, Pos Pos, int Amount);

public sealed class Player() : Entity("you", '@', default, 30, 4, 1)
{
    public const int PackSize = 9;

    public int Level { get; private set; } = 1;
    public int Xp { get; private set; }
    public int Gold { get; private set; }
    public List<ItemKind> Inventory { get; } = [];

    public int XpNeeded => Level * 20;

    public event Action<int>? LeveledUp;

    public void AddGold(int amount) => Gold = checked(Gold + amount);

    public void GainXp(int amount)
    {
        Xp += amount;
        while (Xp >= XpNeeded)
        {
            Xp -= XpNeeded;
            Level++;
            MaxHp += 5;
            Hp = MaxHp;
            Attack++;
            LeveledUp?.Invoke(Level);
        }
    }

    public void Restore(SaveData d)
    {
        MaxHp = d.MaxHp;
        Hp = d.Hp;
        Attack = d.Attack;
        Defense = d.Defense;
        Level = d.Level;
        Xp = d.Xp;
        Gold = d.Gold;
        Inventory.Clear();
        Inventory.AddRange(d.Inventory);
    }
}