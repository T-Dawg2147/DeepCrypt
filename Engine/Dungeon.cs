using System.Collections;

namespace DeepCrypt.Engine;

public enum Tile : byte { Wall, Floor, Stairs, Trap, TrapRevealed, Shop, Board, Vault }

[Flags]
public enum CellFlags : byte { None = 0, Visible = 1, Seen = 2 }

public sealed class Dungeon
{
    public const int Width = 60;
    public const int Height = 22;

    private readonly Tile[] _tiles = new Tile[Width * Height];
    private readonly CellFlags[] _flags = new CellFlags[Width * Height];

    public List<Room> Rooms { get; } = [];
    public Pos Stairs { get; private set; }

    public static bool InBounds(Pos p) => p.X is >= 0 and < Width && p.Y is >= 0 and < Height;

    private static int Index(Pos p) => p.Y * Width + p.X;

    public Tile this[Pos p]
    {
        get => InBounds(p) ? _tiles[Index(p)] : Tile.Wall;
        set { if (InBounds(p)) _tiles[Index(p)] = value; }
    }

    public bool IsWalkable(Pos p) => this[p] != Tile.Wall;
    public bool IsVisible(Pos p) => InBounds(p) && _flags[Index(p)].HasFlag(CellFlags.Visible);
    public bool IsSeen(Pos p) => InBounds(p) && _flags[Index(p)].HasFlag(CellFlags.Seen);

    public IEnumerable<Pos> Neighbours(Pos p)
    {
        foreach (var d in Dirs.All)
        {
            var n = p + d;
            if (IsWalkable(n)) yield return n;
        }
    }

    public static readonly Pos TownStart = new(15, 11);
    public static readonly Pos TownShop = new(22, 7);
    public static readonly Pos TownBoard = new(32, 7);
    public static readonly Pos TownVault = new(27, 14);
    public static readonly Pos TownStairs = new(46, 11);

    public void GenerateTown()
    {
        Array.Clear(_tiles);
        Array.Clear(_flags);
        Rooms.Clear();

        var plaza = new Room(10, 4, 40, 14);
        Rooms.Add(plaza);
        Carve(plaza);

        this[TownShop] = Tile.Shop;
        this[TownBoard] = Tile.Board;
        this[TownVault] = Tile.Vault;
        this[TownStairs] = Tile.Stairs;
        Stairs = TownStairs;
    }

    public void Generate(Rng rng)
    {
        do
        {
            Array.Clear(_tiles);
            Array.Clear(_flags);
            Rooms.Clear();

            for (var attempt = 0; attempt < 80 && Rooms.Count < 9; attempt++)
            {
                var w = rng.Range(4, 11);
                var h = rng.Range(3, 7);
                var room = new Room(rng.Range(1, Width - w - 1), rng.Range(1, Height - h - 1), w, h);

                if (Rooms.Any(room.Intersects)) continue;

                Carve(room);
                if (Rooms.Count > 0) Tunnel(Rooms[^1].Center, room.Center, rng);
                Rooms.Add(room);
            }
        } while (Rooms.Count < 4);

        Stairs = Rooms[^1].Center;
        this[Stairs] = Tile.Stairs;
    }

    private void Carve(Room r)
    {
        for (var y = r.Y; y < r.Y + r.H; y++)
        for (var x = r.X; x < r.X + r.W; x++)
            this[new Pos(x, y)] = Tile.Floor;
    }

    private void Tunnel(Pos a, Pos b, Rng rng)
    {
        var corner = rng.Chance(50) ? new Pos(b.X, a.Y) : new Pos(a.X, b.Y);
        Line(a, corner);
        Line(corner, b);
    }

    private void Line(Pos from, Pos to)
    {
        var step = new Pos(Math.Sign(to.X - from.X), Math.Sign(to.Y - from.Y));
        var p = from;
        while (true)
        {
            if (this[p] == Tile.Wall) this[p] = Tile.Floor;
            if (p == to) break;
            p += step;
        }
    }

    public void UpdateFov(Pos origin, int radius)
    {
        for (var i = 0; i < _flags.Length; i++) _flags[i] &= ~CellFlags.Visible;

        for (var y = origin.Y - radius; y <= origin.Y + radius; y++)
        {
            for (var x = origin.X - radius; x <= origin.X + radius; x++)
            {
                var p = new Pos(x, y);
                if (!InBounds(p)) continue;

                var (dx, dy) = (x - origin.X, y - origin.Y);
                if (dx * dx + dy * dy > radius * radius) continue;
                if (!HasLineOfSight(origin, p)) continue;

                _flags[Index(p)] |= CellFlags.Visible | CellFlags.Seen;
            }
        }
    }

    public bool HasLineOfSight(Pos a, Pos b)
    {
        int dx = Math.Abs(b.X - a.X), dy = Math.Abs(b.Y - a.Y);
        int sx = a.X < b.X ? 1 : -1, sy = a.Y < b.Y ? 1 : -1;
        var err = dx - dy;
        int x = a.X, y = a.Y;

        while (x != b.X || y != b.Y)
        {
            var e2 = 2 * err;
            if (e2 > -dy) { err -= dy; x += sx; }
            if (e2 < dx) { err += dx; y += sy; }
            if (x == b.X && y == b.Y) return true;
            if (this[new Pos(x, y)] == Tile.Wall) return false;
        }

        return true;
    }
}

public sealed class Flood
{
    public const int Unreachable = int.MaxValue;

    private readonly int[] _dist = new int[Dungeon.Width * Dungeon.Height];

    public Flood(Dungeon map, Pos from)
    {
        Array.Fill(_dist, Unreachable);
        _dist[Slot(from)] = 0;

        var queue = new Queue<Pos>();
        queue.Enqueue(from);

        while (queue.TryDequeue(out var current))
        {
            foreach (var n in map.Neighbours(current))
            {
                if (_dist[Slot(n)] != Unreachable) continue;
                _dist[Slot(n)] = _dist[Slot(current)] + 1;
                queue.Enqueue(n);
            }
        }
    }

    private static int Slot(Pos p) => p.Y * Dungeon.Width + p.X;

    public int this[Pos p] => Dungeon.InBounds(p) ? _dist[Slot(p)] : Unreachable;
}