namespace Runeforge.Core.Editing;

/// <summary>The outcome of executing a command against a document.</summary>
public sealed record CommandResult(bool Ok, string Description, string? Error, ChangeSet Changes)
{
    /// <summary>A refusal: nothing changed.</summary>
    public static CommandResult Failure(string description, string error) =>
        new(false, description, error, ChangeSet.Empty);
}
