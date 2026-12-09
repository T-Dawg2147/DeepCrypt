using System.Windows.Media;
using DeepCrypt.Engine;

namespace DeepCrypt.Ui;

// A small overview of everything explored so far
public sealed class MiniMap : FrameworkElement
{
    private const int Scale = 4;

    private GameViewModel? _vm;

    public MiniMap()
    {
        Width = Dungeon.Width * Scale;
        Height = Dungeon.Height * Scale;
    }

    public void Attach(GameViewModel vm)
    {
        _vm = vm;
        vm.Redraw += InvalidateVisual;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, new Pen(Brushes.Gray, 1), new Rect(0, 0, ActualWidth, ActualHeight));
        if (_vm is null) return;

        var map = _vm.Game.Map;

        for (var y = 0; y < Dungeon.Height; y++)
        {
            for (var x = 0; x < Dungeon.Width; x++)
            {
                var pos = new Pos(x, y);
                if (!map.IsSeen(pos)) continue;

                Brush brush = map[pos] switch
                {
                    Tile.Wall => Brushes.SlateGray,
                    Tile.Stairs => Brushes.Gold,
                    _ => Brushes.DimGray,
                };
                dc.DrawRectangle(brush, null, Dot(pos, 0));
            }
        }
        
        foreach (var m in _vm.Game.Monsters.Where(m => map.IsVisible(m.Pos)))
            dc.DrawRectangle(Brushes.Red, null, Dot(m.Pos, 0));
        
        dc.DrawRectangle(Brushes.DeepSkyBlue, null, Dot(_vm.Game.Player.Pos, 1));
    }

    private static Rect Dot(Pos p, int grow) =>
        new(p.X * Scale - grow, p.Y * Scale - grow, Scale + grow * 2, Scale + grow * 2);
}