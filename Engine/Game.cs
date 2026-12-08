namespace DeepCrypt.Engine;

public class Game
{
    public const int MaxDepth = 5;
    public const int FovRadius = 8;

    private readonly Rng _rng;

    public Dungeon Map { get; } = new();
    public Player Player { get; } = new();
    public List<Monster> Monsters { get; private set; } = [];
    public List<Item> Items { get; private set; } = [];

    public int Seed { get; }
    public int Depth { get; private set; }
    public int Turns { get; private set; }
    public bool Over { get; private set; }
    public bool Won { get; private set; }
    public string KilledBy { get; private set; } = "";

    public event Action<string>? Message;
    public event Action<Pos, int, bool>? Damaged;

    public Game(int seed, SaveData? save = null)
    {
        
    }

    public SaveData ToSave() => new(
        Seed, Depth, Turns,
        Player.Hp, Player.MaxHp, Player.Attack, Player.Defense,
        Player.Level, Player.Xp, Player.Gold,
        [..Player.Inventory]);

    public Monster? MonsterAt(Pos p) => Monsters.Find(m => m.Pos == p);
    public Item? ItemAt(Pos p) => Items.Find(i => i.Pos == p);

    private void Say(string text) => Message?.Invoke(text);

    // ---------- level generation -----------
    
    private void StartLevel(int depth)
    {
        Depth = depth;

        var lr = new Rng(unchecked(Seed * 31 + depth * 7919));
        Map.Generate(lr);
        Monsters = [];
        Items = [];
        Player.Pos = Map.Rooms[0].Center;

        var roomCount = Map.Rooms.Count;
        
        for (var i = 0; i < 3 + depth * 2; i++)
            Monsters.Add(new Monster(PickMonster(lr), RandomFloor(lr, 1, roomCount)));
        
        if (depth == MaxDepth)
             Monsters.Add(new Monster(MonsterKind.Dragon, RandomFloor(lr, roomCount - 1, roomCount)));

        for (var i = 0; i < 3 + lr.Range(0, 3); i++)
        {
            var kind = PickItem(lr);
            var amount = kind == ItemKind.Gold ? depth * 5 + lr.Range(1, 10) : 1;
            Items.Add(new Item(kind, RandomFloor(lr, 0, roomCount), amount));
        }

        for (int i = 0; i < 3; i++)
            Map[RandomFloor(lr, 1, roomCount)] = Tile.Trap;

        Map.UpdateFov(Player.Pos, FovRadius);
        Say($"You arrive on depth {depth} of {MaxDepth}.");
    }

    private MonsterKind PickMonster(Rng r)
    {
        var candidates = Enum.GetValues<MonsterKind>()
            .Where(k => k != MonsterKind.Dragon && k.Def.MinDepth <= Depth)
            .ToArray();
        return r.Pick(candidates);
    }

    private ItemKind PickItem(Rng r)
    {
        var pool = Enum.GetValues<ItemKind>().Where(k => k.Def.MinDepth <= Depth).ToArray();
        var roll = r.Range(0, pool.Sum(k => k.Def.Weight));

        foreach (var kind in pool)
        {
            if (roll < kind.Def.Weight) return kind;
            roll -= kind.Def.Weight;
        }

        return ItemKind.Gold;
    }

    private Pos RandomFloor(Rng r, int firstRoom, int lastRoom)
    {
        for (var tries = 0; tries < 200; tries++)
        {
            var room = Map.Rooms[r.Range(firstRoom, lastRoom)];
            var p = new Pos(room.X + r.Range(0, room.W), room.Y + r.Range(0, room.H));

            if (Map[p] == Tile.Floor && MonsterAt(p) is null && ItemAt(p) is null && p != Player.Pos)
                return p;
        }

        return Map.Rooms[firstRoom].Center;
    }

    // ----------- player actions -------------
    
    public bool MovePlayer(int dx, int dy)
    {
        if (Over) return false;

        var to = Player.Pos + new Pos(dx, dy);
        if (!Map.IsWalkable(to)) return false;

        if (MonsterAt(to) is { } target)
        {
            Fight(Player, target);
        }
        else
        {
            Player.Pos = to;
            OnPlayerEnter();
        }
        
        EndTurn();
        return true;
    }

    public void Wait()
    {
        if (!Over) EndTurn();
    }

    public bool Descend()
    {
        if (Over || Map[Player.Pos] != Tile.Stairs)
        {
            Say("There are no stairs here.");
            return false;
        }

        if (Depth == MaxDepth)
        {
            (Won, Over) = (true, true);
            Say("You climb out of the dungeon, victorious!");
        }
        else
        {
            StartLevel(Depth + 1);
        }

        return true;
    }

    public bool UseItem(int idx)
    {
        if (Over || idx < 0 || idx >= Player.Inventory.Count) return false;

        switch (Player.Inventory[idx])
        {
            case ItemKind.HealingPotion when Player.Hp >= Player.MaxHp:
                Say("You are already at full health.");
                return false;
            
            case ItemKind.HealingPotion:
                Player.Hp = Math.Min(Player.MaxHp, Player.Hp + 15);
                Say("You drink the potion and feel better.");
                break;
            
            case ItemKind.Sword:
                Player.Attack += 2;
                Say($"You wield the sword. Attack is now {Player.Attack}.");
                break;
            
            case ItemKind.Shield :
                Player.Defense++;
                Say($"You strap on the shield. Defense is now {Player.Defense}.");
                break;
            
            case ItemKind.TeleportScroll:
                Player.Pos = RandomFloor(_rng, 0, Map.Rooms.Count);
                Say("The scroll crumbles and the world lurches...");
                break;
            
            default:
                return false;
        }

        Player.Inventory.RemoveAt(idx);
        EndTurn();
        return true;
    }
    
    // ---------- internals ------------

    private void OnPlayerEnter()
    {
        if (ItemAt(Player.Pos) is { } item)
        {
            if (item.Kind == ItemKind.Gold)
            {
                Player.AddGold(item.Amount);
                Items.Remove(item);
                Say($"You pick up {item.Amount} gold.");
            }
            else if (Player.Inventory.Count < Player.PackSize)
            {
                Player.Inventory.Add(item.Kind);
                Items.Remove(item);
                Say($"You pick up a {item.Kind.Def.Name}");
            }
            else
            {
                Say("You pack is full.");
            }
        }

        switch (Map[Player.Pos])
        {
            case Tile.Trap:
                var damage = _rng.Range(3, 7);
                Map[Player.Pos] = Tile.TrapRevealed;
                Say($"A hidden trap hits you for {damage}!");
                Hurt(Player, damage, "a trap");
                break;
            
            case Tile.Stairs:
                Say("There are stairs down here. Press Enter to descend.");
                break;
        }
    }

    private void Fight(Entity attacker, Entity defender)
    {
        var byPlayer = attacker is Player;
        var damage = attacker.Attack + _rng.Range(0, 3) - defender.Defense;

        if (damage <= 0)
        {
            Say(byPlayer ? $"You miss the {defender.Name}." : $"The {attacker.Name} misses you.");
            return;
        }

        Say(byPlayer ? $"You hit the {defender.Name} for {damage}." : $"The {attacker.Name} hits you for {damage}.");
        Hurt(defender, damage, attacker.Name);
    }

    private void Hurt(Entity victim, int damage, string source)
    {
        Damaged?.Invoke(victim.Pos, damage, victim is Player);
        victim.Hp -= damage;
        if (victim.IsAlive) return;

        switch (victim)
        {
            case Monster m:
                Monsters.Remove(m);
                Say($"The {m.Name} dies.");
                Player.GainXp(m.XpValue);
                if (m.Kind == MonsterKind.Dragon) Items.Add(new Item(ItemKind.Gold, m.Pos, 100));
                break;
            
            default:
                Over = true;
                KilledBy = source;
                Say("You die...");
                break;
        }
    }

    private void EndTurn()
    {
        if (Over) return;

        Turns++;
        if (Turns % 10 == 0 && Player.Hp < Player.MaxHp) Player.Hp++;

        Map.UpdateFov(Player.Pos, FovRadius);
        MonsterAct();
    }

    private void MonsterAct()
    {
        var toPlayer = new Flood(Map, Player.Pos);

        foreach (var m in Monsters.ToArray())
        {
            if (Over) return;
            if (!m.IsAlive) continue;

            if (Map.IsVisible(m.Pos)) m.Alerted = true;
            if (!m.Alerted) continue;

            var here = toPlayer[m.Pos];
            if (here == 1)
            {
                Fight(m, Player);
                continue;
            }

            var best = m.Pos;
            var bestDist = here;
            foreach (var n in Map.Neighbours(m.Pos))
            {
                var d = toPlayer[n];
                if (d >= bestDist || MonsterAt(n) is not null || n == Player.Pos) continue;
                (best, bestDist) = (n, d);
            }

            m.Pos = best;
        }
    }
}