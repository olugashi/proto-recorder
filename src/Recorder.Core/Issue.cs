using System.Text.Json.Serialization;

namespace Recorder.Core;

/// <summary>An expected problem that the user can solve. The UI writes the text for the code.</summary>
[method: JsonConstructor]
public sealed record Issue(string Code, IReadOnlyDictionary<string, string> Parameters)
{
    public Issue(string code, params (string Name, string Value)[] parameters)
        : this(code, parameters.ToDictionary(p => p.Name, p => p.Value))
    {
    }
}

/// <summary>The result of an operation that can fail for a reason that the user can solve: a value or an issue.</summary>
public sealed record Outcome<T>
    where T : class
{
    private Outcome(T? value, Issue? issue) => (Value, Issue) = (value, issue);

    public T? Value { get; }

    public Issue? Issue { get; }

    public static implicit operator Outcome<T>(T value) => new(value, null);

    public static implicit operator Outcome<T>(Issue issue) => new(null, issue);
}
