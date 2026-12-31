using Recorder.Core.Ports;

namespace Recorder.Core.Icd;

/// <summary>The loaded ICD. A recording or a replay holds it, so that it cannot be replaced at the same time.</summary>
public sealed class CurrentIcd(IIcdLoader loader, ICatalogStore store)
{
    private readonly Lock _lock = new();
    private IcdCatalog? _catalog = store.Read();
    private int _holders;

    /// <summary>Null until the user loads an ICD.</summary>
    public IcdCatalog? Catalog
    {
        get
        {
            lock (_lock)
            {
                return _catalog;
            }
        }
    }

    /// <summary>Loads and stores another ICD. If the result is an issue, the current ICD stays.</summary>
    public Outcome<IcdCatalog> Replace(ReadOnlyMemory<byte> file, IcdIdentity? identity)
    {
        lock (_lock)
        {
            if (_holders > 0)
            {
                return new Issue("icd-in-use");
            }

            var loaded = loader.Load(file, identity);
            if (loaded.Value is { } catalog)
            {
                try
                {
                    store.Write(catalog);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return new Issue("icd-not-stored", ("reason", ex.Message));
                }

                _catalog = catalog;
            }

            return loaded;
        }
    }

    /// <summary>Prevents a replacement until the result is disposed.</summary>
    public IDisposable Hold()
    {
        lock (_lock)
        {
            _holders++;
        }

        return new Holder(this);
    }

    private sealed class Holder(CurrentIcd icd) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            lock (icd._lock)
            {
                if (!_disposed)
                {
                    _disposed = true;
                    icd._holders--;
                }
            }
        }
    }
}
