namespace DeepCrypt.Engine;

// Our own xorshift32 generator: System.Random's sequences are not guaranteed to stay the
// same between .NET versions, but this gives the same dungeon for the same seed forever.
public sealed class Rng
{
    private uint _state;

    public Rng(int seed)
    {
        _state = unchecked((uint)seed * 2654435761u + 0x9E3779B9u);
        if (_state == 0) _state = 1;
        for (int i = 0; i < 4; i++) Next();
    }

    public uint Next()
    {
        var x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return _state = x;
    }

    public int Range(int min, int max) =>
        max <= min ? min : min + (int)(Next() % (uint)(max - min));

    public bool Chance(int percent) => Range(0, 100) < percent;

    public T Pick<T>(IReadOnlyList<T> items) => items[Range(0, items.Count)];
}