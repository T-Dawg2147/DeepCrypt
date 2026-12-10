namespace DeepCrypt.Engine;

// A bot that plays the game. It powers the --selftest mode and the unit tests, so the
// whole engine can be verified without a keyboard or a window.
public static class Bot
{
    public static void Step(Game g)
    {
        var p = g.Player;

        if (g.ShopOpen)
        {
            // Potions first, then arrows; Buy() simply fails once the gold runs out.
            foreach (var offer in new[] { 0, 4 })
                while (g.Buy(offer)) { }
            g.LeaveShop();
            return;
        }

        if (p.Hp * 3 < p.MaxHp && TryUse(g, ItemKind.HealingPotion)) return;
        if (TryUse(g, ItemKind.Sword) || TryUse(g, ItemKind.Shield)) return;

        foreach (var d in Dirs.All)
        {
            if (g.MonsterAt(p.Pos + d) is not null)
            {
                g.MovePlayer(d.X, d.Y);
                return;
            }
        }

        if (p.Arrows > 0 && g.FireAtNearest()) return;

        if (g.Map[p.Pos] == Tile.Stairs)
        {
            g.Descend();
            return;
        }

        var toStairs = new Flood(g.Map, g.Map.Stairs);
        Pos? best = null;
        var bestDist = toStairs[p.Pos];
        foreach (var n in g.Map.Neighbours(p.Pos))
        {
            if (toStairs[n] >= bestDist) continue;
            bestDist = toStairs[n];
            best = n - p.Pos;
        }

        if (best is { } step) g.MovePlayer(step.X, step.Y);
        else g.Wait();
    }

    private static bool TryUse(Game g, ItemKind kind)
    {
        var index = g.Player.Inventory.IndexOf(kind);
        return index >= 0 && g.UseItem(index);
    }
}