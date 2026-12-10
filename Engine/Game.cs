namespace DeepCrypt.Engine;

// One thing the merchant sells: either an item for the pack (Kind) or arrows (Arrows > 0).
public sealed record ShopOffer(string Name, int Price, ItemKind? Kind, int Arrows);

public sealed class Game
{
    public const int MaxDepth = 5;
    public const int CheckpointEvery = 5;
    public const int FovRadius = 8;
    public const int TownViewRadius = 40;   // the town is lit: you can see all of it
    public const int ShootRange = 7;

    public static IReadOnlyList<ShopOffer> Stock { get; } =
    [
        new("healing potion", 15, ItemKind.HealingPotion, 0),
        new("sword", 30, ItemKind.Sword, 0),
        new("shield", 30, ItemKind.Shield, 0),
        new("teleport scroll", 20, ItemKind.TeleportScroll, 0),
        new("5 arrows", 10, null, 5),
    ];

    private readonly Rng _rng;

    public Dungeon Map { get; } = new();
    public Player Player { get; } = new();
    public List<Monster> Monsters { get; private set; } = [];
    public List<Item> Items { get; private set; } = [];
    public RunStats Stats { get; private set; } = new();

    public int Seed { get; }
    public int Depth { get; private set; }   // 0 = the town
    public int Turns { get; private set; }
    public bool Over { get; private set; }
    public bool Won { get; private set; }
    public bool ShopOpen { get; private set; }
    public string KilledBy { get; private set; } = "";

    public bool InTown => Depth == 0;
    public bool Extracted { get; private set; }
    public IReadOnlySet<Unlock> Perks { get; }

    public bool CanReturnToTown => ShopOpen && !InTown && Depth % CheckpointEvery == 0 && Depth < MaxDepth;

    private readonly Dictionary<Unlock, int> _cooldowns = [];
    private int ViewRadius => InTown ? TownViewRadius : FovRadius + (Perks.Contains(Unlock.KeenEyes) ? 2 : 0);

    // Gold you ever collected counts, so spending it at the shop never lowers your score.
    public int Score => Stats.GoldCollected * 2 + Stats.Kills * 10 + Depth * 100 + (Won ? 1000 : 0);

    // The engine knows nothing about any UI: it just raises events.
    public event Action<string>? Message;
    // position, amount, and whether the victim was the player
    public event Action<Pos, int, bool>? Damaged;
    // from, to: an arrow was fired (by the player OR by an archer)
    public event Action<Pos, Pos>? Shot;
    public event Action<GameSound>? Sound;
    // the player used the notice board in town
    public event Action? BoardOpened;
    public event Action? VaultOpened;

    public Game(int seed, SaveData? save = null, bool startInTown = false, IReadOnlySet<Unlock>? perks = null)
    {
        Seed = seed;
        Perks = perks ?? new HashSet<Unlock>();
        Player.LeveledUp += level =>
        {
            Say($"You reach level {level}! You feel stronger.");
            Play(GameSound.LevelUp);
        };

        if (save is null)
        {
            if (Perks.Contains(Unlock.IronSkin)) Player.Defense++;
            if (Perks.Contains(Unlock.ThickSkin))
            {
                Player.MaxHp += 10;
                Player.Hp = Player.MaxHp;
            }

            if (Perks.Contains(Unlock.DeepQuiver)) Player.AddArrows(10);
            
            _rng = new Rng(unchecked(seed * 31 + 7));
            StartArea(startInTown ? 0 : 1);
        }
        else
        {
            // Levels are regenerated from the seed, so a save only needs the numbers.
            Player.Restore(save);
            Turns = save.Turns;
            Stats = save.Stats is null ? new RunStats() : save.Stats with { };
            _rng = new Rng(unchecked(seed + save.Turns));
            StartArea(save.Depth);
        }
    }

    public SaveData ToSave() => new(
        Seed, Depth, Turns,
        Player.Hp, Player.MaxHp, Player.Attack, Player.Defense,
        Player.Level, Player.Xp, Player.Gold, Player.Arrows,
        [.. Player.Inventory],   // spread: copies the list into a new array
        Stats with { });         // `with { }` makes a copy of the record

    public Monster? MonsterAt(Pos p) => Monsters.Find(m => m.Pos == p);
    public Item? ItemAt(Pos p) => Items.Find(i => i.Pos == p);

    private void Say(string text) => Message?.Invoke(text);
    private void Play(GameSound sound) => Sound?.Invoke(sound);

    private void GainGold(int amount)
    {
        Player.AddGold(amount);
        Stats.GoldCollected += amount;
    }

    // ---------- level generation ----------

    private void StartArea(int depth)
    {
        if (depth == 0) StartTown();
        else StartLevel(depth);
    }

    private void StartTown()
    {
        Depth = 0;
        Map.GenerateTown();
        Monsters = [];
        Items = [];
        Player.Pos = Dungeon.TownStart;
        Map.UpdateFov(Player.Pos, ViewRadius);
        Say("You stand in Hearthmoor. Visit the merchant and the notice board, then take the stairs east into the crypt.");
    }

    private void StartLevel(int depth)
    {
        Depth = depth;

        // Each level has its own RNG derived from the game seed, so it is reproducible.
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
            var amount = kind switch
            {
                ItemKind.Gold => depth * 5 + lr.Range(1, 10),
                ItemKind.Arrows => lr.Range(2, 6),
                _ => 1,
            };
            Items.Add(new Item(kind, RandomFloor(lr, 0, roomCount), amount));
        }

        for (var i = 0; i < 3; i++)
            Map[RandomFloor(lr, 1, roomCount)] = Tile.Trap;

        Map.UpdateFov(Player.Pos, ViewRadius);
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

    // A free floor cell in rooms [firstRoom, lastRoom).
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

    // ---------- player actions ----------

    public bool MovePlayer(int dx, int dy)
    {
        if (Over || ShopOpen) return false;

        var to = Player.Pos + new Pos(dx, dy);
        if (!Map.IsWalkable(to)) return false;

        if (MonsterAt(to) is { } target)   // property pattern: "is a non-null Monster"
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
        if (!Over && !ShopOpen) EndTurn();
    }

    // In the crypt, the stairs open the merchant and the next level starts when you leave.
    // In town, Enter uses whatever you are standing on: stairs, stall or board.
    public bool Descend()
    {
        if (Over || ShopOpen) return false;

        var tile = Map[Player.Pos];

        if (InTown)
        {
            switch (tile)
            {
                case Tile.Stairs:
                    Play(GameSound.Stairs);
                    StartLevel(1);
                    return true;
                case Tile.Shop:
                    OpenShop();
                    return true;
                case Tile.Board:
                    OpenBoard();
                    return true;
                case Tile.Vault:
                    OpenVault();
                    return true;
                default:
                    Say("Nothing to use here. The stairs to the crypt are to the east.");
                    Play(GameSound.Denied);
                    return false;
            }
        }

        if (tile != Tile.Stairs)
        {
            Say("There are no stairs here.");
            Play(GameSound.Denied);
            return false;
        }

        if (Depth == MaxDepth)
        {
            (Won, Over) = (true, true);
            Say("You climb out of the dungeon, victorious!");
            Play(GameSound.LevelUp);
        }
        else
        {
            OpenShop(Depth % CheckpointEvery == 0
                ? "A merchant waits by the stairs. Press T to go home safely, or Enter to keep descending."
                : "A merchant waits by the stairs. Spend your gold, then press Enter.");
            Play(GameSound.Stairs);
        }
        return true;
    }

    public bool ReturnToTown()
    {
        if (!CanReturnToTown) return false;
        ShopOpen = false;
        Extracted = true;
        Over = true;
        Say("You climb back to Heathmoor with you treasure.");
        Play(GameSound.Stairs);
        return true;
    }

    private void OpenShop(string message = "The merchant spreads out his wares.")
    {
        ShopOpen = true;
        Say(message);
        Play(GameSound.Buy);
    }

    private void OpenBoard()
    {
        Say("The notice board lists the bravest souls to enter the crypt.");
        BoardOpened?.Invoke();
    }
    
    private void OpenVault()
    {
        Say("The vault keeper nods. Your banked gold buys permanent upgrades!");
        VaultOpened?.Invoke();
    }

    public bool Buy(int index)
    {
        if (!ShopOpen || index < 0 || index >= Stock.Count) return false;
        var offer = Stock[index];

        if (offer.Kind is not null && Player.Inventory.Count >= Player.PackSize)
        {
            Say("Your pack is full.");
            Play(GameSound.Denied);
            return false;
        }

        if (!Player.SpendGold(offer.Price))
        {
            Say($"You cannot afford the {offer.Name}.");
            Play(GameSound.Denied);
            return false;
        }

        if (offer.Kind is { } kind) Player.Inventory.Add(kind);
        else Player.AddArrows(offer.Arrows);

        Say($"You buy {offer.Name} for {offer.Price} gold.");
        Play(GameSound.Buy);
        return true;
    }

    // In the crypt, leaving the shop carries you down to the next level. In town it just closes.
    public void LeaveShop()
    {
        if (!ShopOpen) return;
        ShopOpen = false;
        if (!InTown) StartLevel(Depth + 1);
    }

    // ---------- ranged attacks ----------

    public bool FireAt(Pos target)
    {
        if (Over || ShopOpen) return false;

        if (MonsterAt(target) is not { } monster)
        {
            Say("There is nothing to shoot there.");
            Play(GameSound.Denied);
            return false;
        }

        if (Player.Pos.DistanceTo(target) > ShootRange || !Map.HasLineOfSight(Player.Pos, target))
        {
            Say("You have no clear shot.");
            Play(GameSound.Denied);
            return false;
        }

        if (!Player.SpendArrow())
        {
            Say("You are out of arrows.");
            Play(GameSound.Denied);
            return false;
        }

        Stats.ArrowsShot++;
        Shot?.Invoke(Player.Pos, target);
        Play(GameSound.Shoot);

        // Armour still applies, but an arrow always does at least 1 damage.
        var damage = Math.Max(1, Player.Attack - 1 + _rng.Range(0, 3) - monster.Defense);
        Say($"Your arrow hits the {monster.Name} for {damage}.");
        monster.Alerted = true;
        Hurt(monster, damage, "you");

        EndTurn();
        return true;
    }

    public bool FireAtNearest()
    {
        var target = Monsters
            .Where(m => Player.Pos.DistanceTo(m.Pos) <= ShootRange && Map.HasLineOfSight(Player.Pos, m.Pos))
            .OrderBy(m => Player.Pos.DistanceTo(m.Pos))
            .FirstOrDefault();

        if (target is null)
        {
            Say("No target in range.");
            Play(GameSound.Denied);
            return false;
        }
        return FireAt(target.Pos);
    }
    
    // ------------ active abilities --------------

    public int CooldownLeft(Unlock u) => _cooldowns.GetValueOrDefault(u);

    public bool UseActive(Unlock u)
    {
        if (Over || ShopOpen || !u.Def.IsActive || !Perks.Contains(u)) return false;

        if (CooldownLeft(u) > 0)
        {
            Say($"{u.Def.Name} is not ready ({CooldownLeft(u)} turns).");
            Play(GameSound.Denied);
            return false;
        }

        switch (u)
        {
            case Unlock.Blink:
                Player.Pos = RandomFloor(_rng, 0, Map.Rooms.Count);
                Say("You blink across the room.");
                break;
            case Unlock.SecondWind:
                Player.Hp = Math.Min(Player.MaxHp, Player.Hp + Player.MaxHp * 2 / 5);
                Say("A second wind files your lungs");
                break;
            case Unlock.Shockwave:
                Say("A shockwave rolls out from you.");
                foreach (var m in Monsters.Where(m => m.Pos.DistanceTo(Player.Pos) <= 1).ToArray())
                    Hurt(m, 6, "you");
                break;
        }

        Play(GameSound.Pickup);
        _cooldowns[u] = u.Def.Cooldown;
        EndTurn();
        return true;
    }

    public bool UseItem(int index)
    {
        if (Over || ShopOpen || index < 0 || index >= Player.Inventory.Count) return false;

        switch (Player.Inventory[index])
        {
            case ItemKind.HealingPotion when Player.Hp >= Player.MaxHp:
                Say("You are already at full health.");
                Play(GameSound.Denied);
                return false;

            case ItemKind.HealingPotion:
                Player.Hp = Math.Min(Player.MaxHp, Player.Hp + 15);
                Say("You drink the potion and feel better.");
                break;

            case ItemKind.Sword:
                Player.Attack += 2;
                Say($"You wield the sword. Attack is now {Player.Attack}.");
                break;

            case ItemKind.Shield:
                Player.Defense++;
                Say($"You strap on the shield. Defense is now {Player.Defense}.");
                break;

            case ItemKind.TeleportScroll:
                Player.Pos = RandomFloor(_rng, 0, Map.Rooms.Count);
                Say("The scroll crumbles and the world lurches.");
                break;

            default:
                return false;
        }

        Play(GameSound.Pickup);
        Player.Inventory.RemoveAt(index);
        EndTurn();
        return true;
    }

    // ---------- internals ----------

    private void OnPlayerEnter()
    {
        if (ItemAt(Player.Pos) is { } item)
        {
            if (item.Kind == ItemKind.Gold)
            {
                GainGold(item.Amount);
                Items.Remove(item);
                Say($"You pick up {item.Amount} gold.");
                Play(GameSound.Pickup);
            }
            else if (item.Kind == ItemKind.Arrows)
            {
                Player.AddArrows(item.Amount);
                Items.Remove(item);
                Say($"You pick up {item.Amount} arrows.");
                Play(GameSound.Pickup);
            }
            else if (Player.Inventory.Count < Player.PackSize)
            {
                Player.Inventory.Add(item.Kind);
                Items.Remove(item);
                Say($"You pick up a {item.Kind.Def.Name}.");
                Play(GameSound.Pickup);
            }
            else
            {
                Say("Your pack is full.");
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

            case Tile.Shop:
                OpenShop();
                break;

            case Tile.Board:
                OpenBoard();
                break;
            
            case Tile.Vault:
                OpenVault();
                break;
        }
    }

    // `verb` only changes the message for monsters: "hits" for claws, "shoots" for arrows.
    private void Fight(Entity attacker, Entity defender, string verb = "hits")
    {
        var byPlayer = attacker is Player;
        var damage = attacker.Attack + _rng.Range(0, 3) - defender.Defense;

        if (damage <= 0)
        {
            Say(byPlayer ? $"You miss the {defender.Name}." : $"The {attacker.Name} misses you.");
            return;
        }

        Say(byPlayer ? $"You hit the {defender.Name} for {damage}." : $"The {attacker.Name} {verb} you for {damage}.");
        Hurt(defender, damage, attacker.Name);
    }

    private void Hurt(Entity victim, int damage, string source)
    {
        Damaged?.Invoke(victim.Pos, damage, victim is Player);
        Play(victim is Player ? GameSound.PlayerHurt : GameSound.Hit);

        if (victim is Player) Stats.DamageTaken += damage;
        else Stats.DamageDealt += damage;

        victim.Hp -= damage;
        if (victim.IsAlive) return;

        switch (victim)
        {
            case Monster m:
                Monsters.Remove(m);
                Stats.Kills++;
                Say($"The {m.Name} dies.");
                Player.GainXp(m.XpValue);

                // Monsters drop a little gold, which is what makes the merchant worth visiting.
                var loot = m.XpValue / 2;
                if (Perks.Contains(Unlock.Scavenger)) loot = loot * 3 / 2;
                if (loot > 0)
                {
                    GainGold(loot);
                    Say($"It drops {loot} gold.");
                }
                if (Perks.Contains(Unlock.Vampirism) && Player.Hp < Player.MaxHp) Player.Hp++;
                break;

            default:
                Over = true;
                KilledBy = source;
                Say("You die...");
                Play(GameSound.Death);
                break;
        }
    }

    private void EndTurn()
    {
        if (Over) return;

        Turns++;
        foreach (var key in _cooldowns.Keys.ToArray())
            if (_cooldowns[key] > 0) _cooldowns[key]--;

        Map.UpdateFov(Player.Pos, ViewRadius);
        MonstersAct();
    }

    private void MonstersAct()
    {
        var toPlayer = new Flood(Map, Player.Pos);

        foreach (var m in Monsters.ToArray())   // copy: monsters may die while we loop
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

            // Ranged monsters stand still and shoot whenever they have range and a clear line.
            if (m.Range > 0 && m.Pos.DistanceTo(Player.Pos) <= m.Range && Map.HasLineOfSight(m.Pos, Player.Pos))
            {
                Shot?.Invoke(m.Pos, Player.Pos);
                Play(GameSound.Shoot);
                Fight(m, Player, "shoots");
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