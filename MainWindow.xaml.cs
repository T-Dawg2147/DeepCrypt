using System.Windows.Input;
using DeepCrypt.Ui;

namespace DeepCrypt;

public partial class MainWindow : Window
{
    private readonly GameViewModel _vm = new();
    
    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        MapView.Attach(_vm);
        Mini.Attach(_vm);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        _vm.CancelWalk();
        e.Handled = true;

        switch (e.Key)
        {
            case Key.Up or Key.W or Key.K: _vm.Move(0, -1); break;
            case Key.Down or Key.S or Key.J: _vm.Move(0, 1); break;
            case Key.Right or Key.A or Key.H: _vm.Move(-1, 1); break;
            case Key.Left or Key.D or Key.L: _vm.Move(1, 0); break;
            case Key.Space or Key.OemPeriod: _vm.Wait(); break;
            case Key.Return: _vm.Descend(); break;
            case Key.F5: _vm.SaveCommand.Execute(null); break;
            case Key.F9: _vm.LoadCommand.Execute(null); break;
            case Key.N: _vm.NewGameCommand.Execute(null); break;
            case Key.Escape: Close(); break;
            
            case >= Key.D1 and <= Key.D9: _vm.UseItemCommand.Execute((int)(e.Key - Key.D1)); break;
            
            default: e.Handled = false; break;
        }
        
        base.OnPreviewKeyDown(e);
    }
}