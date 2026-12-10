using System.Windows.Media;
using DeepCrypt.Engine;

namespace DeepCrypt.Ui;

// Plays the synthesised sound effects through WPF's MediaPlayer
public sealed class AudioPlayer
{
    private readonly Dictionary<GameSound, MediaPlayer> _players = [];
    private double _volume;

    public bool Enabled { get; set; }

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = value;
            foreach (var player in _players.Values) player.Volume = value;
        }
    }

    public AudioPlayer(Settings settings)
    {

        Enabled = settings.SoundOn;
        _volume = settings.Volume;
        
        try
        {
            var folder = Path.Combine(Path.GetTempPath(), "DeepCrypt", "sfx");

            foreach (var (sound, path) in SoundSynth.WriteAll(folder))
            {
                var player = new MediaPlayer { Volume = 0.5 };
                player.Open(new Uri(path));
                _players[sound] = player;
            }
        }
        catch (Exception)
        {
            Enabled = false;    // No audio support or no write access: the game stays silent
        }
    }

    public void Play(GameSound sound)
    {
        if (!Enabled || !_players.TryGetValue(sound, out var player)) return;

        player.Stop();
        player.Play();
    }
}