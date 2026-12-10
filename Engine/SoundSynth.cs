using System.Runtime.InteropServices;

namespace DeepCrypt.Engine;

public enum GameSound { Hit, PlayerHurt, Shoot, Pickup, LevelUp, Stairs, Buy, Death, Denied }

public static class SoundSynth
{
    public const int SampleRate = 22050;
    
    private enum Wave { Square, Triangle, Noise }

    private readonly record struct Note(Wave Wave, double From, double To, int Ms);

    private static Note[] Recipe(GameSound sound) => sound switch
    {
        GameSound.Hit => [new(Wave.Square, 0, 0, 50), new(Wave.Square, 100, 90, 70)],
        GameSound.PlayerHurt => [new(Wave.Square, 300, 80, 220)],
        GameSound.Shoot => [new(Wave.Triangle, 900, 300, 130)],
        GameSound.Pickup => [new(Wave.Square, 600, 900, 70), new(Wave.Square, 900, 1200, 70)],
        GameSound.LevelUp =>
        [
            new(Wave.Square, 400, 400, 90), new(Wave.Square, 500, 500, 90),
            new(Wave.Square, 600, 600, 90), new(Wave.Square, 800, 800, 220)
        ],
        GameSound.Stairs => [new(Wave.Triangle, 500, 200, 260)],
        GameSound.Buy => [new(Wave.Square, 400, 60, 700)],
        GameSound.Death => [new(Wave.Square, 400, 60, 700)],
        _ => [new(Wave.Square, 150, 110, 90)],
    };

    public static byte[] Render(GameSound sound)
    {
        var notes = Recipe(sound);
        var samples = new short[notes.Sum(n => n.Ms * SampleRate / 1000)];
        var noise = new Rng(1 + (int)sound);
        var index = 0;
        var phase = 0.0;

        foreach (var note in notes)
        {
            var count = note.Ms * SampleRate / 1000;
            for (var k = 0; k < count; k++)
            {
                var t = k / (double)count;
                phase += (note.From + (note.To - note.From) * t) / SampleRate;
                phase -= Math.Floor(phase);

                var value = note.Wave switch
                {
                    Wave.Square => phase < 0.5 ? 1.0 : -1.0,
                    Wave.Triangle => 4 * Math.Abs(phase - 0.5) - 1,
                    _ => noise.Next() / (double)uint.MaxValue * 2 - 1,
                };
                samples[index++] = (short)(value * (1 - t) * 0.35 * short.MaxValue);
            }
        }

        return ToWav(samples);
    }

    private static byte[] ToWav(short[] samples)
    {
        // MemoryMarshal.AsBytes views the short[] as raw bytes with no copying.
        // (WAV is little-endian, which matches every platform .NET runs WPF on.)
        ReadOnlySpan<byte> data = MemoryMarshal.AsBytes<short>(samples);

        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);           // u8 string literal: a ReadOnlySpan<byte> of UTF-8
        w.Write(36 + data.Length);         // size of everything after this field
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);                       // size of the fmt chunk
        w.Write((short)1);                 // 1 = uncompressed PCM
        w.Write((short)1);                 // mono
        w.Write(SampleRate);
        w.Write(SampleRate * 2);           // bytes per second
        w.Write((short)2);                 // bytes per sample frame
        w.Write((short)16);                // bits per sample
        w.Write("data"u8);
        w.Write(data.Length);
        w.Write(data);
        w.Flush();
        return stream.ToArray();
    }

    // Writes one .wav per sound into a folder and returns where each one went.
    public static Dictionary<GameSound, string> WriteAll(string directory)
    {
        Directory.CreateDirectory(directory);
        var files = new Dictionary<GameSound, string>();
        foreach (var sound in Enum.GetValues<GameSound>())
        {
            var path = Path.Combine(directory, $"{sound}.wav");
            File.WriteAllBytes(path, Render(sound));
            files[sound] = path;
        }

        return files;
    }
}