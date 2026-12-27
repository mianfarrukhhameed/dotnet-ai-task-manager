using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.DomainModel.Constants;
using Fistix.TaskManager.Integration.Tests.Infrastructure;
using Fistix.TaskManager.ServiceLayer.Todos;
using Fistix.TaskManager.ViewModel.Commands.Knowledge;
using Fistix.TaskManager.ViewModel.Commands.Todos;
using Fistix.TaskManager.ViewModel.Dtos;

namespace Fistix.TaskManager.Integration.Tests;

public sealed class KnowledgeAndJobsApiTests : IntegrationTestBase
{
    public KnowledgeAndJobsApiTests(PostgresFixture postgres) : base(postgres) { }

    private PostgresFixture _postgres => Postgres;

    [Fact]
    public async Task Knowledge_UploadIngestQueryAndDelete()
    {
        await using var factory = new KnowledgeApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var marker = $"ops-runbook-{Guid.NewGuid():N}";
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes($"# Runbook\n\nRestart {marker} after deploy."));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/markdown");
        form.Add(file, "file", "runbook.md");

        var upload = await client.PostAsync("/api/ai/knowledge/documents", form);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var uploaded = await ApiJson.ReadAsync<KnowledgeUploadResultDto>(upload);

        await Wait.UntilAsync(async () =>
        {
            var jobResponse = await client.GetAsync($"/api/ai/knowledge/ingest/{uploaded.Job.ExternalId}");
            if (!jobResponse.IsSuccessStatusCode)
            {
                return false;
            }

            var job = await ApiJson.ReadAsync<KnowledgeIngestJobDto>(jobResponse);
            return string.Equals(job.DocumentStatus, KnowledgeDocumentStatus.Ready, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(job.Status, AiBatchJobStatus.Completed, StringComparison.OrdinalIgnoreCase);
        }, TimeSpan.FromSeconds(45), "Knowledge ingest did not reach Ready.");

        var query = await client.PostAsJsonAsync("/api/ai/knowledge/query", new KnowledgeQueryCommand
        {
            Question = $"How do I restart {marker}?"
        });
        Assert.Equal(HttpStatusCode.OK, query.StatusCode);
        var answer = await ApiJson.ReadAsync<KnowledgeQueryResponseDto>(query);
        Assert.False(string.IsNullOrWhiteSpace(answer.Answer));

        var delete = await client.DeleteAsync($"/api/ai/knowledge/documents/{uploaded.Document.ExternalId}");
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        var missing = await client.GetAsync($"/api/ai/knowledge/documents/{uploaded.Document.ExternalId}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Knowledge_OtherUser_CannotReadDocument()
    {
        await using var factory = new KnowledgeApiFactory(_postgres);
        using var owner = factory.CreateAuthenticatedClient("dev");
        using var other = factory.CreateAuthenticatedClient("other");
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("private notes"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(file, "file", "notes.txt");
        var upload = await owner.PostAsync("/api/ai/knowledge/documents", form);
        upload.EnsureSuccessStatusCode();
        var uploaded = await ApiJson.ReadAsync<KnowledgeUploadResultDto>(upload);

        var response = await other.GetAsync($"/api/ai/knowledge/documents/{uploaded.Document.ExternalId}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Batch_EmbeddingStep_Completes()
    {
        await using var todoFactory = new TodoApiFactory(_postgres);
        using var todoClient = todoFactory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(todoClient, $"batch-{Guid.NewGuid():N}");

        await using var jobsFactory = new AiJobsApiFactory(_postgres);
        using var jobs = jobsFactory.CreateAuthenticatedClient();
        var start = await jobs.PostAsJsonAsync("/api/ai/batch", new StartAiBatchJobCommand
        {
            TodoExternalIds = [created.ExternalId],
            Steps = ["Embedding"],
            BatchSize = 1,
            DelayMsBetweenItems = 0,
            OnlyMissing = true
        });
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var job = await ApiJson.ReadAsync<AiBatchJobDto>(start);

        await Wait.UntilAsync(async () =>
        {
            var poll = await jobs.GetAsync($"/api/ai/batch/{job.ExternalId}");
            if (!poll.IsSuccessStatusCode)
            {
                return false;
            }

            var latest = await ApiJson.ReadAsync<AiBatchJobDto>(poll);
            return string.Equals(latest.Status, AiBatchJobStatus.Completed, StringComparison.OrdinalIgnoreCase);
        }, TimeSpan.FromSeconds(45), "Embedding batch did not complete.");
    }

    [Fact]
    public async Task SprintApprove_PersistsSprint_WhenSagaDisabled()
    {
        await using var todoFactory = new TodoApiFactory(_postgres);
        using var todoClient = todoFactory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(todoClient, $"sprint-{Guid.NewGuid():N}");
        var jobId = await SeedAwaitingApprovalJobAsync(created);

        await using var jobsFactory = new AiJobsApiFactory(_postgres);
        using var jobs = jobsFactory.CreateAuthenticatedClient();
        var approve = await jobs.PostAsJsonAsync(
            $"/api/ai/agent/sprint-optimizer/{jobId}/approve",
            new ApproveSprintOptimizerProposalCommand { JobExternalId = jobId });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        var approved = await ApiJson.ReadAsync<SprintOptimizerJobDto>(approve);
        Assert.Equal(AiBatchJobStatus.Completed, approved.Status);
        Assert.NotNull(approved.CreatedSprintId);

        var sprints = await todoClient.GetAsync("/api/sprints");
        sprints.EnsureSuccessStatusCode();
        var list = await ApiJson.ReadAsync<List<SprintDto>>(sprints);
        Assert.Contains(list, s => s.ExternalId == approved.CreatedSprintId);
    }

    [Fact]
    public async Task SprintJob_OtherUser_IsForbidden()
    {
        await using var todoFactory = new TodoApiFactory(_postgres);
        using var todoClient = todoFactory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(todoClient, $"sprint-forbid-{Guid.NewGuid():N}");
        var jobId = await SeedAwaitingApprovalJobAsync(created);

        await using var jobsFactory = new AiJobsApiFactory(_postgres);
        using var other = jobsFactory.CreateAuthenticatedClient("other");
        var response = await other.GetAsync($"/api/ai/agent/sprint-optimizer/{jobId}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<Guid> SeedAwaitingApprovalJobAsync(TodoTaskDto todo)
    {
        await using var db = _postgres.CreateWriteContext();
        var proposal = new SprintOptimizerProposalDto
        {
            Reasoning = "Seeded proposal",
            SelectedTasks =
            [
                new SprintTaskSummaryDto
                {
                    ExternalId = todo.ExternalId,
                    Title = todo.Title,
                    Priority = todo.Priority,
                    Status = todo.Status.ToString(),
                    DueDate = todo.DueDate
                }
            ]
        };
        var job = new SprintOptimizerJob
        {
            CreatedByUserId = TestUsers.DevExternalId,
            MaxTasks = 8,
            DurationDays = 14,
            Name = "Seeded sprint",
            Status = AiBatchJobStatus.AwaitingApproval,
            CurrentPhase = SprintOptimizerPhase.AwaitingApproval,
            ProposalJson = SprintOptimizerJobMapper.SerializeProposal(proposal),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        job.GenerateNewExternalId();
        db.SprintOptimizerJobs.Add(job);
        await db.SaveChangesAsync();
        return job.ExternalId;
    }
}
