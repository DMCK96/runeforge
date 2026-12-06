using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Runeforge.Core.Viewing;
using Runeforge.Desktop.ViewModels;

namespace Runeforge.Desktop.Services;

/// <summary>
/// <c>--screenshot &lt;directory&gt; [--client &lt;path&gt;]</c>: renders the whole editor window with the client-resolved
/// Dungeon Finder framework loaded and writes PNGs for the documentation. With a valid WoW client the stock Blizzard textures draw.
/// </summary>
public static class ScreenshotMode
{
    public static string? OutputDirectory { get; set; }

    public static string? ClientPath { get; set; }

    public static string? GameClientPath { get; set; }

    public static string? PanelPath { get; set; }

    public static string? ProjectPath { get; set; }

    public static bool Simulate { get; set; }

    public static void Run(IClassicDesktopStyleApplicationLifetime desktop) => _ = RunAsync(desktop);

    private static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var exitCode = 1;
        try
        {
            exitCode = await CaptureAsync();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SCREENSHOT_FAIL {ex}");
        }
        finally
        {
            desktop.Shutdown(exitCode);
        }
    }

    private static async Task<int> CaptureAsync()
    {
        if (App.EditorWindow is not { } window || window.DataContext is not MainWindowViewModel vm || OutputDirectory is null)
            return 1;

        Directory.CreateDirectory(OutputDirectory);
        window.Show();
        await PumpAsync(6);

        if (ClientPath is { Length: > 0 })
            vm.SetWoWClientPath(ClientPath);
        if (ProjectPath is { Length: > 0 })
        {
            vm.OpenFromFile(ProjectPath);
        }
        else if (PanelPath is { Length: > 0 } && GameClientPath is { Length: > 0 })
        {
            var scanned = await Task.Run(() => Assets.GameUiCatalog.Scan(GameClientPath));
            vm.GameUiEntries = scanned;
            var wanted = PanelPath.Replace('/', '\\');
            var entry = scanned.FirstOrDefault(e => e.Path.Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                Console.Error.WriteLine($"SCREENSHOT_FAIL no such game UI file: {PanelPath}");
                return 1;
            }

            if (Simulate)
            {
                var all = await Task.Run(() => Assets.GameUiCatalog.Scan(GameClientPath, null, [".xml", ".lua", ".toc"]));
                var session = new Assets.SimulationSession(all, all.First(e => e.Path.Equals(entry.Path, StringComparison.OrdinalIgnoreCase)))
                {
                    ClientRoot = GameClientPath,
                };
                var simWindow = new Views.SimulationWindow(session, () => vm.Project, (project, status) => vm.LoadSimulated(project, status));
                simWindow.Show();
                for (var i = 0; i < 600 && !simWindow.Finished; i++)
                    await Task.Delay(100);
                await PumpAsync(8);
                Save(simWindow, Path.Combine(OutputDirectory, "simulation-window.png"));
            }
            else
            {
                vm.ImportGameUi(entry);
            }
        }
        else if (!vm.NewDungeonFinderProject())
        {
            Console.Error.WriteLine($"SCREENSHOT_FAIL the Dungeon Finder project needs a valid WoW 3.3.5a client (--client). {vm.Status}");
            return 1;
        }
        await PumpAsync(10);

        var canvas = window.FindControl<Controls.LayoutCanvas>("Canvas");
        var root = window.FindControl<Control>("RootGrid");
        if (canvas is null || root is null)
            return 1;

        foreach (var (mode, file) in new[]
                 {
                     (CanvasViewMode.PREVIEW, "editor-preview.png"),
                     (CanvasViewMode.DEBUG, "editor-debug.png"),
                 })
        {
            vm.SetViewMode(mode);
            await PumpAsync(4);
            canvas.FitToContent();
            await PumpAsync(6);
            Save(root, Path.Combine(OutputDirectory, PanelPath is { Length: > 0 } || ProjectPath is { Length: > 0 } ? "panel-" + file : file));
        }

        if (GameClientPath is { Length: > 0 })
        {
            var entries = await Task.Run(() => Assets.GameUiCatalog.Scan(GameClientPath));
            var browser = new Views.GameFilesWindow(GameClientPath, entries) { Width = 1100, Height = 520 };
            browser.SetFilter("Appearance");
            browser.Show();
            await PumpAsync(8);
            Save(browser, Path.Combine(OutputDirectory, "game-files.png"));
            browser.Close();
        }

        Console.WriteLine($"SCREENSHOT_OK {OutputDirectory} client={(vm.WoWClientPath.Length > 0 ? vm.WoWClientPath : "none")}");
        return 0;
    }

    private static void Save(Control root, string path, Control? sizeFrom = null)
    {
        var size = sizeFrom ?? root;
        var width = (int)Math.Max(1, Math.Round(size.Bounds.Width));
        var height = (int)Math.Max(1, Math.Round(size.Bounds.Height));
        var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        bitmap.Render(root);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    private static async Task PumpAsync(int times)
    {
        for (var i = 0; i < times; i++)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }
}
