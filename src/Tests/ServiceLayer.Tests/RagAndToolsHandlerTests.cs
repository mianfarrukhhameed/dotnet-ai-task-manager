#nullable enable

using System.Text.Json;
using Fistix.TaskManager.AiLayer.Abstractions;
using Fistix.TaskManager.AiLayer.Implementations;
using Fistix.TaskManager.AiLayer.Models;
using Fistix.TaskManager.AiLayer.Shared;
using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.Exceptions;
using Fistix.TaskManager.ServiceLayer.Tests.Fakes;
using Fistix.TaskManager.ServiceLayer.Todos;
using Fistix.TaskManager.ViewModel.Commands.Todos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fistix.TaskManager.ServiceLayer.Tests;

public class RagAndToolsHandlerTests
{
    [Fact]
    public async Task Ask_Throws_WhenFeatureDisabled()
    {
        var (_, user) = TestFakes.CreateUser();
        var handler = CreateAskHandler(user, ragEnabled: false, hits: []);

        await Assert.ThrowsAsync<FeatureDisabledException>(() =>
            handler.Handle(new AiQueryCommand { Question = "What is due this week?" }, CancellationToken.None));
    }

    [Fact]
    public async Task Ask_TemporalList_SkipsLlm()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var todo = TestFakes.MakeTodo(ownerId, "Pay invoice");
        todo.DueDate = DateTime.UtcNow.Date;
        var llm = new FakeLlm { Response = "should not run" };
        var conversations = new FakeConversationRepository();
        var handler = CreateAskHandler(user, ragEnabled: true, hits: [], todos: [todo], llm: llm, conversations: conversations);

        var result = await handler.Handle(new AiQueryCommand { Question = "What is due today?" }, CancellationToken.None);

        Assert.Equal(0, llm.CallCount);
        Assert.Equal("deterministic-temporal", result.Payload.Model);
        Assert.Contains("Pay invoice", result.Payload.Answer);
        Assert.Single(conversations.Items);
    }

    [Fact]
    public async Task Ask_EmptyRetrieval_DoesNotCallLlm()
    {
        var (_, user) = TestFakes.CreateUser();
        var llm = new FakeLlm { Response = "should not run" };
        var handler = CreateAskHandler(user, ragEnabled: true, hits: [], llm: llm);

        var result = await handler.Handle(new AiQueryCommand { Question = "Explain the auth outage" }, CancellationToken.None);

        Assert.Equal(0, llm.CallCount);
        Assert.Equal(LlmOutputValidator.InsufficientContextMessage, result.Payload.Answer);
    }

    [Fact]
    public async Task ProposeTools_Throws_WhenFeatureDisabled()
    {
        var handler = new ProposeAiToolsCommandHandler(
            new ToolProposalPipeline(new FakeLlm(), NullLogger<ToolProposalPipeline>.Instance),
            new AiConfiguration { Features = { EnableFunctionCalling = false } },
            NullLogger<ProposeAiToolsCommandHandler>.Instance);

        await Assert.ThrowsAsync<FeatureDisabledException>(() =>
            handler.Handle(new ProposeAiToolsCommand { Prompt = "create a task" }, CancellationToken.None));
    }

    [Fact]
    public async Task ProposeTools_ReturnsValidatedCalls_FromStubLlm()
    {
        var llm = new FakeLlm
        {
            Response = """{"explanation":"create","calls":[{"toolName":"create_todo","arguments":{"title":"Plan sprint","description":"Draft plan"}}]}"""
        };
        var handler = new ProposeAiToolsCommandHandler(
            new ToolProposalPipeline(llm, NullLogger<ToolProposalPipeline>.Instance),
            new AiConfiguration { Features = { EnableFunctionCalling = true } },
            NullLogger<ProposeAiToolsCommandHandler>.Instance);

        var result = await handler.Handle(new ProposeAiToolsCommand { Prompt = "create a planning task" }, CancellationToken.None);

        Assert.Contains(result.Payload.ProposedCalls, c => c.ToolName == "create_todo");
    }

    [Fact]
    public async Task ExecuteTools_Throws_WhenFeatureDisabled()
    {
        var handler = new ExecuteAiToolsCommandHandler(
            new FakeExecutor(),
            new AiConfiguration { Features = { EnableFunctionCalling = false } },
            NullLogger<ExecuteAiToolsCommandHandler>.Instance);

        await Assert.ThrowsAsync<FeatureDisabledException>(() =>
            handler.Handle(new ExecuteAiToolsCommand
            {
                ConfirmedCalls = [new ProposedToolCallDto { ToolName = "search_todos" }]
            }, CancellationToken.None));
    }

    [Fact]
    public async Task ToolExecutor_RejectsUnknownTool_AndLogs()
    {
        var (_, user) = TestFakes.CreateUser();
        var logs = new FakeToolLog();
        var executor = new ToolExecutor(
            mediator: null!,
            new FakeTodoRepository(),
            logs,
            user,
            NullLogger<ToolExecutor>.Instance);

        var outcomes = await executor.ExecuteAsync(
        [
            new ProposedToolCall { ToolName = "drop_database", Arguments = new Dictionary<string, JsonElement>() }
        ]);

        Assert.False(outcomes[0].Success);
        Assert.Single(logs.Items);
    }

    private static AiQueryCommandHandler CreateAskHandler(
        FakeCurrentUser user,
        bool ragEnabled,
        List<VectorSearchHit> hits,
        List<TodoTask>? todos = null,
        FakeLlm? llm = null,
        FakeConversationRepository? conversations = null)
    {
        llm ??= new FakeLlm();
        conversations ??= new FakeConversationRepository();
        var search = new SemanticSearchPipeline(
            new FakeEmbedding(),
            new FakeVectorStore { Hits = hits },
            new FakeLexical(),
            new AiConfiguration { Features = { SemanticSearch = { HybridEnabled = false, MinSimilarity = 0.1 } } },
            NullLogger<SemanticSearchPipeline>.Instance);
        var rag = new RAGPipeline(llm, new AiConfiguration { Provider = "ollama" }, NullLogger<RAGPipeline>.Instance);
        return new AiQueryCommandHandler(
            rag,
            search,
            new FakeTodoRepository(todos ?? []),
            conversations,
            user,
            new AiConfiguration
            {
                Features = { EnableRag = ragEnabled, SemanticSearch = { HybridEnabled = false } },
                Provider = "ollama"
            },
            NullLogger<AiQueryCommandHandler>.Instance);
    }

    private sealed class FakeLlm : ILlmProviderService
    {
        public string Response { get; set; } = "ok";
        public int CallCount { get; private set; }
        public Task<string> GetCompletionAsync(string prompt, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(Response);
        }
    }

    private sealed class FakeEmbedding : IEmbeddingService
    {
        public string ModelName => "fake";
        public int Dimension => 3;
        public Task<float[]> GenerateEmbeddingAsync(string text, EmbeddingInputKind kind = EmbeddingInputKind.Passage, CancellationToken cancellationToken = default)
            => Task.FromResult(new float[] { 1, 0, 0 });
    }

    private sealed class FakeVectorStore : IVectorStore
    {
        public List<VectorSearchHit> Hits { get; set; } = [];
        public Task UpsertTodoEmbeddingAsync(int todoId, float[] embedding, string model, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<VectorSearchHit>> SearchAsync(float[] queryEmbedding, string embeddingModel, Guid? ownerExternalId, int limit, CancellationToken cancellationToken = default, IReadOnlyCollection<Guid>? allowedExternalIds = null)
            => Task.FromResult<IReadOnlyList<VectorSearchHit>>(Hits.Take(limit).ToList());
    }

    private sealed class FakeLexical : ILexicalTodoSearch
    {
        public Task<IReadOnlyList<LexicalSearchHit>> SearchAsync(string query, Guid? ownerExternalId, int limit, IReadOnlyCollection<Guid>? allowedExternalIds = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<LexicalSearchHit>>([]);
    }

    private sealed class FakeExecutor : IToolExecutor
    {
        public Task<IReadOnlyList<ToolExecutionOutcome>> ExecuteAsync(IReadOnlyList<ProposedToolCall> calls, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ToolExecutionOutcome>>([]);
    }

    private sealed class FakeToolLog : Core.Abstractions.Repositories.IToolExecutionLogRepository
    {
        public List<ToolExecutionLog> Items { get; } = [];
        public Task AddAsync(ToolExecutionLog log, CancellationToken cancellationToken)
        {
            Items.Add(log);
            return Task.CompletedTask;
        }
    }
}
