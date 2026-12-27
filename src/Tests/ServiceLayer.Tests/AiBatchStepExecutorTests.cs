#nullable enable

using Fistix.TaskManager.AiLayer.Shared;
using Fistix.TaskManager.Core.Abstractions.Repositories;
using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.DomainModel.Constants;
using Fistix.TaskManager.ServiceLayer.Tests.Fakes;
using Fistix.TaskManager.ServiceLayer.Todos;
using Fistix.TaskManager.ViewModel.Dtos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fistix.TaskManager.ServiceLayer.Tests;

public class AiBatchStepExecutorTests
{
    [Fact]
    public async Task Embedding_Skipped_WhenFeatureDisabled()
    {
        var executor = CreateExecutor(embeddings: false);
        var result = await executor.ExecuteAsync(AiBatchStepNames.Embedding, Guid.NewGuid(), onlyMissing: false, CancellationToken.None);
        Assert.True(result.skipped);
    }

    [Fact]
    public async Task Classify_Skipped_WhenAlreadyCompleted_AndOnlyMissing()
    {
        var todoId = Guid.NewGuid();
        var metadata = new FakeMetadataRepository();
        metadata.ByExternalId[todoId] = new TodoAiMetadata
        {
            ClassificationStatus = ClassificationStatus.Completed,
            AiPriority = "HIGH"
        };
        var classify = new FakeClassificationProcessor();
        var executor = CreateExecutor(classify: classify, metadata: metadata, classification: true);

        var result = await executor.ExecuteAsync(AiBatchStepNames.Classify, todoId, onlyMissing: true, CancellationToken.None);

        Assert.True(result.skipped);
        Assert.Equal(0, classify.Calls);
    }

    [Fact]
    public async Task Classify_Runs_WhenMissing()
    {
        var todoId = Guid.NewGuid();
        var classify = new FakeClassificationProcessor();
        var executor = CreateExecutor(classify: classify, classification: true);

        var result = await executor.ExecuteAsync(AiBatchStepNames.Classify, todoId, onlyMissing: true, CancellationToken.None);

        Assert.False(result.skipped);
        Assert.Equal(1, classify.Calls);
    }

    [Fact]
    public async Task UnknownStep_IsSkippedWithError()
    {
        var executor = CreateExecutor();
        var result = await executor.ExecuteAsync("Nope", Guid.NewGuid(), false, CancellationToken.None);
        Assert.True(result.skipped);
        Assert.Contains("Unknown step", result.error);
    }

    private static AiBatchStepExecutor CreateExecutor(
        bool embeddings = true,
        bool classification = true,
        FakeClassificationProcessor? classify = null,
        FakeMetadataRepository? metadata = null)
    {
        return new AiBatchStepExecutor(
            new FakeEmbeddingProcessor(),
            classify ?? new FakeClassificationProcessor(),
            new FakeTodoRepository(),
            metadata ?? new FakeMetadataRepository(),
            new FakeEmbeddingRepository(),
            summarizationPipeline: null!,
            new AiConfiguration
            {
                Features =
                {
                    EnableEmbeddings = embeddings,
                    EnableClassification = classification,
                    EnableSummarization = true
                }
            },
            NullLogger<AiBatchStepExecutor>.Instance);
    }

    private sealed class FakeEmbeddingProcessor : IEmbeddingProcessor
    {
        public Task ProcessQueuedAsync(Guid todoExternalId, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task BackfillMissingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeClassificationProcessor : IClassificationProcessor
    {
        public int Calls { get; private set; }
        public Task<TaskClassificationDto> ProcessAsync(Guid todoExternalId, bool force, CancellationToken cancellationToken)
            => ProcessQueuedAsync(todoExternalId, cancellationToken);
        public Task<TaskClassificationDto> ProcessQueuedAsync(Guid todoExternalId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new TaskClassificationDto { TodoExternalId = todoExternalId });
        }
    }

    private sealed class FakeEmbeddingRepository : ITodoEmbeddingRepository
    {
        public Task UpsertAsync(int todoId, float[] embedding, string model, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<TodoEmbedding?> GetByTodoIdAsync(int todoId, CancellationToken cancellationToken) => Task.FromResult<TodoEmbedding?>(null);
        public Task<IReadOnlyList<TodoEmbeddingSearchHit>> SearchSimilarAsync(float[] queryEmbedding, string embeddingModel, Guid? ownerExternalId, int limit, CancellationToken cancellationToken, IReadOnlyCollection<Guid>? allowedExternalIds = null)
            => Task.FromResult<IReadOnlyList<TodoEmbeddingSearchHit>>([]);
        public Task<IReadOnlyList<Guid>> GetTodoExternalIdsMissingEmbeddingsAsync(string embeddingModel, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Guid>>([]);
    }
}
