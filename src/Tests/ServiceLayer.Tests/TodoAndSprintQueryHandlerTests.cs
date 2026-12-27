#nullable enable

using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.Exceptions;
using Fistix.TaskManager.ServiceLayer.Tests.Fakes;
using Fistix.TaskManager.ServiceLayer.Todos;
using Fistix.TaskManager.ViewModel.Queries.Todos;

namespace Fistix.TaskManager.ServiceLayer.Tests;

public class TodoAndSprintQueryHandlerTests
{
    [Fact]
    public async Task GetAllTodos_ReturnsOnlyOwnerTasks_ForNonAdmin()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var other = Guid.NewGuid();
        var mine = TestFakes.MakeTodo(ownerId, "Mine");
        var theirs = TestFakes.MakeTodo(other, "Theirs");
        var handler = new GetAllTodoTasksQueryHandler(TestFakes.CreateMapper(), new FakeTodoRepository([mine, theirs]), user);

        var result = await handler.Handle(new GetAllTodoTasksQuery(), CancellationToken.None);

        Assert.Single(result.Payload);
        Assert.Equal(mine.ExternalId, result.Payload[0].ExternalId);
    }

    [Fact]
    public async Task GetAllTodos_ReturnsAllTasks_ForAdmin()
    {
        var (_, admin) = TestFakes.CreateUser(isAdmin: true);
        var a = TestFakes.MakeTodo(Guid.NewGuid(), "A");
        var b = TestFakes.MakeTodo(Guid.NewGuid(), "B");
        var handler = new GetAllTodoTasksQueryHandler(TestFakes.CreateMapper(), new FakeTodoRepository([a, b]), admin);

        var result = await handler.Handle(new GetAllTodoTasksQuery(), CancellationToken.None);

        Assert.Equal(2, result.Payload.Count);
    }

    [Fact]
    public async Task GetSprints_ReturnsOnlyOwnerSprints()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var repo = new FakeSprintRepository();
        var mine = MakeSprint(ownerId, "Mine");
        var theirs = MakeSprint(Guid.NewGuid(), "Theirs");
        repo.Items.AddRange([mine, theirs]);
        var handler = new GetSprintsQueryHandler(repo, user);

        var result = await handler.Handle(new GetSprintsQuery(), CancellationToken.None);

        Assert.Single(result.Payload);
        Assert.Equal(mine.ExternalId, result.Payload[0].ExternalId);
    }

    [Fact]
    public async Task GetSprint_ThrowsForbidden_WhenOtherUser()
    {
        var (_, user) = TestFakes.CreateUser();
        var repo = new FakeSprintRepository();
        var sprint = MakeSprint(Guid.NewGuid(), "Secret");
        repo.Items.Add(sprint);
        var handler = new GetSprintQueryHandler(repo, user);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            handler.Handle(new GetSprintQuery { ExternalId = sprint.ExternalId }, CancellationToken.None));
    }

    [Fact]
    public async Task GetSprint_AllowsAdmin()
    {
        var (_, admin) = TestFakes.CreateUser(isAdmin: true);
        var repo = new FakeSprintRepository();
        var sprint = MakeSprint(Guid.NewGuid(), "Any");
        repo.Items.Add(sprint);
        var handler = new GetSprintQueryHandler(repo, admin);

        var result = await handler.Handle(new GetSprintQuery { ExternalId = sprint.ExternalId }, CancellationToken.None);

        Assert.Equal(sprint.ExternalId, result.Payload.ExternalId);
    }

    private static Sprint MakeSprint(Guid ownerId, string name)
    {
        var sprint = new Sprint
        {
            Name = name,
            StartDate = DateTime.UtcNow.Date,
            EndDate = DateTime.UtcNow.Date.AddDays(14),
            CreatedByUserId = ownerId
        };
        sprint.GenerateNewExternalId();
        return sprint;
    }
}
