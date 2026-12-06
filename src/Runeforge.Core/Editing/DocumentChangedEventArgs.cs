using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Why the document's project changed.</summary>
public enum DocumentChangeKind
{
    Executed,
    Undone,
    Redone,
    Reset,
}

/// <summary>Raised after every change to a <see cref="Document"/>.</summary>
public sealed class DocumentChangedEventArgs : EventArgs
{
    public DocumentChangedEventArgs(DocumentChangeKind kind, ChangeSet changes, Project project, int version)
    {
        Kind = kind;
        Changes = changes;
        Project = project;
        Version = version;
    }

    public DocumentChangeKind Kind { get; }

    public ChangeSet Changes { get; }

    public Project Project { get; }

    public int Version { get; }
}
