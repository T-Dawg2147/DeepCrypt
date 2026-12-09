using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepCrypt.Engine;

namespace DeepCrypt.Ui;

public sealed record PackSlot(int Index, string Label);

// MVVM: this class holds everything the HUD displays, and the XAML BINDS to it.
// CommunityToolkit.Mvvm's source generators write the boring INotifyPropertyChanged
// plumbing and the ICommand classes for us at build time.
public sealed partial class GameViewModel : ObservableObject
{
    private readonly DispatcherTimer _walkTimer = new() { Interval = TimeSpan.FromMilliseconds(70) };
    private bool _hurtThisStep;

    // [ObservableProperty] on a private FIELD: the generator writes a public property
    // (_hp -> Hp) whose setter raises PropertyChanged, so the XAML updates by itself.
    [ObservableProperty] private int _hp;
    [ObservableProperty] private int _maxHp = 1;
    [ObservableProperty] private int _xp;
    [ObservableProperty] private int _xpNeeded = 1;
    [ObservableProperty] private string _stats = "";
    [ObservableProperty] private string _banner = "";
    [ObservableProperty] private bool _isOver;

    public ObservableCollection<PackSlot> Pack { get; } = [];
    public ObservableCollection<string> Messages { get; } = [];

    public Game Game { get; private set; } = null!;
    public Pos? WalkTarget { get; private set; }

    // The views subscribe to these; the view model never references a view.
    public event Action? Redraw;
    public event Action<Pos, int, bool>? Damaged;

    public GameViewModel()
    {
        _walkTimer.Tick += (_, _) => WalkStep();
        StartGame(new Game(Environment.TickCount));
    }

    private void StartGame(Game game, string welcome = "Welcome to the crypt. Click or use the keys to move. Beware the dragon.")
    {
        CancelWalk();
        Game = game;
        game.Message += OnMessage;
        game.Damaged += OnDamaged;

        Messages.Clear();
        OnMessage(welcome);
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

    // Copies the engine state into the bindable properties, then asks the views to redraw.
    private void Refresh()
    {
        var p = Game.Player;
        Hp = p.Hp;
        MaxHp = p.MaxHp;
        Xp = p.Xp;
        XpNeeded = p.XpNeeded;
        IsOver = Game.Over;
        Stats = $"Depth {Game.Depth}/{Game.MaxDepth}   Lvl {p.Level}   ATK {p.Attack}   DEF {p.Defense}   Gold {p.Gold}   Turn {Game.Turns}";

        Banner = !Game.Over ? ""
            : Game.Won ? "VICTORY!\nPress N for a new game"
            : $"YOU DIED ({Game.KilledBy})\nPress N for a new game";

        Pack.Clear();
        for (var i = 0; i < p.Inventory.Count; i++)
            Pack.Add(new PackSlot(i, $"[{i + 1}] {p.Inventory[i].Def.Name}"));

        Redraw?.Invoke();
    }

    // ---------- actions ----------

    public void Move(int dx, int dy) { Game.MovePlayer(dx, dy); Refresh(); }
    public void Wait() { Game.Wait(); Refresh(); }
    public void Descend() { Game.Descend(); Refresh(); }

    // [RelayCommand] turns each method into a bindable ICommand (UseItemCommand etc.).
    [RelayCommand]
    private void UseItem(int index)
    {
        CancelWalk();
        Game.UseItem(index);
        Refresh();
    }

    [RelayCommand]
    private void NewGame() => StartGame(new Game(Environment.TickCount));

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