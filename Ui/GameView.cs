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

    private static readonly Typeface Font = new("Consolas");

    private static readonly Brush[] LitBrushes = BuildBrushes(1);
    private static readonly Brush[] DimBrushes = BuildBrushes(3);

    private static readonly Pen TargetPen = Freeze(new Pen(Brushes.Yellow, 2));
    private static readonly Pen HoverPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), 1));

    private readonly DispatcherTimer _fx = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Random _random = new();
    private readonly List<FloatingText> _floats = [];

    private GameViewModel? _vm;
    private Pos? _hover;
    private int _shakeFrames;
    private Vector _shake;

    public GameView()
    {
        
    }

    public void Attach(GameViewModel vm)
    {
        
    }

    private void OnDamaged(Pos pos, int amount, bool onPlayer)
    {
        
    }

    private void StepEffects()
    {
        
    }
    
    // ----------------- mouse -----------------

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
    
    // --------------- drawing ----------------

    protected override void OnRender(DrawingContext dc)
    {
        
    }

    private static Rect CellRect(Pos p) => new(p.X * Cell, p.Y * Cell, Cell, Cell);

    private static Rect Inset(Rect r) => new(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);

    private static void DrawSprite(DrawingContext dx, string name, Rect cell)
    {
        
    }

    private static void DrawMonster(DrawingContext dc, Monster m, Rect cell)
    {
        
    }

    private void DrawFloatingTexts(DrawingContext dc)
    {
        
    }

    private static Brush[] BuildBrushes(int divisor)
    {
        
    }

    private static T Freeze<T>(T value) where T : System.Windows.Freezable
    {
        value.Freeze();
        return value;
    }
}