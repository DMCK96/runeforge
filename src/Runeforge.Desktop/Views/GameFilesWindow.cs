using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Runeforge.Desktop.Assets;

namespace Runeforge.Desktop.Views;

/// <summary>What the person picked in the Game Files browser, and whether to import it as written or run it in the simulator.</summary>
public sealed record GameUiPick(GameUiEntry Entry, bool Simulate);

/// <summary>Lists the UI XML files of a game client and returns the one the person picks.</summary>
public sealed class GameFilesWindow : Window
{
    private readonly IReadOnlyList<GameUiEntry> _entries;
    private readonly TextBox _filter = new() { PlaceholderText = "Filter by path, e.g. Appearance or Talent", Margin = new Thickness(0, 0, 0, 8) };
    private readonly ListBox _list = new();
    private readonly TextBlock _summary = new() { Foreground = new SolidColorBrush(Color.Parse("#8FA3B0")), Margin = new Thickness(0, 8, 0, 0) };
    private readonly CheckBox _onlyArt = new() { Content = "Only files with textures", IsChecked = true, Margin = new Thickness(0, 0, 0, 8) };
    private readonly IReadOnlyDictionary<string, int>? _art;
    private readonly Button _import = new() { Content = "Import", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Button _simulate = new() { Content = "Simulate", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0) };

    public GameFilesWindow(string clientRoot, IReadOnlyList<GameUiEntry> entries, IReadOnlyDictionary<string, int>? art = null)
    {
        _entries = entries;
        _art = art;
        _onlyArt.IsVisible = art is not null;
        Title = $"Game files - {clientRoot}";
        Width = 920;
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#0D141A"));

        _list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<GameUiEntry>((entry, _) =>
            new TextBlock
            {
                Text = entry is null ? string.Empty : $"{entry.Path}   [{entry.Source}: {Path.GetFileName(entry.PhysicalPath)}]" + (art is not null && art.TryGetValue(entry.Path, out var textures) ? $"   {textures} textures" : string.Empty),
                FontSize = 12,
            });
        _list.SelectionChanged += (_, _) => _import.IsEnabled = _simulate.IsEnabled = _list.SelectedItem is GameUiEntry;
        _list.DoubleTapped += (_, _) => Accept(false);
        _filter.TextChanged += (_, _) => Refresh();
        _onlyArt.IsCheckedChanged += (_, _) => Refresh();
        _import.Click += (_, _) => Accept(false);
        _simulate.Click += (_, _) => Accept(true);

        var layout = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(_filter, Dock.Top);
        var footer = new DockPanel();
        DockPanel.SetDock(_import, Dock.Right);
        footer.Children.Add(_import);
        DockPanel.SetDock(_simulate, Dock.Right);
        footer.Children.Insert(0, _simulate);
        footer.Children.Add(_summary);
        DockPanel.SetDock(footer, Dock.Bottom);
        DockPanel.SetDock(_onlyArt, Dock.Top);
        layout.Children.Add(_filter);
        layout.Children.Add(_onlyArt);
        layout.Children.Add(footer);
        layout.Children.Add(_list);
        Content = layout;

        Refresh();
    }

    /// <summary>Sets the filter text, as typing would.</summary>
    public void SetFilter(string text) => _filter.Text = text;

    private void Refresh()
    {
        var text = _filter.Text?.Trim() ?? string.Empty;
        var withArt = _onlyArt.IsChecked == true && _art is not null;
        var shown = _entries
            .Where(e => text.Length == 0 || e.Path.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Where(e => !withArt || (_art!.TryGetValue(e.Path, out var textureCount) && textureCount > 0))
            .ToArray();
        _list.ItemsSource = shown.Take(2000).ToArray();
        _summary.Text = $"{shown.Length} of {_entries.Count} UI XML files" + (shown.Length > 2000 ? " (first 2000 shown; narrow the filter)" : string.Empty);
    }

    private void Accept(bool simulate)
    {
        if (_list.SelectedItem is GameUiEntry entry)
            Close(new GameUiPick(entry, simulate));
    }
}
