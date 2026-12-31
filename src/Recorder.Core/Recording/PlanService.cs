using Recorder.Core.Ports;

namespace Recorder.Core.Recording;

/// <summary>The plans that the user saved.</summary>
public sealed class PlanService(ISettingsStore store)
{
    private readonly Lock _lock = new();

    public IReadOnlyList<SavedPlan> All => store.Plans;

    /// <summary>Adds the plan, or replaces the one with the same name.</summary>
    public Issue? Save(SavedPlan plan)
    {
        var name = plan.Name.Trim();
        if (name == "")
        {
            return new Issue("plan-name-required");
        }

        lock (_lock)
        {
            store.WritePlans([.. Without(name), plan with { Name = name }]);
        }

        return null;
    }

    public void Delete(string name)
    {
        lock (_lock)
        {
            store.WritePlans([.. Without(name)]);
        }
    }

    private IEnumerable<SavedPlan> Without(string name) =>
        store.Plans.Where(p => !p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
