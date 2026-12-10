using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeepCrypt.Engine;

namespace DeepCrypt.Ui;

// A custom element that draws the whole dungeon itself through WPF's retained-mode
// DrawingContext. Unlike WinForms' OnPaint, WPF remembers what we draw and composes it on
// the GPU, so there is no flicker and no manual double buffering.
public sealed class GameView : FrameworkElement
{
    public const int Cell = 24;
    private const int ArrowFrames = 8;

    private static readonly Typeface Font = new("Consolas");

    // One brush per Tile value, in a lit and a dimmed ("remembered") version. Frozen
    // brushes are immutable and shareable, so creating them once is free.
    private static readonly Brush[] LitBrushes = BuildBrushes(1);
    private static readonly Brush[] DimBrushes = BuildBrushes(3);

    private static readonly Pen TargetPen = Freeze(new Pen(Brushes.Yellow, 2));
    private static readonly Pen HoverPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), 1));
    private static readonly Pen ArrowPen = Freeze(new Pen(Brushes.Khaki, 2));

    // Fast timer (~60 fps) that only runs while a shake, number or arrow is alive.
    private readonly DispatcherTimer _fx = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };

    // Slow timer that flips every sprite between its two animation frames.
    private readonly DispatcherTimer _anim = new() { Interval = TimeSpan.FromMilliseconds(450) };

    private readonly Random _random = new();
    private readonly List<FloatingText> _floats = [];
    private readonly List<Projectile> _arrows = [];

    private GameViewModel? _vm;
    private Pos? _hover;
    private int _tick;
    private int _shakeFrames;
    private Vector _shake;

    private sealed class FloatingText(Pos pos, string text, Brush brush)
    {
        public Pos Pos { get; } = pos;
        public string Text { get; } = text;
        public Brush Brush { get; } = brush;
        public int Age { get; set; }
    }

    private sealed class Projectile(Pos from, Pos to)
    {
        public Pos From { get; } = from;
        public Pos To { get; } = to;
        public int Age { get; set; }
    }

    public GameView()
    {
        Width = Dungeon.Width * Cell;
        Height = Dungeon.Height * Cell;
        ClipToBounds = true;
        Cursor = Cursors.Hand;

        // NearestNeighbor keeps the 10x10 sprites crisp when they're scaled up.
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);

        _fx.Tick += (_, _) => StepEffects();
        _anim.Tick += (_, _) => { _tick++; InvalidateVisual(); };
        _anim.Start();
    }

    public void Attach(GameViewModel vm)
    {
        _vm = vm;
        vm.Redraw += InvalidateVisual;
        vm.Damaged += OnDamaged;
        vm.Shot += OnShot;
    }

    // ---------- effects ----------

    private void OnDamaged(Pos pos, int amount, bool onPlayer)
    {
        if (onPlayer) _shakeFrames = 10;
        _floats.Add(new FloatingText(pos, amount.ToString(), onPlayer ? Brushes.OrangeRed : Brushes.Gold));
        _fx.Start();
    }

    private void OnShot(Pos from, Pos to)
    {
        _arrows.Add(new Projectile(from, to));
        _fx.Start();
    }

    private void StepEffects()
    {
        if (_shakeFrames > 0)
        {
            _shakeFrames--;
            var strength = _shakeFrames / 3 + 1;
            _shake = _shakeFrames == 0
                ? default
                : new Vector(_random.Next(-strength, strength + 1), _random.Next(-strength, strength + 1));
        }

        foreach (var f in _floats) f.Age++;
        _floats.RemoveAll(f => f.Age > 40);

        foreach (var a in _arrows) a.Age++;
        _arrows.RemoveAll(a => a.Age > ArrowFrames);

        if (_shakeFrames == 0 && _floats.Count == 0 && _arrows.Count == 0) _fx.Stop();
        InvalidateVisual();
    }

    // ---------- mouse ----------

    private static Pos CellAt(System.Windows.Point p) => new((int)(p.X / Cell), (int)(p.Y / Cell));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var cell = CellAt(e.GetPosition(this));
        if (cell == _hover) return;
        _hover = cell;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) =>
        _vm?.WalkTo(CellAt(e.GetPosition(this)));

    // Right-click a monster to shoot it.
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) =>
        _vm?.FireAt(CellAt(e.GetPosition(this)));

    // ---------- drawing ----------

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_vm is null) return;

        var game = _vm.Game;
        var map = game.Map;

        // PushTransform affects everything drawn until the matching Pop. Shaking only the
        // map (not the HUD, which is separate XAML) keeps the text perfectly readable.
        dc.PushTransform(new TranslateTransform(_shake.X, _shake.Y));

        for (var y = 0; y < Dungeon.Height; y++)
        {
            for (var x = 0; x < Dungeon.Width; x++)
            {
                var pos = new Pos(x, y);
                if (!map.IsSeen(pos)) continue;

                var visible = map.IsVisible(pos);
                var tile = map[pos];
                var cell = CellRect(pos);

                dc.DrawRectangle((visible ? LitBrushes : DimBrushes)[(int)tile], null, cell);

                if (!visible) dc.PushOpacity(0.5);   // remembered things are drawn faded

                switch (tile)
                {
                    case Tile.Stairs: DrawSprite(dc, "stairs", cell, 0); break;
                    case Tile.TrapRevealed: DrawSprite(dc, "trap", cell, 0); break;
                    case Tile.Shop: DrawSprite(dc, "shop", cell, 0); break;
                    case Tile.Board: DrawSprite(dc, "board", cell, 0); break;
                    case Tile.Vault: DrawSprite(dc, "vault", cell, 0); break;
                }

                if (game.ItemAt(pos) is { } item) DrawSprite(dc, item.Kind.SpriteName, cell, _tick % 2);

                if (!visible) dc.Pop();

                if (visible && game.MonsterAt(pos) is { } monster) DrawMonster(dc, monster, cell);
            }
        }

        DrawSprite(dc, "player", CellRect(game.Player.Pos), _tick % 2);

        if (_vm.WalkTarget is { } target) dc.DrawRectangle(null, TargetPen, Inset(CellRect(target)));
        if (_hover is { } hover && Dungeon.InBounds(hover)) dc.DrawRectangle(null, HoverPen, Inset(CellRect(hover)));

        DrawArrows(dc);
        DrawFloatingTexts(dc);
        dc.Pop();   // end of the shake transform

        if (_shakeFrames > 0)
        {
            var flash = new SolidColorBrush(Color.FromArgb((byte)(_shakeFrames * 12), 255, 0, 0));
            dc.DrawRectangle(flash, null, new Rect(0, 0, ActualWidth, ActualHeight));
        }
    }

    private static Rect CellRect(Pos p) => new(p.X * Cell, p.Y * Cell, Cell, Cell);

    private static Rect Inset(Rect r) => new(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);

    private static System.Windows.Point Centre(Pos p) => new(p.X * Cell + Cell / 2.0, p.Y * Cell + Cell / 2.0);

    private static void DrawSprite(DrawingContext dc, string name, Rect cell, int frame)
    {
        if (Sprites.Get(name, frame) is { } bmp) dc.DrawImage(bmp, cell);
        else dc.DrawRectangle(Brushes.Magenta, null, cell);   // a missing sprite is obvious
    }

    private void DrawMonster(DrawingContext dc, Monster m, Rect cell)
    {
        // Adding the cell coordinates means neighbours animate out of step with each other.
        DrawSprite(dc, m.Name, cell, (_tick + m.Pos.X + m.Pos.Y) % 2);

        var width = (Cell - 4) * m.Hp / m.MaxHp;
        dc.DrawRectangle(Brushes.Lime, null, new Rect(cell.X + 2, cell.Y + 1, width, 3));
    }

    // An arrow is a short streak that slides from the player to the target.
    private void DrawArrows(DrawingContext dc)
    {
        foreach (var a in _arrows)
        {
            var (from, to) = (Centre(a.From), Centre(a.To));
            var head = from + (to - from) * Math.Min(1.0, a.Age / (double)ArrowFrames);
            var tail = from + (to - from) * Math.Max(0.0, (a.Age - 2) / (double)ArrowFrames);
            dc.DrawLine(ArrowPen, tail, head);
        }
    }

    private void DrawFloatingTexts(DrawingContext dc)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        foreach (var f in _floats)
        {
            var text = new FormattedText(f.Text, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Font, 16, f.Brush, dpi);

            // Rises and fades out over its 40-frame life.
            dc.PushOpacity(1.0 - f.Age / 40.0);
            dc.DrawText(text, new System.Windows.Point(f.Pos.X * Cell + 4, f.Pos.Y * Cell - f.Age * 0.6));
            dc.Pop();
        }
    }

    private static Brush[] BuildBrushes(int divisor)
    {
        Color[] colors =
        [
            Color.FromRgb(90, 80, 100),    // Wall
            Color.FromRgb(60, 56, 50),     // Floor
            Color.FromRgb(70, 60, 30),     // Stairs
            Color.FromRgb(60, 56, 50),     // Trap (looks like floor until it is sprung)
            Color.FromRgb(90, 40, 40),     // TrapRevealed
            Color.FromRgb(70, 52, 40),     // Shop
            Color.FromRgb(70, 52, 40),     // Board
            Color.FromRgb(70, 52, 40),      // Vault 
        ];

        return [.. colors.Select(c => Freeze(new SolidColorBrush(
            Color.FromRgb((byte)(c.R / divisor), (byte)(c.G / divisor), (byte)(c.B / divisor)))))];
    }

    private static T Freeze<T>(T value) where T : System.Windows.Freezable
    {
        value.Freeze();
        return value;
    }
}