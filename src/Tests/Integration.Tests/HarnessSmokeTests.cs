using Fistix.TaskManager.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Fistix.TaskManager.Integration.Tests;

public sealed class HarnessSmokeTests : IntegrationTestBase
{
    public HarnessSmokeTests(PostgresFixture postgres) : base(postgres) { }

    private PostgresFixture _postgres => Postgres;

    [Fact]
    public async Task Migrations_SeedDevAndAdminProfiles()
    {
        await using var db = _postgres.CreateWriteContext();
        var emails = await db.UserProfiles.Select(u => u.EmailAddress).ToListAsync();

        Assert.Contains(TestUsers.DevEmail, emails);
        Assert.Contains(TestUsers.AdminEmail, emails);
        Assert.Contains(TestUsers.OtherEmail, emails);
    }
}
