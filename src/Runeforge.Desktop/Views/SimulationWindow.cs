using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Runeforge.Core.Models;
using Runeforge.Desktop.Assets;
using Runeforge.Sim;

namespace Runeforge.Desktop.Views;

/// <summary>
/// The simulation panel: the mock data the panel reads (editable JSON with generators), the events it is fired, a Run button
/// that re-runs the panel and pushes the result into the editor, and the errors and missing APIs the run reported.
/// </summary>
public sealed class SimulationWindow : Window
{
    private readonly SimulationSession _session;
    private readonly Func<Project> _currentProject;
    private readonly Action<Project, string> _apply;
    private readonly TextBox _data = new() { AcceptsReturn = true, FontFamily = new FontFamily("Consolas,Menlo,monospace"), FontSize = 12 };
    private readonly TextBox _events = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBox _seed = new() { Text = "1", Width = 70 };
    private readonly ListBox _problems = new();
    private readonly TextBlock _status = new() { Foreground = new SolidColorBrush(Color.Parse("#8FA3B0")), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private Project? _previous;

    /// <summary>True once a run has finished and its result has been applied to the editor.</summary>
    public bool Finished { get; private set; }

    public SimulationWindow(SimulationSession session, Func<Project> currentProject, Action<Project, string> apply)
    {
        _session = session;
        _currentProject = currentProject;
        _apply = apply;
        Title = $"Simulation - {session.Target.FileName}";
        Width = 980;
        Height = 700;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#0D141A"));
        _data.Text = session.Data.ToJson();
        _events.Text = string.Join(", ", session.Events);

        var generate = new Button { Content = "Generate" };
        generate.Click += (_, _) => _data.Text = MockGenerators.Default(int.TryParse(_seed.Text, out var seed) ? seed : 1).ToJson();
        var run = new Button { Content = "Run", HorizontalAlignment = HorizontalAlignment.Right };
        run.Click += async (_, _) => await RunAsync();

        var dataTools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 8) };
        dataTools.Children.Add(new TextBlock { Text = "Mock data", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold });
        dataTools.Children.Add(new TextBlock { Text = "seed", VerticalAlignment = VerticalAlignment.Center });
        dataTools.Children.Add(_seed);
        dataTools.Children.Add(generate);

        var left = new DockPanel { Margin = new Thickness(0, 0, 12, 0) };
        DockPanel.SetDock(dataTools, Dock.Top);
        left.Children.Add(dataTools);
        left.Children.Add(_data);

        var right = new DockPanel();
        var eventsLabel = new TextBlock { Text = "Events fired after the panel loads (comma separated)", Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(eventsLabel, Dock.Top);
        DockPanel.SetDock(_events, Dock.Top);
        DockPanel.SetDock(run, Dock.Top);
        var problemsLabel = new TextBlock { Text = "Errors and missing APIs from the last run", Margin = new Thickness(0, 12, 0, 4), FontWeight = FontWeight.SemiBold };
        DockPanel.SetDock(problemsLabel, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        right.Children.Add(eventsLabel);
        right.Children.Add(_events);
        right.Children.Add(run);
        right.Children.Add(problemsLabel);
        right.Children.Add(_status);
        right.Children.Add(_problems);

        var grid = new Grid { Margin = new Thickness(12), ColumnDefinitions = new ColumnDefinitions("*,*") };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        Content = grid;

        Opened += async (_, _) => await RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            _session.Data = MockData.FromJson(_data.Text ?? "{}");
        }
        catch (JsonException ex)
        {
            _status.Text = $"The mock data is not valid JSON: {ex.Message}";
            return;
        }

        _session.Events = [.. (_events.Text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        var edited = _currentProject();
        var previous = _previous;
        _status.Text = "Running the panel ...";
        var ok = await Task.Run(() => _session.Run());
        var panel = _session.Panel!;
        if (previous is not null)
            panel = SimulationSession.ReapplyEdits(previous, edited, panel);
        _previous = panel;

        _problems.ItemsSource = _session.Missing.OrderByDescending(p => p.Value).Select(p => $"missing API  {p.Key}  x{p.Value}")
            .Concat(_session.World!.MissingTemplates.Select(t => $"missing template  {t}"))
            .Concat(_session.PlaceholderStrings.Select(s => $"undefined string  {s}  (shown as its name; set it under globals)"))
            .Concat(_session.Errors)
            .Concat(_session.World!.SentAddonMessages.Select(m => $"sent {m.Prefix} {m.Message}")).ToArray();
        _status.Text = $"{(ok ? "Ran" : "Ran with errors")}: {panel.Frames.Count} frames, {_session.Errors.Count} errors, {_session.Missing.Count} missing APIs. {_session.EnvironmentErrors} errors came from the client's own base UI and are not shown. Edits you make in the editor are kept when you run again.";
        _apply(panel, $"Simulated {_session.Target.FileName}: {panel.Frames.Count} frames.");
        Finished = true;
    }
}
