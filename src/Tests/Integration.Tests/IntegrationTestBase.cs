using Fistix.TaskManager.Integration.Tests.Infrastructure;

namespace Fistix.TaskManager.Integration.Tests;

[Collection(PostgresCollection.Name)]
public abstract class IntegrationTestBase : IAsyncLifetime
{
    protected IntegrationTestBase(PostgresFixture postgres) => Postgres = postgres;

    protected PostgresFixture Postgres { get; }

    public Task InitializeAsync()
    {
        TestBusScope.Begin();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        TestBusScope.End();
        return Task.CompletedTask;
    }
}
