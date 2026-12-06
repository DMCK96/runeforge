using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>
/// The current project plus its undo and redo history. Every edit goes through <c>Execute</c>; history is a
/// stack of whole immutable <see cref="Project"/> snapshots, which share every unchanged frame.
/// All members are thread safe; <see cref="Changed"/> is raised on the calling thread after the lock is released.
/// </summary>
public sealed class Document
{
    /// <summary>The most undo steps kept; the oldest is dropped first.</summary>
    public const int MaxHistory = 200;

    private sealed record Entry(Project Before, Project After, string Description, string? CoalesceKey);

    private sealed class Batch(Document owner, int generation) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            owner.EndBatch(generation);
        }
    }

    private readonly object _gate = new();
    private readonly List<Entry> _undo = [];
    private readonly List<Entry> _redo = [];
    private Project _project;
    private int _version;
    private int _batchDepth;
    private int _generation;
    private Project? _batchStart;
    private string _batchDescription = string.Empty;
    private Entry? _coalescible;

    public Document(Project initial)
    {
        _project = initial;
    }

    /// <summary>Raised after every executed, undone, redone or reset change.</summary>
    public event EventHandler<DocumentChangedEventArgs>? Changed;

    public Project Project
    {
        get { lock (_gate) return _project; }
    }

    /// <summary>Increases on every change, including undo, redo and reset.</summary>
    public int Version
    {
        get { lock (_gate) return _version; }
    }

    public bool CanUndo
    {
        get { lock (_gate) return _batchDepth == 0 && _undo.Count > 0; }
    }

    public bool CanRedo
    {
        get { lock (_gate) return _batchDepth == 0 && _redo.Count > 0; }
    }

    public string? UndoDescription
    {
        get { lock (_gate) return _undo.Count > 0 ? _undo[^1].Description : null; }
    }

    public string? RedoDescription
    {
        get { lock (_gate) return _redo.Count > 0 ? _redo[^1].Description : null; }
    }

    public CommandResult Execute(ProjectCommand command) =>
        Execute(command.Description, command.Apply, command.CoalesceKey);

    /// <summary>
    /// Applies <paramref name="change"/> to the current project. A <see cref="CommandRejectedException"/> becomes a
    /// failed result; any other exception propagates and leaves the document untouched.
    /// </summary>
    public CommandResult Execute(string description, Func<Project, Project> change, string? coalesceKey = null)
    {
        DocumentChangedEventArgs raised;
        CommandResult result;
        lock (_gate)
        {
            Project next;
            try
            {
                next = change(_project);
            }
            catch (CommandRejectedException rejected)
            {
                return CommandResult.Failure(description, rejected.Message);
            }

            if (ReferenceEquals(next, _project) || next.Equals(_project))
                return new CommandResult(true, description, null, ChangeSet.Empty);

            var before = _project;
            var changes = ChangeSet.Between(before, next);
            _project = next;
            _version++;
            _redo.Clear();
            if (_batchDepth == 0)
                Record(before, next, description, coalesceKey);
            raised = new DocumentChangedEventArgs(DocumentChangeKind.Executed, changes, next, _version);
            result = new CommandResult(true, description, null, changes);
        }

        Changed?.Invoke(this, raised);
        return result;
    }

    /// <summary>
    /// Changes the current project without recording history or clearing redo, for view state that is stored in the
    /// project but is not an edit (the active workspace, the active design state).
    /// </summary>
    public void Amend(Func<Project, Project> change)
    {
        DocumentChangedEventArgs raised;
        lock (_gate)
        {
            var next = change(_project);
            if (ReferenceEquals(next, _project) || next.Equals(_project))
                return;

            var changes = ChangeSet.Between(_project, next);
            _project = next;
            _version++;
            raised = new DocumentChangedEventArgs(DocumentChangeKind.Executed, changes, next, _version);
        }

        Changed?.Invoke(this, raised);
    }

    public bool Undo() => Step(undo: true);

    public bool Redo() => Step(undo: false);

    /// <summary>Groups every command executed until the returned object is disposed into one undo step.</summary>
    public IDisposable BeginBatch(string description)
    {
        lock (_gate)
        {
            if (_batchDepth == 0)
            {
                _batchStart = _project;
                _batchDescription = description;
                _coalescible = null;
            }

            _batchDepth++;
            return new Batch(this, _generation);
        }
    }

    /// <summary>Replaces the project and clears all history, as a load does.</summary>
    public void Reset(Project project)
    {
        DocumentChangedEventArgs raised;
        lock (_gate)
        {
            var changes = ChangeSet.Between(_project, project);
            _project = project;
            _undo.Clear();
            _redo.Clear();
            _batchDepth = 0;
            _batchStart = null;
            _coalescible = null;
            _generation++;
            _version++;
            raised = new DocumentChangedEventArgs(DocumentChangeKind.Reset, changes, project, _version);
        }

        Changed?.Invoke(this, raised);
    }

    private bool Step(bool undo)
    {
        DocumentChangedEventArgs raised;
        lock (_gate)
        {
            var from = undo ? _undo : _redo;
            if (_batchDepth > 0 || from.Count == 0)
                return false;

            var entry = from[^1];
            from.RemoveAt(from.Count - 1);
            (undo ? _redo : _undo).Add(entry);
            var previous = _project;
            _project = undo ? entry.Before : entry.After;
            _coalescible = null;
            _version++;
            raised = new DocumentChangedEventArgs(
                undo ? DocumentChangeKind.Undone : DocumentChangeKind.Redone,
                ChangeSet.Between(previous, _project),
                _project,
                _version);
        }

        Changed?.Invoke(this, raised);
        return true;
    }

    private void EndBatch(int generation)
    {
        lock (_gate)
        {
            if (generation != _generation || _batchDepth == 0)
                return;
            if (--_batchDepth > 0)
                return;

            var start = _batchStart!;
            _batchStart = null;
            if (!start.Equals(_project))
                Record(start, _project, _batchDescription, null);
        }
    }

    private void Record(Project before, Project after, string description, string? coalesceKey)
    {
        if (coalesceKey is not null && _coalescible is { } top && top.CoalesceKey == coalesceKey
            && _undo.Count > 0 && ReferenceEquals(_undo[^1], top))
        {
            var merged = top with { After = after };
            if (merged.After.Equals(merged.Before))
            {
                _undo.RemoveAt(_undo.Count - 1);
                _coalescible = null;
                return;
            }

            _undo[^1] = merged;
            _coalescible = merged;
            return;
        }

        var entry = new Entry(before, after, description, coalesceKey);
        _undo.Add(entry);
        if (_undo.Count > MaxHistory)
            _undo.RemoveAt(0);
        _coalescible = coalesceKey is null ? null : entry;
    }
}
