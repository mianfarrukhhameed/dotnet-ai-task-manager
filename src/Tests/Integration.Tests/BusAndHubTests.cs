using System.Net;
using System.Net.Http.Json;
using Fistix.TaskManager.Contracts.Notifications;
using Fistix.TaskManager.Core.DomainModel.Constants;
using Fistix.TaskManager.Integration.Tests.Infrastructure;
using Fistix.TaskManager.ViewModel.Commands.Todos;
using Fistix.TaskManager.ViewModel.Dtos;
using MassTransit;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fistix.TaskManager.Integration.Tests;

public sealed class BusAndHubTests : IntegrationTestBase
{
    public BusAndHubTests(PostgresFixture postgres) : base(postgres) { }

    private PostgresFixture _postgres => Postgres;

    [Fact]
    public async Task AiWorker_EmbedsTodo_AfterCreate()
    {
        await using var worker = await AiWorkerTestHost.StartAsync(_postgres);
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(client, $"embed-bus-{Guid.NewGuid():N}");

        await Wait.UntilAsync(async () =>
        {
            await using var db = _postgres.CreateWriteContext();
            var todo = await db.TodoTasks.SingleAsync(t => t.ExternalId == created.ExternalId);
            return await db.TodoEmbeddings.AnyAsync(e => e.TodoId == todo.Id);
        }, TimeSpan.FromSeconds(45), "AiWorker did not persist an embedding.");
    }

    [Fact]
    public async Task AiWorker_ClassifiesTodo_AfterCreate()
    {
        await using var worker = await AiWorkerTestHost.StartAsync(_postgres);
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(client, $"classify-bus-{Guid.NewGuid():N}");

        await Wait.UntilAsync(async () =>
        {
            await using var db = _postgres.CreateWriteContext();
            var todo = await db.TodoTasks.Include(t => t.AiMetadata)
                .SingleAsync(t => t.ExternalId == created.ExternalId);
            return string.Equals(
                todo.AiMetadata?.ClassificationStatus,
                ClassificationStatus.Completed,
                StringComparison.OrdinalIgnoreCase);
        }, TimeSpan.FromSeconds(45), "AiWorker did not persist a completed classification.");

        var status = await client.GetAsync($"/api/ai/classify/{created.ExternalId}");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        var payload = await ApiJson.ReadAsync<TaskClassificationDto>(status);
        Assert.Equal(ClassificationStatus.Completed, payload.Status);
        Assert.Equal("High", payload.SuggestedPriority);
    }

    [Fact]
    public async Task AiWorker_DoesNotReembed_WhenUpdateLeavesTextUnchanged()
    {
        await using var worker = await AiWorkerTestHost.StartAsync(_postgres);
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(client, $"embed-stable-{Guid.NewGuid():N}");

        DateTime? firstUpdatedAt = null;
        DateTime firstCreatedAt = default;
        await Wait.UntilAsync(async () =>
        {
            await using var db = _postgres.CreateWriteContext();
            var todo = await db.TodoTasks.SingleAsync(t => t.ExternalId == created.ExternalId);
            var embedding = await db.TodoEmbeddings.SingleOrDefaultAsync(e => e.TodoId == todo.Id);
            if (embedding is null)
            {
                return false;
            }

            firstCreatedAt = embedding.CreatedAt;
            firstUpdatedAt = embedding.UpdatedAt;
            return true;
        }, TimeSpan.FromSeconds(45), "AiWorker did not persist an embedding.");

        var update = await client.PutAsJsonAsync($"/api/todos/{created.ExternalId}", new UpdateTodoTaskCommand
        {
            ExternalId = created.ExternalId,
            Title = created.Title ?? string.Empty,
            Description = created.Description ?? string.Empty,
            DueDate = (created.DueDate ?? DateTime.UtcNow).AddDays(1),
            Priority = created.Priority ?? "Medium"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        await Task.Delay(TimeSpan.FromSeconds(8));

        await using var afterDb = _postgres.CreateWriteContext();
        var afterTodo = await afterDb.TodoTasks.SingleAsync(t => t.ExternalId == created.ExternalId);
        var afterEmbedding = await afterDb.TodoEmbeddings.SingleAsync(e => e.TodoId == afterTodo.Id);
        Assert.Equal(firstCreatedAt, afterEmbedding.CreatedAt);
        Assert.Equal(firstUpdatedAt, afterEmbedding.UpdatedAt);
    }

    [Fact]
    public async Task ClassificationHub_RejectsAnonymous_AndAcceptsQueryToken()
    {
        await using var factory = new NotificationApiFactory(_postgres);
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var negotiate = await anonymous.PostAsync("/hubs/classification/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, negotiate.StatusCode);

        var received = new TaskCompletionSource<TaskClassificationDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var todoId = Guid.NewGuid();
        await using var connection = BuildHub(factory, "/hubs/classification", "dev");
        connection.On<TaskClassificationDto>("ClassificationUpdated", dto => received.TrySetResult(dto));
        await connection.StartAsync();
        await connection.InvokeAsync("JoinTodo", todoId);

        var bus = factory.Services.GetRequiredService<IBus>();
        await bus.Publish(new TodoClassificationUpdated(
            todoId, ClassificationStatus.Completed, "High", 0.9f, "hub", DateTime.UtcNow));

        var completed = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.Same(received.Task, completed);
        Assert.Equal(todoId, (await received.Task).TodoExternalId);
    }

    [Fact]
    public async Task VoiceHub_RejectsAnonymous()
    {
        await using var factory = new WebApiFactory(_postgres);
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var negotiate = await anonymous.PostAsync("/hubs/voice-transcribe/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, negotiate.StatusCode);
    }

    [Fact]
    public async Task SprintApproveSaga_CompletesAcrossTodoAndAiJobs()
    {
        await using var todoFactory = new TodoApiFactory(_postgres);
        using var todos = todoFactory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(todos, $"saga-{Guid.NewGuid():N}");
        var jobId = await SeedAwaitingApprovalJobAsync(created);

        await using var jobsFactory = new AiJobsApiFactory(_postgres, new Dictionary<string, string?>
        {
            ["Ai:Features:EnableSprintApproveSaga"] = "true"
        });
        using var jobs = jobsFactory.CreateAuthenticatedClient();
        var approve = await jobs.PostAsJsonAsync(
            $"/api/ai/agent/sprint-optimizer/{jobId}/approve",
            new ApproveSprintOptimizerProposalCommand { JobExternalId = jobId });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        SprintOptimizerJobDto? latest = null;
        await Wait.UntilAsync(async () =>
        {
            var poll = await jobs.GetAsync($"/api/ai/agent/sprint-optimizer/{jobId}");
            if (!poll.IsSuccessStatusCode)
            {
                return false;
            }

            latest = await ApiJson.ReadAsync<SprintOptimizerJobDto>(poll);
            if (string.Equals(latest.Status, AiBatchJobStatus.Failed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(latest.Status, AiBatchJobStatus.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Sprint approve saga ended as {latest.Status} ({latest.CurrentPhase}): {latest.LastError}");
            }

            return string.Equals(latest.Status, AiBatchJobStatus.Completed, StringComparison.OrdinalIgnoreCase);
        }, TimeSpan.FromSeconds(60), "Sprint approve saga did not complete.");

        Assert.NotNull(latest?.CreatedSprintId);
    }

    private async Task<Guid> SeedAwaitingApprovalJobAsync(TodoTaskDto todo)
    {
        await using var db = _postgres.CreateWriteContext();
        var proposal = new SprintOptimizerProposalDto
        {
            Reasoning = "Saga proposal",
            SelectedTasks =
            [
                new SprintTaskSummaryDto
                {
                    ExternalId = todo.ExternalId,
                    Title = todo.Title,
                    Priority = "Medium",
                    Status = "Pending",
                    DueDate = todo.DueDate
                }
            ]
        };
        var job = new Fistix.TaskManager.Core.DomainModel.Aggregates.SprintOptimizerJob
        {
            CreatedByUserId = TestUsers.DevExternalId,
            MaxTasks = 8,
            DurationDays = 14,
            Name = "Saga sprint",
            Status = AiBatchJobStatus.AwaitingApproval,
            CurrentPhase = SprintOptimizerPhase.AwaitingApproval,
            ProposalJson = Fistix.TaskManager.ServiceLayer.Todos.SprintOptimizerJobMapper.SerializeProposal(proposal),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        job.GenerateNewExternalId();
        db.SprintOptimizerJobs.Add(job);
        await db.SaveChangesAsync();
        return job.ExternalId;
    }

    private static HubConnection BuildHub(NotificationApiFactory factory, string path, string token)
    {
        var handler = factory.Server.CreateHandler();
        return new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress!, path.TrimStart('/') + $"?access_token={token}"), options =>
            {
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
    }
}
