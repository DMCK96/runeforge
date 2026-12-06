using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Runeforge.Desktop.Assets;

namespace Runeforge.Desktop.Views;

/// <summary>Lists the UI XML files of a game client and returns the one the person picks.</summary>
public sealed class GameFilesWindow : Window
{
    private readonly IReadOnlyList<GameUiEntry> _entries;
    private readonly TextBox _filter = new() { PlaceholderText = "Filter by path, e.g. Appearance or Talent", Margin = new Thickness(0, 0, 0, 8) };
    private readonly ListBox _list = new();
    private readonly TextBlock _summary = new() { Foreground = new SolidColorBrush(Color.Parse("#8FA3B0")), Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _import = new() { Content = "Import", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Right };

    public GameFilesWindow(string clientRoot, IReadOnlyList<GameUiEntry> entries)
    {
        _entries = entries;
        Title = $"Game files - {clientRoot}";
        Width = 920;
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#0D141A"));

        _list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<GameUiEntry>((entry, _) =>
            new TextBlock
            {
                Text = entry is null ? string.Empty : $"{entry.Path}   [{entry.Source}: {Path.GetFileName(entry.PhysicalPath)}]",
                FontSize = 12,
            });
        _list.SelectionChanged += (_, _) => _import.IsEnabled = _list.SelectedItem is GameUiEntry;
        _list.DoubleTapped += (_, _) => Accept();
        _filter.TextChanged += (_, _) => Refresh();
        _import.Click += (_, _) => Accept();

        var layout = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(_filter, Dock.Top);
        var footer = new DockPanel();
        DockPanel.SetDock(_import, Dock.Right);
        footer.Children.Add(_import);
        footer.Children.Add(_summary);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(_filter);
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
        var shown = text.Length == 0
            ? _entries
            : [.. _entries.Where(e => e.Path.Contains(text, StringComparison.OrdinalIgnoreCase))];
        _list.ItemsSource = shown.Take(2000).ToArray();
        _summary.Text = $"{shown.Count} of {_entries.Count} UI XML files" + (shown.Count > 2000 ? " (first 2000 shown; narrow the filter)" : string.Empty);
    }

    private void Accept()
    {
        if (_list.SelectedItem is GameUiEntry entry)
            Close(entry);
    }
}
