namespace MessageTransport.Tests;

public class InMemoryTransportTests : TransportContractTests
{
    protected override Task<IEnvironment> StartAsync() => Task.FromResult<IEnvironment>(new Environment());

    private sealed class Environment : IEnvironment
    {
        private readonly InMemoryTransport _transport = new();

        public ITransport Transport => _transport;

        public ConnectionSettings Settings { get; } = new(new Dictionary<string, string>());

        public ConnectionSettings WrongSettings { get; } = new(new Dictionary<string, string> { ["password"] = "wrong" });

        public Address NewAddress() => new(new Dictionary<string, string> { ["topic"] = Guid.NewGuid().ToString() });

        public Task CreateAsync(Address address)
        {
            _transport.Create(address);
            return Task.CompletedTask;
        }

        public Task BreakConnectionsAsync()
        {
            _transport.Break();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
