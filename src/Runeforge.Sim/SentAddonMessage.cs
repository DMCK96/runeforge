namespace Runeforge.Sim;

/// <summary>One <c>SendAddonMessage(prefix, message, channel, target)</c> call the simulated panel made.</summary>
public sealed record SentAddonMessage(string Prefix, string Message, string Channel, string? Target);
