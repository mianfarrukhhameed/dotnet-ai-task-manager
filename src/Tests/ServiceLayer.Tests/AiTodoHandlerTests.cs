#nullable enable

using Fistix.TaskManager.AiLayer.Abstractions;
using Fistix.TaskManager.AiLayer.Implementations;
using Fistix.TaskManager.AiLayer.Shared;
using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.DomainModel.Constants;
using Fistix.TaskManager.Core.Exceptions;
using Fistix.TaskManager.ServiceLayer.Tests.Fakes;
using Fistix.TaskManager.ServiceLayer.Todos;
using Fistix.TaskManager.ViewModel.Commands.Todos;
using Fistix.TaskManager.ViewModel.Dtos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fistix.TaskManager.ServiceLayer.Tests;

public class AiTodoHandlerTests
{
    [Fact]
    public async Task Summarize_Throws_WhenFeatureDisabled()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var todo = TestFakes.MakeTodo(ownerId);
        var handler = new SummarizeTodoTaskCommandHandler(
            new FakeTodoRepository([todo]),
            new FakeMetadataRepository(),
            summarizationPipeline: null!,
            user,
            new AiConfiguration { Features = { EnableSummarization = false } },
            NullLogger<SummarizeTodoTaskCommandHandler>.Instance);

        await Assert.ThrowsAsync<FeatureDisabledException>(() =>
            handler.Handle(new SummarizeTodoTaskCommand { TodoExternalId = todo.ExternalId }, CancellationToken.None));
    }

    [Fact]
    public async Task Summarize_ReturnsCache_WithoutCallingPipeline()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var todo = TestFakes.MakeTodo(ownerId);
        var metadata = new FakeMetadataRepository();
        metadata.ByExternalId[todo.ExternalId] = new TodoAiMetadata
        {
            AiSummary = "Cached summary",
            AiSummaryModel = "fake",
            UpdatedAt = DateTime.UtcNow
        };
        var handler = new SummarizeTodoTaskCommandHandler(
            new FakeTodoRepository([todo]),
            metadata,
            summarizationPipeline: null!,
            user,
            new AiConfiguration { Features = { EnableSummarization = true } },
            NullLogger<SummarizeTodoTaskCommandHandler>.Instance);

        var result = await handler.Handle(
            new SummarizeTodoTaskCommand { TodoExternalId = todo.ExternalId, Force = false },
            CancellationToken.None);

        Assert.True(result.Payload.FromCache);
        Assert.Equal("Cached summary", result.Payload.Summary);
    }

    [Fact]
    public async Task Summarize_ThrowsForbidden_WhenOtherUser()
    {
        var (_, user) = TestFakes.CreateUser();
        var todo = TestFakes.MakeTodo(Guid.NewGuid());
        var handler = new SummarizeTodoTaskCommandHandler(
            new FakeTodoRepository([todo]),
            new FakeMetadataRepository(),
            summarizationPipeline: null!,
            user,
            new AiConfiguration { Features = { EnableSummarization = true } },
            NullLogger<SummarizeTodoTaskCommandHandler>.Instance);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            handler.Handle(new SummarizeTodoTaskCommand { TodoExternalId = todo.ExternalId }, CancellationToken.None));
    }

    [Fact]
    public async Task Classify_Throws_WhenFeatureDisabled()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var todo = TestFakes.MakeTodo(ownerId);
        var handler = new ClassifyTodoTaskCommandHandler(
            new FakeTodoRepository([todo]),
            new FakeClassificationProcessor(),
            user,
            new AiConfiguration { Features = { EnableClassification = false } },
            NullLogger<ClassifyTodoTaskCommandHandler>.Instance);

        await Assert.ThrowsAsync<FeatureDisabledException>(() =>
            handler.Handle(new ClassifyTodoTaskCommand { TodoExternalId = todo.ExternalId }, CancellationToken.None));
    }

    [Fact]
    public async Task Classify_InvokesProcessor_WhenEnabled()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var todo = TestFakes.MakeTodo(ownerId);
        var processor = new FakeClassificationProcessor();
        var handler = new ClassifyTodoTaskCommandHandler(
            new FakeTodoRepository([todo]),
            processor,
            user,
            new AiConfiguration { Features = { EnableClassification = true } },
            NullLogger<ClassifyTodoTaskCommandHandler>.Instance);

        var result = await handler.Handle(
            new ClassifyTodoTaskCommand { TodoExternalId = todo.ExternalId, Force = true },
            CancellationToken.None);

        Assert.Equal(todo.ExternalId, result.Payload.TodoExternalId);
        Assert.Equal(1, processor.Calls);
    }

    [Fact]
    public async Task ApplyPriority_WritesSuggestion_WhenCompleted()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var todo = TestFakes.MakeTodo(ownerId);
        todo.Priority = "Low";
        var metadata = new FakeMetadataRepository();
        metadata.ByExternalId[todo.ExternalId] = new TodoAiMetadata
        {
            ClassificationStatus = ClassificationStatus.Completed,
            AiPriority = "HIGH",
            ConfidenceScore = 0.9f
        };
        var handler = new ApplyAiPriorityCommandHandler(
            new FakeTodoRepository([todo]),
            metadata,
            user,
            TestFakes.CreateMapper(),
            new AiConfiguration { Features = { EnableClassification = true } });

        var result = await handler.Handle(
            new ApplyAiPriorityCommand { TodoExternalId = todo.ExternalId },
            CancellationToken.None);

        Assert.Equal("High", result.Payload.Priority);
        Assert.True(metadata.WasOverriddenSet);
    }

    [Fact]
    public async Task ApplyPriority_Throws_WhenSuggestionNotCompleted()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var todo = TestFakes.MakeTodo(ownerId);
        var metadata = new FakeMetadataRepository();
        metadata.ByExternalId[todo.ExternalId] = new TodoAiMetadata
        {
            ClassificationStatus = ClassificationStatus.Pending,
            AiPriority = "HIGH"
        };
        var handler = new ApplyAiPriorityCommandHandler(
            new FakeTodoRepository([todo]),
            metadata,
            user,
            TestFakes.CreateMapper(),
            new AiConfiguration { Features = { EnableClassification = true } });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.Handle(new ApplyAiPriorityCommand { TodoExternalId = todo.ExternalId }, CancellationToken.None));
    }

    [Fact]
    public async Task SemanticSearch_Throws_WhenEmbeddingsDisabled()
    {
        var (_, user) = TestFakes.CreateUser();
        var handler = new SemanticSearchTodosCommandHandler(
            pipeline: null!,
            new FakeTodoRepository(),
            user,
            new AiConfiguration { Features = { EnableSemanticSearch = true, EnableEmbeddings = false } },
            NullLogger<SemanticSearchTodosCommandHandler>.Instance);

        await Assert.ThrowsAsync<FeatureDisabledException>(() =>
            handler.Handle(new SemanticSearchTodosCommand { Query = "payments" }, CancellationToken.None));
    }

    [Fact]
    public async Task SemanticSearch_DropsHitsTheCallerCannotAccess()
    {
        var (ownerId, user) = TestFakes.CreateUser();
        var mine = TestFakes.MakeTodo(ownerId, "Mine");
        var theirs = TestFakes.MakeTodo(Guid.NewGuid(), "Theirs");
        var pipeline = new SemanticSearchPipeline(
            new FakeEmbedding(),
            new FakeVectorStore
            {
                Hits =
                [
                    new VectorSearchHit(mine.ExternalId, 1, 0.91),
                    new VectorSearchHit(theirs.ExternalId, 2, 0.90)
                ]
            },
            new FakeLexical(),
            new AiConfiguration { Features = { EnableSemanticSearch = true, EnableEmbeddings = true, SemanticSearch = { HybridEnabled = false, MinSimilarity = 0.1 } } },
            NullLogger<SemanticSearchPipeline>.Instance);

        var handler = new SemanticSearchTodosCommandHandler(
            pipeline,
            new FakeTodoRepository([mine, theirs]),
            user,
            new AiConfiguration { Features = { EnableSemanticSearch = true, EnableEmbeddings = true } },
            NullLogger<SemanticSearchTodosCommandHandler>.Instance);

        var result = await handler.Handle(new SemanticSearchTodosCommand { Query = "task", Limit = 5 }, CancellationToken.None);

        Assert.Single(result.Payload.Results);
        Assert.Equal(mine.ExternalId, result.Payload.Results[0].TodoExternalId);
    }

    private sealed class FakeClassificationProcessor : IClassificationProcessor
    {
        public int Calls { get; private set; }

        public Task<TaskClassificationDto> ProcessAsync(Guid todoExternalId, bool force, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new TaskClassificationDto { TodoExternalId = todoExternalId, Status = ClassificationStatus.Completed });
        }

        public Task<TaskClassificationDto> ProcessQueuedAsync(Guid todoExternalId, CancellationToken cancellationToken)
            => ProcessAsync(todoExternalId, false, cancellationToken);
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
}
