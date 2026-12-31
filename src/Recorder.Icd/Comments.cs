using System.Reflection;
using Google.Protobuf.Reflection;

namespace Recorder.Icd;

/// <summary>The comments of the author of the ICD. They are in a different place in each kind of file.</summary>
internal interface IComments
{
    string Of(MessageDescriptor message);

    string Of(FieldDescriptor field);

    string Of(EnumDescriptor type);

    string Of(EnumValueDescriptor value);
}

/// <summary>Comments in the definitions, as <c>buf</c> writes them.</summary>
internal sealed class SourceComments : IComments
{
    public string Of(MessageDescriptor message) => Text(message.Declaration);

    public string Of(FieldDescriptor field) => Text(field.Declaration);

    public string Of(EnumDescriptor type) => Text(type.Declaration);

    public string Of(EnumValueDescriptor value) => Text(value.Declaration);

    private static string Text(DescriptorDeclaration? declaration) => declaration?.LeadingComments ?? "";
}

/// <summary>Comments in the documentation file of a NuGet package, by the name of the C# member.</summary>
internal sealed class DocumentationComments(IReadOnlyDictionary<string, string> comments) : IComments
{
    public string Of(MessageDescriptor message) => Comment('T', message.ClrType, "");

    public string Of(FieldDescriptor field)
    {
        // The name of the C# property is known from its constant, such as TemperatureFieldNumber = 2.
        const string suffix = "FieldNumber";
        var constant = Constants(field.ContainingType.ClrType)
            .FirstOrDefault(c => c.Name.EndsWith(suffix, StringComparison.Ordinal) && Equals(c.GetRawConstantValue(), field.FieldNumber));
        return constant is null ? "" : Comment('P', field.ContainingType.ClrType, $".{constant.Name[..^suffix.Length]}");
    }

    public string Of(EnumDescriptor type) => Comment('T', type.ClrType, "");

    public string Of(EnumValueDescriptor value)
    {
        var constant = Constants(value.EnumDescriptor.ClrType)
            .FirstOrDefault(c => c.GetCustomAttribute<OriginalNameAttribute>()?.Name == value.Name);
        return constant is null ? "" : Comment('F', value.EnumDescriptor.ClrType, $".{constant.Name}");
    }

    private string Comment(char kind, Type? type, string member) =>
        comments.GetValueOrDefault($"{kind}:{type?.FullName?.Replace('+', '.')}{member}", "");

    private static IEnumerable<FieldInfo> Constants(Type? type) =>
        type?.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral) ?? [];
}
