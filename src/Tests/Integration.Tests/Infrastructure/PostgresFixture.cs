using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.DataLayer;
using Microsoft.EntityFrameworkCore;
using Pgvector.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace Fistix.TaskManager.Integration.Tests.Infrastructure;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .WithDatabase("taskdb")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder()
        .WithImage("heidiks/rabbitmq-delayed-message-exchange:latest")
        .WithPortBinding(15672, true)
        .Build();

    public string ConnectionString => _postgres.GetConnectionString();

    public string RabbitMqConnectionString => _rabbit.GetConnectionString();

    public Guid OtherUserExternalId { get; private set; }

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _rabbit.StartAsync());
        await using var db = CreateWriteContext();
        await db.Database.MigrateAsync();
        OtherUserExternalId = await EnsureOtherUserAsync(db);
    }

    public async Task DisposeAsync()
    {
        await _rabbit.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public WriteEfContext CreateWriteContext()
    {
        var options = new DbContextOptionsBuilder<WriteEfContext>()
            .UseNpgsql(ConnectionString, o => o.UseVector())
            .Options;
        return new WriteEfContext(options);
    }

    public ReadEfContext CreateReadContext()
    {
        var options = new DbContextOptionsBuilder<ReadEfContext>()
            .UseNpgsql(ConnectionString, o => o.UseVector())
            .Options;
        return new ReadEfContext(options);
    }

    private static async Task<Guid> EnsureOtherUserAsync(WriteEfContext db)
    {
        var existing = await db.UserProfiles.FirstOrDefaultAsync(u => u.EmailAddress == TestUsers.OtherEmail);
        if (existing is not null)
        {
            return existing.ExternalId;
        }

        var other = new UserProfile
        {
            Name = "other",
            EmailAddress = TestUsers.OtherEmail,
            IsAdmin = false
        };
        other.GenerateNewExternalId();
        db.UserProfiles.Add(other);
        await db.SaveChangesAsync();
        return other.ExternalId;
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
