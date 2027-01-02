using MessageTransport;
using Recorder.Core.Filters;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core.Sending;

namespace Recorder.Core.Recording;

/// <summary>Decides for each received message whether the plan includes it.</summary>
internal sealed class MessageSelector
{
    private readonly IMessageCodec _codec;
    private readonly MessageRecognizer _recognizer;
    private readonly Dictionary<string, IcdMessage> _messages;
    private readonly Dictionary<string, MessageFilter?> _filters = new(StringComparer.Ordinal);

    private MessageSelector(IcdCatalog icd, IMessageCodec codec, MessageRecognizer recognizer) =>
        (Icd, _codec, _recognizer, _messages) = (icd, codec, recognizer, icd.Messages.ToDictionary(m => m.TypeName));

    /// <summary>The ICD with the address that each message has in this recording.</summary>
    public IcdCatalog Icd { get; }

    /// <summary>Says for a message that this program sent that it is left out.</summary>
    public required Predicate<TransportMessage> LeavesOut { get; init; }

    /// <summary>The addresses to receive.</summary>
    public required IReadOnlyList<Address> Addresses { get; init; }

    public static Outcome<MessageSelector> Create(RecordingPlan plan, IcdCatalog icd, ITransport transport, IMessageCodec codec)
    {
        if (plan.Messages.Count == 0 && plan.OtherAddresses.Count == 0)
        {
            return new Issue("plan-empty");
        }

        var messages = icd.Messages.ToDictionary(m => m.TypeName);
        var filters = new Dictionary<string, MessageFilter?>(StringComparer.Ordinal);
        foreach (var planned in plan.Messages)
        {
            if (!messages.TryGetValue(planned.TypeName, out var message))
            {
                return new Issue("plan-message-missing", ("message", planned.TypeName));
            }

            if ((planned.Address ?? message.Address) is not { } address || !IsComplete(address, transport))
            {
                return new Issue("plan-address-required", ("message", message.TypeName));
            }

            messages[planned.TypeName] = message with { Address = address };
            filters[planned.TypeName] = null;
            if (!string.IsNullOrWhiteSpace(planned.Filter))
            {
                var filter = MessageFilter.Create(planned.Filter, icd, [planned.TypeName]);
                if (filter.Issue is { } issue)
                {
                    return issue with { Parameters = issue.Parameters.Append(new("message", message.TypeName)).ToDictionary() };
                }

                filters[planned.TypeName] = filter.Value;
            }
        }

        if (plan.OtherAddresses.Any(a => !IsComplete(a, transport)))
        {
            return new Issue("plan-other-address-required");
        }

        icd = icd with { Messages = [.. icd.Messages.Select(m => messages[m.TypeName])] };
        var recognizer = new MessageRecognizer(icd, transport.AddressRules);
        var selector = new MessageSelector(icd, codec, recognizer)
        {
            LeavesOut = plan.IncludeReplayed ? _ => false : message => SentMark.IsOn(message, transport),
            Addresses = [.. filters.Keys.Select(name => messages[name].Address!).Concat(plan.OtherAddresses).Distinct()],
        };
        foreach (var (name, filter) in filters)
        {
            selector._filters[name] = filter;
        }

        return selector;
    }

    /// <summary>
    /// A message that cannot be recognized or decoded is included: it can be the reason for the investigation.
    /// </summary>
    public Selection Select(DateTimeOffset time, TransportMessage message, out string? typeName)
    {
        if (LeavesOut(message))
        {
            typeName = null;
            return Selection.Replayed;
        }

        typeName = _recognizer.Recognize(message.Address, message.TypeHint).Message?.TypeName;
        if (typeName is null)
        {
            return Selection.Included;
        }

        // Another message of the ICD can use the same address.
        if (!_filters.TryGetValue(typeName, out var filter))
        {
            return Selection.NotChosen;
        }

        if (filter is null)
        {
            return Selection.Included;
        }

        var filtered = new FilteredMessage(new RecordedMessage(time, typeName, message), _messages[typeName], message.Body.Length, Icd, _codec);
        return filter.Matches(filtered) || filtered.Decoded!.Error is not null ? Selection.Included : Selection.Rejected;
    }

    private static bool IsComplete(Address address, ITransport transport) =>
        transport.Description.AddressParts.Where(p => p.Required).All(p => address.Parts.GetValueOrDefault(p.Name, "") != "");
}

internal enum Selection
{
    Included,

    /// <summary>The filter of the user does not match.</summary>
    Rejected,

    /// <summary>This program sent it, and the user does not want such messages.</summary>
    Replayed,

    /// <summary>The user did not choose this message.</summary>
    NotChosen,
}
