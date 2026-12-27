#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Fistix.TaskManager.Core.Abstractions.Repositories;
using Fistix.TaskManager.Core.Abstractions.Services;
using Fistix.TaskManager.Core.AutoMapperProfiles;
using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fistix.TaskManager.ServiceLayer.Tests.Fakes;

internal static class TestFakes
{
    public static IMapper CreateMapper()
    {
        var config = new MapperConfiguration(cfg => cfg.AddProfile<TodoTaskProfileMapping>(), NullLoggerFactory.Instance);
        return config.CreateMapper();
    }

    public static (Guid OwnerId, FakeCurrentUser User) CreateUser(bool isAdmin = false)
    {
        var profile = new UserProfile
        {
            Name = isAdmin ? "admin" : "dev",
            EmailAddress = isAdmin ? "admin@test.com" : "dev@test.com",
            IsAdmin = isAdmin
        };
        profile.GenerateNewExternalId();
        return (profile.ExternalId, new FakeCurrentUser(profile));
    }

    public static TodoTask MakeTodo(Guid ownerId, string title = "Task")
    {
        var todo = new TodoTask
        {
            Title = title,
            Description = "Description",
            Priority = "Medium",
            Status = "Pending",
            DueDate = DateTime.UtcNow.Date.AddDays(3),
            CreatedByUserId = ownerId,
            CreatedOn = DateTime.UtcNow,
            Category = "Dev"
        };
        todo.GenerateNewExternalId();
        return todo;
    }
}

internal sealed class FakeCurrentUser(UserProfile profile) : ICurrentUserService
{
    public string Email => profile.EmailAddress;
    public bool HasAdminProfile => profile.IsAdmin;
    public UserProfile UserProfile => profile;
}

internal sealed class FakeTodoRepository : ITodoTaskRepository
{
    public FakeTodoRepository(List<TodoTask>? items = null) => Items = items ?? [];

    public List<TodoTask> Items { get; }

    public Task<bool> Create(TodoTask todoTask, CancellationToken cancellationToken)
    {
        Items.Add(todoTask);
        return Task.FromResult(true);
    }

    public Task CreateManyAsync(IReadOnlyList<TodoTask> todoTasks, CancellationToken cancellationToken)
    {
        Items.AddRange(todoTasks);
        return Task.CompletedTask;
    }

    public Task<bool> Update(TodoTask todoTask, CancellationToken calcellationToken) => Task.FromResult(true);

    public Task<bool> Delete(Guid id, CancellationToken cancellationToken)
    {
        Items.RemoveAll(t => t.ExternalId == id);
        return Task.FromResult(true);
    }

    public Task<int> DeleteByImportTagAsync(Guid ownerExternalId, string importTag, CancellationToken cancellationToken)
        => Task.FromResult(0);

    public Task<TodoTask> Get(Guid id, CancellationToken cancellationToken)
    {
        var todo = Items.FirstOrDefault(t => t.ExternalId == id) ?? throw new NotFoundException();
        return Task.FromResult(todo);
    }

    public Task<List<TodoTask>> GetAll(CancellationToken cancellationToken) => Task.FromResult(Items.ToList());

    public Task<List<TodoTask>> GetByOwner(Guid ownerExternalId, CancellationToken cancellationToken)
        => Task.FromResult(Items.Where(t => t.CreatedByUserId == ownerExternalId).ToList());

    public Task<List<TodoTask>> GetByOwnerAndImportTagAsync(Guid ownerExternalId, string importTag, CancellationToken cancellationToken)
        => Task.FromResult(Items.Where(t => t.CreatedByUserId == ownerExternalId && t.ImportTag == importTag).ToList());

    public Task<IReadOnlyList<TodoImportBatchSummary>> GetImportBatchesByOwnerAsync(Guid ownerExternalId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<TodoImportBatchSummary>>([]);
}

internal sealed class FakeSprintRepository : ISprintRepository
{
    public List<Sprint> Items { get; } = [];

    public Task<bool> Create(Sprint sprint, CancellationToken cancellationToken)
    {
        Items.Add(sprint);
        return Task.FromResult(true);
    }

    public Task<Sprint> Get(Guid externalId, CancellationToken cancellationToken)
    {
        var sprint = Items.FirstOrDefault(s => s.ExternalId == externalId) ?? throw new NotFoundException();
        return Task.FromResult(sprint);
    }

    public Task<List<Sprint>> GetByOwner(Guid ownerExternalId, CancellationToken cancellationToken)
        => Task.FromResult(Items.Where(s => s.CreatedByUserId == ownerExternalId).ToList());
}

internal sealed class FakeMetadataRepository : ITodoAiMetadataRepository
{
    public Dictionary<Guid, TodoAiMetadata> ByExternalId { get; } = [];
    public string? LastSummary { get; private set; }
    public bool WasOverriddenSet { get; private set; }

    public Task<TodoAiMetadata?> GetByTodoExternalIdAsync(Guid todoExternalId, CancellationToken cancellationToken)
        => Task.FromResult(ByExternalId.GetValueOrDefault(todoExternalId));

    public Task UpsertSummaryAsync(int todoId, string summary, string model, CancellationToken cancellationToken)
    {
        LastSummary = summary;
        return Task.CompletedTask;
    }

    public Task MarkClassificationPendingAsync(int todoId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task UpsertClassificationAsync(int todoId, string priority, float confidence, string? reason, string model, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task MarkClassificationFailedAsync(int todoId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SetWasOverriddenAsync(int todoId, bool wasOverridden, CancellationToken cancellationToken)
    {
        WasOverriddenSet = true;
        return Task.CompletedTask;
    }
}

internal sealed class FakeConversationRepository : IAiConversationRepository
{
    public List<AiConversation> Items { get; } = [];

    public Task AddAsync(AiConversation conversation, CancellationToken cancellationToken)
    {
        Items.Add(conversation);
        return Task.CompletedTask;
    }
}
