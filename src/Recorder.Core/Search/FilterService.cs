using Recorder.Core.Ports;

namespace Recorder.Core.Search;

/// <summary>The filters that the user saved.</summary>
public sealed class FilterService(ISettingsStore store)
{
    private readonly Lock _lock = new();

    public IReadOnlyList<SavedFilter> All => store.Filters;

    /// <summary>Adds the filter, or replaces the one with the same name.</summary>
    public Issue? Save(SavedFilter filter)
    {
        var name = filter.Name.Trim();
        if (name == "")
        {
            return new Issue("filter-name-required");
        }

        lock (_lock)
        {
            store.WriteFilters([.. Without(name), filter with { Name = name }]);
        }

        return null;
    }

    public void Delete(string name)
    {
        lock (_lock)
        {
            store.WriteFilters([.. Without(name)]);
        }
    }

    private IEnumerable<SavedFilter> Without(string name) =>
        store.Filters.Where(f => !f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

/// <param name="Conditions">A message must match all of them.</param>
public sealed record SavedFilter(string Name, IReadOnlyList<string> Conditions);
