using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepCrypt.Engine;

namespace DeepCrypt.Ui;

public sealed record PackSlot(int Index, string Label);
public sealed record ShopSlot(int Index, string Label, bool CanAfford);

// MVVM: this class holds everything the HUD displays, and the XAML BINDS to it.
// CommunityToolkit.Mvvm's source generators write the boring INotifyPropertyChanged
// plumbing and the ICommand classes for us at build time.
public sealed partial class GameViewModel : ObservableObject
{
    private readonly DispatcherTimer _walkTimer = new() { Interval = TimeSpan.FromMilliseconds(70) };
    private readonly AudioPlayer _audio;
    private readonly LoadStatus _profileStatus;
    private ProfileData _profile;
    private Settings _settings;
    private List<HighScoreEntry> _scores;
    private bool _hurtThisStep;
    private bool _scoreRecorded;

    // [ObservableProperty] on a private FIELD: the generator writes a public property
    // (_hp -> Hp) whose setter raises PropertyChanged, so the XAML updates by itself.
    [ObservableProperty] private int _hp;
    [ObservableProperty] private int _maxHp = 1;
    [ObservableProperty] private int _xp;
    [ObservableProperty] private int _xpNeeded = 1;
    [ObservableProperty] private string _stats = "";
    [ObservableProperty] private string _banner = "";
    [ObservableProperty] private string _shopHeader = "";
    [ObservableProperty] private string _statsText = "";
    [ObservableProperty] private bool _isOver;
    [ObservableProperty] private bool _inShop;
    [ObservableProperty] private bool _showStats;
    [ObservableProperty] private bool _showVault;
    [ObservableProperty] private bool _canReturnHome;
    [ObservableProperty] private string _vaultText = "";

    public ObservableCollection<PackSlot> Pack { get; } = [];
    public ObservableCollection<ShopSlot> ShopSlots { get; } = [];
    public ObservableCollection<string> Messages { get; } = [];

    public Game Game { get; private set; } = null!;
    public Pos? WalkTarget { get; private set; }

    // The views subscribe to these; the view model never references a view.
    public event Action? Redraw;
    public event Action<Pos, int, bool>? Damaged;
    public event Action<Pos, Pos>? Shot;

    public GameViewModel()
    {
        _settings = Settings.Load(Settings.DefaultPath);
        _audio = new AudioPlayer(_settings);
        _scores = HighScores.Load(HighScores.DefaultPath);
        (_profile, _profileStatus) = ProfileStore.Load(ProfileStore.DefaultPath);
        
        _walkTimer.Tick += (_, _) => WalkStep();
        StartGame(new Game(Environment.TickCount));
    }

    private void StartGame(Game game, string welcome = "Welcome to the crypt. Click or use the keys to move. Beware the dragon.")
    {
        CancelWalk();
        Game = game;
        _scoreRecorded = false;
        ShowStats = false;
        ShowVault = false;
        
        game.Message += OnMessage;
        game.Damaged += OnDamaged;
        game.Shot += (from, to) => Shot?.Invoke(from, to);
        game.Sound += _audio.Play;
        game.BoardOpened += () => ShowStats = true;
        game.VaultOpened += () => ShowVault = true;

        Messages.Clear();
        OnMessage(welcome);
        if (_profileStatus == LoadStatus.Damaged) OnMessage("Your unlocks file was damaged and has reset (kept as unlocks.dat.bad).");
        Refresh();
    }

    private void OnMessage(string text)
    {
        Messages.Add(text);
        while (Messages.Count > 6) Messages.RemoveAt(0);
    }

    private void OnDamaged(Pos pos, int amount, bool onPlayer)
    {
        if (onPlayer) _hurtThisStep = true;
        Damaged?.Invoke(pos, amount, onPlayer);
    }

    private void RecordScore()
    {
        if (!Game.Over || _scoreRecorded) return;
        _scoreRecorded = true;

        var entry = new HighScoreEntry(
            DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Game.Score, Game.Depth, Game.Won,
            Game.Stats.Kills, Game.Turns, Game.Won ? "escaped" : Game.Extracted ? "returned home" : Game.KilledBy);

        var rank = HighScores.Add(HighScores.DefaultPath, entry);
        _scores = HighScores.Load(HighScores.DefaultPath);
        OnMessage(rank > 0 ? $"You take #{rank} on the high-score board!" : "Your score did not reach the board.");
        ShowStats = true;
    }

    private string BuildStatsText()
    {
        var s = Game.Stats;
        var sb = new StringBuilder();

        sb.AppendLine("THIS RUN");
        sb.AppendLine($"  Score            {Game.Score}");
        sb.AppendLine($"  Where            {(Game.InTown ? "Hearthmoor (town)" : $"Depth {Game.Depth} of {Game.MaxDepth}")}");
        sb.AppendLine($"  Level            {Game.Player.Level}");
        sb.AppendLine($"  Turns            {Game.Turns}");
        sb.AppendLine($"  Monsters slain   {s.Kills}");
        sb.AppendLine($"  Damage dealt     {s.DamageDealt}");
        sb.AppendLine($"  Damage taken     {s.DamageTaken}");
        sb.AppendLine($"  Arrows shot      {s.ArrowsShot}");
        sb.AppendLine($"  Gold collected   {s.GoldCollected}");
        sb.AppendLine();

        sb.AppendLine("HIGH SCORES");
        if (_scores.Count == 0) sb.AppendLine("  (nobody has returned yet)");
        for (var i = 0; i < _scores.Count; i++)
        {
            var e = _scores[i];
            sb.AppendLine($"{i + 1,3}. {e.Score,6}    depth {e.Depth}    {(e.Won ? "ESCAPED" : e.Cause),-14} {e.Date}");
        }

        sb.AppendLine();

        var volume = (int)Math.Round(_settings.Volume * 100);
        sb.AppendLine(
            $"Sound {(_audio.Enabled ? "on" : "off")}, volume {volume}%    (M toggle, + and - changes volume).");
        return sb.ToString();
    }

    // Copies the engine state into the bindable properties, then asks the views to redraw.
    private void Refresh()
    {
        RecordScore();
        
        var p = Game.Player;
        Hp = p.Hp;
        MaxHp = p.MaxHp;
        Xp = p.Xp;
        XpNeeded = p.XpNeeded;
        IsOver = Game.Over;
        InShop = Game.ShopOpen;
        CanReturnHome = Game.CanReturnToTown;

        var where = Game.InTown ? "Town" : $"Depth {Game.Depth}/{Game.MaxDepth}";
        Stats = $"{where}   Lvl {p.Level}   ATK {p.Attack}   DEF {p.Defense}   Gold {p.Gold}   Arrows {p.Arrows}   Turn {Game.Turns}{ActiveText()}";
        StatsText = BuildStatsText();
        
        Banner = !Game.Over ? ""
            : Game.Won ? "VICTORY!\nPress N for a new game"
            : $"YOU DIED ({Game.KilledBy})\nPress N for a new game";

        Pack.Clear();
        for (var i = 0; i < p.Inventory.Count; i++)
            Pack.Add(new PackSlot(i, $"[{i + 1}] {p.Inventory[i].Def.Name}"));

        ShopSlots.Clear();
        ShopHeader = $"You have {p.Gold} gold   (pack {p.Inventory.Count}/{Player.PackSize}, arrows {p.Arrows}";
        for (var i = 0; i < Game.Stock.Count; i++)
        {
            var offer = Game.Stock[i];
            ShopSlots.Add(new ShopSlot(i, $"[{i + 1}] {offer.Name}  -  {offer.Price} gold", p.Gold >= offer.Price));
        }

        Redraw?.Invoke();
    }

    // ---------- actions ----------

    public void Move(int dx, int dy) { Game.MovePlayer(dx, dy); Refresh(); }
    public void Wait() { Game.Wait(); Refresh(); }
    public void Descend() { Game.Descend(); Refresh(); }
    public void Fire() { Game.FireAtNearest(); Refresh(); }
    public void FireAt(Pos cell) { CancelWalk(); Game.FireAt(cell); Refresh(); }
    public void CloseStats() => ShowStats = false;

    // [RelayCommand] turns each method into a bindable ICommand (UseItemCommand etc.).
    [RelayCommand]
    private void UseItem(int index)
    {
        CancelWalk();
        Game.UseItem(index);
        Refresh();
    }

    [RelayCommand]
    private void Buy(int index)
    {
        Game.Buy(index);
        Refresh();
    }

    [RelayCommand]
    private void LeaveShop()
    {
        Game.LeaveShop();
        Refresh();
    }

    [RelayCommand]
    private void ToggleStats() => ShowStats = !ShowStats;

    [RelayCommand]
    private void ToggleSound()
    {
        _audio.Enabled = !_audio.Enabled;
        _settings = _settings with { SoundOn = _audio.Enabled };
        _settings.Save(Settings.DefaultPath);
        OnMessage(_audio.Enabled ? "Sound on." : "Sound off.");
        Refresh();
    }

    public void ChangeVolume(double delta)
    {
        _settings = (_settings with { Volume = Math.Round(_settings.Volume + delta, 2) }).Normalised();
        _audio.Volume = _settings.Volume;
        _settings.Save(Settings.DefaultPath);
        _audio.Play(GameSound.Pickup);
        OnMessage($"Volume {(int)Math.Round(_settings.Volume * 100)}%.");
        Refresh();
    }

    private static readonly (Unlock Unlock, string Key)[] ActiveKeys =
        [(Unlock.Blink, "Z"), (Unlock.SecondWind, "X"), (Unlock.Shockwave, "C")];

    private string ActiveText()
    {
        var parts = ActiveKeys.Where(a => Game.Perks.Contains(a.Unlock)).Select(a =>
        {
            var left = Game.CooldownLeft(a.Unlock);
            return $"[{a.Key}] {a.Unlock.Def.Name} {(left == 0 ? "ready" : left + "t")}";
        });
        var text = string.Join("  ", parts);
        return text.Length == 0 ? "" : "\n" + text;
    }

    private string BuildVaultText()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Banked gold: {_profile.Bank}     Runs:{_profile.Runs}    Best depth: {_profile.BestDepth}    Escapes: {_profile.Escapes}");
        sb.AppendLine();
        for (var i = 0; i < UnlockCatalog.All.Count; i++)
        {
            var u = UnlockCatalog.All[i];
            var state = _profile.Has(u) ? "OWNED" : $"{u.Def.Cost} gold";
            sb.AppendLine($"[{i + 1}] {u.Def.Name,-13} {state,-9} {u.Def.Description}");
        }

        sb.AppendLine();
        sb.AppendLine("Gold you carry home in banked: all of it if you escape or return, half if you die.");
        sb.AppendLine("New unlocks apply from your next adventure (press N).");
        return sb.ToString();
    }

    public void BuyUnlock(int index)
    {
        
    }

    public void CloseVault() => ShowVault = false;
    public void UseActive(Unlock u) { Game.UseActive(u); Refresh(); }
    
    [RelayCommand]
    private void NewGame() => StartGame(new Game(Environment.TickCount, startInTown: true),
        "Welcome to Hearthmoor. Click or use the keys to move. Visit the merchant, then take the stairs east.");

    [RelayCommand]
    private void Save()
    {
        SaveGame.Write(SaveGame.DefaultPath, Game);
        OnMessage("Game saved.");
    }

    [RelayCommand]
    private void Load()
    {
        if (SaveGame.Read(SaveGame.DefaultPath) is not { } data)
        {
            OnMessage("No valid save file found.");
            return;
        }
        StartGame(new Game(data.Seed, data), "Game loaded.");
    }

    // ---------- click to move ----------

    public void WalkTo(Pos cell)
    {
        if (Game.Over || cell == Game.Player.Pos) return;
        if (!Game.Map.IsSeen(cell) || !Game.Map.IsWalkable(cell)) return;

        WalkTarget = cell;
        _walkTimer.Start();
        Redraw?.Invoke();
    }

    public void CancelWalk()
    {
        _walkTimer.Stop();
        if (WalkTarget is null) return;
        WalkTarget = null;
        Redraw?.Invoke();
    }

    private int VisibleMonsters() => Game.Monsters.Count(m => Game.Map.IsVisible(m.Pos));

    private void WalkStep()
    {
        if (WalkTarget is not { } target || Game.Over || Game.Player.Pos == target)
        {
            CancelWalk();
            return;
        }

        // A Flood measured FROM THE TARGET: each cell's number is its distance to the
        // target, so stepping to the smallest-numbered neighbour is always a shortest route.
        var toTarget = new Flood(Game.Map, target);
        var pos = Game.Player.Pos;
        var best = toTarget[pos];
        Pos? step = null;

        foreach (var n in Game.Map.Neighbours(pos))
        {
            if (toTarget[n] >= best) continue;
            best = toTarget[n];
            step = n - pos;
        }

        if (step is not { } move)
        {
            CancelWalk();
            return;
        }

        var visibleBefore = VisibleMonsters();
        _hurtThisStep = false;
        Game.MovePlayer(move.X, move.Y);
        Refresh();

        // Stop for danger: we were hurt, or a new monster came into view.
        if (_hurtThisStep || VisibleMonsters() > visibleBefore) CancelWalk();
    }
}