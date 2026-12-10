using System.Collections.Frozen;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeepCrypt.Ui;

public static class Sprites
{
    public const int Size = 10;

    public static readonly FrozenDictionary<string, BitmapSource> All = Load();

    public static BitmapSource? Get(string name, int frame = 0) =>
        frame == 1 && All.TryGetValue(name + ".2", out var second) ? second
        : All.TryGetValue(name, out var bmp) ? bmp
        : null;

    private static FrozenDictionary<string, BitmapSource> Load()
    {
        using var stream = typeof(Sprites).Assembly.GetManifestResourceStream("sprites.txt")
            ?? throw new InvalidOperationException("sprites.txt is not embedded in the assembly.");
        using var reader = new StreamReader(stream);

        var result = new Dictionary<string, BitmapSource>();
        string? name = null;
        List<string> rows = [];

        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.StartsWith('#')) continue;

            if (line.StartsWith("sprite"))
            {
                Flush();
                name = line[7..].Trim();
            }
            else if (line.Length > 0 && name is not null)
            {
                rows.Add(line);
            }
        }

        Flush();
        return result.ToFrozenDictionary();

        // LOCAL FUNCTION: declared after the code that uses it, and it can read and write
        // the surrounding method's variables (name, rows, result).
        void Flush()
        {
            if (name is not null) result[name] = Build(name, rows);
            rows = [];
        }
    }

    private static BitmapSource Build(string name, List<string> rows)
    {
        if (rows.Count != Size || rows.Any(r => r.Length != Size))
            throw new InvalidDataException($"Sprite '{name}' must be {Size} rows of {Size} characters.");

        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var argb = Palette(rows[y][x]);
                var i = (y * Size + 4) * 4;
                pixels[i] = (byte)argb;
                pixels[i + 1] = (byte)(argb >> 8);
                pixels[i + 2] = (byte)(argb >> 16);
                pixels[i + 3] = (byte)(argb >> 24);
            }
        }

        var bmp = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Bgra32, null, pixels, Size * 4);
        bmp.Freeze();
        return bmp;
    }

    private static uint Palette(char c) => c switch
    {
        'k' => 0xFF141419,
        'w' => 0xFFF0F0F0,
        's' => 0xFFAAAFB9,
        'd' => 0xFF50555F,
        'r' => 0xFFD23232,
        'g' => 0xFF5AC850,
        'e' => 0xFF287832,
        'b' => 0xFF325AC8,
        'c' => 0xFF5ADCF0,
        'y' => 0xFFFAD232,
        'o' => 0xFFE6821E,
        'n' => 0xFF825532,
        'p' => 0xFF9646BE,
        'l' => 0xFFF0C8A0,
        '.' => 0x00000000,
        _ => throw new InvalidDataException($"Unknown palette letter '{c}'"),
    };
}