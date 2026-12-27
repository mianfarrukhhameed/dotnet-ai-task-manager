using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.DomainModel.Constants;
using Fistix.TaskManager.Integration.Tests.Infrastructure;
using Fistix.TaskManager.ViewModel.Commands.Todos;
using Fistix.TaskManager.ViewModel.Dtos;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace Fistix.TaskManager.Integration.Tests;

public sealed class AiApiTests : IntegrationTestBase
{
    public AiApiTests(PostgresFixture postgres) : base(postgres) { }

    private PostgresFixture _postgres => Postgres;

    [Fact]
    public async Task Summarize_ReturnsCachedSummary()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(client, $"cache-{Guid.NewGuid():N}");
        await SeedSummaryAsync(created.ExternalId, "Cached summary text");

        var response = await client.PostAsJsonAsync("/api/ai/summarize", new SummarizeTodoTaskCommand
        {
            TodoExternalId = created.ExternalId,
            Force = false
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await ApiJson.ReadAsync<TaskSummaryDto>(response);
        Assert.True(summary.FromCache);
        Assert.Equal("Cached summary text", summary.Summary);
    }

    [Fact]
    public async Task Summarize_Returns503_WhenFeatureDisabled()
    {
        await using var factory = new TodoApiFactory(_postgres, new Dictionary<string, string?>
        {
            ["Ai:Features:EnableSummarization"] = "false"
        });
        using var client = factory.CreateAuthenticatedClient();
        var created = await ApiJson.CreateTodoAsync(client, $"disabled-{Guid.NewGuid():N}");

        var response = await client.PostAsJsonAsync("/api/ai/summarize", new SummarizeTodoTaskCommand
        {
            TodoExternalId = created.ExternalId
        });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task ClassifyGet_ReturnsStoredStatus_AndOtherUserIsForbidden()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var owner = factory.CreateAuthenticatedClient("dev");
        using var other = factory.CreateAuthenticatedClient("other");
        var created = await ApiJson.CreateTodoAsync(owner, $"classify-{Guid.NewGuid():N}");

        var status = await owner.GetAsync($"/api/ai/classify/{created.ExternalId}");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);

        var forbidden = await other.PostAsJsonAsync("/api/ai/classify", new ClassifyTodoTaskCommand
        {
            TodoExternalId = created.ExternalId,
            Force = true
        });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task TemporalQuery_ReturnsDeterministicAnswer()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        await ApiJson.CreateTodoAsync(client, $"temporal-{Guid.NewGuid():N}");

        var response = await client.PostAsJsonAsync("/api/ai/query", new AiQueryCommand
        {
            Question = "What tasks are due this week?"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ApiJson.ReadAsync<AiQueryResponseDto>(response);
        Assert.False(string.IsNullOrWhiteSpace(payload.Answer));
    }

    [Fact]
    public async Task SemanticSearch_FindsSeededEmbedding()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        var title = $"vector-search-{Guid.NewGuid():N}";
        var created = await ApiJson.CreateTodoAsync(client, title, "semantic lookup target");
        await SeedEmbeddingAsync(created.ExternalId, $"{title} semantic lookup target");

        var response = await client.PostAsJsonAsync("/api/ai/todos/search/semantic", new SemanticSearchTodosCommand
        {
            Query = title,
            Limit = 5
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ApiJson.ReadAsync<SemanticSearchResponseDto>(response);
        Assert.Contains(payload.Results, r => r.TodoExternalId == created.ExternalId);
    }

    [Fact]
    public async Task ProposeAndExecuteTools_CreateTodo()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();

        var propose = await client.PostAsJsonAsync("/api/ai/propose-tools", new ProposeAiToolsCommand
        {
            Prompt = "Create a planning task"
        });
        Assert.Equal(HttpStatusCode.OK, propose.StatusCode);
        var proposal = await ApiJson.ReadAsync<ProposeAiToolsResponseDto>(propose);
        Assert.Contains(proposal.ProposedCalls, c => c.ToolName == "create_todo");

        var execute = await client.PostAsJsonAsync("/api/ai/execute-tools", new ExecuteAiToolsCommand
        {
            ConfirmedCalls = proposal.ProposedCalls
        });
        Assert.Equal(HttpStatusCode.OK, execute.StatusCode);
        var executed = await ApiJson.ReadAsync<ExecuteAiToolsResponseDto>(execute);
        Assert.Contains(executed.Results, r => r.Success);
    }

    [Fact]
    public async Task Transcribe_UsesStubSpeechService()
    {
        await using var factory = new TodoApiFactory(_postgres);
        using var client = factory.CreateAuthenticatedClient();
        using var form = new MultipartFormDataContent();
        var audio = new ByteArrayContent([1, 2, 3, 4]);
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/webm");
        form.Add(audio, "file", "clip.webm");

        var response = await client.PostAsync("/api/ai/transcribe", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ApiJson.ReadAsync<TranscribeAudioResponseDto>(response);
        Assert.Contains("planning", payload.Transcript ?? payload.RawTranscript, StringComparison.OrdinalIgnoreCase);
    }

    private async Task SeedSummaryAsync(Guid todoExternalId, string summary)
    {
        await using var db = _postgres.CreateWriteContext();
        var todo = await db.TodoTasks.Include(t => t.AiMetadata)
            .SingleAsync(t => t.ExternalId == todoExternalId);
        todo.AiMetadata ??= new TodoAiMetadata { TodoId = todo.Id, CreatedAt = DateTime.UtcNow };
        todo.AiMetadata.AiSummary = summary;
        todo.AiMetadata.AiSummaryModel = "stub";
        todo.AiMetadata.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    private async Task SeedEmbeddingAsync(Guid todoExternalId, string text)
    {
        await using var db = _postgres.CreateWriteContext();
        var todo = await db.TodoTasks.SingleAsync(t => t.ExternalId == todoExternalId);
        db.TodoEmbeddings.Add(new TodoEmbedding
        {
            TodoId = todo.Id,
            Embedding = new Vector(StubEmbeddingService.VectorFor(text)),
            EmbeddingModel = "bge-small-en-v1.5",
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }
}
