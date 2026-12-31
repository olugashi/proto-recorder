namespace Recorder.Core.Filters;

/// <summary>The names in a filter for what is known about a message besides its content. See docs/ux/investigate.md.</summary>
internal static class MessageLevel
{
    public const string Module = "$module";
    public const string Message = "$message";
    public const string Sender = "$sender";
    public const string Receiver = "$receiver";
    public const string Address = "$address";
    public const string Time = "$time";
    public const string Size = "$size";
    public const string Property = "$property";
    public const string Hint = "$hint";
    public const string Recognized = "$recognized";
    public const string Damaged = "$damaged";

    public static IReadOnlySet<string> All { get; } =
        new HashSet<string> { Module, Message, Sender, Receiver, Address, Time, Size, Property, Hint, Recognized, Damaged };
}
