using Recorder.Core.Messages;

namespace Recorder.Core.Icd;

/// <summary>
/// The content of an ICD, as data. It contains no code, and does not depend on the file that it was read from.
/// It can be stored as JSON, so that a recording stays readable after the ICD has changed.
/// </summary>
/// <param name="Messages">The messages that are sent on their own.</param>
/// <param name="Types">Every message and structure, by full name such as <c>oven.v1.OvenReading</c>.</param>
/// <param name="Enums">Every enum, by full name.</param>
public sealed record IcdCatalog(
    string Name,
    string Version,
    IReadOnlyList<IcdMessage> Messages,
    IReadOnlyDictionary<string, IcdType> Types,
    IReadOnlyDictionary<string, IcdEnum> Enums);

/// <summary>A message that is sent on its own.</summary>
/// <param name="TypeName">Its full name, which is a key of <see cref="IcdCatalog.Types"/>.</param>
/// <param name="Name">Name in the UI: the short name, or the full name if two modules use the same one.</param>
/// <param name="Module">Package without its version, such as <c>oven</c>.</param>
/// <param name="Address">Null if the ICD defines no address.</param>
public sealed record IcdMessage(
    string TypeName, string Name, string Module, string Sender, string Receiver, double? RateHz, Address? Address);

/// <summary>The fields of a message or a structure, in the order of the ICD.</summary>
public sealed record IcdType(string FullName, string Description, IReadOnlyList<IcdField> Fields);

/// <param name="TypeName">Full name of the type or enum, or null for a simple type.</param>
/// <param name="Repeated">True for a list and for a map. A map is a list of entries with the fields 1 (key) and 2 (value).</param>
/// <param name="Optional">True if "not set" differs from the default value. Always true for a structure and in a oneof.</param>
/// <param name="OneOf">Name of the group of which at most one field is set, or null.</param>
public sealed record IcdField(
    int Number, string Name, FieldKind Kind, string? TypeName, bool Repeated, bool Map, bool Optional, string? OneOf,
    string Description, string? Unit, double? Min, double? Max);

/// <summary>The types of a field, which also define how it is written in the bytes.</summary>
public enum FieldKind
{
    Double,
    Float,
    Int32,
    Int64,
    UInt32,
    UInt64,
    SInt32,
    SInt64,
    Fixed32,
    Fixed64,
    SFixed32,
    SFixed64,
    Bool,
    String,
    Bytes,
    Enum,
    Message,
}

public sealed record IcdEnum(string FullName, string Description, IReadOnlyList<IcdEnumValue> Values);

public sealed record IcdEnumValue(int Number, string Name, string Description);
