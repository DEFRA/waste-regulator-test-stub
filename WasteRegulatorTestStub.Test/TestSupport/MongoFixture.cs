using EphemeralMongo;
using WasteRegulatorTestStub.Test.TestSupport;

[assembly: AssemblyFixture(typeof(MongoFixture))]

namespace WasteRegulatorTestStub.Test.TestSupport;

/// <summary>
/// One real mongod for the whole test run, so the stub stores and queries events exactly as it does
/// in CDP. Each test uses its own database on it.
/// </summary>
public sealed class MongoFixture : IAsyncLifetime
{
    private IMongoRunner? _runner;

    public string ConnectionString =>
        _runner?.ConnectionString ?? throw new InvalidOperationException("mongod has not started.");

    public async ValueTask InitializeAsync() => _runner = await MongoRunner.RunAsync(new MongoRunnerOptions());

    public ValueTask DisposeAsync()
    {
        _runner?.Dispose();
        return ValueTask.CompletedTask;
    }
}
