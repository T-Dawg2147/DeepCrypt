using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeepCrypt.Engine;

namespace DeepCrypt;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Usage: DeepCrypt.exe --selftest report.txt snapshot.png
        if (e.Args is ["--selftest", var report, var snapshot])
        {
            Shutdown(SelfTest.Run(report, snapshot));
            return;
        }

        new MainWindow().Show();
    }
}

// Headless verification: a bot plays several games, saving/loading is checked, and the
// real window is rendered into a PNG without ever being shown on screen.
internal static class SelfTest
{
    public static int Run(string reportPath, string snapshotPath)
    {
        var report = new StringBuilder();
        var failures = 0;

        foreach (var seed in new[] { 1234, 2, 3, 4, 5, 6, 7, 8 })
        {
            var game = new Game(seed);
            for (var guard = 0; !game.Over && guard < 4000; guard++) Bot.Step(game);

            var path = Path.Combine(Path.GetTempPath(), $"deepcrypt_test_{seed}.json");
            SaveGame.Write(path, game);
            var back = SaveGame.Read(path);
            File.Delete(path);

            // Records compare by value, but arrays by reference, so blank the arrays out
            // with a `with` expression and compare those separately.
            var ok = back is { } b
                     && b with { Inventory = [] } == game.ToSave() with { Inventory = [] }
                     && b.Inventory.SequenceEqual(game.Player.Inventory);
            if (!ok) failures++;

            var result = game.Won ? "ESCAPED" : $"killed by {game.KilledBy}";
            report.AppendLine($"seed {seed,5}: {result,-18} depth {game.Depth} turns {game.Turns,4} gold {game.Player.Gold,3}  save round trip {(ok ? "OK" : "FAILED")}");
        }

        // A deliberately corrupt save must be rejected, not crash.
        var bad = Path.Combine(Path.GetTempPath(), "deepcrypt_bad.json");
        File.WriteAllText(bad, "{ this is not json");
        var rejected = SaveGame.Read(bad) is null;
        File.Delete(bad);
        if (!rejected) failures++;
        report.AppendLine($"corrupt save rejected: {(rejected ? "OK" : "FAILED")}");

        File.WriteAllText(reportPath, report.ToString());
        RenderWindow(snapshotPath);
        return failures;
    }

    private static void RenderWindow(string path)
    {
        var window = new MainWindow();
        var root = (FrameworkElement)window.Content;

        root.Measure(new Size(1320, 800));
        root.Arrange(new Rect(0, 0, 1320, 800));
        root.UpdateLayout();

        var bitmap = new RenderTargetBitmap(1320, 800, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}