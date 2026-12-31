namespace Recorder.Core.Search;

/// <summary>
/// The numbers of the messages that match, in ascending order. One thread adds, others read at the same time.
/// </summary>
internal sealed class MatchList
{
    private readonly Lock _lock = new();
    private readonly List<long> _numbers = [];

    public long Count
    {
        get
        {
            lock (_lock)
            {
                return _numbers.Count;
            }
        }
    }

    public void Add(IReadOnlyList<long> numbers)
    {
        lock (_lock)
        {
            _numbers.AddRange(numbers);
        }
    }

    public IReadOnlyList<long> Slice(long from, int count)
    {
        lock (_lock)
        {
            var start = (int)Math.Clamp(from, 0, _numbers.Count);
            return _numbers.GetRange(start, Math.Min(count, _numbers.Count - start));
        }
    }

    /// <summary>The index of the first match that is not before the message with this number.</summary>
    public long IndexOf(long number)
    {
        lock (_lock)
        {
            var index = _numbers.BinarySearch(number);
            return index < 0 ? ~index : index;
        }
    }
}
