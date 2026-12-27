#nullable enable

using Fistix.TaskManager.AiLayer.Shared;
using Fistix.TaskManager.Core.Abstractions.Repositories;
using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.DomainModel.Constants;
using Fistix.TaskManager.Core.Exceptions;
using Fistix.TaskManager.ServiceLayer.Notifications;
using Fistix.TaskManager.ServiceLayer.Tests.Fakes;
using Fistix.TaskManager.ServiceLayer.Todos;
using Fistix.TaskManager.ViewModel.Commands.Todos;
using Fistix.TaskManager.ViewModel.Queries.Todos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fistix.TaskManager.ServiceLayer.Tests;

public class SprintOptimizerStartAndOwnershipTests
{
    [Fact]
    public async Task Start_Throws_WhenFeatureDisabled()
    {
        var (_, user) = TestFakes.CreateUser();
        var handler = new OptimizeSprintCommandHandler(
            new FakeJobRepository(),
            user,
            new AiConfiguration { Features = { EnableAgents = false } },
            new NullSprintOptimizerNotifier(),
            NullLogger<OptimizeSprintCommandHandler>.Instance);

        await Assert.ThrowsAsync<FeatureDisabledException>(() =>
            handler.Handle(new OptimizeSprintCommand(), CancellationToken.None));
    }

    [Fact]
    public async Task Start_Throws_WhenActiveJobExists()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var active = MakeJob(ownerId, AiBatchJobStatus.Running);
        var handler = new OptimizeSprintCommandHandler(
            new FakeJobRepository(active),
            user,
            new AiConfiguration { Features = { EnableAgents = true } },
            new NullSprintOptimizerNotifier(),
            NullLogger<OptimizeSprintCommandHandler>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.Handle(new OptimizeSprintCommand(), CancellationToken.None));
    }

    [Fact]
    public async Task Start_QueuesJob_ForOwner()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var repo = new FakeJobRepository();
        var handler = new OptimizeSprintCommandHandler(
            repo,
            user,
            new AiConfiguration { Features = { EnableAgents = true } },
            new NullSprintOptimizerNotifier(),
            NullLogger<OptimizeSprintCommandHandler>.Instance);

        var result = await handler.Handle(new OptimizeSprintCommand { MaxTasks = 8, DurationDays = 10 }, CancellationToken.None);

        Assert.Equal(AiBatchJobStatus.Pending, result.Payload.Status);
        Assert.Single(repo.Items);
        Assert.Equal(ownerId, repo.Items[0].CreatedByUserId);
    }

    [Fact]
    public async Task GetJob_ThrowsForbidden_WhenOtherUser()
    {
        var (_, user) = TestFakes.CreateUser();
        var job = MakeJob(Guid.NewGuid(), AiBatchJobStatus.AwaitingApproval);
        var handler = new GetSprintOptimizerJobQueryHandler(new FakeJobRepository(job), user);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            handler.Handle(new GetSprintOptimizerJobQuery { JobExternalId = job.ExternalId }, CancellationToken.None));
    }

    [Fact]
    public async Task Cancel_ThrowsForbidden_WhenOtherUser()
    {
        var (_, user) = TestFakes.CreateUser();
        var job = MakeJob(Guid.NewGuid(), AiBatchJobStatus.Running);
        var handler = new CancelSprintOptimizerJobCommandHandler(
            new FakeJobRepository(job),
            user,
            new NullSprintOptimizerNotifier());

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            handler.Handle(new CancelSprintOptimizerJobCommand { JobExternalId = job.ExternalId }, CancellationToken.None));
    }

    private static SprintOptimizerJob MakeJob(Guid ownerId, string status)
    {
        var job = new SprintOptimizerJob
        {
            CreatedByUserId = ownerId,
            Status = status,
            MaxTasks = 5,
            DurationDays = 14
        };
        job.GenerateNewExternalId();
        return job;
    }

    private sealed class FakeJobRepository : ISprintOptimizerJobRepository
    {
        public FakeJobRepository(params SprintOptimizerJob[] jobs) => Items.AddRange(jobs);
        public List<SprintOptimizerJob> Items { get; } = [];

        public Task CreateAsync(SprintOptimizerJob job, CancellationToken cancellationToken)
        {
            Items.Add(job);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(SprintOptimizerJob job, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<SprintOptimizerJob?> GetByExternalIdAsync(Guid externalId, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(j => j.ExternalId == externalId));

        public Task<SprintOptimizerJob?> GetActiveByOwnerAsync(Guid ownerExternalId, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(j =>
                j.CreatedByUserId == ownerExternalId
                && j.Status is AiBatchJobStatus.Pending or AiBatchJobStatus.Running or AiBatchJobStatus.AwaitingApproval));

        public Task<IReadOnlyList<SprintOptimizerJob>> GetRunnableAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<SprintOptimizerJob>>([]);

        public Task<IReadOnlyList<SprintOptimizerJob>> GetStaleRunningAsync(TimeSpan staleAfter, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<SprintOptimizerJob>>([]);
    }
}
