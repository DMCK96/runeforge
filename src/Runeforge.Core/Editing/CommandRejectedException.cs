namespace Runeforge.Core.Editing;

/// <summary>Thrown by a command that refuses to apply; the message is the reason shown to the user.</summary>
public sealed class CommandRejectedException : Exception
{
    public CommandRejectedException(string reason)
        : base(reason)
    {
    }
}
